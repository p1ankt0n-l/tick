using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Automation;

public partial class Home : Window {
    const double SheetInset=12;
    [StructLayout(LayoutKind.Sequential)] struct SheetRect { public int L,T,R,B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out SheetRect rect);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);

    static Point AtPointer(){
        var p=System.Windows.Forms.Cursor.Position;return new Point(p.X,p.Y);
    }
    static void LocatePopup(Window w,Point anchor,double gapDip){
        var h=new WindowInteropHelper(w).Handle;
        SheetRect b;
        if(h==IntPtr.Zero||!GetWindowRect(h,out b))return;
        int ax=(int)Math.Round(anchor.X),ay=(int)Math.Round(anchor.Y);
        var screen=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(ax,ay)).WorkingArea;
        int gap=(int)Math.Round(gapDip*VisualTreeHelper.GetDpi(w).PixelsPerDip);
        int width=b.R-b.L,height=b.B-b.T;
        // The click stays just above or below the confirmation. Flip at either
        // edge, keeping all coordinates in physical pixels, including negative X.
        int x=ax-width/2,y=ay+gap;
        if(y+height>screen.Bottom&&ay-gap-height>=screen.Top)y=ay-gap-height;
        x=Math.Max(screen.Left,Math.Min(x,screen.Right-width));
        y=Math.Max(screen.Top,Math.Min(y,screen.Bottom-height));
        if(x!=b.L||y!=b.T)SetWindowPos(h,IntPtr.Zero,x,y,0,0,0x0015);
    }
    static void Near(Window w,Point anchor,double gapDip=10){
        w.WindowStartupLocation=WindowStartupLocation.Manual;
        w.SourceInitialized+=(s,e)=>LocatePopup(w,anchor,gapDip);
        w.Loaded+=(s,e)=>LocatePopup(w,anchor,gapDip);
    }
    void Movable(FrameworkElement handle,Window w){
        handle.MouseLeftButtonDown+=(s,e)=>{
            if(e.LeftButton==MouseButtonState.Pressed){
                e.Handled=true;try{w.DragMove();}catch(InvalidOperationException){}
            }
        };
    }
    Grid ModalFrame(Window w,UIElement content,bool withTitle){
        var layout=new Grid();
        var shade=new Border{CornerRadius=new CornerRadius(18),Background=paper,Margin=new Thickness(SheetInset),
            IsHitTestVisible=false,Effect=new DropShadowEffect{BlurRadius=16,Direction=270,ShadowDepth=3,Opacity=prefs.Dark?.38:.16,Color=Colors.Black}};
        layout.Children.Add(shade);
        var card=new Border{
            CornerRadius=new CornerRadius(17),Margin=new Thickness(SheetInset),
            BorderBrush=prefs.Dark?Paint("#313944"):Paint("#DFE4EB"),BorderThickness=new Thickness(1),Background=paper
        };
        var body=new DockPanel();
        if(withTitle){
            string caption=w.Title.StartsWith("Tick  ·  ")?w.Title.Substring("Tick  ·  ".Length):w.Title;
            var heading=Box(Txt(caption,17,ink,true),Brushes.Transparent);
            Movable(heading,w);
            var x=IconBtn("x","关闭",()=>w.Close(),second,16,28);
            var head=Line(null,x,heading);
            head.Margin=new Thickness(20,14,14,0);
            DockAt(body,head,Dock.Top);
        }
        body.Children.Add(content);card.Child=body;
        RenderOptions.SetClearTypeHint(body,ClearTypeHint.Enabled);
        layout.Children.Add(card);return layout;
    }
    void PrepareDialog(Window w){
        if(w.WindowStyle!=WindowStyle.None||w.Tag!=null)return;
        var content=w.Content as UIElement;
        w.Content=null;w.Content=ModalFrame(w,content,true);w.Tag="sheet";
    }
    bool Ask(Window owner,string title,string msg,Point? origin=null){
        bool destructive=title.StartsWith("删除")||title.StartsWith("清除");
        string label=destructive?(title.StartsWith("删除")?"删除":"清除"):"确定";
        var w=Sheet(owner,title,330,196);
        w.Tag="confirm";w.SizeToContent=SizeToContent.Height;
        w.MaxHeight=Math.Min(420,SystemParameters.WorkArea.Height);
        Near(w,origin??AtPointer());
        var mark=Box(Glyph(destructive?"trash":"note",18,destructive?(prefs.Dark?Paint("#FFA49E"):alert):sky),
            destructive?Paint(prefs.Dark?"#392129":"#FFF0EF"):selected,10);
        mark.Width=mark.Height=34;
        var titleBlock=Txt(title,16,ink,true);titleBlock.Margin=T(11);
        var heading=Line(mark,null,titleBlock);heading.Background=Brushes.Transparent;
        Movable(heading,w);
        var message=Para(msg,14,second);message.Margin=new Thickness(1,12,1,17);
        var question=Scroll(message);question.MaxHeight=206;
        var cancel=Cmd("取消",()=>w.Close(),null,ink,prefs.Dark?hover:surface,13,33,14);
        var accept=Hit(Txt(label,13,Brushes.White,true),()=>w.DialogResult=true,"",33,
            destructive?Paint(prefs.Dark?"#CB414C":"#C63743"):blue,
            destructive?Paint("#B82C39"):Paint("#195ED0"));
        accept.Padding=T(17);AutomationProperties.SetName(accept,label);
        cancel.MinWidth=accept.MinWidth=69;
        var buttons=Row(cancel,Space(9),accept);buttons.HorizontalAlignment=HorizontalAlignment.Right;
        var contents=Col(heading,question,buttons);contents.Margin=new Thickness(19,17,19,17);
        w.Content=ModalFrame(w,contents,false);
        w.ContentRendered+=(s,e)=>cancel.Focus();
        Dialogue(w);return w.DialogResult==true;
    }
}
