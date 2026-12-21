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
        var next = db.tasks.Where(t => t.prev == task.id).ToList();
        string question = "确定删除「" + EdShort(task.name, 64) + "」吗？";
        if (task.logs.Count > 0) question += "\n同时删除 " + task.logs.Count + " 条进展记录。";
        if (task.dailyDone.Count > 0) question += "\n已保存的每日打卡记录也会被删除。";
        if (next.Count > 0)
            question += task.prev == "" ? "\n后续步骤会保留，解除对该任务的依赖。" : "\n后续步骤会保留，并接到原来的前一步。";
        if (!Ask(owner, "删除任务", question, origin)) return false;
        foreach (var child in next) child.prev = task.prev;
        db.tasks.Remove(task);
        return true;
    }

    void Edit(Window owner, Todo task)
    {
        if (task != null) EdTask(owner, task, false, false);
    }

    void NewTask(Window owner, DateTime date)
    {
        string pid = db.projects.Any(p => p.id == project) ? project : "";
        EdTask(owner, new Todo { plan = Key(date), p = pid }, true, false);
    }

    void AddPeer(Window owner, Todo source)
    {
        if (source == null) return;
        string plan = String.CompareOrdinal(source.plan,today)<0 ? today : source.plan;
        var task = new Todo { p=source.p, plan=plan, prev=source.prev };
        if(source.prev!="" && DailyTasks.Active(index[source.prev]))DailyTasks.Enable(task,plan,today);
        EdTask(owner,task,true,false,source);
    }

    void AddNext(Window owner, Todo prev)
    {
        if (prev == null) return;
        string start = Key(DateTime.Today);
        if (String.CompareOrdinal(start, prev.plan) < 0) start = prev.plan;
        var task=new Todo { p = prev.p, prev = prev.id, plan = start };
        if(DailyTasks.Active(prev))DailyTasks.Enable(task,start,Key(DateTime.Today));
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

    // Lazy menu creation and a bounded result list keep a long task history
    // from creating thousands of MenuItems for one click.
    void EdPick(Window owner, FrameworkElement anchor, string caption,
                List<KeyValuePair<string, string>> choices, string current, Action<string> select)
    {
        var menu = MenuShell();
        foreach (var pair in choices.Take(10)) {
            var choice = pair;
            AddMenu(menu, EdShort(choice.Value, 60), () => select(choice.Key), current == choice.Key);
        }
        if (choices.Count > 10) {
            AddMenu(menu, "搜索全部…", () => {
                var w = Sheet(owner, caption, 396, 438);
                var input = Input("", "输入关键词");
                var panel = new DockPanel { Margin = new Thickness(15) };
                DockAt(panel, Field(input, "输入关键词"), Dock.Top);
                var items = new StackPanel { Margin = Top(8) };
                var scroll = Scroll(items);
                panel.Children.Add(scroll);
                int offset = 0;
                Action refresh = null;
                refresh = () => {
                    var q = input.Text.Trim();
                    var matches = choices.Where(c => c.Value.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).Skip(offset).Take(31).ToList();
                    items.Children.Clear();
                    if (offset != 0) items.Children.Add(Cmd("上一页", () => { offset -= 30; refresh(); }, "left", sky));
                    foreach (var entry in matches.Take(30)) {
                        var v = entry;
                        var b = Hit(Txt(EdShort(v.Value, 90), 13, v.Key == current ? sky : ink),
                                    () => { select(v.Key); w.Close(); }, EdShort(v.Value, 150), 34);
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
            }, false, sky);
        }
        Pop(menu, anchor);
    }

    static HashSet<string> EdBranch(Todo task, IEnumerable<Todo> tasks)
    {
        var children = tasks.ToLookup(t => t.prev);
        var ids = new HashSet<string> { task.id };
        var queue = new Queue<string>();
        queue.Enqueue(task.id);
        while (queue.Count != 0) {
            foreach (var t in children[queue.Dequeue()]) if (ids.Add(t.id)) queue.Enqueue(t.id);
        }
        return ids;
    }

    bool ConfirmProjectMove(Window owner, Todo task, string destination, int following)
    {
        if (task.prev == "" && following == 0) return true;
        string message = "将「" + EdShort(task.name, 40) + "」移到「" + EdShort(destination, 40) + "」。";
        if (task.prev != "") message += "\n将解除与前一步「" + EdShort(index[task.prev].name, 40) + "」的关联。";
        if (following > 0) message += "\n" + following + " 个后续步骤也会一起移动。";
        return Ask(owner, "移动任务", message);
    }

    void SetBranchProject(HashSet<string> branch, string pid)
    {
        foreach (var id in branch) index[id].p = pid;
    }

    bool MoveTaskToProject(Window owner, Todo task, string pid, string destination)
    {
        if (task.p == pid || !db.tasks.Contains(task)) return false;
        var branch = EdBranch(task, db.tasks);
        if (!ConfirmProjectMove(owner, task, destination, branch.Count - 1)) return false;
        task.prev = "";
        SetBranchProject(branch, pid);
        if (work == null) Flash(pid == "" ? "已移至未分组" : "已加入「" + EdShort(destination, 18) + "」");
        return true;
    }

    void EdTask(Window owner, Todo task, bool create, bool following, Todo peer=null)
    {
        var w = Sheet(owner, create ? (peer!=null ? "添加同级任务" : following ? "添加下一步" : "添加任务") : "任务详情", 446, create ? 348 : 529);
        if(owner==this||owner==work)Near(w,AtPointer());
        bool every=DailyTasks.Active(task),wasPinned=!create&&PinnedDaily(task);
        string pid = task.p, previous = task.prev;
        bool star = task.star, changed = false, next = false;
        var name = Input(task.name, "任务名称", Math.Max(180, task.name.Length));
        var planned = Input(task.plan, "计划日期", 10);
        var deadline = Input(task.due, "截止日期", 10);
        var projectLabel = Txt(ProjectName(pid), 13);
        var prevLabel = Txt("无前一步", 13);
        var warning = Para("", 12, alert);
        warning.Visibility = Visibility.Collapsed;
        Action<string> warn = msg => { warning.Text = msg; warning.Visibility = Visibility.Visible; };
        HashSet<string> descendants = null;
        Func<HashSet<string>> branch = () => descendants ?? (descendants = EdBranch(task, db.tasks));
        Action updatePrevious = () => {
            var p = previous == "" ? null : db.tasks.FirstOrDefault(t => t.id == previous);
            prevLabel.Text = p == null ? "无前一步" : p.name;
            prevLabel.ToolTip = p == null ? null : p.name;
        };
        updatePrevious();

        Button section = null, before = null, flag = null;
        section = EdSelector(projectLabel, () => {
            var choices = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("", "未分组") };
            choices.AddRange(db.projects.Select(p => new KeyValuePair<string, string>(p.id, p.name)));
            EdPick(w, section, "选择项目", choices, pid, id => {
                if (id == pid) return;
                pid = id;
                projectLabel.Text = ProjectName(pid);
                previous = pid == task.p ? task.prev : "";
                updatePrevious();
            });
        });
        before = EdSelector(prevLabel, () => {
            var choices = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("", "无前一步") };
            var excluded = branch();
            for (int i = db.tasks.Count - 1; i >= 0; i--) {
                var t = db.tasks[i];
                if (t.p != pid || excluded.Contains(t.id) || (task.done != "" && t.done == "")) continue;
                choices.Add(new KeyValuePair<string, string>(t.id, t.name));
            }
            EdPick(w, before, "选择前一步", choices, previous, id => { previous = id; updatePrevious(); });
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
            EdPair(EdField("项目", section), EdField("前一步", before)),
            EdPair(EdField("计划日期", EdDate(planned, false, false)), EdField("截止日期", EdDate(deadline, true, false))));
        var repeatSlot=new Border();
        Action reflect=null;
        reflect=()=>{
            var toggle=Switch("每日任务",every,()=>{every=!every;reflect();},false);
            repeatSlot.Child=Line(Row(Glyph("repeat",16,every?sky:second),Space(7),Txt("每日任务",13),Space(8),Txt("每天自动重置",12,quiet)),toggle);
        };
        reflect();repeatSlot.Margin=Top(10);controls.Children.Add(repeatSlot);
        var panel = new DockPanel { Margin = new Thickness(20, 16, 20, 18) };
        Action save = () => {
            if (name.Text.Trim().Length == 0) { warn("请填写任务名称。"); name.Focus(); return; }
            string start, end;
            if (!EdParse(planned, false, out start) || !EdParse(deadline, true, out end)) {
                warn("日期无效，请按年-月-日填写。");
                return;
            }
            if (previous != "") {
                var b = db.tasks.FirstOrDefault(t => t.id == previous);
                if (b == null || b.p != pid || branch().Contains(previous) || (task.done != "" && b.done == "")) {
                    warn("请选择同项目中有效的前一步。");
                    return;
                }
            }
            string now=Key(DateTime.Today);
            string dailyStart=String.CompareOrdinal(start,now)<0?now:start;
            bool parentDaily=previous!="" && DailyTasks.Active(index[previous]);
            bool linked=!create&&(task.prev!=""||branch().Count>1);
            bool dailyChange=every!=DailyTasks.Active(task);
            bool changeChain=linked&&dailyChange&&previous==task.prev;
            if(previous!=""&&!changeChain&&parentDaily!=every){
                warn("请把前后步骤设为相同的重复方式，或先解除关联。");return;
            }
            if(parentDaily&&every&&index[previous].plan!=dailyStart){
                warn("请与前一步使用相同的计划日期。");return;
            }
            if(linked&&!changeChain&&dailyChange&&branch().Count>1){
                warn("请先保存前一步的修改，再调整每日重复。");return;
            }
            if(linked&&every&&!dailyChange&&branch().Count>1&&task.plan!=dailyStart){
                warn("请保留这组每日步骤的共同计划日期。");return;
            }
            bool moving = !create && task.p != pid;
            if (moving && !ConfirmProjectMove(w, task, ProjectName(pid), branch().Count - 1)) return;
            if(changeChain&&!ChangeDaily(w,task,every,start))return;
            if (moving) SetBranchProject(descendants, pid);
            if(every){
                if(!DailyTasks.Active(task)||task.plan!=dailyStart)
                    DailyTasks.Enable(task,dailyStart,now);
                start=task.plan;
            }else if(DailyTasks.Active(task))DailyTasks.Disable(task,now);
            task.name = name.Text.Trim();
            task.plan = start;
            task.due = end;
            task.star = star;
            task.p = pid;
            task.prev = previous;
            if (create) {
                if(peer!=null && db.tasks.Contains(peer) && peer.prev==previous && peer.p==pid)
                    db.tasks.Insert(EndOfBranch(db.tasks.IndexOf(peer)),task);
                else db.tasks.Add(task);
            }
            changed = true;
            w.Close();
        };
        var saveButton = Primary(create ? "添加" : "保存", save);
        saveButton.IsDefault = true;
        var buttons = Row();
        if (!create) {
            var divider = Hairline();
            divider.Margin = new Thickness(0, 18, 0, 9);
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
            if(create && work!=null && page=="导图")focusNode=task.id;
            try{SaveRefresh();}finally{focusNode=null;}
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
