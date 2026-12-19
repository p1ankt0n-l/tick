// Standalone .NET Framework smoke tests. Compile with native/Store.cs and
// /r:System.Web.Extensions.dll and place the test binary in build/.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

static class StoreTests
{
    const string Legacy = @"{""version"":1,""projects"":[{""id"":""proj123"",""name"":""飞行测试"",""color"":2}],
        ""tasks"":[{""id"":""task123"",""name"":""检查燃料箱"",""p"":""proj123"",""prev"":"""",""plan"":""2026-12-19"",
            ""star"":true,""due"":"""",""created"":""2026-12-18"",""done"":"""",
            ""logs"":[{""id"":""log123"",""date"":""2026-12-19"",""text"":""复查数据\n等待结果""}]}],
        ""notes"":{""2026-12-19"":""周末""}}";

    static void Assert(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
    }
    static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Expected invalid data rejection");
    }
    static void Main()
    {
        var root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "store-qa-" + Guid.NewGuid().ToString("N"));
        var current = Path.Combine(root, "tasks.json");
        var previous = Path.Combine(root, "tasks.previous.json");
        var daily = Path.Combine(root, "backups");
        Db sample = Store.Decode(Legacy);
        Assert(!sample.projects[0].sample && sample.tasks[0].star && sample.tasks[0].logs[0].text.Contains("\n"), "Legacy data");
        Assert(Store.Decode(Store.Encode(sample)).notes["2026-12-19"] == "周末", "Round trip");
        Reject(() => Store.Decode("{}"));
        Reject(() => Store.Decode(Legacy.Replace("2026-12-19", "2025-02-29")));
        Reject(() => Store.Decode(Legacy.Replace("true", "1")));
        Reject(() => Store.Decode(Legacy.Replace("log123", "task123")));
        Reject(() => Store.Decode(Legacy.Replace("\"prev\":\"\"", "\"prev\":\"task123\"")));
        Reject(() => Store.Decode(Legacy.Replace("\"prev\":\"\"", "\"prev\":\"gone\"")));
        Console.WriteLine("Legacy data and validation passed");

        using (var store = new Store(root))
        {
            Assert(store.Load().tasks.Count == 0, "Fresh");
            for (int i = 0; i < 100; i++)
            {
                sample.tasks[0].logs[0].text = "进度 " + i;
                store.Save(sample);
            }
            sample.tasks[0].logs[0].text = "unsaved";
            store.Flush();
            Assert(store.LastError == null, "Clean flush");
            Assert(Store.Decode(File.ReadAllText(current)).tasks[0].logs[0].text == "进度 99", "Latest");
            Assert(Store.Decode(File.ReadAllText(previous)).tasks[0].logs[0].text == "进度 98", "Previous");
            Assert(Directory.GetFiles(daily, "*.json").Length == 1, "Daily");
            File.WriteAllText(current, "unreadable");
            Assert(store.Load().tasks[0].logs[0].text == "进度 98" && store.Recovered, "Recover previous");
            File.WriteAllText(previous, "damaged");
            File.WriteAllText(current, "unreadable");
            Assert(store.Load().tasks.Count == 1 && store.Recovered, "Recover daily");
            Assert(Directory.GetFiles(root, "unreadable-*.json").Length == 2, "Preserve corrupted input");
            store.Save(sample);
        }
        Assert(Store.Decode(File.ReadAllText(current)).tasks[0].logs[0].text == "unsaved", "Flush on close");
        Console.WriteLine("Snapshot, order, backup and recovery passed");

        var db = new Db();
        string parent = "";
        for (int i = 0; i < 5000; i++)
        {
            var item = new Todo { name = "记录" + i + " / 🔬 \"任务\"\\", prev = parent };
            if (i % 10 == 0) item.logs.Add(new LogItem { text = "进度 " + i });
            db.tasks.Add(item);
            parent = item.id;
        }
        db.tasks.Reverse();
        using (var store = new Store(root))
        {
            var timer = Stopwatch.StartNew();
            store.Save(db);
            Console.WriteLine("5000 tasks/500 logs, UI snapshot {0:F2} ms", timer.Elapsed.TotalMilliseconds);
            timer.Restart();
            store.Flush();
            Console.WriteLine("Background write {0:F2} ms", timer.Elapsed.TotalMilliseconds);
            timer.Restart();
            var restored = store.Load();
            Console.WriteLine("Full load {0:F2} ms", timer.Elapsed.TotalMilliseconds);
            Assert(restored.tasks.Count == 5000 && restored.tasks[0].name == db.tasks[0].name, "Large round trip");
            Assert(restored.tasks.Sum(t => t.logs.Count) == 500, "Log count");
            db.tasks.Last().prev = db.tasks[0].id;
            store.Save(db);
            try { store.Flush(); } catch (IOException) { }
            Assert(store.LastError != null, "Reject cycle without rewriting");
            Assert(Store.Decode(File.ReadAllText(current)).tasks.Count == 5000, "Survived failed save");
            db.tasks.Last().prev = "";
            store.Save(db);
            store.Flush();
            Assert(store.LastError == null, "Cleared error");
        }
        Console.WriteLine("Large data, dependency chain and asynchronous errors passed");
        Console.WriteLine("Isolated files: " + root);
    }
}
