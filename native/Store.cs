using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

// Keep the on-disk field names, local calendar dates and empty-string sentinels
// used by the first desktop release. No DateTime/UTC conversion on import.
public sealed class Db
{
    public int version = 2;
    public string defaultProject = "";
    public List<Project> projects = new List<Project>();
    public List<Todo> tasks = new List<Todo>();
    public Dictionary<string, string> notes = new Dictionary<string, string>();

    // Run on initial load and restore, after validating the original links.
    internal bool EnsureDefaultProject()
    {
        bool changed = false;
        if (defaultProject == "")
        {
            var target = projects.Find(p => p.name == "日常");
            if (target == null) { target = new Project { name = "日常" }; projects.Add(target); }
            defaultProject = target.id;
            changed = true;
        }
        foreach (var t in tasks)
            if (t.p == "") { t.p = defaultProject; changed = true; }
        return changed;
    }

    // Prior revisions are immutable once handed to the writer and undo history.
    internal Db Replacing(int at, Todo changed)
    {
        var copy = (Db)MemberwiseClone();
        copy.tasks = new List<Todo>(tasks);
        copy.tasks[at] = changed.Copy();
        return copy;
    }

    internal Db Snapshot()
    {
        var copy = (Db)MemberwiseClone();
        copy.projects = projects.ConvertAll(p => p.Copy());
        copy.tasks = tasks.ConvertAll(t => t.Copy());
        copy.notes = new Dictionary<string, string>(notes);
        return copy;
    }
}

public sealed class Project
{
    public string id = Guid.NewGuid().ToString("N"), name = "";
    public int color;
    public bool sample, archived;
    internal Project Copy() { return (Project)MemberwiseClone(); }
}

public sealed class Todo
{
    public string id = Guid.NewGuid().ToString("N"), name = "", p = "", prev = "";
    public string plan, due = "", done = "", created;
    public string createdTime = "", planTime = "", dueTime = "";
    public const int UseDefault = -2, ReminderOff = -1, MaxLead = 365 * 24 * 60;
    public int remindMinutes = UseDefault;
    public bool reminded;
    // One local clock reading per completed day, including one-off tasks.
    // Missing entries in old backups mean the time of day was never recorded.
    public Dictionary<string, string> completionTimes = new Dictionary<string, string>();
    public bool star;
    public List<LogItem> logs = new List<LogItem>();
    // One task remains one row. A completed day is recorded independently of
    // done, which is the transient status displayed in the current task list.
    public List<string> also = new List<string>();
    public string cycle = "daily", snooze = "";
    public int every = 1, monthDay;
    internal bool CompatibleSeries(Todo other) {
        if (dailyFrom==""||other.dailyFrom=="") return dailyFrom==other.dailyFrom;
        if(plan!=other.plan||cycle!=other.cycle||every!=other.every)return false;
        if(cycle=="monthly")return monthDay==other.monthDay;
        if(cycle=="weekly"||cycle=="interval"){
            var start=DateTime.ParseExact(dailyFrom,"yyyy-MM-dd",CultureInfo.InvariantCulture);
            var second=DateTime.ParseExact(other.dailyFrom,"yyyy-MM-dd",CultureInfo.InvariantCulture);
            return (start-second).Days%(cycle=="weekly"?7:every)==0;
        }
        return true;
    }
    internal bool Depends(string key) { return prev == key || also.Contains(key); }
    internal IEnumerable<string> Parents() {
        if (prev != "") yield return prev;
        foreach (string key in also) yield return key;
    }
    internal void SetParents(IEnumerable<string> keys) {
        var ids = keys.Where(k=>!String.IsNullOrEmpty(k)).Distinct().ToList();
        prev = ids.FirstOrDefault() ?? "";
        also = ids.Skip(1).ToList();
    }
    public string dailyFrom = "", dailyUntil = "";
    public List<string> dailyDone = new List<string>();
    public List<DailyRange> dailyRanges = new List<DailyRange>();

    public Todo() { MarkCreated(DateTime.Now); plan = created; }
    internal void MarkCreated(DateTime now)
    {
        created = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        createdTime = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
    }
    internal string CompletedTime(string day)
    {
        string value;
        return completionTimes.TryGetValue(day, out value) ? value : "";
    }
    internal bool ReminderDue(DateTime now, int defaultMinutes)
    {
        int lead = remindMinutes == UseDefault ? defaultMinutes : remindMinutes;
        if (dueTime == "" || done != "") return false;
        if (snooze != "") return String.CompareOrdinal(now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), snooze) >= 0;
        if (lead < 0 || reminded) return false;
        DateTime deadline;
        if (!DateTime.TryParseExact(due + " " + dueTime, "yyyy-MM-dd HH:mm",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out deadline)) return false;
        // Include the deadline minute. A late startup must not replay old reminders.
        double minutes = (deadline - now).TotalMinutes;
        return minutes <= lead && minutes > -1;
    }
    internal static string Stamp(string day, string time)
    {
        return time == "" ? day : day + " " + time;
    }
    internal Todo Copy()
    {
        var copy = (Todo)MemberwiseClone();
        copy.logs = logs.ConvertAll(l => l.Copy());
        copy.also = new List<string>(also);
        copy.dailyDone = new List<string>(dailyDone);
        copy.completionTimes = new Dictionary<string, string>(completionTimes);
        copy.dailyRanges = new List<DailyRange>(dailyRanges);
        return copy;
    }
}

// Inclusive local calendar dates for previous runs, including missed days.
// Value type so snapshots never share mutable history with the UI.
public struct DailyRange
{
    public string from, until, cycle;
    public int every, monthDay;
}

public sealed class LogItem
{
    public string id = Guid.NewGuid().ToString("N"), text = "";
    public string date = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    internal LogItem Copy() { return (LogItem)MemberwiseClone(); }
}

public sealed class Store : IDisposable
{
    const int MaxChars = 33554432;
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    readonly string root, current, previous, backups;
    readonly object gate = new object();
    readonly Queue<Db> pending = new Queue<Db>();
    bool running, closed;
    string lastError;
    public bool Recovered { get; private set; }
    public string LastError { get { lock (gate) return lastError; } }

    public Store(string root)
    {
        this.root = Path.GetFullPath(root);
        current = Path.Combine(this.root, "tasks.json");
        previous = Path.Combine(this.root, "tasks.previous.json");
        backups = Path.Combine(this.root, "backups");
    }

    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    static void Unique(HashSet<string> ids, string id)
    {
        Require(id != null && id.Length >= 4 && id.Length <= 42 && ids.Add(id), "项目、任务或进展记录的编号缺失或重复。");
        foreach (char c in id)
            Require((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'), "项目或任务编号包含无效字符。");
    }

    static void Date(HashSet<string> dates, string value)
    {
        if (!dates.Add(value)) return;
        DateTime result;
        Require(DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out result), "记录中有无效日期。");
    }

    static void Clock(string value, bool seconds)
    {
        DateTime result;
        Require(DateTime.TryParseExact(value, seconds ? "HH:mm:ss" : "HH:mm",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out result), "任务时刻无效。");
    }

    static void CheckCycle(string rule, int every)
    {
        Require((rule == "daily" || rule == "weekdays" || rule == "weekly" ||
                 rule == "monthly" || rule == "interval") && every >= 1 && every <= 3650, "重复周期无效。");
    }

    static void Validate(Db data)
    {
        Require(data != null && data.version == 2 && data.notes != null && data.tasks != null
            && data.projects != null, "Tick 数据格式不正确。");
        var ids = new HashSet<string>();
        var dates = new HashSet<string>();
        foreach (Project p in data.projects)
        {
            Require(p != null && !String.IsNullOrWhiteSpace(p.name) && p.color >= 0 && p.color < 6, "项目名称或颜色无效。");
            Unique(ids, p.id);
        }
        var projectIds = new HashSet<string>(ids);
        if (data.defaultProject == "") projectIds.Add(""); // Pre-2.5 backup
        else Require(projectIds.Contains(data.defaultProject), "默认项目不存在。");
        var tasks = new Dictionary<string, Todo>(data.tasks.Count);
        foreach (Todo t in data.tasks)
        {
            Require(t != null && !String.IsNullOrWhiteSpace(t.name) && projectIds.Contains(t.p)
                && t.prev != null && t.logs != null, "任务名称或所属项目无效。");
            Unique(ids, t.id);
            tasks.Add(t.id, t);
            Date(dates, t.plan);
            Date(dates, t.created);
            if (t.done != "") Date(dates, t.done);
            if (t.due != "") Date(dates, t.due);
            if (t.createdTime != "") Clock(t.createdTime, true);
            if (t.planTime != "") Clock(t.planTime, false);
            if (t.dueTime != "") { Require(t.due != "", "截止时间缺少日期。"); Clock(t.dueTime, false); }
            Require(t.remindMinutes >= Todo.UseDefault && t.remindMinutes <= Todo.MaxLead, "提醒时间无效。");
            CheckCycle(t.cycle,t.every);
            Require(t.cycle!="monthly"||(t.monthDay>=1&&t.monthDay<=31),"每月重复日无效。");
            Require(t.also != null && (t.also.Count == 0 || (t.prev != "" && !t.also.Contains(t.prev)
                && t.also.Distinct().Count() == t.also.Count)), "上一步缺失或重复。");
            if (t.snooze != "") {
                DateTime later;
                Require(t.dueTime != "" && DateTime.TryParseExact(t.snooze, "yyyy-MM-dd HH:mm:ss",
                    CultureInfo.InvariantCulture,DateTimeStyles.None,out later), "稍后提醒时间无效。");
            }
            Require(t.dailyDone != null && t.dailyRanges != null, "每日任务记录无效。");
            if (t.dailyFrom != "") Date(dates, t.dailyFrom);
            if (t.dailyUntil != "")
            {
                Date(dates, t.dailyUntil);
                Require(t.dailyFrom != "" && String.CompareOrdinal(t.dailyFrom, t.dailyUntil) <= 0,
                    "每日任务的结束日期早于开始日期。");
            }
            foreach (var range in t.dailyRanges)
            {
                Require(range.cycle!="monthly"||(range.monthDay>=1&&range.monthDay<=31),"历史重复日无效。");
                CheckCycle(range.cycle ?? "daily", range.every == 0 ? 1 : range.every);
                Date(dates, range.from);
                Date(dates, range.until);
                Require(String.CompareOrdinal(range.from, range.until) <= 0, "每日任务历史时段无效。");
            }
            string last = null;
            foreach (string day in t.dailyDone)
            {
                Date(dates, day);
                Require(String.CompareOrdinal(last, day) < 0, "每日完成记录需要按日期排列且不重复。");
                last = day;
            }
            Require(t.completionTimes != null, "完成时间记录无效。");
            foreach (var pair in t.completionTimes)
            {
                Date(dates, pair.Key);
                Require(pair.Key == t.done || t.dailyDone.BinarySearch(pair.Key, StringComparer.Ordinal) >= 0,
                    "完成时间没有对应的完成记录。");
                Clock(pair.Value, true);
            }
            foreach (LogItem l in t.logs)
            {
                Require(l != null && !String.IsNullOrWhiteSpace(l.text), "进展记录不能为空。");
                Unique(ids, l.id);
                Date(dates, l.date);
            }
        }
        // Remove leaves iteratively. Shared predecessors and very deep chains are safe.
        var incoming = new Dictionary<string,int>();
        foreach (var t in data.tasks) {
            if (t.prev == "") continue;
            foreach (var id in t.Parents()) {
                Todo parent;
                Require(tasks.TryGetValue(id ?? "", out parent), "前一步缺失。");
                Require(parent.p == t.p, "前后步骤必须属于同一个项目。");
                Require(t.CompatibleSeries(parent),"前后步骤的计划日期或重复周期不一致。");
                Require(t.done == "" || parent.done != "", "已完成任务的前一步尚未完成。");
                int n; incoming.TryGetValue(id,out n); incoming[id]=n+1;
            }
        }
        if (incoming.Count > 0) {
            var ready = new Queue<Todo>(data.tasks.Where(t=>!incoming.ContainsKey(t.id)));
            int seen=0;
            while (ready.Count>0) {
                var t=ready.Dequeue(); seen++;
                if(t.prev!="") foreach(var id in t.Parents()) if(--incoming[id]==0)ready.Enqueue(tasks[id]);
            }
            Require(seen==data.tasks.Count, "前后步骤形成了循环。");
        }
        foreach (var note in data.notes) { Date(dates, note.Key); Require(note.Value != null, "每日随记无效。"); }
    }

    static Dictionary<string, object> Obj(object raw)
    {
        var o = raw as Dictionary<string, object>;
        Require(o != null, "Tick 备份的对象格式错误。");
        return o;
    }

    static T Field<T>(Dictionary<string, object> o, string name)
    {
        object value;
        Require(o.TryGetValue(name, out value) && value is T, "缺少字段或字段类型错误：" + name);
        return (T)value;
    }

    // Decode from untyped JSON, not Deserialize<Db>. Automatic coercions and
    // object initializers must never fill in missing fields in a broken backup.
    public static Db Decode(string json)
    {
        Require(!String.IsNullOrWhiteSpace(json) && json.Length <= MaxChars, "数据为空或文件过大。");
        var parser = new JavaScriptSerializer { MaxJsonLength = MaxChars, RecursionLimit = 16 };
        Dictionary<string, object> root;
        try { root = Obj(parser.DeserializeObject(json)); }
        catch (ArgumentException e) { throw new InvalidDataException("备份内容无法解析。", e); }
        catch (InvalidOperationException e) { throw new InvalidDataException("备份格式不受支持。", e); }
        int version = Field<int>(root, "version");
        if (version != 1 && version != 2) throw new InvalidDataException("不支持此版本的Tick 数据。");
        Db db = new Db();
        if (root.ContainsKey("defaultProject")) db.defaultProject = Field<string>(root, "defaultProject");
        foreach (object item in Field<object[]>(root, "projects"))
        {
            var p = Obj(item);
            db.projects.Add(new Project {
                id = Field<string>(p, "id"), name = Field<string>(p, "name"), color = Field<int>(p, "color"),
                archived = p.ContainsKey("archived") && Field<bool>(p,"archived"),
                sample = p.ContainsKey("sample") && Field<bool>(p, "sample")
            });
        }
        foreach (object item in Field<object[]>(root, "tasks"))
        {
            var raw = Obj(item);
            var task = new Todo {
                id = Field<string>(raw, "id"), name = Field<string>(raw, "name"),
                p = Field<string>(raw, "p"), prev = Field<string>(raw, "prev"),
                plan = Field<string>(raw, "plan"), due = Field<string>(raw, "due"),
                done = Field<string>(raw, "done"), created = Field<string>(raw, "created"),
                createdTime = raw.ContainsKey("createdTime") ? Field<string>(raw, "createdTime") : "",
                planTime = raw.ContainsKey("planTime") ? Field<string>(raw, "planTime") : "",
                dueTime = raw.ContainsKey("dueTime") ? Field<string>(raw, "dueTime") : "",
                remindMinutes = raw.ContainsKey("remindMinutes") ? Field<int>(raw, "remindMinutes") : Todo.UseDefault,
                reminded = raw.ContainsKey("reminded") && Field<bool>(raw, "reminded"),
                cycle = raw.ContainsKey("cycle") ? Field<string>(raw,"cycle") : "daily",
                monthDay = raw.ContainsKey("monthDay") ? Field<int>(raw,"monthDay") : 0,
                every = raw.ContainsKey("every") ? Field<int>(raw,"every") : 1,
                snooze = raw.ContainsKey("snooze") ? Field<string>(raw,"snooze") : "",
                star = Field<bool>(raw, "star"),
                dailyFrom = raw.ContainsKey("dailyFrom") ? Field<string>(raw, "dailyFrom") : "",
                dailyUntil = raw.ContainsKey("dailyUntil") ? Field<string>(raw, "dailyUntil") : ""
            };
            if (raw.ContainsKey("also"))
                foreach(var key in Field<object[]>(raw,"also")) {
                    Require(key is string, "上一步编号无效。"); task.also.Add((string)key);
                }
            if (raw.ContainsKey("completionTimes"))
                foreach (var pair in Field<Dictionary<string, object>>(raw, "completionTimes"))
                    task.completionTimes.Add(pair.Key, pair.Value as string);
            if (raw.ContainsKey("dailyDone"))
            {
                var days = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var day in Field<object[]>(raw, "dailyDone"))
                {
                    Require(day is string, "每日完成日期格式无效。");
                    days.Add((string)day);
                }
                task.dailyDone.AddRange(days);
            }
            if (raw.ContainsKey("dailyRanges"))
            {
                foreach (var pair in Field<object[]>(raw, "dailyRanges"))
                {
                    var range = Obj(pair);
                    task.dailyRanges.Add(new DailyRange {
                        from = Field<string>(range, "from"), until = Field<string>(range, "until"),
                        cycle = range.ContainsKey("cycle") && range["cycle"]!=null ? Field<string>(range,"cycle") : "daily",
                        monthDay = range.ContainsKey("monthDay") ? Field<int>(range,"monthDay") : 0,
                        every = range.ContainsKey("every") ? Field<int>(range,"every") : 1
                    });
                }
            }
            foreach (object entry in Field<object[]>(raw, "logs"))
            {
                var log = Obj(entry);
                task.logs.Add(new LogItem { id = Field<string>(log, "id"), date = Field<string>(log, "date"),
                    text = Field<string>(log, "text") });
            }
            db.tasks.Add(task);
        }
        foreach (var note in Field<Dictionary<string, object>>(root, "notes"))
            db.notes.Add(note.Key, note.Value as string);
        Validate(db);
        return db;
    }

    public static string Encode(Db db)
    {
        Validate(db);
        return new JavaScriptSerializer { MaxJsonLength = MaxChars, RecursionLimit = 16 }.Serialize(db);
    }

    IEnumerable<string> Snapshots()
    {
        if (!Directory.Exists(backups)) yield break;
        foreach (string file in Directory.GetFiles(backups, "????????.json").OrderByDescending(x => x, StringComparer.Ordinal))
        {
            DateTime date;
            if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), "yyyyMMdd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) yield return file;
        }
    }

    public Db Load()
    {
        lock (gate)
        {
            if (closed) throw new ObjectDisposedException("Store");
            Flush();
            Directory.CreateDirectory(root);
            Recovered = false;
            Exception issue = null;
            foreach (string path in new[] { current, previous }.Concat(Snapshots()))
            {
                Db data;
                string json;
                try
                {
                    if (new FileInfo(path).Length > 4L * MaxChars) throw new InvalidDataException("备份文件过大。");
                    json = File.ReadAllText(path, Utf8);
                    data = Decode(json);
                }
                catch (FileNotFoundException) { continue; }
                catch (InvalidDataException e) { issue = e; continue; }
                catch (DecoderFallbackException e) { issue = e; continue; }
                if (path != current)
                {
                    // Preserve unexpected data verbatim rather than overwriting it
                    // or allowing it to replace the last readable previous copy.
                    WriteAtomic(json, Path.Combine(root, "unreadable-" + DateTime.UtcNow.Ticks + ".json"));
                    Recovered = true;
                }
                return data;
            }
            if (issue != null) throw new InvalidDataException("无法读取任务和备份，已保留原文件。", issue);
            return new Db();
        }
    }

    void WriteAtomic(string json, string fallback)
    {
        string tmp = Path.Combine(root, "tasks-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            var bytes = Utf8.GetBytes(json);
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(current)) File.Replace(tmp, current, fallback, true);
            else File.Move(tmp, current);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    void DailySnapshot()
    {
        Directory.CreateDirectory(backups);
        string today = DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".json";
        string path = Path.Combine(backups, today);
        if (File.Exists(path)) return;
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.Copy(File.Exists(previous) ? previous : current, tmp);
            File.Move(tmp, path);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
        foreach (string old in Snapshots().Skip(14)) File.Delete(old);
    }

    public void Save(Db db)
    {
        if (db == null) throw new ArgumentNullException("db");
        SaveSnapshot(db.Snapshot());
    }

    internal void SaveSnapshot(Db snapshot)
    {
        lock (gate)
        {
            if (closed) throw new ObjectDisposedException("Store");
            // Keep the latest two complete revisions during bursts. Both files
            // (tasks and tasks.previous) must reflect the last two user edits.
            if (pending.Count == 2) pending.Dequeue();
            pending.Enqueue(snapshot);
            if (!running)
            {
                running = true;
                ThreadPool.QueueUserWorkItem(WritePending);
            }
        }
    }

    void WritePending(object unused)
    {
        while (true)
        {
            Db db;
            lock (gate)
            {
                if (pending.Count == 0)
                {
                    running = false;
                    Monitor.PulseAll(gate);
                    return;
                }
                db = pending.Dequeue();
            }
            string error = null;
            try
            {
                string json = Encode(db);
                Directory.CreateDirectory(root);
                WriteAtomic(json, previous);
                DailySnapshot();
            }
            catch (Exception e) { error = e.Message; }
            lock (gate) lastError = error;
        }
    }

    public void Flush()
    {
        lock (gate)
        {
            while (running) Monitor.Wait(gate);
            if (lastError != null) throw new IOException(lastError);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            closed = true;
            while (running) Monitor.Wait(gate);
        }
    }
}
