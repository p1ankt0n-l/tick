using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

// World-space layout, culled on every paint. A large project does not create a
// tree of WPF controls or remeasure all the text while panning.
public sealed class BranchGraph : Grid
{
    private readonly Surface surface;
    private readonly Button progress, scale;
    private readonly Brush card, line, text, hover, accent;
    internal Action<Todo,Todo> Link;
    internal Action<Todo,ItemsControl> ManageLinks;
    internal void Highlight(IEnumerable<string> ids){surface.Highlight(ids);}
    internal Func<Todo, MenuItem> PreviousMenu { get; set; }

    public BranchGraph(Db data, string projectId, bool isDark, Action<Todo> edit,
                       Action<Todo> addNext, Action<Todo> toggle,
                       Action<Todo> addPeer = null, Action addRoot = null, string focusId = null, Dictionary<string,Camera> views=null)
    {
        Style = null;
        ClipToBounds = true;
        text = Ink(isDark ? Home.DarkInk : "#1F2328");
        card = Ink(isDark ? "#161B22" : "#FFFFFF");
        line = Ink(isDark ? "#30363D" : "#D7E0EB");
        hover = Ink(isDark ? "#1B314E" : "#EAF2FF");
        accent = Ink(isDark ? "#79B8FF" : Home.AccentBlue);
        Background = Ink(isDark ? Home.DarkPaper : "#F6F8FB");
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var tools = new WrapPanel {
            Style = null, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(5, 6, 8, 6)
        };
        progress = Tool("展开进展", "切换节点下方的每日进展", () => surface.ShowNotes(!surface.Notes));
        scale = Tool("1×", "恢复原始大小", () => surface.SetZoom(1));
        tools.Children.Add(Tool("展开分支", "展开所有折叠步骤", ()=>surface.Expand()));
        tools.Children.Add(progress);
        tools.Children.Add(Tool("−", "缩小", () => surface.SetZoom(surface.Zoom / 1.2)));
        tools.Children.Add(scale);
        tools.Children.Add(Tool("＋", "放大", () => surface.SetZoom(surface.Zoom * 1.2)));
        tools.Children.Add(Tool("适应窗口", "显示整个项目", () => Fit()));
        Children.Add(tools);
        surface = new Surface(data, projectId ?? "", isDark, this, edit, addNext, toggle, addPeer, addRoot, focusId,views);
        SetRow(surface, 1);
        Children.Add(surface);
        surface.Rebuild();
    }

    public void Refresh() { surface.Rebuild(); }
    public void Fit() { surface.Fit(); }

    private static SolidColorBrush Ink(string value)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        b.Freeze();
        return b;
    }

    private Button Tool(string title, string hint, Action action)
    {
        var btn = new Button {
            Style = null, Content = title, ToolTip = hint, Background = card,
            Foreground = text, BorderBrush = line, Height = 29, MinWidth = 30,
            FontFamily = Home.Face, FontSize = 12,
            Margin = new Thickness(2), Cursor = Cursors.Hand
        };
        var box = new FrameworkElementFactory(typeof(Border));
        box.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        box.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        box.SetValue(Border.PaddingProperty, new Thickness(8, 0, 8, 0));
        box.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
        box.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        box.AppendChild(presenter);
        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = box };
        btn.MouseEnter += (s, e) => btn.Background = hover;
        btn.MouseLeave += (s, e) => btn.Background = card;
        btn.Click += (s, e) => { e.Handled = true; action(); };
        return btn;
    }

    private sealed class Item
    {
        internal Todo Task;
        internal Item Parent;
        internal readonly List<Item> Children = new List<Item>();
        internal LogItem[] Entries;
        internal double X, Y, W, H, Span, Top;
        internal double Right { get { return X + W; } }
        internal double Center { get { return Y + H / 2; } }
        internal bool Done { get { return Task != null && !String.IsNullOrEmpty(Task.done); } }
        internal List<Item> Others;
        internal bool Folded, Visible;
        internal bool Waiting { get { return (Parent != null && Parent.Task != null && !Parent.Done) ||
            (Others!=null&&Others.Any(p=>!p.Done)); } }
        internal bool Carried;
        internal DrawingGroup Drawing;
        internal Geometry Link;
    }

    // Editing a task may replace the whole graph. Keep only the last camera
    // values for this open database, never the view or any of its callbacks.
    public sealed class Camera
    {
        public double X, Y, Zoom = 1;
        public bool Notes, Touched, Fit, Positioned;
        public List<string> Folded=new List<string>();
    }

    private static readonly ConditionalWeakTable<Db, Dictionary<string, Camera>> Cameras =
        new ConditionalWeakTable<Db, Dictionary<string, Camera>>();

    private sealed class Surface : FrameworkElement
    {
        private const double Across = 54, Between = 23, CardWidth = 218;
        private readonly Db data;
        private readonly string project;
        private readonly Action<Todo> edit, addNext, toggle, addPeer;
        private readonly Action addRoot;
        private ContextMenu choices;
        private readonly BranchGraph owner;
        private readonly Camera camera;
        private readonly List<Item> items = new List<Item>();
        private readonly Brush quiet, chip, blue, doneColor, carriedColor, background, dots, rootColor;
        private readonly Pen outline, focus, connector, completedConnector, ring, check;
        private readonly Typeface regular, semibold;
        private readonly CultureInfo culture = CultureInfo.GetCultureInfo("zh-CN");
        private string rootLabel;
        private double extentW, extentH, x, y, pixels = 1;
        private bool moved, touched, fitMode;
        private Point down, origin;
        private Item pointed, pressed;
        private Item focusItem, dropTarget;
        private Point dragPoint;
        private HashSet<string> highlighted=new HashSet<string>();
        private readonly System.Windows.Threading.DispatcherTimer fade=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1.8)};
        internal void Highlight(IEnumerable<string> ids){
            highlighted=new HashSet<string>(ids);
            fade.Stop();fade.Start();InvalidateVisual();
        }
        internal void Expand(){camera.Folded.Clear();Rebuild();}
        private string pendingFocusId;
        private int part, pressedPart;
        private string cachedTip;
        internal bool Notes { get; private set; }
        internal double Zoom { get; private set; }

        internal Surface(Db db, string projectId, bool dark, BranchGraph graph,
                         Action<Todo> onEdit, Action<Todo> onAdd, Action<Todo> onToggle,
                         Action<Todo> onPeer, Action onRoot, string focusId, Dictionary<string,Camera> views)
        {
            data = db;
            project = projectId;
            owner = graph;
            edit = onEdit;
            addNext = onAdd;
            addPeer = onPeer;
            addRoot = onRoot;
            toggle = onToggle;
            pendingFocusId = focusId;
            var states = views ?? Cameras.GetOrCreateValue(db);
            Camera saved;
            if (!states.TryGetValue(project, out saved)||saved==null||saved.Zoom<=0||saved.Folded==null) states[project] = saved = new Camera();
            camera = saved;
            x = saved.X; y = saved.Y;
            Zoom = saved.Zoom;
            touched = saved.Touched;
            fitMode = saved.Fit;
            Notes = saved.Notes;
            if (Notes) owner.progress.Content = "收起进展";
            ClipToBounds = true;
            Focusable = true;
            Cursor = Cursors.ScrollAll;
            Style = null;
            quiet = Ink(dark ? "#B1BAC4" : "#5D6D84");
            doneColor = Ink(dark ? "#9198A1" : "#738095");
            carriedColor = Ink(dark ? "#F85149" : "#CF222E");
            chip = Ink(dark ? "#1E314B" : "#E9F2FF");
            blue = Ink(Home.AccentBlue);
            rootColor = Ink(dark ? "#1C4688" : "#1F6FEB");
            background = graph.Background;
            var texture = new DrawingBrush(new GeometryDrawing(
                Ink(dark ? "#252C38" : "#DAE3ED"), null, new EllipseGeometry(new Point(13, 13), 1, 1))) {
                ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 26, 26),
                ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 26, 26),
                TileMode = TileMode.Tile
            };
            texture.Freeze();
            dots = texture;
            outline = Stroke(graph.line, 1.05);
            ring = Stroke(Ink(dark ? "#6E7681" : "#91A2B9"), 1.5);
            connector = Stroke(Ink(dark ? "#404F64" : "#BFCEE0"), 1.45);
            completedConnector = Stroke(Ink(dark ? "#1F6FEB" : "#6B9FDB"), 1.65);
            focus = Stroke(graph.accent, 1.45);
            check = Stroke(Brushes.White, 1.9);
            var family = Home.Face;
            regular = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            semibold = new Typeface(family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            ToolTipService.SetInitialShowDelay(this, 420);
            ToolTipService.SetShowDuration(this, 7000);
            Loaded += delegate {
                var src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null) {
                    pixels = src.CompositionTarget.TransformToDevice.M11;
                    foreach (Item i in items) i.Drawing = null;
                }
                Position();
            };
            SizeChanged += delegate { Position(); };
            fade.Tick+=delegate{fade.Stop();highlighted.Clear();InvalidateVisual();};
            Unloaded += delegate { fade.Stop();CloseChoices(); };
        }

        private static Pen Stroke(Brush color, double thickness)
        {
            var pen = new Pen(color, thickness) {
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            pen.Freeze();
            return pen;
        }

        internal void Rebuild()
        {
            CloseChoices();
            // Iterative postorder avoids blowing the UI stack on long chains.
            items.Clear();
            pointed = pressed = null;
            cachedTip = null;
            ToolTip = null;
            var p = data.projects.FirstOrDefault(a => a.id == project);
            rootLabel = p == null ? "" : p.name;
            var root = new Item { W = 151, H = 72 };
            var lookup = new Dictionary<string, Item>();
            var list = new List<Item>();
            // The app refreshes the graph on a new local day. Cache this flag
            // at layout time so dragging and zooming do not recheck dates.
            string today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            foreach (var task in data.tasks) {
                if ((task.p ?? "") != project) continue;
                var n = new Item { Task = task, W = CardWidth, H = 82 };
                n.Carried = DailyTasks.Carried(task, today);
                if (Notes && task.logs != null && task.logs.Count > 0) {
                    n.Entries = task.logs.OrderBy(a => a.date, StringComparer.Ordinal).ToArray();
                    n.H += 9 + n.Entries.Length * 25.0;
                }
                lookup[task.id] = n;
                list.Add(n);
            }
            // The caller knows the inserted ID. Sorting or moving tasks must
            // never make the final item in the list steal the viewport.
            focusItem = null;
            if (!String.IsNullOrEmpty(pendingFocusId) && !lookup.TryGetValue(pendingFocusId, out focusItem))
                pendingFocusId = null;
            foreach (var n in list) {
                Item parent;
                if (!lookup.TryGetValue(n.Task.prev ?? "", out parent)) parent = root;
                parent.Children.Add(n);
                n.Parent = parent;
                foreach(var key in n.Task.also) {
                    Item other;
                    if(!lookup.TryGetValue(key,out other))continue;
                    if(n.Others==null)n.Others=new List<Item>();
                    n.Others.Add(other);
                }
            }
            var folded=new HashSet<string>(camera.Folded);
            if(focusItem!=null){
                for(var ancestor=focusItem.Parent;ancestor!=null&&ancestor.Task!=null;ancestor=ancestor.Parent)
                    folded.Remove(ancestor.Task.id);
                camera.Folded=folded.ToList();
            }
            items.Add(root);
            for (int i = 0; i < items.Count; ++i) {
                var node=items[i];node.Visible=true;
                if(node.Task!=null&&node.Children.Count!=0&&folded.Contains(node.Task.id)){
                    node.Folded=true;node.Children.Clear();
                }
                items.AddRange(node.Children);
            }
            for (int i = items.Count - 1; i >= 0; --i) {
                var n = items[i];
                double h = -Between;
                foreach (var child in n.Children) h += Between + child.Span;
                n.Span = Math.Max(n.H, h);
            }
            extentW = root.W + (addRoot == null ? 0 : 15);
            extentH = root.Span;
            foreach (var n in items) {
                n.Y = n.Top + (n.Span - n.H) / 2;
                double h = -Between;
                foreach (var child in n.Children) h += Between + child.Span;
                double top = n.Top + (n.Span - h) / 2;
                foreach (var child in n.Children) {
                    child.Top = top;
                    child.X = n.Right + Across;
                    top += child.Span + Between;
                    extentW = Math.Max(extentW, child.Right + 15);
                }
            }
            Position();
        }

        private double FitRatio()
        {
            return Math.Max(.000001, Math.Min(1, Math.Min((ActualWidth - 40) / extentW, (ActualHeight - 40) / extentH)));
        }

        private void Position()
        {
            if (ActualWidth < 1 || ActualHeight < 1 || items.Count == 0) return;
            if (fitMode || (!touched && !(focusItem != null && camera.Positioned))) {
                Zoom = fitMode ? FitRatio() : Math.Max(.68, FitRatio());
                x = 20;
                y = (ActualHeight - extentH * Zoom) / 2;
                // With many independent branches start near the first task.
                if (extentH * Zoom > ActualHeight * 1.25) y = 20;
            }
            if (focusItem != null) {
                if (!fitMode) {
                    x = RevealAxis(x, focusItem.X * Zoom, (focusItem.W + 15) * Zoom, ActualWidth);
                    y = RevealAxis(y, focusItem.Y * Zoom, focusItem.H * Zoom, ActualHeight);
                    touched = true;
                }
                if (IsLoaded) {
                    pendingFocusId = null;
                    focusItem = null;
                }
            }
            Limit();
        }

        private static double RevealAxis(double offset, double start, double size, double viewport)
        {
            // Keep the zoom and pan only as far as necessary. For a node
            // taller than the viewport, reveal its heading and first rows.
            if (offset + start < 20 || size > viewport - 40) return 20 - start;
            if (offset + start + size > viewport - 20) return viewport - 20 - start - size;
            return offset;
        }

        private static double Bound(double pos, double pixels, double viewport)
        {
            if (pixels + 40 <= viewport) return (viewport - pixels) / 2;
            return Math.Max(viewport - pixels - 20, Math.Min(20, pos));
        }

        private void Limit()
        {
            x = Bound(x, extentW * Zoom, ActualWidth);
            y = Bound(y, extentH * Zoom, ActualHeight);
            if (IsLoaded) {
                camera.X = x; camera.Y = y; camera.Zoom = Zoom;
                camera.Touched = touched; camera.Fit = fitMode; camera.Notes = Notes;
                camera.Positioned = true;
            }
            var indicator = Zoom < .01 ? "全景" : Zoom.ToString("0.##", CultureInfo.InvariantCulture) + "×";
            if ((string)owner.scale.Content != indicator) owner.scale.Content = indicator;
            InvalidateVisual();
        }

        internal void Fit()
        {
            touched = true;
            fitMode = true;
            Position();
        }

        internal void SetZoom(double next)
        {
            ZoomAt(next, new Point(ActualWidth / 2, ActualHeight / 2));
        }

        private void ZoomAt(double next, Point screen)
        {
            touched = true;
            fitMode = false;
            double z = Math.Max(Math.Min(.05, FitRatio()), Math.Min(2.4, next));
            x = screen.X - (screen.X - x) * z / Zoom;
            y = screen.Y - (screen.Y - y) * z / Zoom;
            Zoom = z;
            Limit();
        }

        internal void ShowNotes(bool value)
        {
            Notes = value;
            owner.progress.Content = value ? "收起进展" : "展开进展";
            Rebuild();
        }

        private FormattedText Label(string raw, double size, Brush color, double width, bool strong, int lines)
        {
            string s = raw ?? "";
            if (s.Length > 220) s = s.Substring(0, 216) + "…";
            var result = new FormattedText(s.Replace('\r', ' ').Replace('\n', ' '), culture,
                FlowDirection.LeftToRight, strong ? semibold : regular, size, color, null, TextFormattingMode.Display, pixels);
            result.MaxTextWidth = width;
            result.MaxLineCount = lines;
            result.Trimming = TextTrimming.CharacterEllipsis;
            return result;
        }

        private static string Day(string s)
        {
            return !String.IsNullOrEmpty(s) && s.Length >= 10 ? s.Substring(5, 5).Replace('-', '/') : "";
        }

        private DrawingGroup Card(Item n)
        {
            var drawing = new DrawingGroup();
            using (var dc = drawing.Open()) {
                var body = new Rect(0, 0, n.W, n.H);
                if (n.Task == null) {
                    dc.DrawRoundedRectangle(rootColor, null, body, 12, 12);
                    var rootText = Label(rootLabel, 16, Brushes.White, n.W - (addRoot == null ? 26 : 38), true, 2);
                    rootText.TextAlignment = TextAlignment.Center;
                    dc.DrawText(rootText, new Point(13, (n.H - rootText.Height) / 2));
                } else {
                    Todo t = n.Task;
                    dc.DrawRoundedRectangle(owner.card, outline, body, 11, 11);
                    dc.DrawEllipse(n.Done ? blue : null, n.Done ? null : ring, new Point(23, 27), 8.5, 8.5);
                    if (n.Done) {
                        dc.DrawLine(check, new Point(19, 27), new Point(22, 30));
                        dc.DrawLine(check, new Point(22, 30), new Point(27, 24));
                    }
                    var name = Label(t.name, Home.BodySize, n.Done ? doneColor : n.Carried ? carriedColor : owner.text,
                                     n.W - 58, false, 2);
                    if (n.Done) name.SetTextDecorations(TextDecorations.Strikethrough);
                    dc.DrawText(name, new Point(41, 31 - name.Height / 2));
                    string status = n.Done ? "已完成" : n.Waiting ? "等待上一步" :
                        (t.logs != null && t.logs.Count > 0 ? "进行中" : "待办");
                    if (n.Carried) status = status == "待办" ? "顺延" : "顺延 · " + status;
                    if(n.Folded)status+=" · 已折叠";
                    if(n.Others!=null)status+=" · "+(n.Others.Count+1)+" 项前置";
                    string time = n.Done ? t.CompletedTime(t.done) : t.planTime;
                    string detail = status + "   " + Todo.Stamp(Day(n.Done ? t.done : t.plan), time.Length > 5 ? time.Substring(0, 5) : time);
                    if (n.Entries == null && t.logs != null && t.logs.Count > 0)
                        detail += "   " + t.logs.Count + " 条进展";
                    dc.DrawText(Label(detail, 11.5, n.Carried ? carriedColor : quiet, n.W - 54, false, 1),
                                new Point(41, 54));
                    if (n.Entries != null) {
                        dc.DrawLine(outline, new Point(14, 78), new Point(n.W - 14, 78));
                        double rowY = 86;
                        foreach (var log in n.Entries) {
                            dc.DrawText(Label(Day(log.date), 11, quiet, 42, false, 1), new Point(14, rowY + 1));
                            dc.DrawText(Label(log.text, 12, owner.text, n.W - 76, false, 1), new Point(56, rowY));
                            rowY += 25;
                        }
                    }
                }
                if (CanAdd(n)) DrawAdd(dc, n, false);
            }
            if (drawing.CanFreeze) drawing.Freeze();
            return drawing;
        }

        private bool CanAdd(Item n)
        {
            return n.Task == null ? addRoot != null : addNext != null || addPeer != null;
        }

        private static double AddRadius(Item n) { return n.Task == null ? 12.5 : 10.5; }

        private void DrawAdd(DrawingContext dc, Item n, bool hot)
        {
            bool root = n.Task == null;
            double r = AddRadius(n) + (hot ? 1 : 0), arm = root ? 5 : 4;
            var pt = new Point(n.W, n.H / 2);
            dc.DrawEllipse(root || hot ? blue : chip, hot || root ? focus : outline, pt, r, r);
            var p = root || hot ? check : focus;
            dc.DrawLine(p, new Point(pt.X - arm, pt.Y), new Point(pt.X + arm, pt.Y));
            dc.DrawLine(p, new Point(pt.X, pt.Y - arm), new Point(pt.X, pt.Y + arm));
        }

        private void Connect(DrawingContext dc, Item n, Rect visible)
        {
            var parent = n.Parent;
            if (parent == null || n.X < visible.Left || parent.Right > visible.Right) return;
            double mid = parent.Right + Across / 2;
            double cy = n.Center, py = parent.Center;
            if (parent.Children.Count == 1 &&
                (Math.Min(cy, py) > visible.Bottom || Math.Max(cy, py) < visible.Top)) return;
            if (parent.Children.Count > 1) {
                if (parent.Children[0] == n) {
                    dc.DrawLine(connector, new Point(parent.Right, py), new Point(mid, py));
                    double a = parent.Children[0].Center, b = parent.Children[parent.Children.Count - 1].Center;
                    dc.DrawLine(connector, new Point(mid, a + Math.Min(11, Math.Abs(a - py))),
                                           new Point(mid, b - Math.Min(11, Math.Abs(b - py))));
                }
                if (cy < visible.Top - 12 || cy > visible.Bottom + 12) return;
            }
            if (n.Link == null) {
                var path = new StreamGeometry();
                using (var g = path.Open()) {
                    if (parent.Children.Count == 1) {
                        g.BeginFigure(new Point(parent.Right, py), false, false);
                        g.BezierTo(new Point(mid, py), new Point(mid, cy), new Point(n.X, cy), true, true);
                    } else {
                        var start = cy + Math.Sign(py - cy) * Math.Min(11, Math.Abs(py - cy));
                        g.BeginFigure(new Point(mid, start), false, false);
                        g.QuadraticBezierTo(new Point(mid, cy), new Point(mid + 11, cy), true, true);
                        g.LineTo(new Point(n.X, cy), true, true);
                    }
                }
                path.Freeze();
                n.Link = path;
            }
            dc.DrawGeometry(null, n.Done ? completedConnector : connector, n.Link);
        }

        void DrawExtra(DrawingContext dc,Item n,Rect view){
            if(n.Others==null)return;
            foreach(var parent in n.Others){
                if(!parent.Visible||Math.Max(parent.Center,n.Center)<view.Top||Math.Min(parent.Center,n.Center)>view.Bottom)continue;
                bool forward=parent.Right<n.X;
                double start=parent.Right, end=forward?n.X:n.Right;
                double bend=forward?(start+end)/2:Math.Max(start,end)+36;
                var curve=new StreamGeometry();
                using(var g=curve.Open()){
                    g.BeginFigure(new Point(start,parent.Center),false,false);
                    g.BezierTo(new Point(bend,parent.Center),new Point(bend,n.Center),new Point(end,n.Center),true,false);
                }
                dc.DrawGeometry(null,parent.Done?completedConnector:focus,curve);
                dc.DrawEllipse(owner.accent,null,new Point(end,n.Center),3,3);
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double actualDpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if(Math.Abs(pixels-actualDpi)>.001){
                pixels=actualDpi;
                foreach(Item i in items)i.Drawing=null;
            }
            dc.DrawRectangle(background, null, new Rect(RenderSize));
            if (items.Count == 0 || (items.Count == 1 && addRoot == null)) {
                var tip = Label("添加第一项任务后，步骤会显示在这里。", 14, quiet, Math.Max(1, ActualWidth - 32), false, 2);
                tip.TextAlignment = TextAlignment.Center;
                dc.DrawText(tip, new Point(16, Math.Max(8, (ActualHeight - tip.Height) / 2)));
                return;
            }
            dc.DrawRectangle(dots, null, new Rect(RenderSize));
            var visible = new Rect(-x / Zoom, -y / Zoom, ActualWidth / Zoom, ActualHeight / Zoom);
            dc.PushTransform(new MatrixTransform(Zoom, 0, 0, Zoom, x, y));
            foreach (var n in items){ Connect(dc,n,visible);DrawExtra(dc,n,visible); }
            if(moved&&pressed!=null)
                dc.DrawLine(focus,new Point(pressed.Right,pressed.Center),dragPoint);
            foreach (var n in items) {
                if (n.Right + 15 < visible.Left || n.X > visible.Right ||
                    n.Y + n.H < visible.Top || n.Y > visible.Bottom) continue;
                if (Zoom < .26) {
                    dc.DrawRoundedRectangle(n.Task == null ? rootColor : n.Done ? blue : chip, outline,
                                            new Rect(n.X, n.Y, n.W, n.H), 11, 11);
                    continue;
                }
                if (n.Drawing == null) n.Drawing = Card(n);
                dc.PushTransform(new TranslateTransform(n.X, n.Y));
                dc.DrawDrawing(n.Drawing);
                if(n==dropTarget||(n.Task!=null&&highlighted.Contains(n.Task.id)))
                    dc.DrawRoundedRectangle(null,focus,new Rect(-3,-3,n.W+6,n.H+6),13,13);
                if (n == pointed && !moved) {
                    if (part == 1) dc.DrawEllipse(null, focus, new Point(23, 27), 9, 9);
                    else if (part == 2) DrawAdd(dc, n, true);
                    else dc.DrawRoundedRectangle(null, focus, new Rect(0, 0, n.W, n.H), 11, 11);
                }
                dc.Pop();
            }
            dc.Pop();
        }

        // 0 = edit task, 1 = toggle its state, 2 = add at this branch.
        private Item Pick(Point screen, out int area)
        {
            area = 0;
            double u = (screen.X - x) / Zoom, v = (screen.Y - y) / Zoom;
            // Keep the plus easy to click at normal zoom-out without crossing
            // into the adjacent column. Test the outside half as well.
            double hitRadius = Math.Min(Across / 2 - 1, Math.Max(15, 12 / Zoom));
            foreach (var n in items) {
                if (u < n.X || u > n.Right + hitRadius || v < n.Y || v > n.Y + n.H) continue;
                double dx = u - n.Right, dy = v - n.Center;
                if (CanAdd(n) && dx * dx + dy * dy <= hitRadius * hitRadius) area = 2;
                else if (u > n.Right || n.Task == null) continue;
                else if (u - n.X < 38 && v - n.Y < 48) area = 1;
                return n;
            }
            return null;
        }

        private void Hover(Item node, int area)
        {
            if (node == pointed && part == area) return;
            pointed = node;
            part = area;
            Cursor = node == null ? Cursors.ScrollAll : Cursors.Hand;
            string tip = null;
            if (node != null) {
                if (Zoom < .26) tip = "点按放大";
                else if (part == 1) tip = node.Done ? "撤销完成" : node.Waiting ? "请先完成上一步" : "标为完成";
                else if (part == 2) tip = node.Task == null ? "添加顶级任务" :
                    owner.PreviousMenu != null ? "添加同级任务、添加下一步或连接上一步" :
                    addPeer == null ? "添加下一步" : addNext == null ? "添加同级任务" : "添加同级任务或添加下一步";
                else tip = node.Task.name+"  ·  拖到后续任务上建立连接";
            }
            if(node==null&&!moved)tip="双击添加任务，拖动空白处平移，拖动卡片连接下一步";
            if (tip != cachedTip) {
                cachedTip = tip;
                ToolTip = tip == null ? null : new ToolTip {
                    Style = null, Content = tip, MaxWidth = 400, Background = owner.card,
                    Foreground = owner.text, BorderBrush = owner.line, Padding = new Thickness(8, 5, 8, 5)
                };
            }
            InvalidateVisual();
        }

        private void CloseChoices()
        {
            if (choices != null) choices.IsOpen = false;
            choices = null;
        }

        private void Choice(ContextMenu menu, Todo task, string title, string symbol, Action<Todo> action)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new System.Windows.Shapes.Path {
                Width = 17, Height = 16, Data = Geometry.Parse(symbol), Stroke = owner.accent,
                StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0)
            });
            row.Children.Add(new TextBlock {
                Text = title, Foreground = owner.text, FontFamily = Home.Face, FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            });
            var item = new MenuItem { Header = row, Style = null, Height = 33,
                                      Background = Brushes.Transparent, Cursor = Cursors.Hand };
            AutomationProperties.SetName(item, title);
            var box = new FrameworkElementFactory(typeof(Border));
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            box.SetValue(Border.PaddingProperty, new Thickness(10, 0, 13, 0));
            box.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            box.AppendChild(content);
            var template = new ControlTemplate(typeof(MenuItem)) { VisualTree = box };
            var highlight = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            highlight.Setters.Add(new Setter(Control.BackgroundProperty, owner.hover));
            template.Triggers.Add(highlight);
            item.Template = template;
            item.Click += delegate {
                menu.IsOpen = false;
                // Release popup capture before the editing dialog takes focus.
                Dispatcher.BeginInvoke(new Action(() => {
                    if (!IsLoaded || !data.tasks.Contains(task)) return;
                    action(task);
                    if (IsLoaded) Rebuild();
                }));
            };
            menu.Items.Add(item);
        }

        private void ShowChoices(Item n)
        {
            CloseChoices();
            // PlacementRectangle is in Surface DIPs, not chart coordinates.
            // WPF can flip the popup if the button is near a monitor edge.
            double cx = x + n.Right * Zoom, cy = y + n.Center * Zoom;
            double r = AddRadius(n) * Zoom + 4;
            var menu = new ContextMenu {
                Style = null, Background = owner.card, Foreground = owner.text, BorderBrush = owner.line,
                PlacementTarget = this, Placement = PlacementMode.Bottom,
                PlacementRectangle = new Rect(cx - r, cy - r, 2 * r, 2 * r),
                UseLayoutRounding = true, SnapsToDevicePixels = true, HasDropShadow = true
            };
            TextOptions.SetTextFormattingMode(menu, TextFormattingMode.Display);
            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.BackgroundProperty, owner.card);
            frame.SetValue(Border.BorderBrushProperty, owner.line);
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            frame.SetValue(Border.PaddingProperty, new Thickness(4));
            frame.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            menu.Template = new ControlTemplate(typeof(ContextMenu)) { VisualTree = frame };
            Choice(menu, n.Task, "添加同级任务", "M2 8H5V3H9 M5 8V13H9 M12 3H15 M12 13H15", addPeer);
            Choice(menu, n.Task, "添加下一步", "M2 8H15 M10 3L15 8L10 13", addNext);
            if (owner.PreviousMenu != null) menu.Items.Add(owner.PreviousMenu(n.Task));
            if(owner.ManageLinks!=null)owner.ManageLinks(n.Task,menu);
            if(n.Children.Count>0||n.Folded)
                Choice(menu,n.Task,n.Folded?"展开后续步骤":"折叠后续步骤","M2 5L8 11L14 5",t=>{
                    if(n.Folded)camera.Folded.Remove(t.id);else camera.Folded.Add(t.id);
                });
            menu.Closed += delegate { if (choices == menu) choices = null; };
            choices = menu;
            menu.IsOpen = true;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Focus();
            down = e.GetPosition(this);
            origin = new Point(x, y);
            pressed = Pick(down, out pressedPart);
            if(e.ClickCount==2&&pressed==null&&addRoot!=null){
                e.Handled=true;addRoot();return;
            }
            moved = false;
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point now = e.GetPosition(this);
            if (!IsMouseCaptured) {
                int area;
                var hit = Pick(now, out area);
                Hover(hit, area);
                return;
            }
            if (!moved && (now - down).Length < 4) return;
            moved = true;
            if(pressed!=null&&pressed.Task!=null&&Zoom>=.26&&owner.Link!=null&&pressedPart!=1){
                int region;
                dropTarget=Pick(now,out region);
                if(dropTarget==pressed||dropTarget!=null&&dropTarget.Task==null)dropTarget=null;
                dragPoint=new Point((now.X-x)/Zoom,(now.Y-y)/Zoom);
                InvalidateVisual();return;
            }
            touched = true;
            fitMode = false;
            Hover(null, 0);
            x = origin.X + now.X - down.X;
            y = origin.Y + now.Y - down.Y;
            Limit();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            var now = e.GetPosition(this);
            int area;
            var hit = Pick(now, out area);
            bool click = IsMouseCaptured && !moved && hit != null && hit == pressed && area == pressedPart;
            var source=pressed;
            var target=dropTarget;
            bool connect=IsMouseCaptured&&moved&&target!=null&&target==hit&&source!=null;
            dropTarget=null;
            ReleaseMouseCapture();
            moved = false;
            pressed = null;
            e.Handled = true;
            InvalidateVisual();
            if(connect){owner.Link(source.Task,target.Task);return;}
            if (!click) return;
            if (Zoom < .26) { ZoomAt(.9, now); return; }
            Hover(null, 0);
            if (area == 2 && hit.Task == null) {
                if (addRoot != null) addRoot();
            } else if (area == 2 && addPeer != null && addNext != null) {
                ShowChoices(hit);
                return;
            } else {
                var callback = area == 1 ? toggle : area == 2 ? (addNext ?? addPeer) : edit;
                if (callback != null) callback(hit.Task);
            }
            if (IsLoaded) Rebuild();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e){
            base.OnLostMouseCapture(e);
            moved=false;pressed=dropTarget=null;InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            Hover(null, 0);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            Hover(null, 0);
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) {
                ZoomAt(Zoom * Math.Pow(1.16, e.Delta / 120.0), e.GetPosition(this));
            } else {
                touched = true;
                fitMode = false;
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 || extentH * Zoom + 40 <= ActualHeight)
                    x += e.Delta * .65;
                else y += e.Delta * .65;
                Limit();
            }
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if(e.Key==Key.Escape&&IsMouseCaptured){ReleaseMouseCapture();e.Handled=true;return;}
            if (e.Key == Key.Home) { Fit(); e.Handled = true; return; }
            if (e.Key == Key.Add || e.Key == Key.OemPlus) { SetZoom(Zoom * 1.2); e.Handled = true; return; }
            if (e.Key == Key.Subtract || e.Key == Key.OemMinus) { SetZoom(Zoom / 1.2); e.Handled = true; return; }
            switch (e.Key) {
                case Key.Left: x += 70; break;
                case Key.Right: x -= 70; break;
                case Key.Up: y += 70; break;
                case Key.Down: y -= 70; break;
                default: return;
            }
            e.Handled = true;
            touched = true;
            fitMode = false;
            Hover(null, 0);
            Limit();
        }
    }
}
