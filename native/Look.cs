using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using PathIcon = System.Windows.Shapes.Path;

public partial class Home : Window
{
    static SolidColorBrush Paint(string hex) {return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));}
    SolidColorBrush paper, ink, second, quiet, surface, edge, sky, selected, ring, alert, hover, soft, blue;
    // Typography and accent mirror the local desktop appearance preferences.
    // Private fonts stay in this executable. CJK glyphs use the Windows UI family.
    internal const double BodySize=15;
    internal const string DarkPaper="#0D1117", DarkInk="#FFFFFF", AccentBlue="#1F6FEB";
    internal static readonly FontFamily Face=new FontFamily(new Uri("pack://application:,,,/"),"./fonts/#Inter, Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
    static readonly Dictionary<string,string> Symbols=new Dictionary<string,string>{
      {"check","M5 12.3L10 17 19 7"},
      {"pin","M8 3H16 M9 3V9L5 14V15H19V14L15 9V3 M12 15V22"},
      {"bell","M5 10a7 7 0 0 1 14 0c0 4 2 5 2 7H3c0-2 2-3 2-7M9 20a3 3 0 0 0 6 0M12 2V3"},
      {"menu","M4 12h.2 M12 12h.2 M20 12h.2"},
      {"plus","M4 12H20 M12 4V20"},
      {"repeat","M17 2L21 6 17 10M21 6H8A5 5 0 0 0 3 11M7 22L3 18 7 14M3 18H16A5 5 0 0 0 21 13"},
      {"minus","M5 12H19"},
      {"left","M15 5L8 12 15 19"},
      {"right","M9 5L16 12 9 19"},
      {"down","M5 9L12 16 19 9"},
      {"x","M6 6L18 18M6 18L18 6"},
      {"carry","M4 4V11Q4 15 8 15H20M15 10L20 15 15 20"},
      {"moon","M20 16A9 9 0 0 1 8 4A9 9 0 1 0 20 16Z"},
      {"sun","M17 12A5 5 0 1 1 7 12A5 5 0 1 1 17 12 M12 2V4M12 20V22M2 12H4M20 12H22M5 5L6.5 6.5M17.5 17.5L19 19M19 5L17.5 6.5M6.5 17.5L5 19"},
      {"chart","M5 19V12M12 19V5M19 19V9"},
      {"cal","M5 5H19Q21 5 21 7V19Q21 21 19 21H5Q3 21 3 19V7Q3 5 5 5M3 10H21M8 3V7M16 3V7 M8 14h1M12 14h1M16 14h.1 M8 17h1M12 17h1"},
      {"map","M2 9H8V15H2Z M16 3h6v5h-6z M16 16h6v5h-6z M8 12H10Q12 12 12 10V7Q12 5 14 5H16 M10 12Q12 12 12 14V17Q12 19 14 19H16"},
      {"list","M3 6l1.5 1.5L8 4m3 2h10M3 12l1.5 1.5L8 10m3 2h10M3 18l1.5 1.5L8 16m3 2h10"},
      {"arrow","M3 12H20M14 6L20 12 14 18"},
      {"back","M21 12H3M10 5L3 12 10 19"},
      {"pen","M4 16L17 3l4 4L8 20l-5 1zM14 6l4 4"},
      {"copy","M8 8h12v13H8zM4 16V3h11"},
      {"note","M4 3h16v13l-5 5H4zM15 21v-5h5M8 8h8m-8 4h5"},
      {"trash","M3 6h18M9 6V3h6v3M5 6l1 15h12l1-15M10 10v7M14 10v7"},
      {"flag","M5 21V4Q9 2 13 4T20 4V14Q17 16 13 14T5 14"},
      {"dots","M6 18h.1M12 18h.1M18 18h.1M12 12h.1M18 12h.1M18 6h.1"},
      {"sliders","M3 7H6M11 7H21M3 17H13M18 17H21 M6 7A2.5 2.5 0 1 0 11 7A2.5 2.5 0 1 0 6 7 M13 17A2.5 2.5 0 1 0 18 17A2.5 2.5 0 1 0 13 17"},
      {"power","M12 2V12M6.6 5.8A8.5 8.5 0 1 0 17.4 5.8"},
      {"window","M5 4H19Q21 4 21 6V18Q21 20 19 20H5Q3 20 3 18V6Q3 4 5 4 M3 9H21"},
      {"tray","M3 14V20H21V14M12 3V15M7 10l5 5 5-5"}
    };
    static void SetTypeRendering(FrameworkElement element){
        element.UseLayoutRounding=true;
        element.SnapsToDevicePixels=true;
        TextOptions.SetTextFormattingMode(element,TextFormattingMode.Display);
        TextOptions.SetTextHintingMode(element,TextHintingMode.Fixed);
        TextOptions.SetTextRenderingMode(element,TextRenderingMode.ClearType);
    }
    void Palette(){
        bool d=prefs.Dark;
        paper=Paint(d?DarkPaper:"#FFFFFF");
        ink=Paint(d?DarkInk:"#1F2328");
        second=Paint(d?"#B1BAC4":"#494F57");
        quiet=Paint(d?"#9198A1":"#656D76");
        surface=Paint(d?"#161B22":"#F6F8FA");
        edge=Paint(d?"#292E36":"#E1E5EA");
        sky=Paint(d?"#79B8FF":"#0969DA");
        selected=Paint(d?"#14294A":"#DDEEFF");
        ring=Paint(d?"#6E7681":"#8C959F");
        alert=Paint(d?"#F85149":"#CF222E");
        hover=Paint(d?"#21262D":"#EAEFF5");
        soft=Paint(d?"#12171E":"#FAFBFC");
        blue=Paint(AccentBlue);
    }
    static Thickness T(double x,double y=0){return new Thickness(x,y,x,y);}
    new static Thickness Top(double n){return new Thickness(0,n,0,0);}
    TextBlock Txt(string s,double size=13,Brush color=null,bool bold=false){
        return new TextBlock{Text=s??"",FontSize=size,FontFamily=Face,Foreground=color??ink,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    TextBlock Para(string s,double size=13,Brush col=null){
        var t=Txt(s,size,col);t.TextWrapping=TextWrapping.Wrap;t.LineHeight=size*1.65;t.TextTrimming=TextTrimming.None;return t;
    }
    FrameworkElement Glyph(string key,double size,Brush color){
        var path=new PathIcon{Data=Geometry.Parse(Symbols[key]),Stroke=color,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeThickness=key=="check"?2.7:key=="menu"||key=="dots"?3.4:key=="chart"?2.5:1.8};
        var g=new Grid{Width=24,Height=24};
        g.Children.Add(path);
        if(key=="pin"){g.RenderTransformOrigin=new Point(.5,.5);g.RenderTransform=new RotateTransform(34);}
        return new Viewbox{Width=size,Height=size,Child=g,VerticalAlignment=VerticalAlignment.Center};
    }
    static StackPanel Row(params UIElement[] els){
        var p=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};foreach(var e in els)if(e!=null)p.Children.Add(e);return p;
    }
    static StackPanel Col(params UIElement[] els){
        var p=new StackPanel();foreach(var e in els)if(e!=null)p.Children.Add(e);return p;
    }
    static DockPanel Line(UIElement left,UIElement right=null,UIElement center=null){
        var p=new DockPanel{LastChildFill=true};
        if(right!=null){DockPanel.SetDock(right,Dock.Right);p.Children.Add(right);}
        if(left!=null){DockPanel.SetDock(left,Dock.Left);p.Children.Add(left);}
        if(center!=null)p.Children.Add(center);
        return p;
    }
    static void DockAt(DockPanel p,UIElement el,Dock d){DockPanel.SetDock(el,d);p.Children.Add(el);}
    static Border Box(UIElement content,Brush bg=null,double radius=0,double x=0,double y=0){
        return new Border{Child=content,CornerRadius=new CornerRadius(radius),Background=bg,Padding=T(x,y)};
    }
    Border Hairline(){return new Border{Height=1,Background=edge};}
    static readonly ControlTemplate buttonSkin=MakeButton();
    static ControlTemplate MakeButton(){
        var border=new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
        border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
        var content=new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty,new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        border.AppendChild(content);
        return new ControlTemplate(typeof(Button)){VisualTree=border};
    }
    Button Hit(UIElement content,Action action,string tip="",double height=30,Brush bg=null,Brush over=null){
        var b=new Button{Content=content,Height=height,Background=bg??Brushes.Transparent,HorizontalContentAlignment=HorizontalAlignment.Center,Cursor=Cursors.Hand,Padding=new Thickness(0),Template=buttonSkin};
        if(tip!=""){b.ToolTip=tip;AutomationProperties.SetName(b,tip);}
        b.Click+=(s,e)=>{e.Handled=true;action();};
        var start=b.Background;var hot=over??hover;
        b.MouseEnter+=(s,e)=>b.Background=hot;
        b.MouseLeave+=(s,e)=>b.Background=start;
        return b;
    }
    Button IconBtn(string name,string tip,Action f,Brush color=null,double size=16,double width=27){
        var b=Hit(Glyph(name,size,color??second),f,tip,width);b.Width=width;return b;
    }
    Button Cmd(string label,Action f,string glyph=null,Brush fg=null,Brush bg=null,double size=13,double height=32,double pad=10){
        var text=Txt(label,size,fg??ink);
        if(glyph!=null)text.Margin=new Thickness(5,0,0,0);
        var b=Hit(glyph==null?(UIElement)text:Row(Glyph(glyph,size+2,fg??ink),text),f,"",height,bg);
        b.Padding=T(pad);AutomationProperties.SetName(b,label);
        return b;
    }
    Button Primary(string s,Action f){
        var b=Hit(Txt(s,13,Brushes.White,true),f,"",35,blue,Paint("#1A60D0"));b.Padding=T(15);AutomationProperties.SetName(b,s);return b;
    }
    TextBox Input(string value,string hint,int limit=180,bool multiline=false){
        var x=new TextBox{Text=value??"",FontFamily=Face,FontSize=BodySize,Foreground=ink,CaretBrush=sky,SelectionBrush=blue,SelectionOpacity=.6,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),MaxLength=limit,AcceptsReturn=multiline,VerticalContentAlignment=multiline?VerticalAlignment.Top:VerticalAlignment.Center,TextWrapping=multiline?TextWrapping.Wrap:TextWrapping.NoWrap,VerticalScrollBarVisibility=multiline?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden};
        AutomationProperties.SetName(x,hint);
        x.ContextMenu=EditMenu(x);
        return x;
    }
    ContextMenu EditMenu(TextBox x){
        var m=MenuShell();
        AddMenu(m,"剪切",()=>x.Cut());AddMenu(m,"复制",()=>x.Copy());AddMenu(m,"粘贴",()=>x.Paste());AddMenu(m,"全选",()=>x.SelectAll());
        return m;
    }
    Border Field(TextBox input,string hint,double height=37){
        var g=new Grid();
        var t=Txt(hint,13,quiet);t.IsHitTestVisible=false;t.VerticalAlignment=input.AcceptsReturn?VerticalAlignment.Top:VerticalAlignment.Center;
        Action ghost=()=>t.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        input.TextChanged+=(s,e)=>ghost();ghost();g.Children.Add(t);g.Children.Add(input);
        var b=Box(g,surface,8,9,5);b.Height=height;b.BorderThickness=new Thickness(1);b.BorderBrush=edge;
        input.GotKeyboardFocus+=(s,e)=>b.BorderBrush=sky;input.LostKeyboardFocus+=(s,e)=>b.BorderBrush=edge;
        b.PreviewMouseDown+=(s,e)=>{if(!input.IsKeyboardFocusWithin)input.Focus();};return b;
    }
    public sealed class SlimTrack : Track {
        public SlimTrack(){
            var shape=new FrameworkElementFactory(typeof(Border));
            shape.SetValue(Border.CornerRadiusProperty,new CornerRadius(4));
            shape.SetValue(Border.MarginProperty,T(2,1));
            shape.SetValue(Border.BackgroundProperty,Paint("#80758599"));
            Thumb=new Thumb{Template=new ControlTemplate(typeof(Thumb)){VisualTree=shape},MinHeight=16};
            var blank=new FrameworkElementFactory(typeof(Border));
            blank.SetValue(Border.BackgroundProperty,Brushes.Transparent);
            var fill=new ControlTemplate(typeof(RepeatButton)){VisualTree=blank};
            DecreaseRepeatButton=new RepeatButton{Command=ScrollBar.PageUpCommand,Template=fill};
            IncreaseRepeatButton=new RepeatButton{Command=ScrollBar.PageDownCommand,Template=fill};
        }
    }
    Style ScrollStyle(){
        var bar=new Style(typeof(ScrollBar));
        bar.Setters.Add(new Setter(FrameworkElement.WidthProperty,10.0));
        var part=new FrameworkElementFactory(typeof(SlimTrack),"PART_Track");
        part.SetValue(Track.IsDirectionReversedProperty,true);
        part.SetValue(Track.OrientationProperty,Orientation.Vertical);
        bar.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(ScrollBar)){VisualTree=part}));
        return bar;
    }
    ScrollViewer Scroll(UIElement el){
        var scroller=new ScrollViewer{Content=el,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,PanningMode=PanningMode.VerticalOnly,CanContentScroll=false};
        scroller.Resources[typeof(ScrollBar)]=ScrollStyle();return scroller;
    }
    FrameworkElementFactory MenuFrame(){
        var root=new FrameworkElementFactory(typeof(Border));root.SetValue(Border.BackgroundProperty,surface.Clone());root.SetValue(Border.BorderBrushProperty,edge.Clone());root.SetValue(Border.BorderThicknessProperty,new Thickness(1));root.SetValue(Border.PaddingProperty,new Thickness(5));root.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));
        var scroll=new FrameworkElementFactory(typeof(ScrollViewer));scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty,ScrollBarVisibility.Auto);scroll.SetValue(FrameworkElement.MaxHeightProperty,390.0);
        scroll.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));root.AppendChild(scroll);
        return root;
    }
    ContextMenu MenuShell(){
        var m=new ContextMenu{FontFamily=Face,Foreground=ink,Background=surface,BorderBrush=edge,Padding=new Thickness(4),HasDropShadow=true};
        m.Template=new ControlTemplate(typeof(ContextMenu)){VisualTree=MenuFrame()};
        SetTypeRendering(m);
        m.Resources[typeof(ScrollBar)]=ScrollStyle();
        m.Opened+=(s,e)=>Hold(1);m.Closed+=(s,e)=>Hold(-1);return m;
    }
    MenuItem MenuEntry(string caption,bool marked=false,Brush fg=null,bool submenu=false,string glyph=null){
        var label=Txt(caption,13,fg??(marked?sky:ink));label.MaxWidth=310;
        var icon=submenu?Glyph("right",15,second):marked?Glyph("check",15,sky):new Border{Width=15};
        var leading=glyph==null?null:Glyph(glyph,17,sky);
        if(leading!=null)leading.Margin=new Thickness(0,0,8,0);
        var item=new MenuItem{Header=Line(leading,icon,label),MinWidth=150,Background=Brushes.Transparent};
        AutomationProperties.SetName(item,caption);
        var bd=new FrameworkElementFactory(typeof(Border));bd.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));bd.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));bd.SetValue(Border.PaddingProperty,T(10,7));
        var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetValue(ContentPresenter.ContentSourceProperty,"Header");bd.AppendChild(cp);
        var skin=new ControlTemplate(typeof(MenuItem)){VisualTree=bd};
        if(submenu){
            var popup=new FrameworkElementFactory(typeof(Popup),"PART_Popup");
            popup.SetValue(Popup.PlacementProperty,PlacementMode.Right);
            popup.SetValue(Popup.VerticalOffsetProperty,-6.0);
            popup.SetValue(Popup.AllowsTransparencyProperty,true);
            popup.SetBinding(Popup.IsOpenProperty,new Binding("IsSubmenuOpen"){RelativeSource=RelativeSource.TemplatedParent,Mode=BindingMode.TwoWay});
            popup.AppendChild(MenuFrame());
            var grid=new FrameworkElementFactory(typeof(Grid));
            grid.AppendChild(bd);grid.AppendChild(popup);skin.VisualTree=grid;
        }
        var tr=new Trigger{Property=MenuItem.IsHighlightedProperty,Value=true};tr.Setters.Add(new Setter(Control.BackgroundProperty,hover.Clone()));skin.Triggers.Add(tr);item.Template=skin;
        return item;
    }
    MenuItem AddMenu(ItemsControl m,string caption,Action act,bool marked=false,Brush fg=null){
        var item=MenuEntry(caption,marked,fg);
        item.Click+=(s,e)=>{
            var menu=m as ContextMenu??m.Parent as ContextMenu;
            if(menu!=null)menu.IsOpen=false;
            Dispatcher.BeginInvoke(act,DispatcherPriority.Normal);
        };
        m.Items.Add(item);return item;
    }
    void Pop(ContextMenu m,FrameworkElement target){
        m.Placement=PlacementMode.Bottom;m.PlacementTarget=target;m.IsOpen=true;
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int a,ref int v,int size);
    void TitleBar(Window w){
        int dark=prefs.Dark?1:0,theme=prefs.Dark?0x17110d:0xffffff;
        var h=new WindowInteropHelper(w).Handle;
        if(h==IntPtr.Zero)return;
        try{DwmSetWindowAttribute(h,20,ref dark,4);DwmSetWindowAttribute(h,35,ref theme,4);}catch{}
    }
    Window Sheet(Window owner,string title,double width,double height,bool canResize=false){
        var a=SystemParameters.WorkArea;
        var w=new Window{Owner=owner,Title="Tick  ·  "+title,Background=paper,Foreground=ink,FontFamily=Face,FontSize=13,Width=Math.Min(width,a.Width),Height=Math.Min(height,a.Height),WindowStartupLocation=WindowStartupLocation.CenterScreen,ShowInTaskbar=false,ResizeMode=canResize?ResizeMode.CanResize:ResizeMode.NoResize,UseLayoutRounding=true,SnapsToDevicePixels=true};
        if(!canResize){
            w.WindowStyle=WindowStyle.None;w.AllowsTransparency=true;w.Background=Brushes.Transparent;
            w.Width=Math.Min(width+SheetInset*2,a.Width);
            w.Height=Math.Min(height+SheetInset*2+10,a.Height);
            w.WindowStartupLocation=WindowStartupLocation.CenterOwner;
        }
        SetTypeRendering(w);
#if CHECK
        w.Opacity=0;w.ShowActivated=false;
#endif
        if(canResize)w.SourceInitialized+=(s,e)=>TitleBar(w);
        w.PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;if(sorting!=null)EndSort(false);else w.Close();}};
        return w;
    }
    void Dialogue(Window w){PrepareDialog(w);Hold(1);try{w.ShowDialog();}finally{Hold(-1);}}
    static Border Space(double w){return new Border{Width=w};}
}
