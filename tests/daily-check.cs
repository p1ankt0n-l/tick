// Standalone console tests. Build with native/Store.cs and native/DailyTasks.cs.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

static class DailyCheck
{
    const string A = "2028-02-28", B = "2028-02-29", C = "2028-03-01";
    const string D = "2028-03-02", E = "2028-03-03", F = "2028-03-04";
    const string Legacy = @"{""version"":1,""projects"":[],""tasks"":[{""id"":""task123"",""name"":""复核数据"",
        ""p"":"""",""prev"":"""",""plan"":""2028-02-28"",""created"":""2028-02-27"",""due"":"""",""done"":"""",
        ""star"":false,""logs"":[]}],""notes"":{}}";

    static void Assert(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
    }

    static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Invalid data accepted");
    }

    static void Main()
    {
        var db = Store.Decode(Legacy);
        var t = db.tasks[0];
        Assert(t.createdTime == "" && t.completionTimes.Count == 0, "Legacy dates do not invent times");
        Assert(db.EnsureDefaultProject() && db.projects.Single().name == "日常" &&
               db.defaultProject == t.p && !db.EnsureDefaultProject(), "Migrate old task once");
        var prior = Store.Decode(Legacy);
        prior.projects.Add(new Project { name = "其他" });
        prior.projects.Add(new Project { name = "日常" });
        prior.EnsureDefaultProject();
        Assert(prior.projects.Count == 2 && prior.tasks[0].p == prior.projects[1].id, "Reuse existing daily project");
        t.planTime = "00:00"; t.due = B; t.dueTime = "23:59";
        string scheduled = Store.Encode(db);
        var at = new DateTime(2028,2,29,23,59,0);
        Assert(!t.ReminderDue(at.AddMinutes(-15).AddSeconds(-1),15) &&
               t.ReminderDue(at.AddMinutes(-15),15) && t.ReminderDue(at.AddMinutes(-7),15),
               "Reminder window and late start");
        Assert(!t.ReminderDue(at.AddMinutes(-1),0) && t.ReminderDue(at,0) &&
               t.ReminderDue(at.AddSeconds(59),0) && !t.ReminderDue(at.AddMinutes(1),0), "Deadline minute");
        Assert(!t.ReminderDue(at,Todo.ReminderOff), "Global off");
        t.remindMinutes=1440;
        Assert(t.ReminderDue(at.AddDays(-1),Todo.ReminderOff) && !t.ReminderDue(at.AddDays(-2),15),
               "Per-task override across midnight");
        t.remindMinutes=Todo.ReminderOff;
        Assert(!t.ReminderDue(at,15), "Per-task off");
        t.remindMinutes=Todo.UseDefault;
        t.reminded=true;
        Assert(!Store.Decode(Store.Encode(db)).tasks.Single().ReminderDue(at,15), "No duplicate on restart");
        t.reminded=false;
        Reject(()=>Store.Decode(scheduled.Replace("\"remindMinutes\":-2", "\"remindMinutes\":-3")));
        Reject(() => Store.Decode(scheduled.Replace("23:59", "24:00")));
        Reject(() => Store.Decode(scheduled.Replace("00:00", "12:60")));
        Reject(() => Store.Decode(scheduled.Replace("\"defaultProject\":\"" + t.p + "\"", "\"defaultProject\":\"gone\"")));
        Assert(!DailyTasks.Active(t) && !DailyTasks.Roll(db, B) && t.plan == A, "Existing backlog preserved");
        Assert(DailyTasks.Scheduled(t, A) && !DailyTasks.Scheduled(t, B), "One-off plan");
        DailyTasks.Toggle(t, B, new DateTime(2028, 2, 29, 9, 1, 3));
        Assert(t.CompletedTime(B) == "09:01:03", "One-off clock");
        Assert(!t.ReminderDue(at,15), "Completed tasks stay silent");
        string timed = Store.Encode(db);
        Reject(() => Store.Decode(timed.Replace("09:01:03", "24:01:01")));
        Reject(() => Store.Decode(timed.Replace("\"" + B + "\":\"09:01:03\"", "\"" + C + "\":\"09:01:03\"")));
        Assert(DailyTasks.Completed(t, B) && t.dailyDone.Count == 0, "One-off completion");
        DailyTasks.Toggle(t, C);
        Assert(t.done == "" && !DailyTasks.Completed(t, B) && t.CompletedTime(B) == "", "Ordinary undo");

        DailyTasks.Enable(t, B, A);
        DailyTasks.Toggle(t, A);
        Assert(t.plan == B && t.done == "" && !DailyTasks.Scheduled(t, A), "Future recurrence");
        Assert(DailyTasks.Scheduled(t, B) && DailyTasks.Scheduled(t, F), "Open-ended schedule");
        DailyTasks.Roll(db, B);
        DailyTasks.Toggle(t, B);
        Assert(t.done == B && DailyTasks.Completed(t, B), "Leap day");
        Assert(!DailyTasks.Roll(db, B) && t.dailyDone.SequenceEqual(new[] { B }), "Idempotent refresh");
        DailyTasks.Toggle(t, B);
        Assert(t.done == "" && t.dailyDone.Count == 0 && !DailyTasks.Completed(t, B), "Undo");
        DailyTasks.Toggle(t, B, new DateTime(2028, 2, 29, 23, 59, 59));
        t.logs.Add(new LogItem { date = B, text = "结果已记录" });
        string key = t.id;
        var copy = db.Snapshot();
        Assert(DailyTasks.Roll(db, D) && !DailyTasks.Roll(db, D), "Skipped a day");
        Assert(t.done == "" && t.plan == D && db.tasks.Count == 1 && t.id == key, "Single instance without backlog");
        Assert(t.logs.Count == 1 && DailyTasks.Completed(t, B) && !DailyTasks.Completed(t, C), "History survived");
        DailyTasks.Toggle(t, D, new DateTime(2028, 3, 2, 0, 0, 0));
        Assert(copy.tasks[0].dailyDone.SequenceEqual(new[] { B }) && copy.tasks[0].CompletedTime(D) == "" &&
               t.CompletedTime(D) == "00:00:00" && t.CompletedTime(B) == "23:59:59", "Independent snapshot");
        DailyTasks.Roll(db, B);
        Assert(t.done == B, "Backwards clock");
        DailyTasks.Roll(db, D);
        DailyTasks.Disable(t, D);
        Assert(!DailyTasks.Active(t) && t.plan == D && t.done == D, "Deactivate");
        Assert(DailyTasks.Scheduled(t, C) && !DailyTasks.Scheduled(t, E), "Past planned dates retained");
        DailyTasks.Toggle(t, D);
        Assert(!DailyTasks.Completed(t, D) && DailyTasks.Completed(t, B) && t.CompletedTime(D) == "", "Undo on deactivation day");
        Assert(!DailyTasks.Roll(db, E) && t.plan == D, "Disabled does not refresh");
        DailyTasks.Toggle(t, E);
        DailyTasks.Enable(t, F, E);
        Assert(t.plan == F && t.done == "" && DailyTasks.Completed(t, E), "Convert completed one-off");
        Assert(!DailyTasks.Scheduled(t, E) && DailyTasks.Scheduled(t, F), "Re-enable without backfill");
        DailyTasks.Toggle(t, F);
        db = Store.Decode(Store.Encode(db));
        t = db.tasks[0];
        Assert(t.CompletedTime(B) == "23:59:59" && t.planTime == "00:00" && t.dueTime == "23:59" &&
               db.defaultProject == t.p, "Clocks and project survive JSON");
        Assert(t.dailyDone.SequenceEqual(new[] { B, E, F }) && DailyTasks.Scheduled(t, C), "Round-trip");
        Assert(DailyTasks.Roll(db, "2029-01-01") && t.plan == "2029-01-01" && t.done == "", "Year transition");
        Console.WriteLine("One-off, recurrence, undo, cross-day, gaps, history, re-enable and JSON passed.");

        string extra = Legacy.Replace("\"star\":false", "\"star\":false,\"dailyDone\":[\"" + C + "\",\"" + B + "\",\"" + C + "\"]");
        Assert(Store.Decode(extra).tasks[0].dailyDone.SequenceEqual(new[] { B, C }), "Import deduplication");
        Reject(() => Store.Decode(extra.Replace(B, "2027-02-29")));
        Reject(() => Store.Decode(extra.Replace("\"" + B + "\"", "null")));
        db.tasks.Add(new Todo { name = "不同重复模式", prev = t.id });
        Reject(() => Store.Encode(db));
        db.tasks.Last().prev = "";
        t.prev = db.tasks.Last().id;
        Reject(() => Store.Encode(db));
        t.prev = "";
        t.dailyUntil = A;
        Reject(() => Store.Encode(db));
        t.dailyUntil = "2029-01-02";
        Assert(DailyTasks.Scheduled(t, "2029-01-02") && !DailyTasks.Scheduled(t, "2029-01-03"), "Inclusive end");
        DailyTasks.Roll(db, "2029-01-03");
        Assert(!DailyTasks.Active(t) && DailyTasks.Completed(t, B), "Expiry without history loss");
        Console.WriteLine("Import, invalid dates and dependency checks passed.");

        var flow = new Db();
        var collect = new Todo { name = "整理原始数据" };
        var verify = new Todo { name = "核对数据", prev = collect.id };
        var send = new Todo { name = "提交结果", prev = verify.id };
        flow.tasks.AddRange(new[] { send, verify, collect }); // Order independent
        DailyTasks.Enable(collect, A, A);
        DailyTasks.Toggle(collect, A);
        DailyTasks.Roll(flow, B);
        DailyTasks.Enable(verify, B, B);
        DailyTasks.Enable(send, B, B);
        Assert(collect.dailyFrom != verify.dailyFrom && collect.plan == verify.plan, "Step can join later");
        Assert(!DailyTasks.Scheduled(verify, A), "New step has no retroactive history");
        Store.Encode(flow);
        send.plan = C;
        Reject(() => Store.Encode(flow));
        send.plan = B;
        DailyTasks.Toggle(verify, B);
        Reject(() => Store.Encode(flow)); // Today's parent is still open
        DailyTasks.Toggle(verify, B);
        DailyTasks.Toggle(collect, B);
        DailyTasks.Toggle(verify, B);
        var loaded = Store.Decode(Store.Encode(flow));
        Assert(DailyTasks.Roll(loaded, C), "Synchronized roll after restart");
        Assert(loaded.tasks.All(x => x.plan == C && x.done == "" && DailyTasks.Active(x)), "Current chain open");
        Assert(loaded.tasks.Count(x => DailyTasks.Completed(x, B)) == 2, "Previous partial completions preserved");
        Assert(loaded.tasks.Count(x => DailyTasks.Completed(x, A)) == 1, "Prior parent preserved");
        Assert(!DailyTasks.Roll(loaded, C), "Repeated same-day roll is inert");
        Store.Encode(loaded);
        foreach (var step in loaded.tasks) DailyTasks.Disable(step, C);
        Assert(!DailyTasks.Roll(loaded, E) && loaded.tasks.All(x => x.plan == C), "Whole chain stops together");
        Store.Encode(loaded);
        foreach (var step in loaded.tasks) DailyTasks.Enable(step, F, E);
        Assert(loaded.tasks.All(x => x.plan == F && !DailyTasks.Scheduled(x, E)), "Future chain start");
        Store.Encode(loaded);
        Console.WriteLine("Daily sequence setup, mixed-mode rejection, same-day matching, restart and history passed.");

        var many = new Db();
        for (int i = 0; i < 5000; ++i)
        {
            var item = new Todo { name = "任务 " + i };
            DailyTasks.Enable(item, A, A);
            if (i % 2 == 0) DailyTasks.Toggle(item, A);
            many.tasks.Add(item);
        }
        var timer = Stopwatch.StartNew();
        DailyTasks.Roll(many, B);
        timer.Stop();
        Assert(many.tasks.Count == 5000 && many.tasks.All(q => q.done == "" && q.plan == B), "Bulk refresh");
        Assert(many.tasks.Count(q => DailyTasks.Completed(q, A)) == 2500, "Bulk history");
        Console.WriteLine("5,000 daily tasks rolled in {0:F2} ms, 2,500 prior completions.", timer.Elapsed.TotalMilliseconds);
    }
}
