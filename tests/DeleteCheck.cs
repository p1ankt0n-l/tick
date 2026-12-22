#if CHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

public partial class Home : Window
{
    static IEnumerable<T> DeleteCheckNodes<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent == null) yield break;
        if (parent is T) yield return (T)parent;
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
            foreach (var result in DeleteCheckNodes<T>(child))
                yield return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DeleteCheckRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", EntryPoint = "GetWindowRect", SetLastError = true)]
    static extern bool DeleteCheckGetRect(IntPtr handle, out DeleteCheckRect box);

    void DeleteCheckPosition(Window dialog, Point origin)
    {
        // Both the supplied click location and the HWND rectangle are screen
        // pixels. Using Window.Left here would give the wrong answer at 125%.
        var anchor = new System.Drawing.Point((int)origin.X, (int)origin.Y);
        var workArea = System.Windows.Forms.Screen.FromPoint(anchor).WorkingArea;
        DeleteCheckRect bounds;
        if (!DeleteCheckGetRect(new WindowInteropHelper(dialog).Handle, out bounds))
            throw new InvalidOperationException("Cannot read deletion dialog bounds.");
        double scale = VisualTreeHelper.GetDpi(dialog).PixelsPerDip;
        Record(String.Format("delete {0} click {1},{2} hwnd {3},{4}..{5},{6} work {7} dpi {8}",
            prefs.Dark ? "dark" : "light", anchor.X, anchor.Y, bounds.Left, bounds.Top,
            bounds.Right, bounds.Bottom, workArea, scale));
        Test(bounds.Right > bounds.Left && bounds.Bottom > bounds.Top &&
             bounds.Left >= workArea.Left - 1 && bounds.Top >= workArea.Top - 1 &&
             bounds.Right <= workArea.Right + 1 && bounds.Bottom <= workArea.Bottom + 1,
             "dialog and shadow stay within working area, excluding the taskbar");
        // Measure against the card inside the transparent shadow. Either side
        // of the click is valid when the nearest edge forces a flip.
        double inset = 12 * scale;
        double dx = Math.Max(0, Math.Max(bounds.Left + inset - origin.X, origin.X - (bounds.Right - inset)));
        double dy = Math.Max(0, Math.Max(bounds.Top + inset - origin.Y, origin.Y - (bounds.Bottom - inset)));
        Test(dx <= 40 * scale + 1 && dy <= 40 * scale + 1, "confirmation appears next to the supplied click");
    }

    async Task DeleteCheckClick(Todo task, bool confirm, Point origin, string screenshot = null)
    {
        // Use the real menu and its routed click, but never expose a Popup or
        // send keyboard/mouse input to the desktop.
        var menu = TaskMenu(this, task, origin);
        var remove = menu.Items.OfType<MenuItem>().SingleOrDefault(item =>
            AutomationProperties.GetName(item) == "删除任务");
        Test(remove != null && remove.IsEnabled &&
             DeleteCheckNodes<TextBlock>(remove.Header as DependencyObject).Any(t => t.Text == "删除任务"),
             (task.done == "" ? "pending" : "completed") + " task menu contains enabled delete command");
        remove.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, remove));

        // AddMenu posts its callback at Normal priority. The lower-priority
        // operation runs in ShowDialog's nested frame and dismisses that sheet.
        await Dispatcher.InvokeAsync(() => {
            var dialog = OwnedWindows.Cast<Window>().FirstOrDefault(w => w.IsVisible);
            if (dialog == null) throw new InvalidOperationException("Delete confirmation was not opened.");
            try {
                Test(dialog.Title.Contains("删除任务") && dialog.Opacity == 0,
                     "isolated confirmation sheet");
                dialog.UpdateLayout();
                DeleteCheckPosition(dialog, origin);
                var content = dialog.Content as DependencyObject;
                var question = String.Join(" ", DeleteCheckNodes<TextBlock>(content).Select(t => t.Text));
                Test(question.Contains(task.name) && question.Contains("后续步骤") &&
                     (task.logs.Count == 0 || question.Contains("进展记录")),
                     "warning identifies task, affected notes and successor handling");
                var buttons = DeleteCheckNodes<Button>(content).ToList();
                var cancel = buttons.Single(b => AutomationProperties.GetName(b) == "取消");
                var delete = buttons.Single(b => AutomationProperties.GetName(b) == "删除");
                Test(cancel.IsEnabled && delete.IsEnabled && cancel.ActualWidth > 0 && delete.ActualWidth > 0,
                     "confirmation has enabled cancel and delete actions");
                if (screenshot != null) Capture((FrameworkElement)dialog.Content, screenshot);
                var button = confirm ? delete : cancel;
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
                Test(!dialog.IsVisible && (dialog.DialogResult == true) == confirm,
                     confirm ? "confirm accepted" : "cancel dismissed");
            } finally {
                if (dialog.IsVisible) dialog.Close();
            }
        }, DispatcherPriority.Background).Task;
        // Let the modal frame unwind and the original click finish SaveRefresh.
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;
        Test(holds == 0, "delete dialog releases auto-hide hold");
        store.Flush();
    }

    async Task TestDeleteMenu()
    {
        Test(App.Root.Contains("native-test-") && !dock.Enabled && db.tasks.Count == 0 &&
             db.projects.Single().id == db.defaultProject && db.notes.Count == 0, "isolated empty delete fixture");
        var original = db;
        var area = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
        var center = new Point(area.Left + area.Width * 34 / 100, area.Top + area.Height * 27 / 100);
        var upperLeft = new Point(area.Left + 2, area.Top + 2);
        var upperRight = new Point(area.Right - 2, area.Top + 2);
        var lowerLeft = new Point(area.Left + 2, area.Bottom - 2);
        var lowerRight = new Point(area.Right - 2, area.Bottom - 2);
        try {
            if (!prefs.Dark) Theme();
            db = new Db();
            var root = new Todo { name = "起点", done = today };
            var middle = new Todo { name = "中间步骤", prev = root.id };
            var first = new Todo { name = "分支甲", prev = middle.id };
            var second = new Todo { name = "分支乙", prev = middle.id };
            var leaf = new Todo { name = "更深的一步", prev = first.id };
            var other = new Todo { name = "独立任务" };
            middle.logs.Add(new LogItem { text = "待删除的进展" });
            first.logs.Add(new LogItem { text = "保留的进展" });
            db.tasks.AddRange(new[] { root, middle, first, second, leaf, other });
            db.notes[today] = "保留的每日随记";
            SaveRefresh();
            store.Flush();
            string file = App.FileAt("tasks.json");
            string before = File.ReadAllText(file);
            Test(Waiting(first) && Waiting(second) && Waiting(leaf), "fixture dependencies initially locked");
            await DeleteCheckClick(middle, false, center, "delete-dark");
            Theme();
            Test(!prefs.Dark, "light theme for deletion");
            await DeleteCheckClick(middle, false, upperLeft, "delete-light");
            await DeleteCheckClick(middle, false, upperRight);
            Theme();
            Test(db.tasks.Contains(middle) && middle.logs.Count == 1 && first.prev == middle.id &&
                 second.prev == middle.id && File.ReadAllText(file) == before, "cancel preserves tasks and saved data");

            await DeleteCheckClick(middle, true, lowerRight);
            Test(!index.ContainsKey(middle.id) && first.prev == root.id && second.prev == root.id &&
                 !Waiting(first) && !Waiting(second) && leaf.prev == first.id && Waiting(leaf),
                 "middle deletion reconnects all direct branches only");
            var saved = Store.Decode(File.ReadAllText(file));
            Test(saved.tasks.Count == 5 && saved.tasks.Count(t => t.prev == root.id) == 2 &&
                 saved.tasks.All(t => t.id != middle.id) && !saved.tasks.SelectMany(t => t.logs)
                 .Any(l => l.id == middle.logs[0].id), "middle deletion persisted without orphan progress");

            await DeleteCheckClick(root, true, lowerLeft);
            saved = Store.Decode(File.ReadAllText(file));
            Test(!index.ContainsKey(root.id) && first.prev == "" && second.prev == "" && Waiting(leaf),
                 "completed root deletion detaches both branches");
            Test(saved.tasks.Select(t => t.id).SequenceEqual(new[] { first.id, leaf.id, second.id, other.id }) &&
                 saved.tasks[0].prev == "" && saved.tasks[1].prev == first.id && saved.tasks[2].prev == "" &&
                 saved.tasks[0].logs.Single().text == "保留的进展" && saved.notes[today] == "保留的每日随记",
                 "round trip preserves branch order, deeper dependency, remaining progress and daily note");
        } finally {
            db = original;
            if (!prefs.Dark) Theme();
            SaveRefresh();
            store.Flush();
        }
        Test(prefs.Dark && index.Count == 0 && store.Load().tasks.Count == 0, "delete fixture restored dark and empty");
    }
}
#endif
