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
        widgetRows.Clear();pageButtons.Clear();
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
        progressLabel=Txt("",11,sky);
        var drag=Box(Row(todayTitle,Space(6),weekday,Space(6),progressLabel),Brushes.Transparent);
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
            DockAt(panel,ProgressStrip(),Dock.Top);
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
        HideMatches();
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
        SuggestPrevious(x);
        x.KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter||e.Key==System.Windows.Input.Key.Return){e.Handled=true;Submit();}};
        var stop=IconBtn("x","取消",()=>{draft="";dailyDraft=false;EndWriting();},quiet,16,23);
        var send=IconBtn("arrow","添加（回车）",Submit,sky,19,27);
        var field=Field(x,(dailyDraft?"每日 · ":"添加到 ")+EdShort(ProjectName(db.defaultProject),7),34);
        field.ToolTip="明天15:00 整理数据 #项目名\n输入空格和 @ 搜索上一步，回车选择";
        var flag=IconBtn("repeat","每日任务 · 每天自动重置",()=>{bool repeat=!dailyDraft;EndWriting();dailyDraft=repeat;Write();},dailyDraft?sky:quiet,17,27);
        flag.Background=dailyDraft?selected:Brushes.Transparent;
        entrySlot.Child=Line(null,Row(flag,stop,send),field);
        x.Focus();x.CaretIndex=x.Text.Length;
    }
    void Submit(){
        if(quick==null)return;
        var v=quick.Text.Trim();if(v.Length==0){draft="";EndWriting();return;}
        var task=ParseQuick(v);
        if(task==null)return;
        dailyDraft=false;
        db.tasks.Add(task);
        PlaceWithProject(task);
        draft="";EndWriting();SaveRefresh(task.id);
        if(items.Children.Count>0){
            var last=items.Children.OfType<FrameworkElement>().LastOrDefault(o=>o.Tag==task);
            if(last!=null)last.BringIntoView();else Flash("已添加 · "+task.plan+" "+task.planTime);
        }
    }
    Todo Blocking(Todo t){
        Todo p;
        if(t.prev==""||!index.TryGetValue(t.prev,out p))return null;
        if(p.done=="")return p;
        foreach(string id in t.also)if(index.TryGetValue(id,out p)&&p.done=="")return p;
        return null;
    }
    bool Waiting(Todo t){return Blocking(t)!=null;}
    bool ToggleTask(Todo t,Window owner){
        var now=DateTime.Now;
        string dayKey=Key(now);
        if(today!=dayKey){
            today=dayKey;
            if(DailyTasks.Roll(db,today))SaveState(false);
            Index();RepaintList();RefreshWork();
        }
        if(DailyTasks.Active(t)&&!DailyTasks.Scheduled(t,dayKey)){
            if(owner==this)Flash("下次重复 · "+t.plan);else Ask(owner,"重复任务","下次计划日期为 "+t.plan+"。");
            return false;
        }
        var blocked=Blocking(t);
        if(blocked!=null){JumpTo(blocked,owner);return false;}
        if(t.done!=""&&ChildrenOf(t).Any(q=>q.done!="")){
            if(owner==this)Flash("请先撤销已完成的下一步");
            else Ask(owner,"无法撤销","请先撤销已完成的下一步。");
            return false;
        }
        bool stays=t.plan==today && (t.done==""||t.done==today);
        DailyTasks.Toggle(t,dayKey,now);
        // Completing a carried task can join it to today's steps for the first time.
        if(!stays||roots.ContainsKey(t.id))ArrangeSteps();
        bool reopen=t.done==""&&HistoricalProject(t.p);
        if(reopen)projectById[t.p].archived=false;
        SaveState(true,stays&&!roots.ContainsKey(t.id)&&!reopen?t:null);
        if(!stays||roots.ContainsKey(t.id))dayRowsDirty=true;
        if(!stays||folded||prefs.FocusMode)RepaintList();
        else{
            // Keep the scrolling surface and all unrelated checkboxes intact.
            for(int i=0;i<items.Children.Count;i++){
                var row=items.Children[i] as FrameworkElement;
                var task=row==null?null:row.Tag as Todo;
                if(task!=null&&(task==t||task.Depends(t.id))){
                    var next=WidgetRow(task);
                    if(row!=next){items.Children.RemoveAt(i);items.Children.Insert(i,next);}
                }
            }
        }
        if(stays&&!folded&&!prefs.FocusMode)SetProgress(doneToday+(t.done==""?-1:1),totalToday);
        if(work!=null && page!="导图")RefreshWork();
        if(t.done!=""){
            var unlocked=ChildrenOf(t).Where(item=>item.done==""&&!Waiting(item)).ToList();
            if(unlocked.Count>0){
                if(work==null)Flash("已解锁 · "+EdShort(unlocked[0].name,13)+(unlocked.Count>1?" 等 "+unlocked.Count+" 项":""));
                foreach(var child in unlocked.Take(12))RevealTask(child.id,false);
                if(activeGraph!=null)activeGraph.Highlight(unlocked.Select(x=>x.id));
            }
        }
        return true;
    }
    Button Circle(Todo t,Window owner){
        bool completed=t.done!="";
        var c=new TaskMark(completed,Waiting(t),ring,blue,second,paper);
        string tip=completed?"撤销完成":Waiting(t)?"定位未完成的上一步":"标为完成";
        var hit=Hit(c,()=>ToggleTask(t,owner),tip,30);
        hit.Width=28;AutomationProperties.SetName(hit,tip+" "+t.name);return hit;
    }
    FrameworkElement TaskLine(Todo t,Window owner,bool simple,RowEntry cache=null){
        bool done=t.done!="";
        bool carried=DailyTasks.Carried(t,today);
        var name=Txt(t.name,prefs.TaskSize,done?quiet:carried?alert:ink);
        if(done)name.TextDecorations=TextDecorations.Strikethrough;
        string planned=Todo.Stamp(t.plan,t.planTime),completed=Todo.Stamp(t.done,t.CompletedTime(t.done));
        string tip=t.name+"\n"+ProjectName(t.p)+"\n创建 "+Todo.Stamp(t.created,t.createdTime);
        tip+=(carried?"\n顺延 · 原计划 ":"\n计划 ")+planned;
        if(t.due!="")tip+="\n截止 "+Todo.Stamp(t.due,t.dueTime);
        if(done&&cache==null)tip+="\n完成 "+completed;
        if(t.prev!="")foreach(var id in t.Parents())tip+=(index[id].done==""?"\n等待 · ":"\n上一步 · ")+index[id].name;
        var badges=Row();
        if(simple&&!done&&t.planTime!="")badges.Children.Add(Txt(" "+t.planTime,11,carried?alert:second));
        if(DailyTasks.Active(t)){
            var mark=Glyph("repeat",15,done?quiet:sky);mark.Margin=T(3);badges.Children.Add(mark);
            tip+="\n"+DailyTasks.Label(t.cycle,t.every)+"重复";
        }
        FrameworkElement flag=null;
        if(t.star&&!done){flag=Glyph("flag",13,sky);badges.Children.Add(flag);}
        if(!done&&t.due!=""&&String.CompareOrdinal(t.due,today)<=0){
            string label=t.dueTime==""?"今天截止":t.dueTime+" 截止";
            badges.Children.Add(Txt(" "+(t.due==today?label:"已逾期"),11,alert));
        }
        FrameworkElement middle=name;
        if(!simple){
            var caption=ProjectName(t.p)+"    "+(done?"完成 "+completed:(carried?"顺延 · 原计划 ":"计划 ")+planned)+(t.logs.Count==0?"":"    进展 "+t.logs.Count+" 条");
            middle=Col(name,Txt(caption,12,second));
        }
        if(simple&&prefs.ProjectDots)middle=Line(Row(ProjectDot(t.p),Space(6)),null,middle);
        var content=Line(null,badges,middle);content.Margin=T(4);
        var full=Hit(content,()=>Edit(owner,t),tip,simple?34:55);
        full.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        ToolTipService.SetInitialShowDelay(full,920);
        full.ToolTip=tip+"\n单击打开详情，长按拖动排序";
        if(!simple||!prefs.FocusMode)EnableSort(full,t,owner,simple);
        var checkButton=Circle(t,owner);
        var b=Line(checkButton,simple?null:IconBtn("arrow","添加下一步",()=>AddNext(owner,t)),full);
        // For ordinary untimed rows only the checkmark, text and flag change.
        // Keep the existing WPF elements mounted during a rapid series of clicks.
        if(cache!=null&&!DailyTasks.Active(t)&&t.due==""&&t.planTime==""&&!carried){
            cache.Apply=()=>{
                bool checkedNow=t.done!="";
                var icon=(TaskMark)checkButton.Content;
                icon.Update(checkedNow,Waiting(t));
                string label=checkedNow?"撤销完成":Waiting(t)?"定位未完成的上一步":"标为完成";
                checkButton.ToolTip=label;AutomationProperties.SetName(checkButton,label+" "+t.name);
                name.Foreground=checkedNow?quiet:ink;
                name.TextDecorations=checkedNow?TextDecorations.Strikethrough:null;
                if(t.star&&!checkedNow&&flag==null){flag=Glyph("flag",13,sky);badges.Children.Add(flag);}
                if(flag!=null)flag.Visibility=t.star&&!checkedNow?Visibility.Visible:Visibility.Collapsed;
                string current=tip+(checkedNow?"\n完成 "+Todo.Stamp(t.done,t.CompletedTime(t.done)):"");
                full.ToolTip=current+(prefs.FocusMode?"\n单击打开详情":"\n单击打开详情，长按拖动排序");
                AutomationProperties.SetName(full,current);
            };
            cache.Apply();
        }else if(done&&cache!=null)full.ToolTip=tip+"\n完成 "+completed;
        b.Height=simple?35:57;b.Tag=t;
        int depth=Depth(t);
        if(depth>0&&!(simple&&prefs.FocusMode))b.Margin=new Thickness(Math.Min(depth,simple?5:12)*(simple?17:21),0,0,0);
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
        EditDependencies(owner,t,m);
        if(t.prev!=""||ChildrenOf(t).Count>0){
            var related=MenuEntry("跳转到步骤",submenu:true);m.Items.Add(related);
            foreach(var item in t.Parents().Select(id=>index[id]).Concat(ChildrenOf(t)).Take(24)){
                var target=item;
                AddMenu(related,(t.Depends(item.id)?"上一步 · ":"下一步 · ")+EdShort(item.name,24),()=>JumpTo(target,owner));
            }
        }
        AddMenu(m,"添加同级任务",()=>AddPeer(owner,t));
        AddMenu(m,"添加下一步",()=>AddNext(owner,t));
        AddMenu(m,DailyTasks.Active(t)?(t.cycle=="daily"?"停止每日重复":"停止重复"):"设为每日任务",()=>ChangeDailyShortcut(owner,t),DailyTasks.Active(t));
        if(t.done==""){
            AddMenu(m,t.star?"取消重要":"标为重要",()=>{t.star=!t.star;SaveState(true,t);RepaintList();RefreshWork();});
            if(!DailyTasks.Active(t))AddMenu(m,"移到明天",()=>{var date=Key(DateTime.Today.AddDays(1));ShiftFollowing(owner,t,date,EdBranch(t));t.plan=date;SaveRefresh();});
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
        PopulateWidget(offset);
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
        AddMenu(m,"专注视图",()=>{prefs.FocusMode=!prefs.FocusMode;SavePrefs();RepaintList();},prefs.FocusMode);
        AddMenu(m,"撤销操作    Ctrl+Z",UndoLast).IsEnabled=undo.Count>0;
        AddMenu(m,"项目总览",()=>OpenWork("项目"));
        AddMenu(m,"添加每日任务",StartDailyDraft);
        AddMenu(m,"全部待办",()=>OpenWork("清单"));
        ProjectManagement(m);
        AddMenu(m,"今日随记",()=>Daily(this,DateTime.Today));
        AddMenu(m,folded?"展开小窗":"折叠小窗",Fold);
        AddMenu(m,"收至系统托盘",Hide);AddMenu(m,"退出 Tick",Close);
        return m;
    }
}
