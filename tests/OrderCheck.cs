#if CHECK
using System;
using System.IO;
using System.Linq;
using System.Windows;

public partial class Home : Window
{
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
