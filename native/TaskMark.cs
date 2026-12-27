using System;
using System.Windows;
using System.Windows.Media;

// Draw the ring and its mark in a single visual. No nested border, viewbox or
// independently rounded layout slots inside a small DPI-scaled target.
internal sealed class TaskMark : FrameworkElement {
    readonly Brush ring, blue, glyph, cutout;
    bool done, blocked;
    internal void Update(bool completed,bool waiting){
        if(done==completed&&blocked==waiting)return;
        done=completed;blocked=waiting;InvalidateVisual();
    }
    internal TaskMark(bool done, bool blocked, Brush ring, Brush blue, Brush glyph, Brush paper) {
        this.done=done; this.blocked=blocked; this.ring=ring; this.blue=blue;
        this.glyph=glyph; cutout=paper;
        Width=Height=16;
        VerticalAlignment=VerticalAlignment.Center;
        HorizontalAlignment=HorizontalAlignment.Center;
        UseLayoutRounding=true;
        // The drawing below snaps its own geometry to physical pixels.
        SnapsToDevicePixels=false;
    }
    protected override void OnRender(DrawingContext dc) {
        double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double width=RenderSize.Width*dpi, height=RenderSize.Height*dpi;
        double d=Math.Min(width,height), x=width*.5,y=height*.5;
        dc.PushTransform(new ScaleTransform(1/dpi,1/dpi));
        double edge=Math.Max(1,Math.Round(d*.092));
        double r=(d-(done?0:edge))*.5;
        dc.DrawEllipse(done?blue:null,done?null:new Pen(ring,edge),new Point(x,y),r,r);
        if(done){
            var pen=new Pen(Brushes.White,Math.Max(1.6,d*.105)){
                StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
            var tick=new StreamGeometry();
            using(var g=tick.Open()){
                g.BeginFigure(new Point(x-.245*d,y+.005*d),false,false);
                g.LineTo(new Point(x-.064*d,y+.177*d),true,false);
                g.LineTo(new Point(x+.254*d,y-.18*d),true,false);
            }
            dc.DrawGeometry(null,pen,tick);
        }else if(blocked){
            // Account for the lower half carrying more ink than the shackle.
            // At 125% the outer circle is 20px, body 8x6 and shackle 6px wide.
            double half=Math.Round(d*.2);
            double upper=Math.Round(y-.08*d), lower=Math.Round(y+.22*d);
            double thick=Math.Max(1.15,.072*d), arc=d*.115;
            double join=upper-.043*d;
            var handle=new StreamGeometry();
            using(var g=handle.Open()){
                g.BeginFigure(new Point(x-arc,upper+1),false,false);
                g.LineTo(new Point(x-arc,join),true,false);
                g.ArcTo(new Point(x+arc,join),new Size(arc,arc),0,false,SweepDirection.Clockwise,true,false);
                g.LineTo(new Point(x+arc,upper+1),true,false);
            }
            dc.DrawGeometry(null,new Pen(glyph,thick),handle);
            dc.DrawRoundedRectangle(glyph,null,new Rect(x-half,upper,2*half,lower-upper),d*.065,d*.065);
            double key=d*.045;
            dc.DrawRoundedRectangle(cutout,null,new Rect(x-key,(upper+lower)*.5-key*1.45,key*2,key*2.9),key,key);
        }
        dc.Pop();
    }
}
