using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public partial class Home {
    bool historyMode;
    Button ArchivePicker(){
        Button pick=null;
        pick=Cmd(prefs.ArchiveDays==0?"关闭":prefs.ArchiveDays+" 天后",()=>{
            var menu=MenuShell();
            foreach(var n in new[]{7,30,90,0}){
                int d=n;
                AddMenu(menu,n==0?"关闭":n+" 天后",()=>Configure(()=>{prefs.ArchiveDays=d;RefreshWork();}),n==prefs.ArchiveDays);
            }
            Pop(menu,pick);
        },"down",sky,selected,13,31,10);
        return pick;
    }
    bool HistoricalTask(Todo t,string cutoff){
        Project p;
        return (projectById.TryGetValue(t.p,out p)&&p.archived)||
            (prefs.ArchiveDays>0&&!DailyTasks.Active(t)&&t.done!=""&&String.CompareOrdinal(t.done,cutoff)<=0);
    }
    void OpenProject(Project p,bool graph){
        project=filter=p.id;
        query="";historyMode=p.archived;limit=36;
        page=graph?"导图":"清单";
        RefreshWork();
    }
    void Archive(Project p){
        if(!p.archived&&(p.id==db.defaultProject||db.tasks.Any(t=>t.p==p.id&&(t.done==""||DailyTasks.Active(t))))){
            Ask(work,"暂不能归档","请先完成全部任务并停止重复。如为默认项目，请先到设置更换默认项目。");return;
        }
        p.archived=!p.archived;
        if(p.archived){
            if(filter==p.id)filter="";
            if(project==p.id)project=db.defaultProject;
            if(prefs.LastProject==p.id)prefs.LastProject="";
        }
        SaveRefresh();
    }
    FrameworkElement ProjectOverview(){
        var panel=new DockPanel();
        var header=Line(Row(Txt("项目进度",17,ink,true),Space(12),Txt("已完成 / 全部任务",12,second)),
            Row(Cmd("项目周报",()=>ShowReport(work,DateTime.Today),"chart",sky),Space(7),
                Primary("新建项目",()=>ProjectEditor(null))));
        header.Margin= new Thickness(0,0,0,14);
        DockAt(panel,header,Dock.Top);
        var list=Col();
        var tasks=db.tasks.ToLookup(t=>t.p);
        bool archived=false;
        foreach(var entry in db.projects.OrderBy(p=>p.archived)){
            var p=entry;
            if(p.archived&&!archived){list.Children.Add(Txt("已归档",13,second));archived=true;}
            var group=tasks[p.id];
            int total=group.Count(),done=group.Count(t=>t.done!="");
            double frac=total==0?0:(double)done/total;
            var bar=new Grid{Height=5,Background=edge};
            bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(frac,GridUnitType.Star)});
            bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1-frac,GridUnitType.Star)});
            bar.Children.Add(Box(null,Paint(dots[p.color]),2));
            var title=Line(Row(ProjectDot(p.id),Space(8)),Txt(done+" / "+total+"    "+Math.Round(frac*100)+"%",12,second),
                Txt(EdShort(p.name,20),14,ink,true));
            var main=Hit(Col(title,SpaceV(10),bar),()=>OpenProject(p,false),"查看清单 · "+p.name,54);
            main.HorizontalContentAlignment=HorizontalAlignment.Stretch;main.Padding=T(10);
            var actions=Row(Space(12),Cmd("导图",()=>OpenProject(p,true),"map",sky),
                IconBtn("pen","编辑项目",()=>ProjectEditor(p)),Space(6),
                Cmd(p.archived?"恢复":"归档",()=>Archive(p),null,second));
            var card=Box(Line(null,actions,main),soft,10,8,9);
            card.Margin=new Thickness(0,4,4,6);
            list.Children.Add(card);
        }
        panel.Children.Add(Scroll(list));return panel;
    }

    string WeeklyReport(DateTime date){
        var start=RvMonday(date);
        var days=RvRead(start,7,false);
        var next=RvRead(start.AddDays(7),7,true);
        var result=new StringBuilder("项目周报  "+RvIso(start)+" 至 "+RvIso(start.AddDays(6)));
        var completed=days.SelectMany(d=>d.Done.Select(t=>new{task=t,text=RvShort(d.Date)+"  "+t.name})).ToLookup(v=>v.task.p);
        var updates=days.SelectMany(d=>d.Logs.Select(l=>new{task=l.Key,text=RvShort(d.Date)+"  "+l.Key.name+" · "+l.Value.text})).ToLookup(v=>v.task.p);
        var plans=next.SelectMany(d=>d.Scheduled.Concat(d.Daily).Where(t=>!DailyTasks.Completed(t,d.Key)&&
            (DailyTasks.Active(t)||t.done=="")&&DailyTasks.Scheduled(t,d.Key))
            .Select(t=>new{task=t,text=RvShort(d.Date)+"  "+t.name})).ToLookup(v=>v.task.p);
        var open=db.tasks.Where(t=>t.done==""&&!DailyTasks.Active(t)&&String.CompareOrdinal(t.plan,days[6].Key)<=0).ToLookup(t=>t.p);
        foreach(var p in db.projects){
            if(!completed.Contains(p.id)&&!updates.Contains(p.id)&&!plans.Contains(p.id)&&!open.Contains(p.id))continue;
            result.AppendLine().AppendLine().Append("【"+p.name+"】");
            Action<string,IEnumerable<string>> section=(title,lines)=>{
                bool first=true;
                foreach(string line in lines){
                    if(first){result.AppendLine().Append(title);first=false;}
                    result.AppendLine().Append("  • "+line);
                }
            };
            section("本周完成",completed[p.id].Select(v=>v.text));
            section("进展记录",updates[p.id].Select(v=>v.text));
            section("当前待跟进",open[p.id].Select(t=>t.name+(Waiting(t)?"（等待 "+Blocking(t).name+"）":"")));
            section("下周计划",plans[p.id].Select(v=>v.text));
        }
        return result.ToString();
    }
    void ShowReport(Window owner,DateTime date){
        var w=Sheet(owner,"项目周报",560,580);
        var panel=new DockPanel{Margin=new Thickness(18,12,18,16)};
        var status=Txt("可编辑后复制，不影响原任务",12,second);
        var content=WeeklyReport(date);
        var editor=Input(content,"周报内容",Math.Max(32000,content.Length+5000),true);
        editor.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        var copy=Primary("复制周报",()=>{
            try{Clipboard.SetText(editor.Text);status.Text="已复制";}
            catch(System.Runtime.InteropServices.ExternalException){status.Text="剪贴板正忙，请重试";}
        });
        DockAt(panel,Line(status,Row(Cmd("关闭",w.Close),Space(8),copy)),Dock.Bottom);
        var field=Box(editor,soft,8,12,10);
        field.Margin=new Thickness(0,0,0,14);panel.Children.Add(field);w.Content=panel;
        Dialogue(w);
    }
}
