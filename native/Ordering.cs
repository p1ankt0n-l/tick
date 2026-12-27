using System;
using System.Collections.Generic;
using System.Linq;

public partial class Home {
    readonly Dictionary<string,int> levels=new Dictionary<string,int>();
    readonly Dictionary<string,Todo> roots=new Dictionary<string,Todo>();
    readonly Dictionary<string,int> sections=new Dictionary<string,int>();
    string SameParent(Todo t){
        Todo parent;
        if(t.prev==""||!index.TryGetValue(t.prev,out parent))return "";
        // A step planned for yesterday may be finished alongside today's child.
        bool together=parent.plan==t.plan ||
            (parent.done!="" && (parent.done==t.plan || parent.done==t.done));
        return together?t.prev:"";
    }
    int Depth(Todo t){int n;return levels.TryGetValue(t.id,out n)?n:0;}
    // Pin today's series in the list views without moving its stored project order.
    const int DailyGroup=-1;
    bool PinnedDaily(Todo t){return DailyTasks.Active(t)&&t.plan==today;}
    static string ListDay(Todo t){return t.done!=""?t.done:t.plan;}
    static bool SameDayGroup(Todo a,Todo b){
        return ListDay(a)==ListDay(b)&&DailyTasks.Active(a)==DailyTasks.Active(b);
    }
    int AllSection(Todo t){
        Todo root;int section;
        if(roots.TryGetValue(t.id,out root)&&sections.TryGetValue(root.id,out section))return section;
        return t.done!=""?2:String.CompareOrdinal(t.plan,today)>0?1:0;
    }
    // Use the same stable, iterative traversal for the lists and a calendar day's visible rows.
    static List<Todo> StepOrder(List<Todo> tasks,Func<Todo,string> parentOf,Dictionary<string,int> depths){
        var children=new Dictionary<string,List<Todo>>();
        foreach(var t in tasks){
            var key=parentOf(t);
            if(key=="")continue;
            List<Todo> list;
            if(!children.TryGetValue(key,out list))children[key]=list=new List<Todo>();
            list.Add(t);
        }
        if(children.Count==0)return tasks;
        var ordered=new List<Todo>(tasks.Count);
        var pending=new Stack<Todo>();
        foreach(var root in tasks){
            if(parentOf(root)!="")continue;
            if(!children.ContainsKey(root.id)){ordered.Add(root);continue;}
            depths[root.id]=0;pending.Push(root);
            while(pending.Count>0){
                var current=pending.Pop();ordered.Add(current);
                List<Todo> list;
                if(!children.TryGetValue(current.id,out list))continue;
                for(int i=list.Count-1;i>=0;i--){
                    depths[list[i].id]=depths[current.id]+1;
                    pending.Push(list[i]);
                }
            }
        }
        if(ordered.Count!=tasks.Count)throw new InvalidOperationException("步骤关系存在循环。");
        return ordered;
    }
    void ArrangeSteps(){
        levels.Clear();roots.Clear();sections.Clear();
        db.tasks=StepOrder(db.tasks,SameParent,levels);
        if(levels.Count==0)return;
        Todo root=null;
        foreach(var task in db.tasks){
            int depth;
            if(!levels.TryGetValue(task.id,out depth))continue;
            if(depth==0){root=task;sections[root.id]=2;}
            roots[task.id]=root;
            if(task.done=="")sections[root.id]=Math.Min(sections[root.id],String.CompareOrdinal(task.plan,today)>0?1:0);
        }
    }
    int EndOfBranch(int start){
        int depth=Depth(db.tasks[start]),end=start+1;
        while(end<db.tasks.Count&&Depth(db.tasks[end])>depth)end++;
        return end;
    }
    // Only position the incoming branch. A refresh must preserve manual ordering.
    void PlaceWithProject(Todo task,HashSet<string> moving=null){
        if(task.p==""||SameParent(task)!="")return;
        var last=db.tasks.FindLast(t=>t!=task&&t.p==task.p&&SameDayGroup(t,task)&&
            (moving==null||!moving.Contains(t.id)));
        if(last==null)return;
        Todo root;
        ReorderEntry(task,roots.TryGetValue(last.id,out root)?root:last,true);
    }
    void ReorderEntry(Todo source,Todo target,bool after){
        if(source==null||target==null||source==target||SameParent(source)!=SameParent(target)||
            PinnedDaily(source)!=PinnedDaily(target))return;
        int start=db.tasks.IndexOf(source),dest=db.tasks.IndexOf(target);
        if(start<0||dest<0)return;
        int end=EndOfBranch(start);
        if(after)dest=EndOfBranch(dest);
        if(dest>=start&&dest<=end)return;
        dayRowsDirty=true;
        var moved=db.tasks.GetRange(start,end-start);
        db.tasks.RemoveRange(start,moved.Count);
        if(dest>end)dest-=moved.Count;
        db.tasks.InsertRange(dest,moved);
    }
    // Schedule all linked steps as one series so that yesterday's state never
    // releases a step in a newly started day.
    List<Todo> Related(Todo t){
        var ids=new HashSet<string>{t.id};
        var pending=new Queue<Todo>();pending.Enqueue(t);
        while(pending.Count!=0){
            var item=pending.Dequeue();
            foreach(var id in item.Parents())if(ids.Add(id))pending.Enqueue(index[id]);
            foreach(var child in ChildrenOf(item))if(ids.Add(child.id))pending.Enqueue(child);
        }
        return db.tasks.Where(x=>ids.Contains(x.id)).ToList();
    }
    bool ChangeDaily(System.Windows.Window owner,Todo t,bool on,string plan,string cycle="daily",int every=1){
        if(DailyTasks.Active(t)==on&&(!on||(cycle==t.cycle&&every==t.every)))return true;
        var linked=Related(t);
        if(on && linked.Any(x=>x!=t&&x.plan!=plan)){
            Ask(owner,"每日任务","前后步骤的计划日期不同。请先将它们安排在同一天，再设为每日任务。");
            return false;
        }
        if(linked.Count>1&&!Ask(owner,on?"重复这组步骤":"停止重复",
            "关联的 "+linked.Count+" 个步骤将一起"+(on?"设为"+DailyTasks.Label(cycle,every)+"重复。":"停止重复，之前的完成记录会保留。")))return false;
        string key=Key(DateTime.Today);
        string begin=String.CompareOrdinal(plan,key)<0?key:plan;
        foreach(var item in linked){
            if(on)DailyTasks.Enable(item,begin,key,cycle,every);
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
