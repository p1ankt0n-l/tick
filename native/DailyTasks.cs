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

    public static bool Scheduled(Todo t, string day)
    {
        if (Active(t) ? InRange(day, t.dailyFrom, t.dailyUntil) : t.plan == day) return true;
        foreach (var period in t.dailyRanges)
            if (InRange(day, period.from, period.until)) return true;
        return false;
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
            t.dailyRanges.Add(new DailyRange { from = t.dailyFrom, until = through });
        }
        t.dailyFrom = t.dailyUntil = "";
    }

    public static void Enable(Todo t, string from, string today)
    {
        if (String.IsNullOrEmpty(from)) from = today;
        if (Active(t) && t.dailyFrom != from) CloseRange(t, today);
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
            if (Active(t) && !InRange(today, t.dailyFrom, t.dailyUntil)) return;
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
        string plan = String.CompareOrdinal(t.dailyFrom, today) > 0 ? t.dailyFrom : today;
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
