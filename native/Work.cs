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
    string focusNode;
    int limit=36;
    ScrollViewer fullScroll;
    string ProjectName(string id){var p=db.projects.Find(x=>x.id==id);return p==null?"未分组":p.name;}
    void OpenWork(string section){
        day=DateTime.Today;page=section;filter=query="";limit=36;
        work=Sheet(this,"工作记录",860,610,true);
        work.MinWidth=710;work.MinHeight=458;
        RefreshWork();
        try{Dialogue(work);}finally{activeGraph=null;fullScroll=null;work=null;}
    }
    Button Tab(string text,string key){
        bool on=page==text;
        return Cmd(text,()=>{page=text;limit=36;RefreshWork();},key,on?sky:second,on?selected:null,13,34,13);
    }
    void RefreshWork(){
        if(work==null)return;
        activeGraph=null;
        work.Background=paper;work.Foreground=ink;TitleBar(work);
        var panel=new DockPanel{Margin=new Thickness(20,14,20,20)};
        var tabs=Row(Tab("清单","list"),Space(4),Tab("复盘","chart"),Space(4),Tab("导图","map"),Space(4),Tab("日历","cal"));
        DockAt(panel,Line(tabs,Row(IconBtn(prefs.Dark?"sun":"moon","切换深浅色",Theme),Space(9),Cmd("返回小窗",()=>work.Close(),null,sky,surface))),Dock.Top);
        var hr=Hairline();hr.Margin=T(0,14);DockAt(panel,hr,Dock.Top);
        FrameworkElement content;
        if(page=="导图")content=GraphView();
        else if(page=="日历")content=CalendarView(work);
        else if(page=="复盘")content=ReviewView(work);
        else content=AllView();
        panel.Children.Add(content);work.Content=Box(panel,paper);
    }
    Button PickProject(bool all){
        string label=all&&filter==""?"全部项目":ProjectName(all?filter:project);
        Button pick=null;
        pick=Cmd(label.Length>14?label.Substring(0,14)+"…":label,()=>{
            var m=MenuShell();
            Action<string> choose=id=>{if(all)filter=id;else project=id;limit=36;RefreshWork();};
            if(all)AddMenu(m,"全部项目",()=>choose(""),filter=="");
            AddMenu(m,"未分组",()=>choose(all?"-":""),all?filter=="-":project=="");
            foreach(var p in db.projects)AddMenu(m,p.name,()=>choose(p.id),p.id==(all?filter:project));
            AddMenu(m,"＋ 新建项目",()=>ProjectEditor(null),false,sky);
            Pop(m,pick);
        },"down",ink,surface);
        return pick;
    }
    void ProjectEditor(Project p){
        var w=Sheet(work,p==null?"新建项目":"编辑项目",388,206);
        var edit=Input(p==null?"":p.name,"项目名称",45);
        Action commit=()=>{
            string name=edit.Text.Trim();
            if(name.Length==0){edit.Focus();return;}
            if(db.projects.Any(q=>q!=p&&q.name==name)){edit.SelectAll();edit.Focus();return;}
            if(p==null){p=new Project();db.projects.Add(p);}
            p.name=name;project=p.id;if(page=="清单")filter=project;
            w.DialogResult=true;
        };
        var bar=new DockPanel{Margin=Top(18)};
        DockAt(bar,Primary("保存",commit),Dock.Right);
        if(p!=null)DockAt(bar,Cmd("删除项目",()=>{
            if(!Ask(w,"删除项目","将删除该项目，已有任务和进展会保存在未分组。"))return;
            foreach(var t in db.tasks)if(t.p==p.id)t.p="";
            db.projects.Remove(p);project=filter="";w.DialogResult=true;
        },"trash",alert),Dock.Left);
        w.Content=Box(Col(Txt("项目名称",12,second),SpaceV(6),Field(edit,"填写项目名称"),bar),null,0,18,18);
        w.ContentRendered+=(s,e)=>{edit.Focus();edit.SelectAll();};
        edit.KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter)commit();};
        Dialogue(w);if(w.DialogResult==true)SaveRefresh();
    }
    FrameworkElement GraphView(){
        if(!db.projects.Any(pr=>pr.id==project))project="";
        if(project==""&&!db.tasks.Any(t=>t.p=="")&&db.projects.Count>0)project=db.projects[0].id;
        var area=new DockPanel();
        var p=db.projects.Find(q=>q.id==project);
        var head=Line(Row(PickProject(false),Space(5),p==null?null:IconBtn("pen","编辑项目",()=>ProjectEditor(p))),
            Row(Cmd("新建项目",()=>ProjectEditor(null),"plus",sky),Space(10),Primary("添加任务",()=>NewTask(work,DateTime.Today))));
        head.Margin=new Thickness(0,0,0,12);
        DockAt(area,head,Dock.Top);
        if(db.tasks.Any(t=>t.p==project)){
            activeGraph=new BranchGraph(db,project,prefs.Dark,t=>Edit(work,t),t=>AddNext(work,t),t=>ToggleTask(t,work),t=>AddPeer(work,t),()=>NewTask(work,DateTime.Today),focusNode);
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
        var bar=Line(PickProject(true),Row(Cmd("新建项目",()=>ProjectEditor(null),"plus",sky),Space(6),Primary("添加任务",()=>{project=filter=="-"?"":filter;NewTask(work,DateTime.Today);})),search);
        bar.Margin=new Thickness(0,0,0,14);
        DockAt(panel,bar,Dock.Top);
        var stack=Col();var list=Scroll(stack);fullScroll=list;panel.Children.Add(list);
        Action populate=null;
        populate=()=>{
            stack.Children.Clear();
            var q=query.Trim();
            var visible=db.tasks.Where(t=>(filter==""||(filter=="-"?t.p=="":filter==t.p))&&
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
