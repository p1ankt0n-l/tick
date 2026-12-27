using System;
using System.Globalization;

// Dates are local ISO calendar keys. All operations take the same "today"
// from their caller so a single action cannot straddle two calendar days.
public static class DailyTasks
{
    public static bool Active(Todo t)
    {
        return !String.IsNullOrEmpty(t.dailyFrom);
    }

    // Carry is based on the original plan, independently of a deadline.
    public static bool Carried(Todo task, string today)
    {
        return task.done == "" && !Active(task) && task.plan != "" &&
            String.CompareOrdinal(task.plan, today) < 0;
    }

    static bool InRange(string day, string from, string until)
    {
        return String.CompareOrdinal(day, from) >= 0 &&
            (until == "" || String.CompareOrdinal(day, until) <= 0);
    }

    static DateTime Date(string key) { return DateTime.ParseExact(key,"yyyy-MM-dd",CultureInfo.InvariantCulture); }
    static string Key(DateTime d) { return d.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture); }
    public static string Next(string from, string today, string cycle, int every, int monthDay=0)
    {
        string key = String.CompareOrdinal(from,today)>0 ? from : today;
        if (cycle == "daily" || String.IsNullOrEmpty(cycle)) return key;
        DateTime d=Date(key), start=Date(from);
        if(cycle=="weekdays") {
            if(d.DayOfWeek==DayOfWeek.Saturday)d=d.AddDays(2);
            if(d.DayOfWeek==DayOfWeek.Sunday)d=d.AddDays(1);
        } else if(cycle=="monthly") {
            int target=monthDay==0?start.Day:monthDay;
            if(d.Day>target)d=d.AddMonths(1);
            d=new DateTime(d.Year,d.Month,Math.Min(target,DateTime.DaysInMonth(d.Year,d.Month)));
        } else {
            int step=cycle=="weekly"?7:Math.Max(1,every);
            d=d.AddDays((step-(d-start).Days%step)%step);
        }
        return Key(d);
    }

    static bool Occurs(string day,string from,string until,string cycle,int every,int monthDay)
    {
        if(!InRange(day,from,until))return false;
        if(String.IsNullOrEmpty(cycle)||cycle=="daily")return true;
        var d=Date(day);
        if(cycle=="weekdays")return d.DayOfWeek!=DayOfWeek.Sunday&&d.DayOfWeek!=DayOfWeek.Saturday;
        var start=Date(from);
        if(cycle=="monthly")return d.Day==Math.Min(monthDay==0?start.Day:monthDay,DateTime.DaysInMonth(d.Year,d.Month));
        return (d-start).Days%(cycle=="weekly"?7:Math.Max(1,every))==0;
    }
    internal static bool Historical(Todo t,string day) {
        foreach(var r in t.dailyRanges)
            if(Occurs(day,r.from,r.until,r.cycle,r.every,r.monthDay))return true;
        return false;
    }
    internal static bool SameRule(Todo a, Todo b) {
        return a.CompatibleSeries(b);
    }
    public static string Label(string cycle,int every) {
        switch(cycle) {
            case "weekly":return "每周";
            case "weekdays":return "工作日";
            case "monthly":return "每月";
            case "interval":return "每 "+every+" 天";
            default:return "每日";
        }
    }
    internal static void Follow(Todo task, Todo parent, string today) {
        // Join at the next occurrence without inventing any earlier check-ins.
        Enable(task,parent.plan,today,parent.cycle,parent.every,parent.monthDay);
    }

    public static bool Scheduled(Todo t, string day)
    {
        return (Active(t) ? Occurs(day,t.dailyFrom,t.dailyUntil,t.cycle,t.every,t.monthDay) : t.plan==day) || Historical(t,day);
    }

    public static bool Completed(Todo t, string day)
    {
        return !String.IsNullOrEmpty(day) && (t.done == day ||
            (t.dailyDone.Count != 0 && t.dailyDone.BinarySearch(day, StringComparer.Ordinal) >= 0));
    }

    // The JSON reader sorts and deduplicates imported dates. Keep the order
    // when the local date goes backwards or a completion is undone.
    static bool Remember(Todo t, string day)
    {
        if (String.IsNullOrEmpty(day)) return false;
        int index = t.dailyDone.BinarySearch(day, StringComparer.Ordinal);
        if (index >= 0) return false;
        t.dailyDone.Insert(~index, day);
        return true;
    }

    static void CloseRange(Todo t, string today)
    {
        if (String.CompareOrdinal(t.dailyFrom, today) < 0)
        {
            string through = DateTime.ParseExact(today, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                .AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (t.dailyUntil != "" && String.CompareOrdinal(t.dailyUntil, through) < 0)
                through = t.dailyUntil;
            t.dailyRanges.Add(new DailyRange { from = t.dailyFrom, until = through, cycle=t.cycle, every=t.every, monthDay=t.monthDay });
        }
        t.dailyFrom = t.dailyUntil = "";
    }

    public static void Enable(Todo t, string from, string today, string cycle="daily", int every=1, int monthDay=0)
    {
        if (String.IsNullOrEmpty(from)) from = today;
        if (Active(t) && (t.dailyFrom != from || t.cycle!=cycle || t.every!=every)) CloseRange(t, today);
        t.cycle=cycle; t.every=every;
        t.monthDay=cycle=="monthly"?(monthDay==0?Date(from).Day:monthDay):0;
        Remember(t, t.done);
        t.dailyFrom = from;
        t.dailyUntil = "";
        Refresh(t, today);
    }

    public static void Disable(Todo t, string today)
    {
        if (!Active(t)) return;
        Remember(t, t.done);
        // Today's occurrence becomes the ordinary task. A series which was
        // disabled before it started retains its future start date.
        t.plan = String.CompareOrdinal(t.dailyFrom, today) > 0 ? t.dailyFrom : today;
        t.done = t.plan == today && Completed(t, today) ? today : "";
        CloseRange(t, today);
        t.cycle="daily";t.every=1;t.monthDay=0;
    }

    public static void Toggle(Todo t, string today)
    {
        Toggle(t, today, DateTime.Now);
    }

    internal static void Toggle(Todo t, string today, DateTime now)
    {
        if (Active(t))
        {
            Refresh(t, today);
            if (Active(t) && !Occurs(today, t.dailyFrom, t.dailyUntil,t.cycle,t.every,t.monthDay)) return;
        }
        if (t.done != "")
        {
            // If today's checked item was just converted to a one-off task,
            // undo the same completion in history as well.
            t.dailyDone.Remove(t.done);
            t.completionTimes.Remove(t.done);
            t.done = "";
        }
        else
        {
            t.snooze = "";
            t.done = today;
            t.completionTimes[today] = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            if (Active(t)) Remember(t, today);
        }
    }

    static bool Refresh(Todo t, string today)
    {
        if (!Active(t)) return false;
        if (t.dailyUntil != "" && String.CompareOrdinal(t.dailyUntil, today) < 0)
        {
            Disable(t, today);
            return true;
        }
        bool updated = Remember(t, t.done);
        string plan = Next(t.dailyFrom,today,t.cycle,t.every,t.monthDay);
        string done = plan == today && Completed(t, today) ? today : "";
        if (t.plan == plan && t.done == done) return updated;
        t.plan = plan;
        t.done = done;
        return true;
    }

    public static bool Roll(Db db, string today)
    {
        bool changed = false;
        foreach (var t in db.tasks)
            if (Refresh(t, today)) changed = true;
        return changed;
    }
}
