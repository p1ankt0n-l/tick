using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

public partial class Home {
    static readonly Regex QuickWhen=new Regex(@"^(?:(今天|明天|后天|[0-9]{4}-[0-9]{1,2}-[0-9]{1,2})\s*)?([0-9]{1,2}[:：][0-9]{2})?(?:\s+|$)");
    static readonly Regex QuickParent=new Regex(@"(?:^|\s)[@＠]([^@＠]*)$");
    string pickedParent="",pickedSuffix="";
    Popup matches;
    void HideMatches(){
        if(matches!=null)matches.IsOpen=false;
        matches=null;
        if(draft=="")pickedParent=pickedSuffix="";
    }
    void SuggestPrevious(TextBox box){
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(90)};
        var content=Col();
        var pop=new Popup{PlacementTarget=box,Placement=PlacementMode.Top,AllowsTransparency=true,StaysOpen=true,
            Child=Box(content,surface,8,6,6),Focusable=false};
        int pos=0;
        Todo[] found=new Todo[0];
        Action<Todo> choose=item=>{
            var match=QuickParent.Match(box.Text);
            if(!match.Success)return;
            string suffix="@"+item.name;
            var title=box.Text.Substring(0,match.Index).TrimEnd();
            if(title.Length+1+suffix.Length>box.MaxLength){Flash("任务名称过长，请在详情中连接");return;}
            pickedParent=item.id;pickedSuffix=suffix;
            box.Text=(title+" "+suffix).TrimStart();
            timer.Stop();pop.IsOpen=false;box.Focus();box.CaretIndex=box.Text.Length;
        };
        Action show=()=>{
            content.Children.Clear();
            for(int i=0;i<found.Length;i++){
                var item=found[i];
                var label=item.name+" · "+ProjectName(item.p);
                var b=Hit(Txt(EdShort(label,30),12,i==pos?sky:ink),()=>choose(item),label,32,i==pos?selected:surface);
                b.Width=250;b.Focusable=false;b.Padding=T(8);b.HorizontalContentAlignment=HorizontalAlignment.Left;
                content.Children.Add(b);
            }
            if(found.Length==0)content.Children.Add(Txt("没有匹配的上一步",12,second));
            pop.IsOpen=true;matches=pop;
        };
        box.TextChanged+=(s,e)=>{
            timer.Stop();pop.IsOpen=false;
            if(pickedParent!=""&&box.Text.EndsWith(pickedSuffix,StringComparison.Ordinal))return;
            pickedParent=pickedSuffix="";
            if(QuickParent.IsMatch(box.Text))timer.Start();
        };
        timer.Tick+=(s,e)=>{
            timer.Stop();
            if(box!=quick||!box.IsKeyboardFocusWithin)return;
            var match=QuickParent.Match(box.Text);
            if(!match.Success)return;
            string q=match.Groups[1].Value.Trim();
            found=db.tasks.AsEnumerable().Reverse().Where(t=>!HistoricalProject(t.p)&&
                (t.name.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0||
                 ProjectName(t.p).IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0)).Take(6).ToArray();
            pos=0;show();
        };
        box.PreviewKeyDown+=(s,e)=>{
            if(!pop.IsOpen||found.Length==0)return;
            if(e.Key==System.Windows.Input.Key.Up||e.Key==System.Windows.Input.Key.Down){
                pos=(pos+found.Length+(e.Key==System.Windows.Input.Key.Up?-1:1))%found.Length;show();e.Handled=true;
            }else if(e.Key==System.Windows.Input.Key.Tab||e.Key==System.Windows.Input.Key.Enter){choose(found[pos]);e.Handled=true;}
        };
        box.Unloaded+=(s,e)=>{timer.Stop();pop.IsOpen=false;};
        box.LostKeyboardFocus+=(s,e)=>{timer.Stop();pop.IsOpen=false;};
    }
    bool HistoricalProject(string id){Project p;return projectById.TryGetValue(id,out p)&&p.archived;}
    Todo ParseQuick(string value){
        var task=new Todo{p=db.defaultProject};
        Todo parent=null;
        var mention=QuickParent.Match(value);
        if(pickedParent!=""&&value.EndsWith(pickedSuffix,StringComparison.Ordinal)&&index.TryGetValue(pickedParent,out parent))
            value=value.Substring(0,value.Length-pickedSuffix.Length).TrimEnd();
        else if(mention.Success){
            var choices=db.tasks.Where(t=>t.name==mention.Groups[1].Value.Trim()).Take(2).ToList();
            if(choices.Count!=1){Flash("请从候选中选择上一步");return null;}
            parent=choices[0];value=value.Substring(0,mention.Index).TrimEnd();
        }
        var projectMatch=Regex.Match(value,@"(?:^|\s)[#＃]([^#＃]+)$");
        if(projectMatch.Success){
            var target=db.projects.Find(p=>!p.archived&&p.name==projectMatch.Groups[1].Value.Trim());
            if(target!=null){task.p=target.id;value=value.Substring(0,projectMatch.Index).TrimEnd();}
        }
        var when=QuickWhen.Match(value);
        if(when.Success&&when.Length<value.Length){
            string date=when.Groups[1].Value,time=when.Groups[2].Value.Replace('：',':');
            DateTime dt;
            if(date=="明天"||date=="后天")task.plan=Key(DateTime.Today.AddDays(date=="明天"?1:2));
            else if(date!=""&&date!="今天"){
                if(!DateTime.TryParseExact(date,"yyyy-M-d",CultureInfo.InvariantCulture,DateTimeStyles.None,out dt)){
                    Flash("计划日期无效");return null;
                }
                task.plan=Key(dt);
            }
            if(time!=""){
                if(!DateTime.TryParseExact(time,"H:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out dt)){
                    Flash("计划时间无效");return null;
                }
                task.planTime=dt.ToString("HH:mm",CultureInfo.InvariantCulture);
            }
            value=value.Substring(when.Length).Trim();
        }
        if(value==""){Flash("请输入任务名称");return null;}
        task.name=value;
        if(parent!=null){
            task.p=parent.p;task.prev=parent.id;
            if(DailyTasks.Active(parent))DailyTasks.Follow(task,parent,today);
            else if(dailyDraft){Flash("普通任务不能连接每日步骤");return null;}
        }else if(dailyDraft)DailyTasks.Enable(task,task.plan,today);
        return task;
    }
}
