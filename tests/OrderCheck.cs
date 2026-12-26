#if CHECK
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

public partial class Home : Window
{
    void TestProjectPlacement()
    {
        var original = db;
        string savedProject = project;
        try
        {
            db = new Db();
            var p = new Project { name = "研究计划" };
            var q = new Project { name = "组会" };
            db.projects.AddRange(new[] { p, q });
            db.defaultProject = p.id;
            project = q.id;
            var date = DateTime.Today;
            string tomorrow = Key(date.AddDays(1)), yesterday = Key(date.AddDays(-1));
            var first = new Todo { name = "整理数据", p = p.id, done = today };
            var child = new Todo { name = "核对数据", p = p.id, prev = first.id };
            var other = new Todo { name = "准备议程", p = q.id };
            var future = new Todo { name = "查看反馈", p = p.id, plan = tomorrow };
            var daily = new Todo { name = "每日记录", p = p.id };
            DailyTasks.Enable(daily, today, today);
            var carry = new Todo { name = "查阅文献", p = p.id, plan = yesterday };
            db.tasks.AddRange(new[] { first, child, other, future, daily, carry });
            SaveRefresh();

            Func<DateTime, string, Todo> add = (when, title) => {
                var submit = Dispatcher.InvokeAsync(() => {
                    var dialog = OwnedWindows.Cast<Window>().Single(w => w.IsVisible);
                    try {
                        var panel = (FrameworkElement)dialog.Content;
                        DeleteCheckNodes<TextBox>(panel).Single(t => AutomationProperties.GetName(t) == "任务名称").Text = title;
                        var button = DeleteCheckNodes<Button>(panel).Single(b => AutomationProperties.GetName(b) == "添加");
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
                    } finally { if (dialog.IsVisible) dialog.Close(); }
                }, DispatcherPriority.Background);
                NewTask(this, when);
                submit.Task.GetAwaiter().GetResult();
                return db.tasks.Single(t => t.name == title);
            };
            var added = add(date, "编写报告");
            var later = add(date.AddDays(1), "更新报告");
            Test(db.tasks.SequenceEqual(new[] { first, child, added, other, future, later, daily, carry }) &&
                 added.prev == "" && added.p == p.id && Depth(added) == 0,
                 "project additions follow the last branch on the chosen day without creating dependencies");
            Test(items.Children.OfType<FrameworkElement>().Select(el => el.Tag).OfType<Todo>()
                .SequenceEqual(new[] { daily, first, child, added, other }),
                "today's widget keeps the project together below pinned tasks");

            Write(); quick.Text = "发送报告"; Submit();
            var quickTask = db.tasks.Single(t=>t.name=="发送报告");
            Test(quickTask.p == p.id && quickTask.createdTime.Length == 8, "quick entry uses default project and timestamps");
            store.Flush();
            Test(store.Load().tasks.Select(t => t.id).SequenceEqual(
                new[] { first.id, child.id, added.id, quickTask.id, other.id, future.id, later.id, daily.id, carry.id }),
                "joining a project from the end of the list persists the new order");
            ReorderEntry(quickTask, other, true);
            SaveRefresh();
            Test(db.tasks.IndexOf(quickTask) == db.tasks.IndexOf(other) + 1,
                "refresh preserves manual reordering across projects");

            var firstOnDate = add(date.AddDays(2), "归档报告");
            Test(db.tasks.Last() == firstOnDate, "first project task on a new day keeps the default position");
            var otherDaily = new Todo { name = "收集议题", p = q.id };
            DailyTasks.Enable(otherDaily, today, today);
            db.tasks.Add(otherDaily);
            SaveRefresh();
            StartDailyDraft(); quick.Text = "记录进度"; Submit();
            var repeat = db.tasks.Single(t=>t.name=="记录进度");
            Test(repeat.p == p.id && DailyTasks.Active(repeat), "daily entry also uses the default project");
            Test(items.Children.OfType<FrameworkElement>().Select(el => el.Tag).OfType<Todo>()
                .Take(3).SequenceEqual(new[] { daily, repeat, otherDaily }),
                "daily additions join the right project within the pinned group");

            db = new Db { defaultProject = p.id };
            db.projects.AddRange(new[] { p, q });
            db.tasks.Add(other);
            SaveRefresh();
            var chooseParent = Dispatcher.InvokeAsync(() => {
                var dialog = OwnedWindows.Cast<Window>().Single(w => w.IsVisible);
                try {
                    var panel = (FrameworkElement)dialog.Content;
                    DeleteCheckNodes<TextBox>(panel).Single(t => AutomationProperties.GetName(t) == "任务名称").Text = "整理议程";
                    var buttons = DeleteCheckNodes<Button>(panel);
                    var before = buttons.Single(b => DeleteCheckNodes<TextBlock>(b).Any(t => t.Text == "未连接"));
                    before.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, before));
                    var choice = before.ContextMenu.Items.OfType<MenuItem>().Single(i => AutomationProperties.GetName(i).StartsWith(other.name));
                    choice.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, choice));
                    Dispatcher.Invoke(() => {}, DispatcherPriority.Background);
                    var labels = DeleteCheckNodes<TextBlock>(panel).Select(t => t.Text);
                    Test(labels.Contains(q.name) && labels.Contains(other.name) && !labels.Contains(p.name),
                         "choosing a predecessor updates the draft project before saving");
                    var save = buttons.Single(b => AutomationProperties.GetName(b) == "添加");
                    save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, save));
                } finally { if (dialog.IsVisible) dialog.Close(); }
            }, DispatcherPriority.Background);
            NewTask(this, date);
            chooseParent.Task.GetAwaiter().GetResult();
            store.Flush();
            var linked = store.Load().tasks.Single(t => t.name == "整理议程");
            Test(linked.p == q.id && linked.prev == other.id && db.defaultProject == p.id,
                 "new task saves in the predecessor's project without changing the default");
        }
        finally
        {
            project = savedProject;
            db = original;
            SaveRefresh();
            store.Flush();
        }
    }

    void TestTreeAndDaily()
    {
        var original = db;
        var date = DateTime.Today;
        string yesterday = Key(date.AddDays(-1)), tomorrow = Key(date.AddDays(1));
        try
        {
            Test(Path.GetFileName(App.Root).StartsWith("native-test-", StringComparison.Ordinal),
                "step tests use only the isolated CHECK profile");
            db = new Db();
            var report = new Todo { name = "准备周报", plan = today, done = today };
            var collect = new Todo { name = "整理本周数据", plan = today, prev = report.id };
            var chart = new Todo { name = "绘制图表", plan = today, prev = collect.id };
            var check = new Todo { name = "核对结论", plan = today, prev = report.id };
            var send = new Todo { name = "提交周报", plan = tomorrow, prev = chart.id };
            var read = new Todo { name = "阅读文献", plan = today };
            DailyTasks.Enable(read, yesterday, today);

            // Both children and a grandchild are deliberately interleaved with
            // other root rows; the subsequent day's item keeps its dependency.
            db.tasks.AddRange(new[] { chart, report, read, collect, send, check });
            Index();
            var ordered = new[] { report, collect, chart, check, read, send };
            Test(db.tasks.SequenceEqual(ordered), "same-day children grouped in stable preorder");
            Test(db.tasks.Select(Depth).SequenceEqual(new[] { 0, 1, 2, 1, 0, 0 }),
                "one level of indentation per same-day step");
            Test(SameParent(send) == "" && send.prev == chart.id && Waiting(send) &&
                AllSection(send) == 1, "next day step keeps dependency but starts a separate row");
            Test(AllSection(report) == 0 && AllSection(collect) == 0 && !Waiting(collect) &&
                Waiting(chart), "finished parent stays with its unfinished steps");
            Test(EndOfBranch(0) == 4 && EndOfBranch(1) == 3, "branch ends before sibling or different day");
            RepaintList();
            scroll.ScrollToTop();
            UpdateLayout();
            Test(items.Children.OfType<FrameworkElement>().Select(el => el.Tag).OfType<Todo>()
                .SequenceEqual(new[] { read, report, collect, chart, check }), "daily task pinned before today's steps");
            Capture(shell, "steps-dark");
            ReorderEntry(report, read, true);
            Test(db.tasks.SequenceEqual(ordered), "ordinary tasks cannot cross pinned tasks by drag");
            DailyTasks.Disable(read, today);
            Index();
            RepaintList();
            Test(items.Children.OfType<FrameworkElement>().Select(el => el.Tag).OfType<Todo>()
                .SequenceEqual(ordered.Take(5)), "stopped series returns to the ordinary list");

            var predecessors = db.tasks.ToDictionary(t => t.id, t => t.prev);
            ReorderEntry(report, read, true);
            Index();
            Test(db.tasks.SequenceEqual(new[] { read, report, collect, chart, check, send }),
                "moving a parent carries its child and grandchild together");
            ReorderEntry(collect, check, true);
            Index();
            Test(db.tasks.SequenceEqual(new[] { read, report, check, collect, chart, send }),
                "reorder siblings with their subtrees");
            ReorderEntry(chart, check, false);
            Index();
            Test(db.tasks.SequenceEqual(new[] { read, report, check, collect, chart, send }),
                "cross-level drag does not change ancestry");
            ReorderEntry(check, collect, true);
            Index();
            ReorderEntry(report, read, false);
            Index();
            Test(db.tasks.SequenceEqual(ordered) && db.tasks.All(t => t.prev == predecessors[t.id]),
                "reverse move preserves order and all dependencies");

            db = new Db();
            var projectEntry = new Project { name = "实验计划" };
            db.projects.Add(projectEntry);
            var carried = new Todo { name = "整理原始数据", plan = yesterday, p = projectEntry.id };
            var child = new Todo { name = "绘制曲线", prev = carried.id, p = projectEntry.id };
            var detail = new Todo { name = "标记峰值", prev = child.id, p = projectEntry.id };
            var separate = new Todo { name = "查阅文献", p = projectEntry.id };
            db.tasks.AddRange(new[] { child, separate, carried, detail });
            Index();RepaintList();
            Test(Depth(child)==0 && ToggleTask(carried,this) && Depth(child)==1 && Depth(detail)==2 &&
                 AllSection(carried)==0 && carried.plan==yesterday, "checking a carry joins today's steps immediately");
            var calendarRows=RvRows(this,RvRead(date,1,true),false)
                .Select(row=>DeleteCheckNodes<Button>(row).Single()).ToArray();
            Test(calendarRows.Select(b=>b.Padding.Left).SequenceEqual(new double[]{8,8,25,42}) &&
                 DeleteCheckNodes<TextBlock>(calendarRows[1]).Any(t=>t.Text==carried.name),
                 "calendar renders completed parent before its pending children");
            Test(ToggleTask(carried,this) && Depth(child)==0 && Depth(detail)==1,
                 "undoing a carry restores the separate groups");
            ToggleTask(carried,this);ToggleTask(child,this);ToggleTask(detail,this);
            store.Flush();db=store.Load();Index();RepaintList();UpdateLayout();
            var sameDay=items.Children.OfType<FrameworkElement>().Where(el=>el.Tag is Todo).ToArray();
            Test(sameDay.Select(row=>row.Margin.Left).SequenceEqual(new double[]{0,0,17,34}) &&
                 db.tasks.All(t=>t.id==separate.id||AllSection(t)==2),
                 "widget restores completed steps with different original dates and independent peers");
            Capture(shell,"completed-steps");
            var reviewRows=RvRows(this,RvRead(date,1,false),false)
                .Select(row=>DeleteCheckNodes<Button>(row).Single());
            Test(reviewRows.Select(b=>b.Padding.Left).SequenceEqual(new double[]{8,25,42}),
                 "same-day review keeps nested steps");
            Test(TaskLine(index[child.id],this,false).Margin.Left==21 &&
                 TaskLine(index[detail.id],this,false).Margin.Left==42, "full list indents completed steps");

            // A new step can join a daily sequence after the first occurrence.
            db = new Db();
            var start = new Todo { name = "收集数据" };
            var verify = new Todo { name = "核对结果", prev = start.id };
            var finish = new Todo { name = "整理记录", prev = verify.id };
            DailyTasks.Enable(start, yesterday, yesterday);
            DailyTasks.Toggle(start, yesterday);
            db.tasks.Add(start);
            DailyTasks.Roll(db, today);
            DailyTasks.Enable(verify, today, today);
            DailyTasks.Enable(finish, today, today);
            db.tasks.Insert(0, finish);
            db.tasks.Add(verify);
            Index();
            Test(Waiting(verify) && Waiting(finish) && !DailyTasks.Scheduled(verify, yesterday),
                "earlier parent completion does not release today's new steps");
            DailyTasks.Toggle(start, today);
            Test(!Waiting(verify) && Waiting(finish), "only direct next step released");
            DailyTasks.Toggle(verify, today);
            Test(!Waiting(finish), "last step released in order");
            DailyTasks.Toggle(finish, today);
            Index();
            Test(db.tasks.All(t => AllSection(t) == 2 && DailyTasks.Completed(t, today)),
                "completed sequence grouped as done");
            using (var isolated = new Store(App.FileAt("order-check")))
            {
                isolated.Save(db);
                isolated.Flush();
                db = isolated.Load();
                Test(DailyTasks.Roll(db, tomorrow) && !DailyTasks.Roll(db, tomorrow),
                    "daily sequence rolls exactly once after restart");
                Index();
                Test(db.tasks.Count == 3 && db.tasks.All(t => t.plan == tomorrow && t.done == "") &&
                    db.tasks.All(t => DailyTasks.Completed(t, today)), "new day resets all rows without losing history");
                Test(!Waiting(index[start.id]) && Waiting(index[verify.id]) && Waiting(index[finish.id]),
                    "next day relocks every dependent step");
                isolated.Save(db);
                isolated.Flush();
                db = isolated.Load();
                Index();
                Test(db.tasks.Select(t => t.id).SequenceEqual(new[] { start.id, verify.id, finish.id }) &&
                    db.tasks.Select(Depth).SequenceEqual(new[] { 0, 1, 2 }) &&
                    DailyTasks.Completed(index[start.id], yesterday) &&
                    index[verify.id].prev == start.id && index[finish.id].prev == verify.id &&
                    Waiting(index[finish.id]), "saved order, history and dependencies survive a second reload");
            }
        }
        finally
        {
            db = original;
            Index();
            RepaintList();
        }
    }
}
#endif
