using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public partial class Home : Window
{
    bool ConfirmDeleteTask(Window owner, Todo task, Point? origin = null)
    {
        if (!db.tasks.Contains(task)) return false;
        var next = db.tasks.Where(t => t.Depends(task.id)).ToList();
        string question = "确定删除「" + EdShort(task.name, 64) + "」吗？";
        if (task.logs.Count > 0) question += "\n同时删除 " + task.logs.Count + " 条进展记录。";
        if (task.dailyDone.Count > 0) question += "\n已保存的每日打卡记录也会被删除。";
        if (next.Count > 0)
            question += task.prev == "" ? "\n后续步骤会保留，解除对该任务的依赖。" : "\n后续步骤会保留，并接到原来的上一步。";
        if (!Ask(owner, "删除任务", question, origin)) return false;
        foreach (var child in next)
            child.SetParents(child.Parents().SelectMany(id=>id==task.id?task.Parents():new[]{id}));
        db.tasks.Remove(task);
        return true;
    }

    void Edit(Window owner, Todo task)
    {
        if (task != null) EdTask(owner, task, false, false);
    }

    void NewTask(Window owner, DateTime date)
    {
        string selected = owner != work ? "" : page == "导图" ? project : page == "清单" ? filter : "";
        string pid = db.projects.Any(p => p.id == selected) ? selected : db.defaultProject;
        EdTask(owner, new Todo { plan = Key(date), p = pid }, true, false);
    }

    void AddPeer(Window owner, Todo source)
    {
        if (source == null) return;
        string plan = String.CompareOrdinal(source.plan,today)<0 ? today : source.plan;
        var task = new Todo { p=source.p, plan=plan, prev=source.prev, also=new List<string>(source.also) };
        if(source.prev!="" && DailyTasks.Active(index[source.prev]))DailyTasks.Follow(task,index[source.prev],today);
        EdTask(owner,task,true,false,source);
    }

    void AddNext(Window owner, Todo prev)
    {
        if (prev == null) return;
        string start = Key(DateTime.Today);
        if (String.CompareOrdinal(start, prev.plan) < 0) start = prev.plan;
        var task=new Todo { p = prev.p, prev = prev.id, plan = start };
        if(DailyTasks.Active(prev))DailyTasks.Follow(task,prev,Key(DateTime.Today));
        EdTask(owner,task,true,true);
    }

    static string EdShort(string name, int max)
    {
        string s = (name ?? "").Replace('\n', ' ').Replace('\r', ' ');
        if (s.Length <= max) return s;
        if (Char.IsHighSurrogate(s[max - 1])) --max;
        return s.Substring(0, max) + "…";
    }

    static bool EdParse(TextBox field, bool emptyAllowed, out string result)
    {
        string value = field.Text.Trim();
        result = "";
        if (emptyAllowed && value.Length == 0) return true;
        DateTime dt;
        if (!DateTime.TryParseExact(value, new[] { "yyyy-M-d", "yyyy/M/d", "yyyy.M.d", "yyyyMMdd", "M-d", "M/d" },
            CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
        {
            field.Focus();
            field.SelectAll();
            return false;
        }
        result = Key(dt);
        return true;
    }

    static bool EdClock(TextBox field, out string time)
    {
        time = "";
        string value = field.Text.Trim().Replace('：', ':');
        if (value == "") return true;
        DateTime dt;
        if (!DateTime.TryParseExact(value, new[] { "H:mm", "HHmm" }, CultureInfo.InvariantCulture,
                                    DateTimeStyles.None, out dt)) {
            field.Focus(); field.SelectAll(); return false;
        }
        time = dt.ToString("HH:mm", CultureInfo.InvariantCulture);
        return true;
    }

    FrameworkElement EdField(string caption, UIElement input)
    {
        var label = Txt(caption, 12, second);
        label.Margin = new Thickness(0, 0, 0, 6);
        var panel = Col(label, input);
        panel.Margin = Top(13);
        return panel;
    }

    static Grid EdPair(UIElement first, UIElement second)
    {
        var pair = new Grid();
        pair.ColumnDefinitions.Add(new ColumnDefinition());
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        pair.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(second, 2);
        pair.Children.Add(first);
        pair.Children.Add(second);
        return pair;
    }

    FrameworkElement EdDate(TextBox input, bool optional, bool past)
    {
        Button choose = null;
        choose = IconBtn("cal", "选择常用日期", () => {
            var m = MenuShell();
            DateTime todayDate = DateTime.Today;
            AddMenu(m, "今天", () => input.Text = Key(todayDate));
            AddMenu(m, "昨天", () => input.Text = Key(todayDate.AddDays(-1)));
            if (!past) {
                AddMenu(m, "明天", () => input.Text = Key(todayDate.AddDays(1)));
                AddMenu(m, "一周后", () => input.Text = Key(todayDate.AddDays(7)));
            }
            if (optional) AddMenu(m, "清除截止日期", () => input.Text = "");
            Pop(m, choose);
        }, second, 16, 30);
        choose.Margin = new Thickness(4, 0, 0, 0);
        var field = Field(input, optional ? "不设截止" : "年-月-日");
        field.ToolTip = "输入 2026-12-19 或 12/19，也可点右侧日历选常用日期。";
        return Line(null, choose, field);
    }

    Button EdSelector(TextBlock title, Action action)
    {
        var b = Hit(Line(null, Glyph("down", 15, second), title), action, "", 37, surface);
        b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        b.Padding = T(10);
        return b;
    }

    void EdPick(Window owner, FrameworkElement anchor, string caption,
                IEnumerable<KeyValuePair<string, string>> choices, string current, Action<string> select)
    {
        var menu = MenuShell();
        FillPicker(owner, menu, caption, choices, current, select);
#if CHECK
        // Let the hidden QA dialog exercise the menu without taking mouse capture.
        anchor.ContextMenu = menu;
#else
        Pop(menu, anchor);
#endif
    }

    // Both selectors and submenus limit the number of live WPF controls.
    void FillPicker(Window owner, ItemsControl menu, string caption,
                    IEnumerable<KeyValuePair<string, string>> choices, string current, Action<string> select)
    {
        var preview = choices.Take(11).ToList();
        foreach (var pair in preview.Take(10)) {
            var choice = pair;
            var item = AddMenu(menu, EdShort(choice.Value, 60), () => select(choice.Key), current == choice.Key);
            item.ToolTip = choice.Value;
        }
        if (preview.Count > 10) {
            AddMenu(menu, "搜索全部…", () => {
                var all = choices.ToList();
                var w = Sheet(owner, caption, 396, 438);
                var input = Input("", "输入关键词");
                var panel = new DockPanel { Margin = new Thickness(15) };
                DockAt(panel, Field(input, "输入关键词"), Dock.Top);
                var items = new StackPanel { Margin = Top(8) };
                var scroll = Scroll(items);
                panel.Children.Add(scroll);
                int offset = 0;
                string picked = null;
                Action refresh = null;
                refresh = () => {
                    var q = input.Text.Trim();
                    var matches = all.Where(c => c.Value.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).Skip(offset).Take(31).ToList();
                    items.Children.Clear();
                    if (offset != 0) items.Children.Add(Cmd("上一页", () => { offset -= 30; refresh(); }, "left", sky));
                    foreach (var entry in matches.Take(30)) {
                        var v = entry;
                        var b = Hit(Txt(EdShort(v.Value, 90), 13, v.Key == current ? sky : ink),
                                    () => { picked = v.Key; w.Close(); }, EdShort(v.Value, 150), 34);
                        b.Padding = T(9);
                        b.HorizontalContentAlignment = HorizontalAlignment.Left;
                        items.Children.Add(b);
                    }
                    if (matches.Count == 0) items.Children.Add(Para("没有匹配项。", 13, quiet));
                    if (matches.Count > 30) items.Children.Add(Cmd("下一页", () => { offset += 30; refresh(); }, "right", sky));
                    scroll.ScrollToTop();
                };
                input.TextChanged += (s, e) => { offset = 0; refresh(); };
                refresh();
                w.Content = panel;
                w.Loaded += (s, e) => input.Focus();
                Dialogue(w);
                // A cross-project selection can open its own confirmation dialog.
                if (picked != null) select(picked);
            }, false, sky);
        }
    }

    HashSet<string> EdBranch(Todo task)
    {
        var ids = new HashSet<string> { task.id };
        var queue = new Queue<Todo>();
        queue.Enqueue(task);
        while (queue.Count != 0) {
            foreach (var child in ChildrenOf(queue.Dequeue())) if (ids.Add(child.id)) queue.Enqueue(child);
        }
        return ids;
    }

    static bool ValidPrevious(Todo task, Todo parent, HashSet<string> branch)
    {
        return !branch.Contains(parent.id) && (task.done == "" || parent.done != "");
    }

    // The editor can change the schedule in the same save. A direct link must
    // already be compatible without changing either task's dates or recurrence.
    static bool CanConnect(Todo task, Todo parent, HashSet<string> branch)
    {
        return ValidPrevious(task, parent, branch) &&
               DailyTasks.SameRule(task,parent);
    }

    KeyValuePair<string, string> PreviousChoice(Todo t)
    {
        var label = t.name + "  ·  " + ProjectName(t.p) + "  ·  " + (t.done == "" ? t.plan : "已完成 " + t.done);
        return new KeyValuePair<string, string>(t.id, label);
    }

    IEnumerable<KeyValuePair<string, string>> PreviousChoices(string current, string pid, Func<Todo, bool> allowed)
    {
        Todo parent;
        if (index.TryGetValue(current, out parent) && allowed(parent)) yield return PreviousChoice(parent);
        // Keep the current project first without sorting the entire list for the menu preview.
        foreach (bool local in new[] { true, false }) {
            for (int i = db.tasks.Count - 1; i >= 0; i--) {
                var t = db.tasks[i];
                if ((t.p == pid) == local && t.id != current && allowed(t)) yield return PreviousChoice(t);
            }
        }
    }

    MenuItem PreviousMenu(Window owner, Todo task, bool graph = false)
    {
        var menu = MenuEntry("连接上一步", submenu: true, glyph: graph ? "back" : null);
        var branch = EdBranch(task);
        var choices = PreviousChoices(task.prev, task.p, t => CanConnect(task, t, branch));
        FillPicker(owner, menu, "连接上一步", choices, task.prev, id => ConnectPrevious(owner, task, id));
        if (task.prev != "") AddMenu(menu, "解除关联", () => ConnectPrevious(owner, task, ""), false, second);
        if (menu.Items.Count == 0) {
            string message = task.done != "" ? "暂无可选的已完成任务" :
                DailyTasks.Active(task) ? "暂无同日且周期一致的任务" : "暂无可选任务";
            var empty = MenuEntry(message, fg: quiet);
            empty.IsEnabled = false;
            menu.Items.Add(empty);
        }
        return menu;
    }

    void ConnectPrevious(Window owner, Todo task, string id)
    {
        if (task.prev == id || !db.tasks.Contains(task)) return;
        Todo parent = null;
        var branch = id == "" ? null : EdBranch(task);
        if (id != "" && (!index.TryGetValue(id, out parent) || !CanConnect(task, parent, branch))) return;
        bool moving = parent != null && task.p != parent.p;
        if (moving && !ConfirmProjectMove(owner, task, ProjectName(parent.p), branch.Count - 1)) return;
        if(moving||id=="")task.also.Clear();
        else task.also.Remove(id);
        task.prev = id;
        if (moving) SetBranchProject(task, branch, parent.p);
        SaveRefresh(task.id);
        if (work == null) Flash(moving ? "已加入「" + EdShort(ProjectName(task.p), 18) + "」" :
            parent == null ? "已解除关联" : "上一步 · " + EdShort(parent.name, 16));
    }

    bool ConfirmProjectMove(Window owner, Todo task, string destination, int following)
    {
        if (task.prev == "" && following == 0) return true;
        string message = "将「" + EdShort(task.name, 40) + "」移到「" + EdShort(destination, 40) + "」。";
        if (task.prev != "") message += "\n将解除与上一步「" + EdShort(index[task.prev].name, 40) + "」的关联。";
        if (following > 0) message += "\n" + following + " 个后续步骤也会一起移动。";
        if(task.also.Count!=0||following>0)message+="\n与原项目中其他任务的跨项目关联也会解除。";
        return Ask(owner, "移动任务", message);
    }

    void SetBranchProject(Todo task, HashSet<string> branch, string pid)
    {
        DetachExternal(task,branch);
        foreach (var id in branch) index[id].p = pid;
        PlaceWithProject(task, branch);
    }

    bool MoveTaskToProject(Window owner, Todo task, string pid, string destination)
    {
        if (task.p == pid || !db.tasks.Contains(task)) return false;
        var branch = EdBranch(task);
        if (!ConfirmProjectMove(owner, task, destination, branch.Count - 1)) return false;
        task.prev = "";task.also.Clear();
        SetBranchProject(task, branch, pid);
        if (work == null) Flash("已加入「" + EdShort(destination, 18) + "」");
        return true;
    }

    void EdTask(Window owner, Todo task, bool create, bool following, Todo peer=null)
    {
        var w = Sheet(owner, create ? (peer!=null ? "添加同级任务" : following ? "添加下一步" : "添加任务") : "任务详情", 446, create ? 468 : 647);
        if(owner==this||owner==work)Near(w,AtPointer());
        bool every=DailyTasks.Active(task),wasPinned=!create&&PinnedDaily(task);
        string cycle=task.cycle;
        int everyDays=task.every;
        string pid = task.p, previous = task.prev, originalPrevious = task.prev;
        bool star = task.star, changed = false, next = false;
        var name = Input(task.name, "任务名称", Math.Max(180, task.name.Length));
        var planned = Input(task.plan, "计划日期", 10);
        var deadline = Input(task.due, "截止日期", 10);
        var planTime = Input(task.planTime, "计划时间", 5);
        var dueTime = Input(task.dueTime, "截止时间", 5);
        deadline.TextChanged += (s,e) => { if (deadline.Text == "") dueTime.Clear(); };
        var projectLabel = Txt("", 13);
        var prevLabel = Txt("", 13);
        var warning = Para("", 12, alert);
        warning.Visibility = Visibility.Collapsed;
        Action<string> warn = msg => { warning.Text = msg; warning.Visibility = Visibility.Visible; };
        HashSet<string> descendants = null;
        Func<HashSet<string>> branch = () => descendants ?? (descendants = EdBranch(task));
        Action reflect=null;
        Action updatePrevious = () => {
            Todo p;
            if (index.TryGetValue(previous, out p)) pid = p.p;
            projectLabel.Text = ProjectName(pid);
            projectLabel.ToolTip = projectLabel.Text;
            int additional=previous==""||pid!=task.p?0:task.also.Count(id=>id!=previous);
            prevLabel.Text = p == null ? "未连接" : (additional>0?"共 "+(additional+1)+" 项 · ":"")+p.name;
            prevLabel.ToolTip = p==null?null:p.name+(additional==0?"":"\n"+String.Join("\n",task.also.Where(id=>id!=previous).Select(id=>index[id].name)));
            if(p!=null&&reflect!=null&&DailyTasks.Active(p)){
                every=true;cycle=p.cycle;everyDays=p.every;planned.Text=p.plan;reflect();
            }
        };
        updatePrevious();

        Button section = null, before = null, flag = null;
        section = EdSelector(projectLabel, () => {
            var choices = db.projects.Where(p=>!p.archived||p.id==pid).Select(p => new KeyValuePair<string, string>(p.id, p.name));
            EdPick(w, section, "选择项目", choices, pid, id => {
                if (id == pid) return;
                pid = id;
                previous = pid == task.p ? task.prev : "";
                updatePrevious();
            });
        });
        before = EdSelector(prevLabel, () => {
            var excluded = branch();
            var none = new KeyValuePair<string, string>("", previous == "" ? "未连接" : "解除关联");
            var choices = new[] { none }.Concat(PreviousChoices(previous, pid, t => ValidPrevious(task, t, excluded)));
            EdPick(w, before, "选择上一步", choices, previous, id => { previous = id; updatePrevious(); });
        });
        flag = IconBtn("flag", "标记为重要", () => {
            star = !star;
            flag.Content = Glyph("flag", 18, star ? sky : quiet);
            flag.ToolTip = star ? "取消重要标记" : "标记为重要";
        }, star ? sky : quiet, 18, 34);
        flag.ToolTip = star ? "取消重要标记" : "标记为重要";
        flag.Margin = new Thickness(6, 0, 0, 0);
        name.FontWeight = FontWeights.Normal;
        var controls = Col(
            Line(null, flag, Field(name, "任务名称", 40)),
            EdPair(EdField("项目", section), EdField("上一步", before)),
            EdPair(EdField("计划日期", EdDate(planned, false, false)), EdField("截止日期", EdDate(deadline, true, false))),
            EdPair(EdField("计划时间", Field(planTime,"可选，如 09:30")), EdField("截止时间", Field(dueTime,"可选，如 18:00"))));
        int reminder=task.remindMinutes;
        var reminderRow=Line(Row(Glyph("bell",16,second),Space(7),Txt("截止提醒")),
            ReminderPicker(w,reminder,value=>reminder=value,true));
        reminderRow.Margin=Top(10);
        Action showReminder=()=>reminderRow.Visibility=dueTime.Text.Trim()==""?Visibility.Collapsed:Visibility.Visible;
        dueTime.TextChanged+=(s,e)=>showReminder();
        showReminder();controls.Children.Add(reminderRow);
        var repeatSlot=new Border();
        reflect=()=>{
            var toggle=Switch("每日任务",every,()=>{every=!every;reflect();},false);
            var label=every?DailyTasks.Label(cycle,everyDays):"不重复";
            Button picker=null;
            picker=Cmd(label,()=>{
                var m=MenuShell();
                Action<string,int> set=(rule,n)=>{cycle=rule;everyDays=n;every=true;reflect();};
                foreach(var kind in new[]{"daily","weekdays","weekly","monthly"}){
                    var rule=kind;
                    AddMenu(m,DailyTasks.Label(rule,1),()=>set(rule,1),every&&cycle==rule);
                }
                AddMenu(m,"自定义间隔…",()=>RepeatInterval(w,everyDays,n=>set("interval",n)),every&&cycle=="interval");
                AddMenu(m,"不重复",()=>{every=false;reflect();},!every);
                Pop(m,picker);
            },"down",sky,selected,13,30,10);
            repeatSlot.Child=Line(Row(Glyph("repeat",16,every?sky:second),Space(7),Txt("重复"),Space(10),picker),toggle);
        };
        reflect();repeatSlot.Margin=Top(10);controls.Children.Add(repeatSlot);
        var panel = new DockPanel { Margin = new Thickness(20, 16, 20, 18) };
        Action save = () => {
            if (name.Text.Trim().Length == 0) { warn("请填写任务名称。"); name.Focus(); return; }
            string start, end, at, by;
            if (!EdParse(planned, false, out start) || !EdParse(deadline, true, out end)) {
                warn("日期无效，请按年-月-日填写。");
                return;
            }
            if (!EdClock(planTime, out at) || !EdClock(dueTime, out by)) {
                warn("请填写有效的 24 小时时间，如 09:30。"); return;
            }
            if (by != "" && end == "") {
                warn("设置截止时间时，请同时填写截止日期。"); deadline.Focus(); return;
            }
            if (previous != "") {
                Todo b;
                if (!index.TryGetValue(previous, out b) || b.p != pid || !ValidPrevious(task, b, branch())) {
                    warn("请重新选择有效的上一步。");
                    return;
                }
            }
            string now=Key(DateTime.Today);
            string dailyStart=String.CompareOrdinal(start,now)<0?now:start;
            bool parentDaily=previous!="" && DailyTasks.Active(index[previous]);
            bool linked=!create&&(task.prev!=""||branch().Count>1);
            bool dailyChange=every!=DailyTasks.Active(task)||(every&&(task.cycle!=cycle||task.every!=everyDays));
            bool changeChain=linked&&dailyChange&&previous==task.prev;
            if(previous!=""&&!changeChain&&parentDaily!=every){
                warn("请把前后步骤设为相同的重复方式，或先解除关联。");return;
            }
            if(parentDaily&&every&&!changeChain&&(index[previous].plan!=dailyStart||cycle!=index[previous].cycle||everyDays!=index[previous].every)){
                warn("请与上一步使用相同的计划日期和重复周期。");return;
            }
            if(linked&&!changeChain&&dailyChange&&branch().Count>1){
                warn("请先保存上一步的修改，再调整重复周期。");return;
            }
            if(linked&&every&&!dailyChange&&branch().Count>1&&task.plan!=dailyStart){
                warn("请保留这组重复步骤的共同计划日期。");return;
            }
            if(parentDaily&&previous!=originalPrevious&&pid==task.p&&
               task.also.Any(id=>id!=previous&&!DailyTasks.SameRule(index[id],index[previous]))){
                warn("其他上一步的周期不同，请先移除不匹配的关联。");return;
            }
            bool moving = !create && task.p != pid;
            if (moving && !ConfirmProjectMove(w, task, ProjectName(pid), branch().Count - 1)) return;
            if(changeChain&&!ChangeDaily(w,task,every,start,cycle,everyDays))return;
            if(!create&&!every&&!dailyChange&&task.plan!=start)ShiftFollowing(w,task,start,branch());
            if(every){
                if(!changeChain){
                    if(parentDaily&&(create||previous!=originalPrevious)) DailyTasks.Follow(task,index[previous],now);
                    else if(!DailyTasks.Active(task)||task.plan!=dailyStart||dailyChange)
                        DailyTasks.Enable(task,dailyStart,now,cycle,everyDays);
                }
                start=task.plan;
            }else if(DailyTasks.Active(task))DailyTasks.Disable(task,now);
            task.name = name.Text.Trim();
            task.plan = start;
            if(task.due!=end || task.dueTime!=by || task.remindMinutes!=reminder){task.reminded=false;task.snooze="";}
            task.remindMinutes=by==""?Todo.UseDefault:reminder;
            task.due = end;
            task.planTime = at;
            task.dueTime = by;
            task.star = star;
            if(previous==""||pid!=task.p)task.also.Clear();else task.also.Remove(previous);
            task.prev = previous;
            if (create) {
                task.MarkCreated(DateTime.Now);
                task.p = pid;
                if(peer!=null && db.tasks.Contains(peer) && peer.prev==previous && peer.p==pid &&
                   SameDayGroup(peer,task))
                    db.tasks.Insert(EndOfBranch(db.tasks.IndexOf(peer)),task);
                else {
                    db.tasks.Add(task);
                    PlaceWithProject(task);
                }
            } else if (moving) SetBranchProject(task, descendants, pid);
            changed = true;
            w.Close();
        };
        var saveButton = Primary(create ? "添加" : "保存", save);
        saveButton.IsDefault = true;
        var buttons = Row();
        if (!create) {
            string completion = task.done != "" ? task.done : task.dailyDone.LastOrDefault();
            string last = completion == null ? "尚未完成" : Todo.Stamp(completion, task.CompletedTime(completion));
            var times = EdPair(Col(Txt("创建时间",12,quiet),SpaceV(4),Txt(Todo.Stamp(task.created,task.createdTime),13)),
                Col(Txt(task.done=="" && completion!=null ? "上次完成时间" : "完成时间",12,quiet),SpaceV(4),Txt(last,13)));
            times.Margin = Top(12);
            controls.Children.Add(times);
            var divider = Hairline();
            divider.Margin = new Thickness(0, 14, 0, 9);
            controls.Children.Add(divider);
            var history = new StackPanel();
            int limit = 5;
            Action redraw = null;
            redraw = () => {
                history.Children.Clear();
                if (task.logs.Count == 0) {
                    var empty = Para("把每天的进展记在这里，复盘时会按日期汇总。", 13, quiet);
                    empty.Margin = Top(8);
                    history.Children.Add(empty);
                }
                foreach (var item in task.logs.AsEnumerable().Reverse().OrderByDescending(l => l.date).Take(limit)) {
                    var log = item;
                    var preview = Txt(EdShort(log.text, 120), BodySize, ink);
                    var date = Txt(log.date, 11, quiet);
                    date.Margin = new Thickness(0, 0, 0, 4);
                    var entry = Hit(Line(null, Glyph("pen", 15, quiet), Col(date, preview)), () => {
                        if (EdNote(w, task, log, DateTime.Today)) redraw();
                    }, "查看或编辑进展", 55, soft);
                    entry.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    entry.Padding = T(10);
                    entry.Margin = Top(6);
                    history.Children.Add(entry);
                }
                if (limit < task.logs.Count) history.Children.Add(Cmd("显示更多", () => { limit += 10; redraw(); }, "down", sky));
            };
            controls.Children.Add(Line(Txt("进展记录", 14, ink, true), Cmd("记录进展", () => {
                if (EdNote(w, task, null, DateTime.Today)) redraw();
            }, "plus", sky)));
            controls.Children.Add(history);
            redraw();
            buttons.Children.Add(Cmd("添加下一步", () => { next = true; save(); if (!changed) next = false; }, "arrow", sky));
            buttons.Children.Add(Space(6));
        }
        buttons.Children.Add(saveButton);
        var left = create ? Cmd("取消", () => w.Close()) : Cmd("删除", () => {
            if (!ConfirmDeleteTask(w, task)) return;
            changed = true;
            w.Close();
        }, "trash", alert);
        var bottom = Line(left, buttons);
        bottom.Margin = Top(12);
        DockAt(panel, Col(warning, bottom), Dock.Bottom);
        panel.Children.Add(Scroll(controls));
        w.Content = panel;
        w.Loaded += (s, e) => { if (create) name.Focus(); };
        Dialogue(w);
        if (changed) {
            SaveRefresh(db.tasks.Contains(task) ? task.id : null);
            if(!wasPinned&&PinnedDaily(task)&&owner==this&&!folded)scroll.ScrollToTop();
            if (next) AddNext(owner, task);
        }
    }

    void Daily(Window owner, DateTime date)
    {
        EdNote(owner, null, null, date);
    }

    bool EdNote(Window owner, Todo task, LogItem log, DateTime date)
    {
        bool daily = task == null;
        string key = Key(date), original = "";
        if (daily) db.notes.TryGetValue(key, out original);
        else if (log != null) original = log.text;
        var w = Sheet(owner, daily ? "每日随记" : log == null ? "记录进展" : "编辑进展", 422, daily ? 332 : 400);
        var panel = new DockPanel { Margin = new Thickness(18, 15, 18, 16) };
        var title = Txt(daily ? date.ToString("yyyy年M月d日  dddd", CultureInfo.GetCultureInfo("zh-CN")) : task.name, 14, ink, true);
        var day = Input(log == null ? key : log.date, "记录日期", 10);
        var head = Col(title);
        if (!daily) head.Children.Add(EdField("记录日期", EdDate(day, false, true)));
        head.Margin = new Thickness(0, 0, 0, 12);
        DockAt(panel, head, Dock.Top);
        var note = Input(original ?? "", "记录内容", Math.Max(12000, (original ?? "").Length), true);
        bool changed = false;
        var warning = Para("", 12, alert);
        warning.Visibility = Visibility.Collapsed;
        Action save = () => {
            string value = note.Text.Trim();
            if (daily) {
                if (value.Length == 0) {
                    if (String.IsNullOrWhiteSpace(original)) { w.Close(); return; }
                    if (!Ask(w, "清除随记", "确定清除这一天的随记？")) return;
                    db.notes.Remove(key);
                } else db.notes[key] = value;
            } else {
                string chosen;
                if (!EdParse(day, false, out chosen) || String.CompareOrdinal(chosen, Key(DateTime.Today)) > 0) {
                    warning.Text = "填写有效的记录日期，不能晚于今天。";
                    warning.Visibility = Visibility.Visible;
                    return;
                }
                if (value.Length == 0) {
                    warning.Text = "请写下本次进展。";
                    warning.Visibility = Visibility.Visible;
                    note.Focus();
                    return;
                }
                if (log == null) task.logs.Add(new LogItem { text = value, date = chosen });
                else { log.text = value; log.date = chosen; }
            }
            changed = true;
            w.Close();
        };
        var cancel = log == null ? Cmd("取消", () => w.Close()) : Cmd("删除", () => {
            if (!Ask(w, "删除进展", "确定删除这条进展记录？")) return;
            task.logs.Remove(log);
            changed = true;
            w.Close();
        }, "trash", alert);
        var footer = Line(cancel, Row(Txt("Ctrl + Enter", 11, quiet), Space(10), Primary("保存", save)));
        footer.Margin = Top(12);
        DockAt(panel, Col(warning, footer), Dock.Bottom);
        var field = Field(note, daily ? "今天发生了什么？" : "记录今天的进展和下一步安排");
        field.Height = Double.NaN;
        panel.Children.Add(field);
        w.Content = panel;
        w.Loaded += (s, e) => { note.Focus(); note.CaretIndex = note.Text.Length; };
        w.PreviewKeyDown += (s, e) => {
            if (e.Key == System.Windows.Input.Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) {
                e.Handled = true;
                save();
            }
        };
        Dialogue(w);
        if (changed) SaveRefresh();
        return changed;
    }
}
