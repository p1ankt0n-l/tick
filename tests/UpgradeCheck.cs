#if CHECK
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Threading;

public partial class Home {
    void TestUpgrade(){
        var original=db;
        var originalProject=project;
        var originalPage=page;
        var originalFilter=filter;
        var saved=prefs.LastProject;
        try {
            db=new Db();db.EnsureDefaultProject();
            var paperProject=new Project{name="论文撰写",color=3};
            var p=new Project{name="实验",color=1};
            var q=new Project{name="数值模拟",color=2};
            db.projects.AddRange(new[]{p,q,paperProject});
            var a=new Todo{name="整理实验数据",p=p.id};
            var b=new Todo{name="核对模拟结果",p=p.id};
            var c=new Todo{name="绘制对比图",p=p.id,prev=a.id};
            var d=new Todo{name="更新论文图表",p=p.id,prev=c.id};
            var important=new Todo{name="修改开题报告",p=paperProject.id,star=true,planTime="15:00"};
            var finished=new Todo{name="提交计算任务",p=q.id,done=today};
            var earlier=new Todo{name="汇总文献",p=paperProject.id,plan=Key(DateTime.Today.AddDays(-1))};
            db.tasks.AddRange(new[]{a,b,c,d,important,finished,earlier});
            a.logs.Add(new LogItem{date=today,text="完成第一组测量"});
            SaveRefresh();
            var quickItem=ParseQuick("明天15:00 整理实验数据 #实验");
            Test(quickItem.name==a.name&&quickItem.p==p.id&&quickItem.planTime=="15:00"&&quickItem.plan==Key(DateTime.Today.AddDays(1)),
                "quick entry extracts project, day and time");
            var linked=ParseQuick("检查图例 #数值模拟 @绘制对比图");
            Test(linked.prev==c.id&&linked.p==p.id&&linked.name=="检查图例","quick predecessor overrides explicit project");
            Test(ParseQuick("后天 9:30 整理结果").planTime=="09:30"&&ParseQuick("23:62 错误时间")==null&&
                ParseQuick("联系 a@example.com").name=="联系 a@example.com","quick entry validates time and preserves email");
            AddDependency(this,c,b);store.Flush();
            Test(Waiting(c)&&c.also.Single()==b.id&&store.Load().tasks.Single(t=>t.id==c.id).Depends(b.id),
                "second dependency persists");
            var bad=db.Snapshot();bad.tasks.Single(t=>t.id==b.id).prev=d.id;
            bool rejected=false;
            try{Store.Encode(bad);}catch(InvalidDataException){rejected=true;}
            Test(rejected&&EdBranch(b).Contains(d.id),"secondary dependency cycles rejected");
            Test(ToggleTask(a,this)&&Waiting(c)&&Blocking(c)==b,"one of two prerequisites still blocks completion");
            prefs.FocusMode=true;prefs.ProjectDots=true;hintLayer.Visibility=Visibility.Collapsed;
            RepaintList();UpdateLayout();
            var visible=items.Children.OfType<FrameworkElement>().Select(e=>e.Tag).OfType<Todo>().ToList();
            Capture(shell,"focus");
            Record("Focus rows: "+String.Join(" ",visible.Select(item=>item.name))+" "+doneToday+"/"+totalToday);
            Test(visible.SequenceEqual(new[]{important,b})&&doneToday==2&&totalToday==6,"focus prioritises starred items and folds waiting and done");
            JumpTo(earlier,this);
            Test(expandCarry&&items.Children.OfType<FrameworkElement>().Any(e=>e.Tag==earlier),"jump expands yesterday's unfinished tasks");
            expandCarry=false;prefs.FocusMode=prefs.ProjectDots=false;RepaintList();
            work=Sheet(this,"测试",850,588,true);project=p.id;
            foreach(string tab in new[]{"项目","导图"}){
                page=tab;RefreshWork();
                var body=(FrameworkElement)work.Content;
                var size=new Size(810,506);
                body.Measure(size);body.Arrange(new Rect(size));body.UpdateLayout();
                Capture(body,tab=="项目"?"overview":"dependencies");
            }
            Test(activeGraph!=null&&activeGraph.Link!=null,"graph supports dragging a prerequisite");
            prefs.Views[p.id].Folded.Add(a.id);RefreshWork(d.id);
            Test(!prefs.Views[p.id].Folded.Contains(a.id),"jump expands a folded ancestor");
            work=null;activeGraph=null;
            Test(ToggleTask(b,this)&&!Waiting(c)&&ToggleTask(c,this),"last prerequisite unlocks the shared step");
            Test(!ToggleTask(b,this),"cannot undo a prerequisite after its child is completed");
            UndoLast();store.Flush();
            Test(db.tasks.Single(t=>t.id==c.id).done==""&&store.Load().tasks.Single(t=>t.id==b.id).done==today,
                "Ctrl+Z restores the last edit and saves it");
            var current=db.tasks.Single(t=>t.id==c.id);
            var answer=Dispatcher.InvokeAsync(()=>{
                var dialog=OwnedWindows.Cast<Window>().Single(w=>w.IsVisible);
                try{
                    var ok=DeleteCheckNodes<Button>((DependencyObject)dialog.Content).Single(btn=>AutomationProperties.GetName(btn)=="确定");
                    ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,ok));
                }finally{if(dialog.IsVisible)dialog.Close();}
            },DispatcherPriority.Background);
            var later=Key(DateTime.Today.AddDays(2));
            ShiftFollowing(this,current,later,EdBranch(current));
            answer.Task.GetAwaiter().GetResult();
            Test(db.tasks.Single(t=>t.id==d.id).plan==later,"rescheduling shifts unfinished descendants once");
            current.plan=later;SaveRefresh();
            var prompt=Dispatcher.InvokeAsync(()=>{
                var dialog=OwnedWindows.Cast<Window>().Single(w=>w.IsVisible);
                try{
                    var ok=DeleteCheckNodes<Button>((DependencyObject)dialog.Content).Single(btn=>AutomationProperties.GetName(btn)=="删除");
                    ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,ok));
                }finally{if(dialog.IsVisible)dialog.Close();}
            },DispatcherPriority.Background);
            bool deleted=ConfirmDeleteTask(this,current);
            prompt.Task.GetAwaiter().GetResult();
            SaveRefresh();
            Test(deleted&&db.tasks.Single(t=>t.id==d.id).Parents().Count()==2,"delete bridges every prerequisite");
            UndoLast();
            Test(db.tasks.Any(t=>t.id==c.id&&t.also.Single()==b.id),"undo recovers removed task and edges");
            var reportTask=new Todo{name="准备组会",p=p.id,plan=Key(RvMonday(DateTime.Today).AddDays(8))};
            db.tasks.Add(reportTask);SaveRefresh();
            var report=WeeklyReport(DateTime.Today);
            Test(report.Contains("【实验】")&&report.Contains("完成第一组测量")&&report.Contains("下周计划")&&report.Contains("准备组会"),
                "project report separates records from next week's plans");
            var archivable=db.projects.Single(x=>x.id==q.id);
            Archive(archivable);
            Test(archivable.archived&&HistoricalTask(db.tasks.Single(t=>t.id==finished.id),today),"archived project keeps searchable history");
            Archive(archivable);
            Test(!archivable.archived,"project can be restored");
            var notice=new Todo{name="提交报告",p=p.id,due=today,dueTime="12:00",reminded=true};
            db.tasks.Add(notice);SaveRefresh();
            var at=DateTime.Today.AddHours(11).AddMinutes(57);
            Snooze(notice,at,10);store.Flush();
            var read=store.Load().tasks.Single(t=>t.id==notice.id);
            Test(!read.ReminderDue(at.AddMinutes(9),15)&&read.ReminderDue(at.AddMinutes(10),15),"snooze survives reload and can fire after the original deadline");
            TestSchedules();TestReplica();
        }finally{
            work=null;activeGraph=null;fullScroll=null;project=originalProject;filter=originalFilter;page=originalPage;
            prefs.LastProject=saved;prefs.FocusMode=prefs.ProjectDots=expandCarry=showBlocked=showCompleted=false;
            db=original;SaveRefresh();store.Flush();
        }
    }
    void TestSchedules(){
        var set=new Db();
        var item=new Todo{name="每月末"};
        set.tasks.Add(item);
        DailyTasks.Enable(item,"2028-01-31","2028-01-31","monthly");
        DailyTasks.Roll(set,"2028-02-01");
        var copy=new Todo{name="后续",prev=item.id};set.tasks.Add(copy);
        DailyTasks.Follow(copy,item,"2028-02-01");
        Test(copy.plan=="2028-02-29"&&!DailyTasks.Scheduled(copy,"2028-01-31"),"monthly leap day and late join without backfill");
        set=Store.Decode(Store.Encode(set));DailyTasks.Roll(set,"2028-03-01");
        Test(set.tasks.All(t=>t.plan=="2028-03-31"),"month end anchor survives short months and reload");
        DailyTasks.Disable(set.tasks[0],"2028-03-02");
        Test(DailyTasks.Scheduled(set.tasks[0],"2028-02-29")&&!DailyTasks.Scheduled(set.tasks[0],"2028-02-28"),"history respects monthly rules");
        Test(DailyTasks.Next("2028-01-01","2028-01-01","weekdays",1)=="2028-01-03"&&
             DailyTasks.Next("2028-01-01","2028-01-03","weekly",1)=="2028-01-08"&&
             DailyTasks.Next("2028-01-01","2028-01-08","interval",3)=="2028-01-10","weekday, weekly, interval next occurrence");
    }
    void TestReplica(){
        var dir=App.FileAt("test-share");Directory.CreateDirectory(dir);
        var source=db.Snapshot();
        var initial=Replica.Exchange(dir,source,"");
        var peer=source.Snapshot();
        peer.tasks[0].name="设备二";
        var updated=Replica.Exchange(dir,peer,initial.Head);
        var received=Replica.Exchange(dir,source,initial.Head);
        Test(received.Incoming.tasks[0].name=="设备二"&&!received.Conflict&&updated.Head==received.Head,
             "shared folder accepts a new remote revision");
        source.tasks[0].name="设备一";
        var clash=Replica.Exchange(dir,source,initial.Head);
        Test(clash.Conflict&&clash.Incoming.tasks[0].name=="设备二","concurrent edits do not auto-overwrite");
        var kept=Replica.Exchange(dir,source,clash.Head,true);
        Test(!kept.Conflict&&Directory.GetFiles(dir,"Tick-conflict-*.json").Length==1&&
            Store.Decode(File.ReadAllText(Path.Combine(dir,"Tick-v3.json"))).tasks[0].name=="设备一",
            "explicit conflict resolution backs up the other copy");
        var malformed=Path.Combine(dir,"Tick-v3.json");
        File.WriteAllText(malformed,"broken");
        bool rejected=false;
        try{Replica.Exchange(dir,source,kept.Head);}catch(InvalidDataException){rejected=true;}
        Test(rejected&&File.ReadAllText(malformed)=="broken","malformed shared data cannot replace local data");
    }
}
#endif
