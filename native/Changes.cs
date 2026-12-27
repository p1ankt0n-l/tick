using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

public partial class Home {
    readonly Dictionary<string,List<Todo>> childrenById=new Dictionary<string,List<Todo>>();
    readonly Dictionary<string,Project> projectById=new Dictionary<string,Project>();
    readonly List<Db> undo=new List<Db>();
    Db tracked, revision;
    int changes;
    static readonly List<Todo> noChildren=new List<Todo>();
    List<Todo> ChildrenOf(Todo task){
        List<Todo> children;
        return childrenById.TryGetValue(task.id,out children)?children:noChildren;
    }
    void RememberInitial(){
        undo.Clear();tracked=db;revision=db.Snapshot();
    }
    // Immutable snapshots can be shared between undo and the background writer.
    // A simple checkmark never copies the other tasks' logs and histories.
    void SaveState(bool record=true,Todo changed=null){
        if(tracked!=db){undo.Clear();tracked=db;revision=null;}
        if(record&&revision!=null){
            int depth=Math.Min(12,Math.Max(2,60000/Math.Max(1,db.tasks.Count)));
            while(undo.Count>=depth)undo.RemoveAt(0);
            undo.Add(revision);
        }
        if(changed==null){
            foreach(var p in db.projects.Where(p=>p.archived))
                if(p.id==db.defaultProject||db.tasks.Any(t=>t.p==p.id&&(t.done==""||DailyTasks.Active(t))))p.archived=false;
        }
        int at=changed==null?-1:db.tasks.IndexOf(changed);
        revision=at>=0&&revision!=null&&revision.tasks.Count==db.tasks.Count&&revision.tasks[at].id==changed.id
            ?revision.Replacing(at,changed):db.Snapshot();
        store.SaveSnapshot(revision);
        changes++;
        SyncChanged();
    }
    void UndoKey(object sender,KeyEventArgs e){
        if(e.Key!=System.Windows.Input.Key.Z||Keyboard.Modifiers!=ModifierKeys.Control||Keyboard.FocusedElement is TextBox)return;
        e.Handled=true;
        UndoLast();
    }
    void UndoLast(){
        if(undo.Count==0||sorting!=null){if(work==null)Flash("暂无可撤销的操作");return;}
        var restored=undo[undo.Count-1].Snapshot();
        undo.RemoveAt(undo.Count-1);
        db=tracked=restored;
        if(reminderWindow!=null)reminderWindow.Close();
        DailyTasks.Roll(db,today);
        Index();
        if(!projectById.ContainsKey(filter))filter="";
        if(!projectById.ContainsKey(project))project=db.defaultProject;
        SaveState(false);RepaintList();RefreshWork();
        if(work==null)Flash("已撤销上一步操作");
    }

    // All moves use the full graph, including secondary edges. Only links
    // crossing the new project boundary are detached.
    void DetachExternal(Todo task,HashSet<string> branch){
        foreach(var id in branch){
            var node=index[id];
            if(node!=task)node.SetParents(node.Parents().Where(branch.Contains));
        }
    }
    void AddDependency(Window owner,Todo child,Todo parent){
        if(!db.tasks.Contains(child)||!db.tasks.Contains(parent)||child.Depends(parent.id))return;
        if(child.p!=parent.p&&child.prev!=""){
            Ask(owner,"项目不同","多个上一步需要在同一项目。如需更换项目，请使用“连接上一步”。");return;
        }
        if(!CanConnect(child,parent,EdBranch(child))){
            Ask(owner,"无法连接","请检查是否形成循环、上一步尚未完成或重复规则不一致。");return;
        }
        if(child.prev==""){ConnectPrevious(owner,child,parent.id);return;}
        child.also.Add(parent.id);SaveRefresh(child.id);
    }
    void EditDependencies(Window owner,Todo task,ItemsControl menu){
        if(task.prev=="")return;
        var extra=MenuEntry("管理多个上一步",submenu:true);
        menu.Items.Add(extra);
        var excluded=EdBranch(task);
        foreach(var id in task.Parents()){
            var key=id;
            AddMenu(extra,"移除 · "+EdShort(index[key].name,24),()=>{
                task.SetParents(task.Parents().Where(x=>x!=key));SaveRefresh(task.id);
            },false,second);
        }
        var options=PreviousChoices("",task.p,t=>t.p==task.p&&!task.Depends(t.id)&&CanConnect(task,t,excluded));
        FillPicker(owner,extra,"再加一个上一步",options,"",id=>AddDependency(owner,task,index[id]));
    }

    // Only unfinished one-off plans shift. Deadlines keep their original meaning.
    void ShiftFollowing(Window owner,Todo task,string plan,HashSet<string> branch){
        if(task.plan==plan||branch.Count<2||DailyTasks.Active(task))return;
        var steps=branch.Where(id=>id!=task.id).Select(id=>index[id]).Where(t=>t.done=="").ToList();
        if(steps.Count==0)return;
        int delta=(DateTime.ParseExact(plan,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)-DateTime.ParseExact(task.plan,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)).Days;
        var shifted=new List<string>();
        foreach(var item in steps){
            var day=DateTime.ParseExact(item.plan,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
            if(day.Ticks+delta*TimeSpan.TicksPerDay<0||day.Ticks+delta*TimeSpan.TicksPerDay>DateTime.MaxValue.Ticks)return;
            shifted.Add(Key(day.AddDays(delta)));
        }
        if(!Ask(owner,"同步调整后续计划","将 "+steps.Count+" 个未完成步骤一起"+(delta>0?"推迟":"提前")+Math.Abs(delta)+" 天？截止日期不变。取消只调整当前任务。"))return;
        for(int i=0;i<steps.Count;i++)steps[i].plan=shifted[i];
    }
}
