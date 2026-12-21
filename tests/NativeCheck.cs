using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows.Threading;

public partial class Home {
    void Record(string s){File.AppendAllText(App.FileAt("result.txt"),s+"\r\n");}
    void Test(bool ok,string s){if(!ok)throw new Exception(s);Record("OK "+s);}
    void Capture(FrameworkElement view,string name){
        view.UpdateLayout();
        double scale=VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var shot=new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth*scale),(int)Math.Ceiling(view.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);
        shot.Render(view);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(shot));
        using(var file=File.Create(App.FileAt(name+".png")))png.Save(file);
    }
    System.Collections.Generic.IEnumerable<string> GlyphSources(Drawing item){
        var s=item as GlyphRunDrawing;
        if(s!=null)yield return s.GlyphRun.GlyphTypeface.FontUri.OriginalString;
        var g=item as DrawingGroup;
        if(g!=null)foreach(var c in g.Children)foreach(var f in GlyphSources(c))yield return f;
    }
    void CheckFont(string content,FontWeight weight, bool expectInter){
        var d=new DrawingGroup();
        var format=new FormattedText(content,System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),
            FlowDirection.LeftToRight,new Typeface(Face,FontStyles.Normal,weight,FontStretches.Normal),
            BodySize,ink,null,TextFormattingMode.Display,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        using(var c=d.Open()){c.DrawText(format,new Point(0,0));}
        var fonts=String.Join(" ",GlyphSources(d));
        Record("Fonts: "+String.Join(" ",Fonts.GetFontFamilies(new Uri("pack://application:,,,/"),"./fonts/").Select(x=>x.Source)));
        Record(content+" "+weight+" "+fonts);
        if(expectInter){
            var file=weight==FontWeights.SemiBold?"inter-semibold.ttf":"inter-regular.ttf";
            Test(fonts.EndsWith("/fonts/"+file,StringComparison.OrdinalIgnoreCase),"bundled "+file);
        }else Test(fonts.Length!=0&&!fonts.Contains("/fonts/inter-"),"CJK fallback loaded");
    }
    void TestSettingClick(string label){
        var b=DeleteCheckNodes<Button>((DependencyObject)options.Content).First(c=>System.Windows.Automation.AutomationProperties.GetName(c)==label);
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
        options.UpdateLayout();
    }
    async Task TestSettingsMenu(){
        var entry=MainMenu().Items.OfType<MenuItem>().Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="设置");
        entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,entry));
        await Dispatcher.InvokeAsync(()=>{
            Test(options!=null&&options.IsVisible&&options.Opacity==0,"settings from main menu");
            try{
                options.UpdateLayout();
                Capture((FrameworkElement)options.Content,"settings-dark");
                TestSettingClick("浅色");Test(!prefs.Dark,"switch light theme");
                Capture((FrameworkElement)options.Content,"settings-light");
                TestSettingClick("增大字号");Test(prefs.TaskSize==16,"change text size");
                TestSettingClick("贴边自动隐藏");Test(dock.Enabled,"dock switch");
                TestSettingClick("右侧");Test(dock.Side=="right","right docking");
                TestSettingClick("自由");Test(dock.Side=="","free positioning");
                TestSettingClick("贴边自动隐藏");Test(!dock.Enabled,"dock switch off");
                LoadPrefs();Test(!prefs.Dark&&prefs.TaskSize==16,"settings persisted");
                TestSettingClick("默认");Test(prefs.TaskSize==15,"reset text size");
                TestSettingClick("深色");TestSettingClick("完成");
            }finally{if(options!=null&&options.IsVisible)options.Close();}
        },DispatcherPriority.Background).Task;
        await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
        Test(options==null&&holds==0,"settings closed");
    }
    async Task<Todo> TestStepEntry(Todo source, string command, string title,bool repeat=false){
        var item=TaskMenu(this,source).Items.OfType<MenuItem>().Single(i=>
            DeleteCheckNodes<TextBlock>(i.Header as DependencyObject).Any(t=>t.Text==command));
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,item));
        await Dispatcher.InvokeAsync(()=>{
            var w=OwnedWindows.Cast<Window>().Single(d=>d.IsVisible);
            try{
                Test(w.Opacity==0 && w.Title.Contains(command),command+" opens the correct dialog");
                var panel=(FrameworkElement)w.Content;
                DeleteCheckNodes<TextBox>(panel).Single(t=>AutomationProperties.GetName(t)=="任务名称").Text=title;
                Action<string> click=label=>{
                    var button=DeleteCheckNodes<Button>(panel).Single(b=>AutomationProperties.GetName(b)==label);
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
                };
                if(repeat)click("每日任务");
                w.UpdateLayout();
                if(title=="核对关键指标") Capture(panel,"add-peer");
                click("添加");
                Test(!w.IsVisible,command+" submitted successfully");
            }finally{if(w.IsVisible)w.Close();}
        },DispatcherPriority.Background).Task;
        await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
        return db.tasks.Single(t=>t.name==title);
    }
    async Task TestProjectMenu(){
        var original=db;
        string savedFilter=filter;
        try{
            db=new Db();
            var daily=new Todo{name="阅读文献"};
            DailyTasks.Enable(daily,today,today);DailyTasks.Toggle(daily,today);
            daily.logs.Add(new LogItem{text="记下结论"});
            var root=new Todo{name="整理数据"};
            var step=new Todo{name="绘制图表",prev=root.id};
            var next=new Todo{name="提交图表",prev=step.id,plan=Key(DateTime.Today.AddDays(1))};
            var peer=new Todo{name="核对数据",prev=root.id};
            db.tasks.AddRange(new[]{daily,root,step,next,peer});SaveRefresh();
            Func<Todo,MenuItem> submenu=t=>TaskMenu(work??this,t).Items.OfType<MenuItem>()
                .Single(i=>AutomationProperties.GetName(i)=="加入项目");
            Action<Todo,string> choose=(t,label)=>{
                var option=submenu(t).Items.OfType<MenuItem>().Single(i=>AutomationProperties.GetName(i)==label);
                option.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,option));
            };
            Action<Window,string> click=(dialog,label)=>{
                var button=DeleteCheckNodes<Button>((DependencyObject)dialog.Content).Single(b=>AutomationProperties.GetName(b)==label);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
            };
            choose(daily,"＋ 新建项目");
            await Dispatcher.InvokeAsync(()=>{
                var dialog=OwnedWindows.Cast<Window>().Single(w=>w.IsVisible);
                try{
                    DeleteCheckNodes<TextBox>((DependencyObject)dialog.Content).Single().Text="研究计划";
                    click(dialog,"保存");
                }finally{if(dialog.IsVisible)dialog.Close();}
            },DispatcherPriority.Background).Task;
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
            var projectId=db.projects.Single().id;
            Test(daily.p==projectId&&daily.done==today&&DailyTasks.Active(daily),"create and join a project from a completed daily task");

            // Lay out both menu levels without opening a popup on the desktop.
            var join=submenu(daily);
            var menu=(ContextMenu)join.Parent;
            var size=new Size(500,500);
            menu.Measure(size);menu.Arrange(new Rect(menu.DesiredSize));
            var popup=(System.Windows.Controls.Primitives.Popup)join.Template.FindName("PART_Popup",join);
            var panel=(FrameworkElement)popup.Child;
            panel.Measure(size);panel.Arrange(new Rect(panel.DesiredSize));
            Test(join.ActualHeight>0&&join.Items.Count==3&&join.Items.OfType<MenuItem>().All(i=>i.ActualHeight>0),
                 "project submenu renders the full list of destinations");
            Capture(menu,"task-menu");Capture(panel,"project-submenu");
            choose(daily,"未分组");
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
            Test(daily.p==""&&daily.dailyDone.Contains(today)&&daily.logs.Count==1,"ungroup without losing progress or daily history");
            choose(step,"未分组");
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
            Test(step.prev==root.id,"selecting the current group retains the previous step");
            foreach(bool confirm in new[]{false,true}){
                choose(step,"研究计划");
                await Dispatcher.InvokeAsync(()=>{
                    var dialog=OwnedWindows.Cast<Window>().Single(w=>w.IsVisible);
                    try{
                        var warning=DeleteCheckNodes<TextBlock>((DependencyObject)dialog.Content).Single(t=>t.Text.Contains(step.name));
                        Test(warning.Text.Contains(root.name)&&warning.Text.Contains("1 个后续步骤"),"project move explains both affected links");
                        click(dialog,confirm?"确定":"取消");
                    }finally{if(dialog.IsVisible)dialog.Close();}
                },DispatcherPriority.Background).Task;
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
                Test(step.prev==(confirm?"":root.id)&&step.p==(confirm?projectId:"")&&next.p==step.p&&next.prev==step.id&&
                     root.p==""&&peer.prev==root.id&&peer.p=="",confirm?"only the selected branch moves across days":"cancel leaves the entire branch unchanged");
            }
            work=Sheet(this,"测试",850,588,true);filter="-";RefreshWork();
            choose(daily,"研究计划");
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
            Test(filter=="-"&&daily.p==projectId&&!DeleteCheckNodes<FrameworkElement>(fullScroll).Any(el=>el.Tag==daily),
                 "moving from the full list preserves and refreshes the current filter");
            store.Flush();
            var saved=store.Load().tasks.ToDictionary(t=>t.id);
            Test(saved[daily.id].p==projectId&&saved[next.id].p==projectId&&saved[next.id].prev==step.id&&
                 saved[step.id].prev==""&&holds==0,"project assignments and valid step links persist");

            filter=projectId;RefreshWork();
            Test(DeleteCheckNodes<Button>((DependencyObject)work.Content).Any(b=>AutomationProperties.GetName(b)=="编辑项目"),
                 "selected project has a list edit button");
            work=null;fullScroll=null;
            db.projects.Add(new Project{name="空项目"});
            var manage=MainMenu().Items.OfType<MenuItem>().Single(i=>AutomationProperties.GetName(i)=="管理项目");
            Test(manage.Items.Count==2,"project management includes empty projects");
            var entry=manage.Items.OfType<MenuItem>().Single(i=>AutomationProperties.GetName(i)=="研究计划");
            entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,entry));
            await Dispatcher.InvokeAsync(()=>{
                var editor=OwnedWindows.Cast<Window>().Single(w=>w.IsVisible);
                try{
                    var input=DeleteCheckNodes<TextBox>((DependencyObject)editor.Content).Single();
                    input.Text="空项目";click(editor,"保存");
                    Test(editor.IsVisible&&db.projects.First().name=="研究计划","duplicate name leaves editor open");
                    input.Text="实验计划";click(editor,"保存");
                }finally{if(editor.IsVisible)editor.Close();}
            },DispatcherPriority.Background).Task;
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
            store.Flush();
            Test(store.Load().projects.Single(p=>p.id==projectId).name=="实验计划"&&filter==projectId&&step.p==projectId,
                 "rename persists with the original project id, filter and tasks");
            foreach(bool confirm in new[]{false,true}){
                var edit=TaskMenu(this,step).Items.OfType<MenuItem>().Single(i=>AutomationProperties.GetName(i)=="编辑所属项目");
                edit.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,edit));
                await Dispatcher.InvokeAsync(()=>{
                    var editor=OwnedWindows.Cast<Window>().Single(w=>w.IsVisible);
                    try{
                        Capture((FrameworkElement)editor.Content,"edit-project");
                        var answer=Dispatcher.InvokeAsync(()=>{
                            var dialog=editor.OwnedWindows.Cast<Window>().Single(w=>w.IsVisible);
                            try{
                                Test(DeleteCheckNodes<TextBlock>((DependencyObject)dialog.Content).Any(t=>t.Text.Contains("实验计划")),
                                     "project confirmation names the project");
                                click(dialog,confirm?"删除":"取消");
                            }finally{if(dialog.IsVisible)dialog.Close();}
                        },DispatcherPriority.Background);
                        click(editor,"删除项目");
                        answer.Task.GetAwaiter().GetResult();
                        Test(editor.IsVisible!=confirm,"cancel keeps project editor open and confirm closes it");
                    }finally{if(editor.IsVisible)editor.Close();}
                },DispatcherPriority.Background).Task;
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
                store.Flush();
                var data=store.Load();
                var tasks=data.tasks.ToDictionary(t=>t.id);
                Test(data.projects.Any(p=>p.id==projectId)!=confirm&&filter==(confirm?"":projectId)&&
                     tasks[daily.id].p==filter&&tasks[step.id].p==filter&&tasks[next.id].p==filter&&
                     tasks[daily.id].logs.Count==1&&tasks[daily.id].dailyDone.Contains(today)&&tasks[next.id].prev==step.id,
                     confirm?"deleted project keeps tasks, logs, daily history and links":"cancel preserves project and all assignments");
            }
        }finally{
            work=null;fullScroll=null;filter=savedFilter;db=original;SaveRefresh();store.Flush();
        }
    }
    async Task TestPeerActions(){
        var original=db;
        string savedPage=page,savedProject=project;
        try{
            db=new Db();
            var p=new Project{name="项目周报"};
            var first=new Todo{p=p.id,name="整理本周数据"};
            db.projects.Add(p);db.tasks.Add(first);SaveRefresh();
            var second=await TestStepEntry(first,"添加同级任务","撰写本周小结");
            var child=await TestStepEntry(first,"添加下一步","绘制对比图");
            var peer=await TestStepEntry(child,"添加同级任务","核对关键指标");
            Test(second.prev==""&&second.p==p.id&&!Waiting(second),"parallel roots in the same project");
            Test(db.tasks.SequenceEqual(new[]{first,child,peer,second}) && peer.p==p.id && child.prev==first.id &&
                 peer.prev==first.id && Waiting(peer) && Waiting(child),"parallel next steps share a predecessor and are adjacent");
            ToggleTask(first,this);
            Test(!Waiting(peer)&&!Waiting(child)&&peer.done==""&&child.done=="","parallel tasks unlock independently");
            ToggleTask(child,this);
            Test(peer.done==""&&!Waiting(peer),"checking one branch leaves the other open");
            project=p.id;page="导图";work=Sheet(this,"测试",850,588,true);RefreshWork();
            var el=(FrameworkElement)work.Content;var size=new Size(828,530);
            el.Measure(size);el.Arrange(new Rect(size));el.UpdateLayout();
            Capture(el,"parallel");
            work=null;activeGraph=null;
            var daily=await TestStepEntry(second,"添加同级任务","检查收件箱",true);
            Test(DailyTasks.Active(daily)&&!DailyTasks.Active(second),"daily task switch in task editor");
            var after=await TestStepEntry(daily,"添加下一步","回复邮件");
            var other=await TestStepEntry(after,"添加同级任务","整理附件");
            Test(DailyTasks.Active(after)&&DailyTasks.Active(other)&&other.prev==daily.id,"daily branch inherits daily recurrence");
            store.Flush();
            var loaded=store.Load();
            Test(loaded.tasks.Single(t=>t.id==peer.id).prev==first.id&&
                loaded.tasks.Single(t=>t.id==second.id).prev=="","parallel branches persist");
        }finally{
            work=null;activeGraph=null;project=savedProject;page=savedPage;db=original;
            SaveRefresh();store.Flush();
        }
    }
    void TestDailyPin(){
        var original=db;var oldPage=page;string oldDate=today;
        try{
            db=new Db();showCount=5;
            var one=new Todo{name="整理实验数据"};
            var two=new Todo{name="准备组会汇报"};
            var read=new Todo{name="阅读文献"};
            var parent=new Todo{name="检查邮件"};
            var child=new Todo{name="回复重要邮件",prev=parent.id};
            var next=new Todo{name="明天开始的每日任务"};
            var tomorrow=Key(DateTime.Today.AddDays(1));
            foreach(var t in new[]{parent,child,read})DailyTasks.Enable(t,today,today);
            DailyTasks.Enable(next,tomorrow,today);
            db.tasks.AddRange(new[]{one,two,parent,child,read,next});
            SaveRefresh();UpdateLayout();
            Func<Todo[]> rows=()=>items.Children.OfType<FrameworkElement>().Select(v=>v.Tag).OfType<Todo>().ToArray();
            Test(rows().SequenceEqual(new[]{parent,child,read,one,two}),"daily steps precede regular tasks without starting future repeats early");
            ToggleTask(parent,this);
            Test(rows().First()==parent&&!Waiting(child),"checked daily parent remains above its steps");
            var handle=(Button)((DockPanel)items.Children[2]).Children[1];
            BeginSort(handle,read,this,true,scroll,new Point(50,92),null);
            sorting.Current=new Point(50,10);PointSort(sorting);EndSort(true);FinishSortMotion();
            UpdateLayout();
            var pinned=new[]{read,parent,child,one,two};
            Test(rows().SequenceEqual(pinned),"dragging within pinned group moves a whole daily branch");
            Capture(shell,"pinned");
            handle=(Button)((DockPanel)items.Children[4]).Children[1];
            BeginSort(handle,two,this,true,scroll,new Point(50,160),null);
            sorting.Current=new Point(50,1);PointSort(sorting);EndSort(true);FinishSortMotion();
            Test(rows().SequenceEqual(new[]{read,parent,child,two,one}),"dragging a regular task to top stops below pinned rows");
            showCount=2;RepaintList();
            Test(rows().SequenceEqual(new[]{read,parent}),"daily priority applied before pagination");
            ToggleTask(child,this);
            ToggleTask(read,this);
            page="清单";work=Sheet(this,"测试",850,588,true);RefreshWork();
            var all=((StackPanel)fullScroll.Content).Children.OfType<FrameworkElement>().Select(v=>v.Tag).OfType<Todo>();
            Test(all.SequenceEqual(new[]{read,parent,child,two,one,next}),"all list pins even fully checked daily series");
            var cal=RvRead(DateTime.Today,1,true).Single();
            Test(cal.Daily.SequenceEqual(new[]{read,parent,child}) && cal.Done.Count==0 &&
                 cal.Scheduled.SequenceEqual(new[]{two,one}),"calendar daily group has no duplicate completed tasks");
            Test(RvRead(DateTime.Today,1,false).Single().Done.Count==3,"review still includes checked daily tasks");
            work=null;fullScroll=null;
            store.Flush();db=store.Load();Index();RepaintList();
            Test(rows().Select(t=>t.id).SequenceEqual(new[]{read.id,parent.id}),"pinned order survives a restart");
            today=tomorrow;showCount=24;DailyTasks.Roll(db,today);Index();RepaintList();
            Test(rows().Select(t=>t.id).SequenceEqual(new[]{read.id,parent.id,child.id,next.id})&&
                rows().All(t=>t.done==""&&PinnedDaily(t)),"next day resets in pinned order and starts scheduled repeat");
        }finally{
            work=null;fullScroll=null;page=oldPage;today=oldDate;showCount=24;db=original;SaveRefresh();store.Flush();
        }
    }
    void TestPartialBranches(){
        var original=db;
        try{
            db=new Db();
            showCount=3;
            var first=new Todo{name="查阅资料"};
            var middle=new Todo{name="整理周报"};
            var last=new Todo{name="确认排期"};
            var child=new Todo{name="通知组员",prev=last.id};
            db.tasks.AddRange(new[]{first,middle,last,child});
            SaveRefresh();UpdateLayout();
            var handle=(Button)((DockPanel)items.Children[2]).Children[1];
            BeginSort(handle,last,this,true,scroll,new Point(48,88),null);
            sorting.Current=new Point(48,9);PointSort(sorting);EndSort(true);FinishSortMotion();
            Test(items.Children.OfType<FrameworkElement>().Select(v=>v.Tag).OfType<Todo>()
                .SequenceEqual(new[]{last,child,first}),"dragging a paged branch reveals its hidden child");
            string day=Key(DateTime.Today.AddDays(-1));
            foreach(var t in db.tasks)t.plan=day;
            last.done=day;expandCarry=true;
            db.tasks.Clear();db.tasks.AddRange(new[]{first,last,child,middle});
            SaveRefresh();UpdateLayout();
            var row=items.Children.OfType<DockPanel>().Single(v=>v.Tag==middle);
            var start=row.TranslatePoint(new Point(47,10),scroll);
            BeginSort((Button)row.Children[1],middle,this,true,scroll,start,null);
            sorting.Current=new Point(47,0);PointSort(sorting);EndSort(true);FinishSortMotion();
            Test(db.tasks.SequenceEqual(new[]{middle,first,last,child}),"carry rows can pass children of hidden predecessors");
        }finally{
            expandCarry=false;showCount=24;db=original;SaveRefresh();store.Flush();
        }
    }
    void TestCarryColor(){
        var original=db;
        var previousDay=day;
        var previousPage=page;
        bool originalDark=prefs.Dark;
        try{
            db=new Db();
            day=DateTime.Today;
            string yesterday=Key(day.AddDays(-1));
            var daily=new Todo{name="阅读文献"};
            DailyTasks.Enable(daily,yesterday,today);
            var current=new Todo{name="准备组会汇报"};
            var overdue=new Todo{name="整理实验数据",plan=yesterday};
            var due=new Todo{name="核对计算结果",plan=Key(day.AddDays(-2)),due=today};
            var done=new Todo{name="修改论文",plan=yesterday,done=yesterday};
            db.tasks.AddRange(new[]{daily,current,overdue,due,done});
            expandCarry=true;SaveRefresh();
            Func<DependencyObject,string,Brush> color=(root,text)=>DeleteCheckNodes<TextBlock>(root).Single(t=>t.Text==text).Foreground;
            Test(!DailyTasks.Carried(daily,today)&&!DailyTasks.Carried(current,today)&&!DailyTasks.Carried(done,today),
                "daily, current and previously checked tasks are not carried");
            foreach(string mode in new[]{"dark","light"}){
                if(prefs.Dark!=(mode=="dark"))Theme();
                scroll.ScrollToTop();UpdateLayout();
                Test(color(items,"昨日遗留")==alert&&color(items,overdue.name)==alert&&color(items,due.name)==alert&&
                    color(items,current.name)==ink&&color(items,daily.name)==ink,mode+" only carried widget rows and group are red");
                Capture(shell,"carry-"+mode);
                work=Sheet(this,"测试",850,588,true);
                foreach(string view in new[]{"日历","清单","导图"}){
                    page=view;RefreshWork();
                    var el=(FrameworkElement)work.Content;
                    var size=new Size(828,530);
                    el.Measure(size);el.Arrange(new Rect(size));el.UpdateLayout();
                    if(view!="导图")Test(color(el,overdue.name)==alert&&color(el,due.name)==alert&&
                        color(el,current.name)==ink&&color(el,daily.name)==ink,mode+" "+view+" carried names in red");
                    if(view=="日历")Test(color(el,"顺延")==alert&&color(el,"顺延 · 截止")==alert,mode+" carry labels retain deadline and appear once");
                    Capture(el,"carry-"+view+"-"+mode);
                }
                work=null;activeGraph=null;fullScroll=null;
            }
            ToggleTask(overdue,this);
            Test(color(items,overdue.name)==quiet,"checked carry returns to muted completed style");
            ToggleTask(overdue,this);
            Test(color(items,overdue.name)==alert,"undo restores red carry");
            overdue.plan=today;SaveRefresh();
            Test(color(items,overdue.name)==ink,"replanning for today clears carry color");
        }finally{
            work=null;activeGraph=null;fullScroll=null;expandCarry=false;
            day=previousDay;page=previousPage;db=original;
            if(prefs.Dark!=originalDark)Theme();
            SaveRefresh();store.Flush();
        }
    }
    async Task TestTray(){
        using(var trayIcon=SmallTrayIcon()){
            Test(trayIcon!=null&&trayIcon.Width>0,"Windows extracts the tray icon from Tick");
            Record("Tray icon "+trayIcon.Width+" x "+trayIcon.Height);
            using(var bmp=trayIcon.ToBitmap())bmp.Save(App.FileAt("tray-icon.png"),System.Drawing.Imaging.ImageFormat.Png);
        }
        var area=System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
        var edge=new Point(area.Right-175,area.Bottom-111);
        Hide();
        foreach(var pt in new[]{edge,new Point(area.Right-3,area.Bottom-2),new Point(area.Left+5,area.Top+4)}){
            TrayClick(System.Windows.Forms.MouseButtons.Right,pt);
            var menu=trayPopup;
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
            Test(menu!=null&&menu.IsVisible&&!menu.ShowInTaskbar&&!IsVisible&&holds==0,"right click leaves widget hidden");
            DeleteCheckPosition(menu,pt);
            if(pt==edge){
                SheetRect bounds;
                GetWindowRect(new System.Windows.Interop.WindowInteropHelper(menu).Handle,out bounds);
                double gap=(edge.Y-bounds.B)/VisualTreeHelper.GetDpi(menu).PixelsPerDip+SheetInset;
                Test(gap>=4&&gap<=8,"menu opens 6 DIP above tray click excluding shadow");
                Capture((FrameworkElement)menu.Content,"tray-menu");
            }
            menu.Close();
            Test(trayPopup==null,"closing tray popup releases it");
        }
        TrayClick(System.Windows.Forms.MouseButtons.Right,edge);
        var settings=DeleteCheckNodes<Button>((DependencyObject)trayPopup.Content)
            .Single(b=>AutomationProperties.GetName(b)=="设置");
        settings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,settings));
        await Dispatcher.InvokeAsync(()=>{
            try{
                Test(trayPopup==null&&options!=null&&options.IsVisible&&!IsVisible,"tray settings opens while widget is hidden");
                DeleteCheckPosition(options,edge);
            }finally{if(options!=null&&options.IsVisible)options.Close();}
        },DispatcherPriority.Background).Task;
        await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
        TrayClick(System.Windows.Forms.MouseButtons.Right,edge);
        var show=DeleteCheckNodes<Button>((DependencyObject)trayPopup.Content)
            .Single(b=>AutomationProperties.GetName(b)=="显示小窗");
        show.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,show));
        await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle).Task;
        Test(IsVisible&&trayPopup==null&&holds==0,"show command restores hidden widget");
        Hide();TrayClick(System.Windows.Forms.MouseButtons.Left,edge);
        Test(IsVisible&&trayPopup==null,"tray left click restores without opening menu");
    }
    async void RunChecks(){
        try{
            await Task.Delay(250);
            dock.Enabled=false;
            Test(App.Root.Contains("native-test-")&&db.tasks.Count==0,"isolated clean start");
            CheckFont("Tick 123",FontWeights.Normal,true);
            CheckFont("Tick 123",FontWeights.SemiBold,true);
            CheckFont("每日待办",FontWeights.Normal,false);
            Test(!ShowInTaskbar,"no taskbar entry");
            await TestDeleteMenu();
            await TestProjectMenu();
            TestTreeAndDaily();
            await TestPeerActions();
            TestPartialBranches();
            TestDailyPin();
            TestCarryColor();
            InstallQuick();
            Record("Registered shortcut: "+activeShortcut);
            await TestTray();
            await TestSettingsMenu();
            if(registration!=0){
                Test(!RegisterHotKey(mainHandle,816,3|NoRepeat,0x4e),"shortcut reserved once");
                Fold();
                bool handled=false;
                Receive(mainHandle,QuickMessage,new IntPtr(registration),IntPtr.Zero,ref handled);
                await Task.Delay(160);
                Test(handled&&!folded&&quick!=null,"shortcut opens add field from folded state");
                quick.Text="保留输入";QuickAdd();
                Test(quick.Text=="保留输入","repeat shortcut keeps draft");
                draft="";EndWriting();
                Hide();QuickAdd();await Task.Delay(160);
                Test(IsVisible&&quick!=null,"tray restore to quick input");
                EndWriting();
                Test(BindQuick(shortcuts.Length-1)&&registration==0,"disable shortcut");
            }
            UnbindQuick();
            Capture(shell,"empty");
            Record("DPI scale "+VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var previous=new Todo{name="验证航线计算结果"};
            db.tasks.Add(new Todo{name="进行推进系统测试",done=today});
            db.tasks.Add(previous);
            db.tasks.Add(new Todo{name="123",prev=previous.id});
            db.tasks.Add(new Todo{name="检查燃料箱",prev=previous.id});
            Index();RepaintList();
            Capture(shell,"locked-dark");Theme();Capture(shell,"locked-light");Theme();
            db=new Db();Index();RepaintList();
            foreach(var title in new[]{"进行推进系统测试","验证航线计算结果","检查燃料箱","复核测试报告","更新任务清单"}){
                Write();quick.Text=title;Submit();
            }
            var t=db.tasks.First();ToggleTask(t,this);
            foreach(var title in new[]{"确认排期","查阅邮件"})db.tasks.Add(new Todo{name=title,plan=Key(DateTime.Today.AddDays(-1))});
            SaveRefresh();UpdateLayout();
            Test(scroll.ScrollableHeight<1,"five regular tasks plus carry fit");
            Capture(shell,"dark");Theme();Capture(shell,"light");
            var p=new Project{name="项目一"};
            db.projects.Add(p);project=p.id;t.p=p.id;t.logs.Add(new LogItem{text="完成第一阶段，记录当前进展。"});
            db.tasks[1].p=p.id;db.tasks[1].prev=t.id;db.tasks[2].p=p.id;db.tasks[2].prev=db.tasks[1].id;
            SaveRefresh();
            Test(Waiting(db.tasks[2])&&!Waiting(db.tasks[1]),"predecessor state");
            store.Flush();
            Test(Store.Decode(File.ReadAllText(App.FileAt("tasks.json"))).tasks.Count==7,"saved data");
            work=Sheet(this,"测试",850,588,true);
            foreach(var mode in new[]{"light","dark"}){
                foreach(var view in new[]{"日历","导图","复盘","清单"}){
                    page=view;RefreshWork();
                    var el=(FrameworkElement)work.Content;
                    var size=new Size(828,530);
                    el.Measure(size);el.Arrange(new Rect(size));el.UpdateLayout();
                    Capture(el,view+"-"+mode);
                }
                if(mode=="light")Theme();
            }
            work=null;
            var movable=db.tasks[3];
            var control=(Button)((DockPanel)items.Children[3]).Children[1];
            BeginSort(control,movable,this,true,scroll,new Point(50,126),null);
            sorting.Current=new Point(50,112);PointSort(sorting);
            Test(sorting!=null&&sorting.Active&&sorting.Panel==items,"direct drag enters sort immediately");
            sorting.Current=new Point(50,10);PointSort(sorting);EndSort(true);
            await Task.Delay(175);
            store.Flush();
            var restored=store.Load();
            Test(restored.tasks.First().id==movable.id&&restored.tasks.First().prev==movable.prev&&restored.tasks.First().plan==movable.plan,"order persisted and dependency retained");
            UpdateLayout();
            var firstBtn=(Button)((DockPanel)items.Children[0]).Children[1];
            BeginSort(firstBtn,movable,this,true,scroll,new Point(50,8),null);
            await Task.Delay(260);Test(sorting!=null&&sorting.Active,"hold enters sort");
            sorting.Current=new Point(50,158);PointSort(sorting);EndSort(false);
            Test(db.tasks[0]==movable&&sorting==null&&holds==0,"cancel sorting");
            Fold();Test(folded&&Height<60,"fold");Fold();
            var pos=System.Windows.Forms.Cursor.Position;
            string side=(pos.X>System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width/2)?"left":"right";
            dock.DockTo(side);
            await Task.Delay(1300);
            Test(dock.Side==side&&dock.IsHidden,"edge hides "+side);
            var working=System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            TrayClick(System.Windows.Forms.MouseButtons.Right,new Point(working.Right-100,working.Bottom-72));
            await Task.Delay(120);
            Test(dock.IsHidden&&trayPopup!=null&&trayPopup.IsVisible,"tray menu does not expand docked widget");
            trayPopup.Close();
            RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=UIElement.MouseEnterEvent});
            await Task.Delay(180);Test(!dock.IsHidden,"pointer enter reveals panel");
            Hold(1);await Task.Delay(950);Test(!dock.IsHidden,"open menu keeps panel visible");Hold(-1);
            dock.DockTo(side=="left"?"right":"left");Test(dock.Side!=side,"opposite edge");
            dock.Enabled=false;Test(!dock.IsHidden&&dock.Side=="","disable undocks");
            db=new Db();for(int i=0;i<5000;i++)db.tasks.Add(new Todo{name="任务 "+i,done=i<20?"":Key(DateTime.Today.AddDays(-1))});
            Index();RepaintList();UpdateLayout();var clock=Stopwatch.StartNew();
            ToggleTask(db.tasks[0],this);UpdateLayout();clock.Stop();Record("5000 tasks, toggle and layout ms "+clock.Elapsed.TotalMilliseconds);
            store.Flush();Test(store.LastError==null,"background save");Record("PASS");
        }catch(Exception ex){Record("FAIL "+ex);}
        finally{Close();}
    }
}
