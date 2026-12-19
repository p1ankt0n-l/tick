using System;
using System.Collections.Generic;
using System.Linq;

public partial class Home {
    readonly Dictionary<string,int> levels=new Dictionary<string,int>();
    readonly Dictionary<string,Todo> roots=new Dictionary<string,Todo>();
    readonly Dictionary<string,int> sections=new Dictionary<string,int>();
    string SameParent(Todo t){
        Todo parent;
        return t.prev!="" && index.TryGetValue(t.prev,out parent) && parent.plan==t.plan ? t.prev : "";
    }
    int Depth(Todo t){int n;return levels.TryGetValue(t.id,out n)?n:0;}
    // Pin today's series in the list views without moving its stored project order.
    const int DailyGroup=-1;
    bool PinnedDaily(Todo t){return DailyTasks.Active(t)&&t.plan==today;}
    int AllSection(Todo t){
        Todo root;int section;
        if(roots.TryGetValue(t.id,out root)&&sections.TryGetValue(root.id,out section))return section;
        return t.done!=""?2:String.CompareOrdinal(t.plan,today)>0?1:0;
    }
    void ArrangeSteps(){
        levels.Clear();roots.Clear();sections.Clear();
        var children=new Dictionary<string,List<Todo>>();
        foreach(var t in db.tasks){
            var key=SameParent(t);
            if(key=="")continue;
            List<Todo> list;
            if(!children.TryGetValue(key,out list))children[key]=list=new List<Todo>();
            list.Add(t);
        }
        if(children.Count==0)return;
        var ordered=new List<Todo>(db.tasks.Count);
        var pending=new Stack<Todo>();
        foreach(var root in db.tasks){
            if(SameParent(root)!="")continue;
            if(!children.ContainsKey(root.id)){ordered.Add(root);continue;}
            bool complete=true;
            levels[root.id]=0;pending.Push(root);
            while(pending.Count>0){
                var current=pending.Pop();ordered.Add(current);roots[current.id]=root;
                if(current.done=="")complete=false;
                List<Todo> list;
                if(!children.TryGetValue(current.id,out list))continue;
                for(int i=list.Count-1;i>=0;i--){
                    levels[list[i].id]=levels[current.id]+1;
                    pending.Push(list[i]);
                }
            }
            sections[root.id]=complete?2:String.CompareOrdinal(root.plan,today)>0?1:0;
        }
        if(ordered.Count!=db.tasks.Count)throw new InvalidOperationException("步骤关系存在循环。");
        db.tasks=ordered;
    }
    int EndOfBranch(int start){
        int depth=Depth(db.tasks[start]),end=start+1;
        while(end<db.tasks.Count&&Depth(db.tasks[end])>depth)end++;
        return end;
    }
    void ReorderEntry(Todo source,Todo target,bool after){
        if(source==null||target==null||source==target||SameParent(source)!=SameParent(target)||
            PinnedDaily(source)!=PinnedDaily(target))return;
        int start=db.tasks.IndexOf(source),dest=db.tasks.IndexOf(target);
        if(start<0||dest<0)return;
        int end=EndOfBranch(start);
        if(after)dest=EndOfBranch(dest);
        if(dest>=start&&dest<=end)return;
        var moved=db.tasks.GetRange(start,end-start);
        db.tasks.RemoveRange(start,moved.Count);
        if(dest>end)dest-=moved.Count;
        db.tasks.InsertRange(dest,moved);
    }
    // Schedule all linked steps as one series so that yesterday's state never
    // releases a step in a newly started day.
    List<Todo> Related(Todo t){
        var root=t;
        while(root.prev!=""&&index.ContainsKey(root.prev))root=index[root.prev];
        var ids=EdBranch(root,db.tasks);
        return db.tasks.Where(x=>ids.Contains(x.id)).ToList();
    }
    bool ChangeDaily(System.Windows.Window owner,Todo t,bool on,string plan){
        if(DailyTasks.Active(t)==on)return true;
        var linked=Related(t);
        if(on && linked.Any(x=>x!=t&&x.plan!=plan)){
            Ask(owner,"每日任务","前后步骤的计划日期不同。请先将它们安排在同一天，再设为每日任务。");
            return false;
        }
        if(linked.Count>1&&!Ask(owner,on?"每天重复这组步骤":"停止每天重复",
            "关联的 "+linked.Count+" 个步骤将一起"+(on?"设为每日任务。":"停止每日重复，之前的完成记录会保留。")))return false;
        string key=Key(DateTime.Today);
        string begin=String.CompareOrdinal(plan,key)<0?key:plan;
        foreach(var item in linked){
            if(on)DailyTasks.Enable(item,begin,key);
            else DailyTasks.Disable(item,key);
        }
        return true;
    }
    void ChangeDailyShortcut(System.Windows.Window owner,Todo task){
        if(!ChangeDaily(owner,task,!DailyTasks.Active(task),task.plan))return;
        SaveRefresh();
        if(PinnedDaily(task)&&owner==this&&!folded)scroll.ScrollToTop();
    }
}
