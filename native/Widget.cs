using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Automation;

public partial class Home : Window {
    readonly Border shell=new Border();
    Border hintLayer,entrySlot;
    Button menuButton,addButton;
    TextBox quick;
    StackPanel items;
    ScrollViewer scroll;
    bool expandCarry,folded,dailyDraft;
    string draft="";
    int showCount=24;
    double unfoldHeight;
    TextBlock todayTitle,weekday;
    DateTime day=DateTime.Today;
    bool weekly;
    void Build(){
        if(Content==null){
            Content=shell;
            PreviewKeyDown+=(s,e)=>{
                if(e.Key==System.Windows.Input.Key.Escape&&sorting!=null){EndSort(false);e.Handled=true;return;}
                if(e.Key==System.Windows.Input.Key.Escape&&quick!=null){EndWriting();e.Handled=true;}
                if(e.Key==System.Windows.Input.Key.N&&Keyboard.Modifiers==ModifierKeys.Control){if(folded)Fold();Write();e.Handled=true;}
            };
        }
        shell.BorderBrush=edge;shell.BorderThickness=new Thickness(1);
        shell.CornerRadius=new CornerRadius(12);
        shell.Background=paper;
        var grid=new Grid();
        // This rectangular inset is fully opaque even with a transparent
        // window around the rounded corners. Keep text on an opaque surface.
        var panel=new DockPanel{Margin=T(15),Background=paper};
        RenderOptions.SetClearTypeHint(panel,ClearTypeHint.Enabled);
        grid.Children.Add(panel);shell.Child=grid;
        todayTitle=Txt("",15,ink,true);weekday=Txt("",12,second);
        menuButton=IconBtn("menu","更多 · 贴边和设置",SettingsMenu,second,16,24);
        var theme=IconBtn(prefs.Dark?"sun":"moon",prefs.Dark?"切换浅色":"切换深色",Theme,second,16,25);
        var pin=IconBtn("pin",Topmost?"取消置顶":"置顶",()=>{Topmost=!Topmost;prefs.Pin=Topmost;Build();SavePrefs();},Topmost?sky:quiet,16,25);
        var tools=Row(theme,pin,menuButton);tools.Margin=new Thickness(0,0,-5,0);
        var drag=Box(Row(todayTitle,Space(8),weekday),Brushes.Transparent);
        drag.Cursor=Cursors.SizeAll;drag.ToolTip="按住移动，双击折叠或展开。拖到左右边缘可自动收起。";
        drag.MouseLeftButtonDown+=(s,e)=>{
            e.Handled=true;
            if(quick!=null)EndWriting();
            if(e.ClickCount>1){Fold();return;}
            if(Mouse.LeftButton==MouseButtonState.Pressed){
                try{DragMove();}catch(InvalidOperationException){}
                dock.DragEnded();
                if(dock.Side!=""&&!Topmost){Topmost=prefs.Pin=true;Build();}
                SavePrefs();
            }
        };
        var header=Line(null,tools,drag);header.Height=47;DockAt(panel,header,Dock.Top);
        if(!folded){
            DockAt(panel,Hairline(),Dock.Top);
            entrySlot=new Border{Height=47};
            DockAt(panel,entrySlot,Dock.Bottom);DockAt(panel,Hairline(),Dock.Bottom);
            EndWriting();
            items=Col();items.Margin=Top(6);
            scroll=Scroll(items);scroll.Margin=new Thickness(-5,0,-6,4);
            panel.Children.Add(scroll);
            var thumb=new Thumb{Cursor=Cursors.SizeNWSE,Height=14,Width=14,VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Right};
            var bd=new FrameworkElementFactory(typeof(Border));bd.SetValue(Border.BackgroundProperty,Brushes.Transparent);
            thumb.Template=new ControlTemplate(typeof(Thumb)){VisualTree=bd};
            var handle=Glyph("dots",11,quiet);handle.IsHitTestVisible=false;handle.Opacity=.6;
            handle.HorizontalAlignment=HorizontalAlignment.Right;handle.VerticalAlignment=VerticalAlignment.Bottom;handle.Margin=new Thickness(0,0,3,3);
            grid.Children.Add(handle);grid.Children.Add(thumb);
            thumb.DragStarted+=(s,e)=>Hold(1);
            thumb.DragDelta+=(s,e)=>{
                Width=Math.Max(MinWidth,Math.Min(900,ActualWidth+e.HorizontalChange));
                Height=Math.Max(MinHeight,Math.Min(SystemParameters.WorkArea.Height,ActualHeight+e.VerticalChange));
            };
            thumb.DragCompleted+=(s,e)=>{Hold(-1);dock.DragEnded();SavePrefs();};
        }
        hintLayer=Box(null,surface,7,8,6);hintLayer.Margin=new Thickness(10,0,10,48);
        hintLayer.IsHitTestVisible=false;hintLayer.Visibility=Visibility.Collapsed;
        hintLayer.VerticalAlignment=VerticalAlignment.Bottom;hintLayer.HorizontalAlignment=HorizontalAlignment.Center;
        grid.Children.Add(hintLayer);
        RepaintList();
    }
    void Theme(){prefs.Dark=!prefs.Dark;Palette();Build();SavePrefs();RefreshWork();}
    void Fold(){
        if(!folded){unfoldHeight=Height;folded=true;MinHeight=49;Height=49;}
        else{folded=false;MinHeight=190;Height=Math.Max(unfoldHeight,MinHeight);Place();}
        Build();SavePrefs();
    }
    void EndWriting(){
        if(draft.Length==0)dailyDraft=false;
        if(quick!=null&&quick.IsKeyboardFocusWithin)Keyboard.ClearFocus();
        quick=null;
        var bar=Row(Cmd("复盘",()=>OpenWork("复盘"),"chart",second,null,12,28,3),
            Cmd("导图",()=>OpenWork("导图"),"map",second,null,12,28,3),
            Cmd("日历",()=>OpenWork("日历"),"cal",second,null,12,28,3));
        bar.Margin=new Thickness(0,0,-3,0);
        var left=Cmd(draft.Length==0?"添加任务":"继续输入",Write,"plus",sky,null,13,31,2);
        left.HorizontalAlignment=HorizontalAlignment.Left;
        entrySlot.Child=Line(null,bar,left);
        addButton=left;UpdateHint();
    }
    void Write(){
        if(folded)Fold();
        if(quick!=null){quick.Focus();return;}
        var x=Input(draft,"添加任务");quick=x;
        x.TextChanged+=(s,e)=>draft=x.Text;
        x.KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter||e.Key==System.Windows.Input.Key.Return){e.Handled=true;Submit();}};
        var stop=IconBtn("x","取消",()=>{draft="";dailyDraft=false;EndWriting();},quiet,16,23);
        var send=IconBtn("arrow","添加（回车）",Submit,sky,19,27);
        var field=Field(x,(dailyDraft?"每日 · ":"添加到 ")+EdShort(ProjectName(db.defaultProject),7),34);
        field.ToolTip="默认项目 · "+ProjectName(db.defaultProject);
        var flag=IconBtn("repeat","每日任务 · 每天自动重置",()=>{bool repeat=!dailyDraft;EndWriting();dailyDraft=repeat;Write();},dailyDraft?sky:quiet,17,27);
        flag.Background=dailyDraft?selected:Brushes.Transparent;
        entrySlot.Child=Line(null,Row(flag,stop,send),field);
        x.Focus();x.CaretIndex=x.Text.Length;
    }
    void Submit(){
        if(quick==null)return;
        var v=quick.Text.Trim();if(v.Length==0){draft="";EndWriting();return;}
        var task=new Todo{name=v,p=db.defaultProject};
        if(dailyDraft)DailyTasks.Enable(task,task.plan,task.plan);
        dailyDraft=false;
        db.tasks.Add(task);
        PlaceWithProject(task);
        draft="";EndWriting();SaveRefresh();
        if(items.Children.Count>0){
            var last=items.Children.OfType<FrameworkElement>().LastOrDefault(o=>o.Tag==task);
            if(last!=null)last.BringIntoView();else Flash("已添加至今日清单");
        }
    }
    bool Waiting(Todo t){Todo p;return t.prev!=""&&index.TryGetValue(t.prev,out p)&&p.done=="";}
    bool ToggleTask(Todo t,Window owner){
        var now=DateTime.Now;
        string dayKey=Key(now);
        if(today!=dayKey){
            today=dayKey;
            if(DailyTasks.Roll(db,today))store.Save(db);
            Index();RepaintList();RefreshWork();
        }
        if(DailyTasks.Active(t)&&!DailyTasks.Scheduled(t,dayKey)){
            if(owner==this)Flash("还没到每日任务的开始日期");else Ask(owner,"每日任务","这项任务从 "+t.dailyFrom+" 开始。");
            return false;
        }
        if(Waiting(t)){
            if(owner==this)Flash("请先完成「"+index[t.prev].name+"」");
            else Ask(owner,"等待上一步","请先完成「"+index[t.prev].name+"」。");
            return false;
        }
        if(t.done!=""&&db.tasks.Any(q=>q.prev==t.id&&q.done!="")){
            if(owner==this)Flash("请先撤销已完成的下一步");
            else Ask(owner,"无法撤销","请先撤销已完成的下一步。");
            return false;
        }
        bool stays=t.plan==today && (t.done==""||t.done==today);
        DailyTasks.Toggle(t,dayKey,now);
        // Completing a carried task can join it to today's steps for the first time.
        if(!stays||roots.ContainsKey(t.id))ArrangeSteps();
        store.Save(db);
        if(!stays||folded)RepaintList();
        else{
            // Keep the scrolling surface and all unrelated checkboxes intact.
            for(int i=0;i<items.Children.Count;i++){
                var row=items.Children[i] as FrameworkElement;
                var task=row==null?null:row.Tag as Todo;
                if(task!=null&&(task==t||task.prev==t.id)){
                    items.Children.RemoveAt(i);items.Children.Insert(i,TaskLine(task,this,true));
                }
            }
        }
        if(work!=null && page!="导图")RefreshWork();
        return true;
    }
    Button Circle(Todo t,Window owner){
        bool completed=t.done!="";
        var c=new TaskMark(completed,Waiting(t),ring,blue,second,paper);
        string tip=completed?"撤销完成":Waiting(t)?"请先完成上一步":"标为完成";
        var hit=Hit(c,()=>ToggleTask(t,owner),tip,30);
        hit.Width=28;AutomationProperties.SetName(hit,tip+" "+t.name);return hit;
    }
    FrameworkElement TaskLine(Todo t,Window owner,bool simple){
        bool done=t.done!="";
        bool carried=DailyTasks.Carried(t,today);
        var name=Txt(t.name,prefs.TaskSize,done?quiet:carried?alert:ink);
        if(done)name.TextDecorations=TextDecorations.Strikethrough;
        string planned=Todo.Stamp(t.plan,t.planTime),completed=Todo.Stamp(t.done,t.CompletedTime(t.done));
        string tip=t.name+"\n"+ProjectName(t.p)+"\n创建 "+Todo.Stamp(t.created,t.createdTime);
        tip+=(carried?"\n顺延 · 原计划 ":"\n计划 ")+planned;
        if(t.due!="")tip+="\n截止 "+Todo.Stamp(t.due,t.dueTime);
        if(done)tip+="\n完成 "+completed;
        if(t.prev!="")tip+=(Waiting(t)?"\n等待 ":"\n上一步 · ")+index[t.prev].name;
        var badges=Row();
        if(simple&&!done&&t.planTime!="")badges.Children.Add(Txt(" "+t.planTime,11,carried?alert:second));
        if(DailyTasks.Active(t)){
            var mark=Glyph("repeat",15,done?quiet:sky);mark.Margin=T(3);badges.Children.Add(mark);
            tip+="\n每日任务 · 每天自动重置";
        }
        if(t.star&&!done)badges.Children.Add(Glyph("flag",13,sky));
        if(!done&&t.due!=""&&String.CompareOrdinal(t.due,today)<=0){
            string label=t.dueTime==""?"今天截止":t.dueTime+" 截止";
            badges.Children.Add(Txt(" "+(t.due==today?label:"已逾期"),11,alert));
        }
        FrameworkElement middle=name;
        if(!simple){
            var caption=ProjectName(t.p)+"    "+(done?"完成 "+completed:(carried?"顺延 · 原计划 ":"计划 ")+planned)+(t.logs.Count==0?"":"    进展 "+t.logs.Count+" 条");
            middle=Col(name,Txt(caption,12,second));
        }
        var content=Line(null,badges,middle);content.Margin=T(4);
        var full=Hit(content,()=>Edit(owner,t),tip,simple?34:55);
        full.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        ToolTipService.SetInitialShowDelay(full,920);
        full.ToolTip=tip+"\n单击打开详情，长按拖动排序";
        EnableSort(full,t,owner,simple);
        var b=Line(Circle(t,owner),simple?null:IconBtn("arrow","添加下一步",()=>AddNext(owner,t)),full);
        b.Height=simple?35:57;b.Tag=t;
        int depth=Depth(t);
        if(depth>0)b.Margin=new Thickness(Math.Min(depth,simple?5:12)*(simple?17:21),0,0,0);
        b.Background=Brushes.Transparent;
        b.MouseRightButtonUp+=(s,e)=>{
            var origin=b.PointToScreen(e.GetPosition(b));
            Pop(TaskMenu(owner,t,origin),b);e.Handled=true;
        };
        return b;
    }
    ContextMenu TaskMenu(Window owner,Todo t,Point? origin=null){
        var m=MenuShell();
        AddMenu(m,"编辑与进展",()=>Edit(owner,t));
        var join=MenuEntry("加入项目",submenu:true);
        m.Items.Add(join);
        ProjectChoices(join,t.p,id=>{
            if(MoveTaskToProject(owner,t,id,ProjectName(id)))SaveRefresh();
        },()=>ProjectEditor(null,t));
        var assigned=db.projects.Find(p=>p.id==t.p);
        if(assigned!=null)AddMenu(m,"编辑所属项目",()=>ProjectEditor(assigned));
        m.Items.Add(PreviousMenu(owner,t));
        AddMenu(m,"添加同级任务",()=>AddPeer(owner,t));
        AddMenu(m,"添加下一步",()=>AddNext(owner,t));
        AddMenu(m,DailyTasks.Active(t)?"停止每日重复":"设为每日任务",()=>ChangeDailyShortcut(owner,t),DailyTasks.Active(t));
        if(t.done==""){
            AddMenu(m,t.star?"取消重要":"标为重要",()=>{t.star=!t.star;SaveRefresh();});
            if(!DailyTasks.Active(t))AddMenu(m,"移到明天",()=>{t.plan=Key(DateTime.Today.AddDays(1));SaveRefresh();});
        }
        AddMenu(m,"删除任务",()=>{
            if(ConfirmDeleteTask(owner,t,origin))SaveRefresh();
        },false,alert);
        return m;
    }
    void RepaintList(){
        var now=DateTime.Today;
        todayTitle.Text=now.ToString("M月d日");weekday.Text="星期"+"日一二三四五六"[(int)now.DayOfWeek];
        if(folded)return;
        double offset=scroll.VerticalOffset;
        items.Children.Clear();
        var pending=new List<Todo>();var current=new List<Todo>();var daily=new List<Todo>();
        foreach(var t in db.tasks){
            if(PinnedDaily(t))daily.Add(t);
            else if(ListDay(t)==today)current.Add(t);
            else if(DailyTasks.Carried(t,today))pending.Add(t);
        }
        // Partition before paging, preserving manual order inside both groups.
        if(daily.Count>0){daily.AddRange(current);current=daily;}
        if(current.Count+pending.Count==0){
            var btn=Hit(Col(Glyph("list",24,quiet),SpaceV(9),Txt("今天还没有待办",13,quiet)),Write,"点此添加任务",98,null,paper);
            btn.Margin=Top(Math.Max(0,(Height-210)/2));items.Children.Add(btn);
        }
        Action<List<Todo>> display=list=>{
            foreach(var t in list.Take(showCount))items.Children.Add(TaskLine(t,this,true));
            if(list.Count>showCount){
                var more=Cmd("查看更多",()=>{showCount+=24;RepaintList();},"down",sky);
                if(Depth(list[showCount])>0)more.Tag=new Action(RepaintList);
                items.Children.Add(more);
            }
        };
        display(current);
        if(pending.Count>0){
            var carry=Line(Row(Glyph("carry",15,alert),Space(8),Txt("昨日遗留",12,alert),Space(8),Txt(pending.Count.ToString(),12,alert,true)),Glyph(expandCarry?"down":"right",15,second));
            var open=Hit(carry,()=>{expandCarry=!expandCarry;RepaintList();if(expandCarry)scroll.ScrollToEnd();},"展开之前未完成的任务",30,surface);
            open.HorizontalContentAlignment=HorizontalAlignment.Stretch;open.Padding=T(9);open.Margin=new Thickness(5,7,6,3);
            items.Children.Add(open);if(expandCarry)display(pending);
        }
        scroll.ScrollToVerticalOffset(offset);
    }
    static Border SpaceV(double h){return new Border{Height=h};}
    void StartDailyDraft(){
        if(folded)Fold();
        EndWriting();dailyDraft=true;Write();
    }
    void SettingsMenu(){Pop(MainMenu(),menuButton);}
    ContextMenu MainMenu(){
        var m=MenuShell();
        AddMenu(m,"设置",OpenSettings);
        AddMenu(m,"添加每日任务",StartDailyDraft);
        AddMenu(m,"全部待办",()=>OpenWork("清单"));
        ProjectManagement(m);
        AddMenu(m,"今日随记",()=>Daily(this,DateTime.Today));
        AddMenu(m,folded?"展开小窗":"折叠小窗",Fold);
        AddMenu(m,"收至系统托盘",Hide);AddMenu(m,"退出 Tick",Close);
        return m;
    }
}
