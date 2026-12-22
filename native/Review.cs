using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

public partial class Home : Window
{
    sealed class RvDay
    {
        internal DateTime Date;
        internal string Key, Note;
        internal readonly List<Todo> Done = new List<Todo>();
        internal readonly List<Todo> Scheduled = new List<Todo>();
        internal readonly List<Todo> Daily = new List<Todo>();
        internal readonly List<KeyValuePair<Todo, LogItem>> Logs = new List<KeyValuePair<Todo, LogItem>>();
        internal bool HasNote { get { return !String.IsNullOrWhiteSpace(Note); } }
        internal bool Populated { get { return HasNote || Daily.Count + Done.Count + Scheduled.Count + Logs.Count > 0; } }
    }

    static string RvIso(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
    static string RvShort(DateTime d) { return d.ToString("M月d日", CultureInfo.InvariantCulture); }
    static string RvLabel(DateTime d) { return RvShort(d) + "  周" + "日一二三四五六"[(int)d.DayOfWeek]; }
    static DateTime RvMonday(DateTime d) { return d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7)); }

    // Disabling a series turns today's occurrence into an ordinary task.
    // Its older days still belong to the former series, even after a restart.
    static bool RvDaily(Todo task, string key)
    {
        if (DailyTasks.Active(task)) return DailyTasks.Scheduled(task, key);
        foreach (var interval in task.dailyRanges)
            if (String.CompareOrdinal(key, interval.from) >= 0 &&
                String.CompareOrdinal(key, interval.until) <= 0) return true;
        return false;
    }

    // A single pass over the task store for either a month grid or a review.
    // Schedule dates are never counted as work completed, even on a rollover.
    List<RvDay> RvRead(DateTime start, int count, bool calendar)
    {
        var dates = new Dictionary<string, RvDay>(StringComparer.Ordinal);
        var ordered = new List<RvDay>();
        for (int i = 0; i < count; i++)
        {
            var d = new RvDay { Date = start.Date.AddDays(i) };
            d.Key = RvIso(d.Date);
            db.notes.TryGetValue(d.Key, out d.Note);
            dates.Add(d.Key, d);
            ordered.Add(d);
        }
        RvDay found, current;
        string today = RvIso(DateTime.Today);
        dates.TryGetValue(today, out current);
        foreach (Todo t in db.tasks)
        {
            foreach (LogItem item in t.logs)
                if (dates.TryGetValue(item.date, out found))
                    found.Logs.Add(new KeyValuePair<Todo, LogItem>(t, item));

            bool active = DailyTasks.Active(t);
            if (active || t.dailyRanges.Count > 0 || t.dailyDone.Count > 0)
            {
                // Query only the displayed dates, never expand an unbounded
                // series or walk all past completions. Each occurrence has a
                // single status even when done and dailyDone both include it.
                bool carry = DailyTasks.Carried(t, today);
                foreach (RvDay d in ordered)
                {
                    // Calendar rows retain the manual order of a series after checking it.
                    if (calendar && RvDaily(t, d.Key)) d.Daily.Add(t);
                    else if (DailyTasks.Completed(t, d.Key)) d.Done.Add(t);
                    else if (calendar && (DailyTasks.Scheduled(t, d.Key) ||
                        (!active && t.due == d.Key) || (carry && d == current))) d.Scheduled.Add(t);
                }
                continue;
            }

            // Plain one-off tasks retain the constant-time lookup path.
            if (t.done != "" && dates.TryGetValue(t.done, out found)) found.Done.Add(t);
            if (!calendar) continue;
            if (t.plan != t.done && dates.TryGetValue(t.plan, out found)) found.Scheduled.Add(t);
            if (t.due != "" && t.due != t.plan && t.due != t.done && dates.TryGetValue(t.due, out found))
                found.Scheduled.Add(t);
            if (current != null && t.due != today && DailyTasks.Carried(t, today))
                current.Scheduled.Add(t);
        }
        return ordered;
    }

    void RvGo(DateTime d)
    {
        if (d.Year < 2 || d.Year > 9998) return;
        day = d.Date;
        RefreshWork();
    }

    FrameworkElement CalendarView(Window w)
    {
        var when = day.Date;
        if (when.Year < 2 || when.Year > 9998) when = DateTime.Today;
        var month = new DateTime(when.Year, when.Month, 1);
        DateTime start = RvMonday(month);
        int rows = (DateTime.DaysInMonth(month.Year, month.Month) + (month - start).Days + 6) / 7;
        var days = RvRead(start, rows * 7, true);
        var chosen = days[(when - start).Days];
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition {
            Width = new GridLength(42, GridUnitType.Star), MaxWidth = 400, MinWidth = 252
        });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58, GridUnitType.Star) });
        var monthPanel = new DockPanel();
        var monthHeader = Line(
            Txt(month.ToString("yyyy 年 M 月", CultureInfo.InvariantCulture), 15, ink, true),
            Row(IconBtn("left", "上个月", () => RvGo(when.AddMonths(-1))),
                Cmd("今天", () => RvGo(DateTime.Today), null, sky, null, 12, 28, 6),
                IconBtn("right", "下个月", () => RvGo(when.AddMonths(1)))));
        DockAt(monthPanel, monthHeader, Dock.Top);
        var names = new UniformGrid { Columns = 7, Height = 29, Margin = Top(7) };
        foreach (char c in "一二三四五六日")
        {
            var label = Txt(c.ToString(), 12, quiet);
            label.TextAlignment = TextAlignment.Center;
            names.Children.Add(label);
        }
        DockAt(monthPanel, names, Dock.Top);
        var cells = new UniformGrid { Columns = 7, Rows = rows };
        foreach (RvDay date in days)
        {
            bool active = date == chosen, current = date.Date == DateTime.Today;
            Brush tone = active ? Brushes.White : current ? sky : date.Date.Month == month.Month ? ink : quiet;
            var box = new Grid();
            var number = Txt(date.Date.Day.ToString(CultureInfo.InvariantCulture), 13, tone, current || active);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            number.Margin = new Thickness(0, 0, 0, 4);
            box.Children.Add(number);
            if (date.Populated)
            {
                box.Children.Add(new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2),
                    Background = active ? Brushes.White : sky, VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center, Margin = Top(21) });
            }
            var cell = Hit(box, () => RvGo(date.Date), RvLabel(date.Date), double.NaN,
                active ? blue : current ? selected : null, active ? blue : hover);
            cell.Margin = new Thickness(1.5);
            cells.Children.Add(cell);
        }
        monthPanel.Children.Add(cells);
        var monthCard = Box(monthPanel, soft, 12, 12, 12);
        monthCard.MaxHeight = 405;
        monthCard.VerticalAlignment = VerticalAlignment.Stretch;
        monthCard.BorderBrush = edge;
        monthCard.BorderThickness = new Thickness(1);
        grid.Children.Add(monthCard);
        var details = new DockPanel();
        var tools = Row(when <= DateTime.Today ? Cmd("随记", () => Daily(w, when), "note", second, null, 12, 30, 6) : null,
            Space(4), Cmd("添加任务", () => NewTask(w, when), "plus", sky, selected, 12, 30, 8));
        var heading = Line(Txt(RvLabel(when), 15, ink, true), tools);
        heading.Margin = new Thickness(2, 4, 0, 11);
        DockAt(details, heading, Dock.Top);
        DockAt(details, Hairline(), Dock.Top);
        details.Children.Add(RvList(w, new[] { chosen }, false, "这一天还没有安排"));
        Grid.SetColumn(details, 2);
        grid.Children.Add(details);
        return grid;
    }

    FrameworkElement ReviewView(Window w)
    {
        DateTime today = DateTime.Today;
        if (day.Date > today || day.Year < 2) day = today;
        var first = weekly ? RvMonday(day) : day.Date;
        var list = RvRead(first, weekly ? 7 : 1, false);
        var last = list[list.Count - 1].Date;
        string range = first.Year + " 年 " + RvShort(first);
        if (weekly) range += " — " + (last.Year == first.Year ? "" : last.Year + " 年 ") + RvShort(last);
        var page = new DockPanel();
        var mode = Box(Row(
            Cmd("每日", () => { weekly = false; RefreshWork(); }, null,
                weekly ? second : sky, weekly ? null : selected, 13, 29, 12),
            Cmd("每周", () => { weekly = true; RefreshWork(); }, null,
                weekly ? sky : second, weekly ? selected : null, 13, 29, 12)), soft, 9, 3, 3);
        var next = IconBtn("right", weekly ? "下一周" : "下一天", () => RvGo(day.AddDays(weekly ? 7 : 1)));
        next.IsEnabled = last < today;
        next.Opacity = next.IsEnabled ? 1 : .34;
        var change = Row(IconBtn("left", weekly ? "上一周" : "上一天", () => RvGo(day.AddDays(weekly ? -7 : -1))),
            Txt(range, 13, ink, true), next,
            Cmd(weekly ? "本周" : "今天", () => RvGo(DateTime.Today), null, sky, null, 12, 28, 5));
        change.HorizontalAlignment = HorizontalAlignment.Center;
        var copyText = Txt("复制复盘", 13, sky);
        var copy = Hit(Row(Glyph("copy", 15, sky), Space(5), copyText),
            () => RvCopy(list, range, copyText), "复制复盘", 32, selected);
        copy.Padding = T(10);
        var toolbar = Line(mode, copy, change);
        DockAt(page, toolbar, Dock.Top);
        var summary = Row(Txt("完成任务", 13, second), Space(8), Txt(list.Sum(d => d.Done.Count) + " 项", 14, ink, true),
            Space(24), Txt("进展记录", 13, second), Space(8), Txt(list.Sum(d => d.Logs.Count) + " 条", 14, ink, true));
        var edit = Cmd(weekly ? RvShort(day) + "随记" : list[0].HasNote ? "编辑随记" : "写随记",
            () => Daily(w, day), "pen", sky, null, 13, 32, 8);
        if (weekly) edit.ToolTip = RvLabel(day);
        var totals = Line(summary, edit);
        totals.Margin = new Thickness(2, 12, 0, 8);
        DockAt(page, totals, Dock.Top);
        if (weekly)
        {
            var strip = new UniformGrid { Columns = 7, Margin = new Thickness(0, 0, 0, 9) };
            foreach (RvDay d in list)
            {
                var name = Txt("周" + "日一二三四五六"[(int)d.Date.DayOfWeek] + " " + d.Date.Day, 12,
                    d.Date == today ? sky : second, true);
                name.HorizontalAlignment = HorizontalAlignment.Center;
                var total = Txt(d.Done.Count + d.Logs.Count > 0 ? d.Done.Count + " 项  " + d.Logs.Count + " 条" :
                    d.HasNote ? "随记" : "—", 11,
                    d.Populated ? ink : quiet);
                total.HorizontalAlignment = HorizontalAlignment.Center;
                total.Margin = Top(3);
                var hit = Hit(Col(name, total), () => { weekly = false; RvGo(d.Date); },
                    "查看" + RvLabel(d.Date) + "的复盘", 53, d.Date == today ? selected : soft);
                hit.Margin = T(2);
                hit.IsEnabled = d.Date <= today;
                if (!hit.IsEnabled) hit.Opacity = .45;
                strip.Children.Add(hit);
            }
            DockAt(page, strip, Dock.Top);
        }
        DockAt(page, Hairline(), Dock.Top);
        page.Children.Add(RvList(w, list, weekly, "完成任务或写下进展后，会显示在这里"));
        return page;
    }

    FrameworkElement RvList(Window w, IEnumerable<RvDay> days, bool headings, string empty)
    {
        if (!days.Any(d => d.Populated))
        {
            var message = Txt(empty, 13, quiet);
            message.HorizontalAlignment = HorizontalAlignment.Center;
            message.Margin = Top(9);
            var emptyState = Col(Glyph("note", 25, ring), message);
            emptyState.VerticalAlignment = VerticalAlignment.Center;
            return emptyState;
        }
        // Build a small page of WPF controls. Long histories are left as data
        // until requested, while counts and clipboard output include all items.
        var scrollContent = Col();
        var rows = RvRows(w, days, headings).GetEnumerator();
        bool more = rows.MoveNext();
        Button add = null;
        Action append = delegate {
            if (add != null) scrollContent.Children.Remove(add);
            for (int i = 0; i < 24 && more; i++)
            {
                scrollContent.Children.Add(rows.Current);
                more = rows.MoveNext();
            }
            if (more) scrollContent.Children.Add(add);
            else rows.Dispose();
        };
        add = Cmd("显示更多", append, "down", sky, soft);
        add.Margin = Top(6);
        append();
        return Scroll(scrollContent);
    }

    IEnumerable<FrameworkElement> RvRows(Window w, IEnumerable<RvDay> days, bool headings)
    {
        foreach (RvDay d in days.Reverse())
        {
            if (!d.Populated) continue;
            if (headings)
            {
                var title = Txt(RvLabel(d.Date), 13, sky, true);
                title.Margin = new Thickness(8, 13, 0, 5);
                yield return title;
            }
            var tasks = d.Daily.Concat(d.Scheduled).Concat(d.Done).ToList();
            var visible = new HashSet<string>(tasks.Select(t => t.id));
            var depths = new Dictionary<string, int>();
            foreach (Todo t in StepOrder(tasks, item => visible.Contains(item.prev) ? item.prev : "", depths))
            {
                int depth;
                depths.TryGetValue(t.id, out depth);
                bool daily = RvDaily(t, d.Key);
                if (DailyTasks.Completed(t, d.Key))
                {
                    string time = t.CompletedTime(d.Key);
                    yield return RvRow("check", daily ? "完成 · 每日" : "完成",
                        t.name, (time == "" ? "" : time + "   ") + ProjectName(t.p), () => Edit(w, t), depth: depth);
                    continue;
                }
                bool carried = !daily && d.Key == today && DailyTasks.Carried(t, today);
                string tag;
                if (carried)
                    tag = t.due == d.Key ? "顺延 · 截止" : "顺延";
                else if (daily)
                    tag = d.Date < DateTime.Today ? "每日 · 未完成" :
                          d.Date == DateTime.Today ? "每日 · 待办" : "每日 · 计划";
                else
                {
                    tag = t.due == d.Key ? "截止" : t.plan == d.Key ? "计划" : "顺延";
                    if (t.done != "") tag += " · 已完成";
                }
                string clock = t.due == d.Key && !daily ? t.dueTime : t.planTime;
                yield return RvRow("cal", tag, t.name, (clock == "" ? "" : clock + "   ") + ProjectName(t.p), () => Edit(w, t), carried, depth);
            }
            foreach (var pair in d.Logs)
                yield return RvRow("pen", "进展", pair.Value.text, pair.Key.name, () => Edit(w, pair.Key));
            if (d.HasNote)
                yield return RvRow("note", "随记", d.Note, "", () => Daily(w, d.Date));
        }
    }

    FrameworkElement RvRow(string symbol, string kind, string text, string sourceName, Action action, bool carried=false, int depth=0)
    {
        var accent = carried ? alert : sky;
        var label = Txt(kind, 12, accent);
        var left = Row(Glyph(symbol, 15, accent), Space(5), label);
        left.VerticalAlignment = VerticalAlignment.Top;
        left.Margin = new Thickness(0, 2, 14, 0);
        var body = Para(text.Length > 320 ? text.Substring(0, 320) + "…" : text, BodySize, carried ? alert : ink);
        var stack = Col(body);
        if (!String.IsNullOrWhiteSpace(sourceName))
        {
            var sub = Txt(sourceName, 12, second);
            sub.Margin = Top(2);
            stack.Children.Add(sub);
        }
        var row = Hit(Line(left, null, stack), action, "", double.NaN);
        row.Padding = new Thickness(8 + Math.Min(depth, 5) * 17, 8, 8, 8);
        row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        System.Windows.Automation.AutomationProperties.SetName(row, kind + " " + body.Text);
        return Col(row, Hairline());
    }

    void RvCopy(List<RvDay> days, string range, TextBlock status)
    {
        var text = new StringBuilder((weekly ? "每周复盘" : "每日复盘") + "  " + range);
        text.AppendLine().AppendLine("完成 " + days.Sum(d => d.Done.Count) + " 项任务，记录 " +
            days.Sum(d => d.Logs.Count) + " 条进展。");
        var projects = db.projects.ToDictionary(p => p.id, p => p.name);
        foreach (RvDay d in days)
        {
            if (!d.Populated) continue;
            if (weekly) text.AppendLine().AppendLine(RvLabel(d.Date));
            foreach (Todo t in d.Done)
                text.AppendLine(Todo.Stamp(RvDaily(t, d.Key) ? "完成 · 每日" : "完成", t.CompletedTime(d.Key)) + "  " +
                    (projects.ContainsKey(t.p) ? "【" + projects[t.p] + "】" : "") + t.name);
            foreach (var pair in d.Logs)
                text.AppendLine("进展  " + pair.Key.name + "  ·  " + pair.Value.text);
            if (d.HasNote) text.AppendLine("随记  " + d.Note);
        }
        try
        {
            Clipboard.SetText(text.ToString());
            status.Text = "已复制";
        }
        catch (ExternalException) { status.Text = "请重试"; }
        var reset = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.8) };
        reset.Tick += delegate { reset.Stop(); status.Text = "复制复盘"; };
        reset.Start();
    }
}
