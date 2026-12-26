using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;

public partial class Home : Window {
    string project="",page="清单",filter="",query="";
    Window work;
    BranchGraph activeGraph;
    int limit=36;
    ScrollViewer fullScroll;
    string ProjectName(string id){var p=db.projects.Find(x=>x.id==id);return p==null?"":p.name;}
    void OpenWork(string section){
        day=DateTime.Today;page=section;filter=query="";project=db.defaultProject;limit=36;
        work=Sheet(this,"工作记录",860,610,true);
        work.MinWidth=710;work.MinHeight=458;
        RefreshWork();
        try{Dialogue(work);}finally{activeGraph=null;fullScroll=null;work=null;}
    }
    Button Tab(string text,string key){
        bool on=page==text;
        return Cmd(text,()=>{page=text;limit=36;RefreshWork();},key,on?sky:second,on?selected:null,13,34,13);
    }
    void RefreshWork(string focusNode=null){
        if(work==null)return;
        // Keep a newly linked step visible when its predecessor belongs to another project.
        Todo linked;
        if(focusNode!=null&&index.TryGetValue(focusNode,out linked)&&linked.prev!=""){
            if(page=="导图")project=linked.p;
            if(page=="清单"&&filter!="")filter=linked.p;
        }
        activeGraph=null;
        work.Background=paper;work.Foreground=ink;TitleBar(work);
        var panel=new DockPanel{Margin=new Thickness(20,14,20,20)};
        var tabs=Row(Tab("清单","list"),Space(4),Tab("复盘","chart"),Space(4),Tab("导图","map"),Space(4),Tab("日历","cal"));
        DockAt(panel,Line(tabs,Row(IconBtn(prefs.Dark?"sun":"moon","切换深浅色",Theme),Space(9),Cmd("返回小窗",()=>work.Close(),null,sky,surface))),Dock.Top);
        var hr=Hairline();hr.Margin=T(0,14);DockAt(panel,hr,Dock.Top);
        FrameworkElement content;
        if(page=="导图")content=GraphView(focusNode);
        else if(page=="日历")content=CalendarView(work);
        else if(page=="复盘")content=ReviewView(work);
        else content=AllView();
        panel.Children.Add(content);work.Content=Box(panel,paper);
    }
    void ProjectChoices(ItemsControl menu,string current,Action<string> choose,Action create,bool all=false){
        if(all)AddMenu(menu,"全部项目",()=>choose(""),current=="");
        foreach(var p in db.projects)AddMenu(menu,p.name,()=>choose(p.id),p.id==current);
        AddMenu(menu,"＋ 新建项目",create,false,sky);
    }
    void ProjectManagement(ContextMenu menu){
        if(db.projects.Count==0)return;
        var manage=MenuEntry("管理项目",submenu:true);
        menu.Items.Add(manage);
        foreach(var p in db.projects)AddMenu(manage,p.name,()=>ProjectEditor(p));
    }
    FrameworkElement PickProject(bool all){
        string label=all&&filter==""?"全部项目":ProjectName(all?filter:project);
        var selectedProject=db.projects.Find(p=>p.id==(all?filter:project));
        Button pick=null;
        pick=Cmd(EdShort(label,14),()=>{
            var m=MenuShell();
            Action<string> choose=id=>{if(all)filter=id;else project=id;limit=36;RefreshWork();};
            ProjectChoices(m,all?filter:project,choose,()=>ProjectEditor(null),all);
            ProjectManagement(m);
            Pop(m,pick);
        },"down",ink,surface);
        if(selectedProject==null)return pick;
        pick.ToolTip=label;
        return Row(pick,Space(5),IconBtn("pen","编辑项目",()=>ProjectEditor(selectedProject)));
    }
    void ProjectEditor(Project p,Todo assign=null,bool makeDefault=false){
        var w=Sheet(options??work??this,makeDefault?"新建默认项目":p==null?"新建项目":"编辑项目",388,206);
        if(assign!=null||work==null)Near(w,AtPointer());
        var edit=Input(p==null?"":p.name,"项目名称",45);
        var warning=Txt("",12,alert);
        edit.TextChanged+=(s,e)=>warning.Text="";
        Action commit=()=>{
            string name=edit.Text.Trim();
            if(name.Length==0){warning.Text="请填写项目名称";edit.Focus();return;}
            if(db.projects.Any(q=>q!=p&&q.name==name)){warning.Text="已有同名项目";edit.SelectAll();edit.Focus();return;}
            var target=p??new Project();
            if(assign!=null&&!MoveTaskToProject(w,assign,target.id,name))return;
            target.name=name;
            if(p==null)db.projects.Add(target);
            if(makeDefault)db.defaultProject=target.id;
            else if(p==null&&assign==null){project=target.id;if(page=="清单")filter=project;}
            w.DialogResult=true;
        };
        var bar=new DockPanel{Margin=Top(18),LastChildFill=false};
        DockAt(bar,Primary("保存",commit),Dock.Right);
        if(p!=null&&p.id==db.defaultProject)
            DockAt(bar,Txt("默认项目 · 删除前请先在设置中更换",12,quiet),Dock.Left);
        else if(p!=null)DockAt(bar,Cmd("删除项目",()=>{
            if(!Ask(w,"删除项目","确定删除「"+p.name+"」吗？\n项目中的任务将移到「"+ProjectName(db.defaultProject)+"」，进展和步骤关联会保留。"))return;
            foreach(var t in db.tasks)if(t.p==p.id)t.p=db.defaultProject;
            db.projects.Remove(p);
            if(project==p.id)project=db.defaultProject;
            if(filter==p.id)filter="";
            w.DialogResult=true;
        },"trash",alert),Dock.Left);
        w.Content=Box(Col(Line(Txt("项目名称",12,second),warning),SpaceV(6),Field(edit,"填写项目名称"),bar),null,0,18,18);
        w.ContentRendered+=(s,e)=>{edit.Focus();edit.SelectAll();};
        edit.KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter)commit();};
        Dialogue(w);
        if(w.DialogResult==true){
            SaveRefresh();
            if(makeDefault)BuildSettings();
        }
    }
    FrameworkElement GraphView(string focusNode){
        if(!db.projects.Any(pr=>pr.id==project))project=db.defaultProject;
        var area=new DockPanel();
        var head=Line(PickProject(false),
            Row(Cmd("新建项目",()=>ProjectEditor(null),"plus",sky),Space(10),Primary("添加任务",()=>NewTask(work,DateTime.Today))));
        head.Margin=new Thickness(0,0,0,12);
        DockAt(area,head,Dock.Top);
        if(db.tasks.Any(t=>t.p==project)){
            activeGraph=new BranchGraph(db,project,prefs.Dark,t=>Edit(work,t),t=>AddNext(work,t),t=>ToggleTask(t,work),t=>AddPeer(work,t),()=>NewTask(work,DateTime.Today),focusNode) {
                PreviousMenu = t => PreviousMenu(work, t, graph: true)
            };
            area.Children.Add(activeGraph);
        }else{
            var prompt=Col(Txt("从第一项任务开始",17,ink,true),SpaceV(9),Txt("点任务旁的 ＋ 添加同级任务或下一步。",13,second),SpaceV(20),Primary("添加任务",()=>NewTask(work,DateTime.Today)));
            prompt.VerticalAlignment=VerticalAlignment.Center;prompt.HorizontalAlignment=HorizontalAlignment.Center;
            area.Children.Add(Box(prompt,soft,10));
        }
        return area;
    }
    FrameworkElement AllView(){
        var panel=new DockPanel();
        var txt=Input(query,"搜索任务或进展");
        var search=Field(txt,"搜索任务或进展");search.Margin=T(10);
        var bar=Line(PickProject(true),Row(Cmd("新建项目",()=>ProjectEditor(null),"plus",sky),Space(6),Primary("添加任务",()=>NewTask(work,DateTime.Today))),search);
        bar.Margin=new Thickness(0,0,0,14);
        DockAt(panel,bar,Dock.Top);
        var stack=Col();var list=Scroll(stack);fullScroll=list;panel.Children.Add(list);
        Action populate=null;
        populate=()=>{
            stack.Children.Clear();
            var q=query.Trim();
            var visible=db.tasks.Where(t=>(filter==""||filter==t.p)&&
                (q==""||t.name.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0||t.logs.Any(l=>l.text.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0)));
            var ordered=visible.OrderBy(t=>SortSection(t,false)).Take(limit+1).ToList();
            if(ordered.Count==0)stack.Children.Add(Txt(q==""?"还没有待办":"没有找到相关任务",14,second));
            string previous="";
            foreach(var item in ordered.Take(limit)){
                int section=SortSection(item,false);
                string group=section==DailyGroup?"每日任务":section==2?"已完成":section==1?"之后的安排":"当前待办";
                if(previous!=group){var header=Txt(group,12,sky,true);header.Margin=T(2,9);stack.Children.Add(header);previous=group;}
                stack.Children.Add(TaskLine(item,work,false));
            }
            if(ordered.Count>limit){
                var more=Cmd("查看更多",()=>{limit+=36;populate();},"down",sky);
                if(Depth(ordered[limit])>0)more.Tag=new Action(()=>{
                    double offset=list.VerticalOffset;populate();list.ScrollToVerticalOffset(offset);
                });
                stack.Children.Add(more);
            }
        };
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(90)};
        timer.Tick+=(s,e)=>{timer.Stop();populate();};
        txt.TextChanged+=(s,e)=>{query=txt.Text;limit=36;timer.Stop();timer.Start();};
        panel.Unloaded+=(s,e)=>timer.Stop();populate();return panel;
    }
}
