using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

public partial class Home {
    TextBlock progressLabel;
    Grid progressTrack;
    int doneToday,totalToday;
    static readonly string[] dots={"#4795EF","#28B49A","#D9A23A","#A284F3","#F07D70","#51B6D0"};
    FrameworkElement ProjectDot(string id){
        Project p;
        int color=projectById.TryGetValue(id,out p)?p.color:0;
        return new Border{Width=7,Height=7,CornerRadius=new CornerRadius(4),Background=Paint(dots[color]),
            VerticalAlignment=VerticalAlignment.Center,ToolTip=ProjectName(id)};
    }
    Grid ProgressStrip(){
        var track=progressTrack=new Grid{Background=edge,Height=prefs.ShowProgress?2:1};
        track.ColumnDefinitions.Add(new ColumnDefinition());
        track.ColumnDefinitions.Add(new ColumnDefinition());
        track.Children.Add(Box(null,blue,1));
        return track;
    }
    void SetProgress(int done,int total){
        doneToday=done;totalToday=total;
        if(progressTrack==null)return;
        progressLabel.Text=prefs.ShowProgress&&total>0?done+"/"+total:"";
        int n=prefs.ShowProgress?Math.Max(0,done):0;
        progressTrack.ColumnDefinitions[0].Width=new GridLength(n,GridUnitType.Star);
        progressTrack.ColumnDefinitions[1].Width=new GridLength(Math.Max(total-n,total==0?1:0),GridUnitType.Star);
    }

    // Only retain rows currently on the widget. Keep their WPF controls and
    // input handlers alive through unrelated edits and layout refreshes.
    sealed class RowEntry {
        internal string Key,Status;
        internal FrameworkElement View;
        internal Action Apply;
    }
    readonly Dictionary<Todo,RowEntry> widgetRows=new Dictionary<Todo,RowEntry>();
    FrameworkElement WidgetRow(Todo t){
        Project pr;
        var key=String.Join("\n",today,t.name,t.p,ProjectName(t.p),projectById.TryGetValue(t.p,out pr)?pr.color.ToString():"",t.plan,t.due,t.dueTime,t.planTime,
            DailyTasks.Carried(t,today).ToString(),t.dailyFrom,t.cycle,t.every.ToString(),Depth(t).ToString(),
            prefs.FocusMode.ToString(),prefs.ProjectDots.ToString(),t.prev==""?"":String.Join("|",t.Parents().Select(id=>id+index[id].name+index[id].done)));
        string status=t.done+t.CompletedTime(t.done)+t.star;
        RowEntry found;
        if(widgetRows.TryGetValue(t,out found)&&found.Key==key){
            if(found.Status==status)return found.View;
            if(found.Apply!=null){found.Status=status;found.Apply();return found.View;}
        }
        found=new RowEntry{Key=key,Status=status};
        found.View=TaskLine(t,this,true,found);
        widgetRows[t]=found;
        return found.View;
    }
    bool showBlocked,showCompleted;
    readonly List<Todo> widgetDay=new List<Todo>(),widgetCarry=new List<Todo>();
    readonly Dictionary<string,Button> pageButtons=new Dictionary<string,Button>();
    bool dayRowsDirty=true;
    Todo locatedTask;
    void CollectDay(){
        widgetDay.Clear();widgetCarry.Clear();
        var plain=new List<Todo>();
        foreach(var t in db.tasks){
            if(PinnedDaily(t))widgetDay.Add(t);
            else if(ListDay(t)==today)plain.Add(t);
            else if(DailyTasks.Carried(t,today))widgetCarry.Add(t);
        }
        widgetDay.AddRange(plain);dayRowsDirty=false;
    }
    void PopulateWidget(double offset){
        if(dayRowsDirty)CollectDay();
        var current=widgetDay;
        var pending=widgetCarry;
        SetProgress(current.Count(t=>t.done==today),current.Count);
        var rows=new List<FrameworkElement>();
        var keep=new HashSet<Todo>();
        Action<List<Todo>> display=list=>{
            if(locatedTask!=null&&list.Count>showCount&&list.Contains(locatedTask)&&!list.Take(showCount).Contains(locatedTask)){
                keep.Add(locatedTask);rows.Add(WidgetRow(locatedTask));
            }
            foreach(var t in list.Take(showCount)){keep.Add(t);rows.Add(WidgetRow(t));}
            if(list.Count>showCount){
                string key=rows.Count.ToString();
                Button more;
                if(!pageButtons.TryGetValue(key,out more)){
                    more=Cmd("查看更多",()=>{locatedTask=null;showCount+=24;RepaintList();},"down",sky);
                    pageButtons[key]=more;
                }
                more.Tag=Depth(list[showCount])>0?new Action(RepaintList):null;
                rows.Add(more);
            }
        };
        Action<string,List<Todo>,bool,Action> group=(label,list,open,toggle)=>{
            if(list.Count==0)return;
            bool carry=label=="昨日遗留";
            var tone=carry?alert:second;
            var head=Line(Row(Glyph(carry?"carry":"list",15,tone),Space(8),Txt(label,12,tone),Space(8),
                Txt(list.Count.ToString(),12,tone,true)),Glyph(open?"down":"right",15,tone));
            var button=Hit(head,()=>{toggle();RepaintList();},label,30,surface);
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Padding=T(9);
            button.Margin=new Thickness(5,6,6,3);rows.Add(button);
            if(open)display(list);
        };
        if(current.Count+pending.Count==0){
            var btn=Hit(Col(Glyph("list",24,quiet),SpaceV(9),Txt("今天还没有待办",13,quiet)),Write,"点此添加任务",98,null,paper);
            btn.Margin=Top(Math.Max(0,(Height-210)/2));rows.Add(btn);
        }
        if(prefs.FocusMode){
            var ready=current.Where(t=>t.done==""&&!Waiting(t)).OrderByDescending(t=>t.star).ToList();
            display(ready);
            group("等待上一步",current.Where(Waiting).ToList(),showBlocked,()=>showBlocked=!showBlocked);
            group("已完成",current.Where(t=>t.done!="").ToList(),showCompleted,()=>showCompleted=!showCompleted);
        } else display(current);
        group("昨日遗留",pending,expandCarry,()=>expandCarry=!expandCarry);
        foreach(var task in widgetRows.Keys.Where(t=>!keep.Contains(t)).ToList())widgetRows.Remove(task);
        // Keep the unmodified prefix and suffix attached, including a scrolled row.
        int first=0,tail=0;
        int before=items.Children.Count,common=Math.Min(before,rows.Count);
        while(first<common&&items.Children[first]==rows[first])first++;
        if(first==before&&first==rows.Count)return;
        while(tail<common-first&&items.Children[before-1-tail]==rows[rows.Count-1-tail])tail++;
        if(first+tail<before)items.Children.RemoveRange(first,before-first-tail);
        for(int i=first;i<rows.Count-tail;i++)items.Children.Insert(i,rows[i]);
        if(offset>0)scroll.ScrollToVerticalOffset(offset);
    }
    void RevealTask(string id,bool scrollTo=true){
        Todo task;
        if(!index.TryGetValue(id,out task))return;
        if(work!=null&&page=="导图"){if(activeGraph!=null&&scrollTo)activeGraph.Highlight(new[]{id});return;}
        var list=work==null?items:page=="清单"&&fullScroll!=null?fullScroll.Content as StackPanel:null;
        if(list==null||work==null&&folded)return;
        var row=list.Children.OfType<Panel>().FirstOrDefault(el=>el.Tag==task);
        if(row==null&&scrollTo&&work==null&&(ListDay(task)==today||DailyTasks.Carried(task,today))){
            locatedTask=task;
            if(DailyTasks.Carried(task,today))expandCarry=true;
            if(prefs.FocusMode&&Waiting(task))showBlocked=true;
            if(prefs.FocusMode&&task.done!="")showCompleted=true;
            RepaintList();
            row=list.Children.OfType<Panel>().FirstOrDefault(el=>el.Tag==task);
        }
        if(row==null)return;
        var color=new SolidColorBrush(Colors.Transparent);
        row.Background=color;
        color.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(((SolidColorBrush)selected).Color,
            Colors.Transparent,TimeSpan.FromSeconds(1.8)){FillBehavior=FillBehavior.Stop});
        if(scrollTo)Dispatcher.BeginInvoke(new Action(()=>{if(row.IsLoaded)row.BringIntoView();}),DispatcherPriority.Loaded);
    }
    void JumpTo(Todo task,Window owner){
        if(work!=null){
            project=task.p;filter=task.p;query="";historyMode=false;
            if(page!="导图")page="清单";
            RefreshWork(task.id);RevealTask(task.id);
        }else if(ListDay(task)==today||DailyTasks.Carried(task,today)){
            if(DailyTasks.Carried(task,today))expandCarry=true;
            if(prefs.FocusMode&&Waiting(task))showBlocked=true;
            if(prefs.FocusMode&&task.done!="")showCompleted=true;
            if(!items.Children.OfType<FrameworkElement>().Any(e=>e.Tag==task)){
                locatedTask=task;
                RepaintList();
            }
            RevealTask(task.id);Flash("已定位 · "+EdShort(task.name,16));
        }else Edit(owner,task);
    }
}
