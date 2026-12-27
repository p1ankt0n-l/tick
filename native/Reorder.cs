using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

public partial class Home : Window {
    // A visible branch has one shared render offset. The original layout slots
    // never move during a drag. Only the final drop changes the children.
    sealed class SortBlock {
        public Todo Root;
        public int First;
        public double Top,Bottom,Landing;
        public List<FrameworkElement> Rows=new List<FrameworkElement>();
        public TranslateTransform Motion;
        public double Height {get{return Bottom-Top;}}
        public void Attach(){
            if(Motion!=null)return;
            Motion=new TranslateTransform();
            foreach(var row in Rows)row.RenderTransform=Motion;
        }
        public void Slide(double from,double to,int ms){
            Motion.BeginAnimation(TranslateTransform.YProperty,null);
            Motion.Y=to;
            if(Math.Abs(from-to)<.35 || !SystemParameters.ClientAreaAnimation)return;
            var animation=new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},
                FillBehavior=FillBehavior.Stop
            };
            Motion.BeginAnimation(TranslateTransform.YProperty,animation);
        }
    }

    sealed class SortState {
        public Todo Source,Target;
        public Button Handle;
        public Window Owner;
        public bool Simple,Active,After,Panning,Dragged;
        public Point Start,Current;
        public ScrollViewer View;
        public StackPanel Panel;
        public DispatcherTimer Clock;
        public TouchDevice Touch;
        public Cursor OldCursor;
        public double StartScroll,Grip,Speed;
        public Stopwatch Elapsed=new Stopwatch();
        public List<SortBlock> Blocks=new List<SortBlock>();
        public int Origin=-1,Gap;
        public SortBlock Lift {get{return Blocks[Origin];}}
    }
    SortState sorting,settling;
    static T ParentOf<T>(DependencyObject obj) where T:DependencyObject {
        for(var p=VisualTreeHelper.GetParent(obj);p!=null;p=VisualTreeHelper.GetParent(p))
            if(p is T)return (T)p;
        return null;
    }
    void EnableSort(Button handle,Todo t,Window owner,bool simple){
        handle.PreviewMouseLeftButtonDown+=(s,e)=>{
            if(sorting!=null||e.StylusDevice!=null&&e.StylusDevice.TabletDevice.Type==TabletDeviceType.Touch)return;
            var view=ParentOf<ScrollViewer>(handle);if(view==null)return;
            e.Handled=true;
            if(handle.CaptureMouse())BeginSort(handle,t,owner,simple,view,e.GetPosition(view),null);
        };
        handle.PreviewMouseMove+=(s,e)=>{
            var state=sorting;if(state==null||state.Handle!=handle||state.Touch!=null)return;
            state.Current=e.GetPosition(state.View);
            if(state.Active||Math.Abs(state.Current.Y-state.Start.Y)>=4)PointSort(state);
        };
        handle.PreviewMouseLeftButtonUp+=(s,e)=>{
            var state=sorting;if(state==null||state.Handle!=handle||state.Touch!=null)return;
            state.Current=e.GetPosition(state.View);e.Handled=true;EndSort(true);
        };
        handle.LostMouseCapture+=(s,e)=>{if(sorting!=null&&sorting.Handle==handle&&sorting.Touch==null)EndSort(false);};
        handle.PreviewTouchDown+=(s,e)=>{
            if(sorting!=null)return;
            var view=ParentOf<ScrollViewer>(handle);if(view==null)return;
            e.Handled=true;
            if(handle.CaptureTouch(e.TouchDevice))BeginSort(handle,t,owner,simple,view,e.GetTouchPoint(view).Position,e.TouchDevice);
        };
        handle.PreviewTouchMove+=(s,e)=>{
            var state=sorting;if(state==null||state.Handle!=handle||state.Touch!=e.TouchDevice)return;
            e.Handled=true;state.Current=e.GetTouchPoint(state.View).Position;
            if(!state.Active&&(state.Panning||Math.Abs(state.Current.Y-state.Start.Y)>8)){
                state.Panning=true;
                state.Clock.Stop();
                state.View.ScrollToVerticalOffset(Math.Max(0,state.StartScroll+state.Start.Y-state.Current.Y));
            }else if(state.Active)PointSort(state);
        };
        handle.PreviewTouchUp+=(s,e)=>{
            var state=sorting;if(state==null||state.Handle!=handle||state.Touch!=e.TouchDevice)return;
            state.Current=e.GetTouchPoint(state.View).Position;e.Handled=true;EndSort(true);
        };
        handle.LostTouchCapture+=(s,e)=>{if(sorting!=null&&sorting.Handle==handle&&sorting.Touch==e.TouchDevice)EndSort(false);};
        handle.Unloaded+=(s,e)=>{if(sorting!=null&&sorting.Handle==handle&&!handle.IsLoaded)EndSort(false);};
    }
    void BeginSort(Button handle,Todo t,Window owner,bool simple,ScrollViewer view,Point p,TouchDevice touch){
        if(sorting!=null)EndSort(false);
        FinishSortMotion();
        var st=new SortState{Source=t,Handle=handle,Owner=owner,Simple=simple,View=view,
            Panel=ParentOf<StackPanel>(handle),Start=p,Current=p,Touch=touch,StartScroll=view.ContentVerticalOffset};
        sorting=st;Hold(1);
        st.Clock=new DispatcherTimer(DispatcherPriority.Input,Dispatcher){Interval=TimeSpan.FromMilliseconds(190)};
        st.Clock.Tick+=(s,e)=>{
            if(st==settling){FinishSortMotion();return;}
            if(st!=sorting||st.Panning){st.Clock.Stop();return;}
            if(!st.Active){st.Clock.Stop();PointSort(st);return;}
            // The only continuous timer is for edge scrolling. ScrollChanged
            // reports the actual offset, so never force a layout on a tick.
            var step=st.Speed*Math.Min(.04,st.Elapsed.Elapsed.TotalSeconds);
            st.Elapsed.Restart();
            var next=Math.Max(0,Math.Min(view.ScrollableHeight,view.ContentVerticalOffset+step));
            if(Math.Abs(next-view.ContentVerticalOffset)<.05){st.Clock.Stop();return;}
            view.ScrollToVerticalOffset(next);
        };
        st.Clock.Start();
    }
    int SortSection(Todo t,bool simple){
        if(PinnedDaily(t))return DailyGroup;
        if(simple)return DailyTasks.Carried(t,today)?1:0;
        return AllSection(t);
    }

    // Resolve ancestors through the data, not through neighbouring visuals:
    // a search or a group may have hidden the parent of the visible siblings.
    Todo SortRoot(Todo item,string parent,Dictionary<string,Todo> roots){
        Todo at=item,known;
        while(at!=null){
            if(roots.TryGetValue(at.id,out known))return known;
            string key=SameParent(at);
            if(key==parent)return at;
            if(key==""||!index.TryGetValue(key,out at))return null;
        }
        return null;
    }
    bool LiftSort(SortState st){
        st.Clock.Stop();
        if(st.Panel==null||st.Panel.Children.Count==0||!st.View.IsAncestorOf(st.Panel))return false;
        string parent=SameParent(st.Source);
        int group=SortSection(st.Source,st.Simple);
        double offset=st.Panel.TranslatePoint(new Point(),st.View).Y+st.View.ContentVerticalOffset;
        SortBlock last=null;
        var roots=new Dictionary<string,Todo>();
        for(int i=0;i<st.Panel.Children.Count;i++){
            var row=st.Panel.Children[i] as FrameworkElement;
            var entry=row==null?null:row.Tag as Todo;
            Todo branch=null;
            if(entry!=null&&SortSection(entry,st.Simple)==group){
                branch=SortRoot(entry,parent,roots);
                roots[entry.id]=branch;
                // A completed predecessor can be hidden from the carry list.
                // Its visible children still occupy their branch's place.
            }
            if(branch==null){
                if(st.Origin>=0)break;
                st.Blocks.Clear();last=null;continue;
            }
            double y=offset+VisualTreeHelper.GetOffset(row).Y;
            if(last==null||last.Root!=branch){
                last=new SortBlock{Root=branch,First=i,Top=y};
                st.Blocks.Add(last);
            }
            if(entry==st.Source)st.Origin=st.Blocks.Count-1;
            last.Rows.Add(row);
            last.Bottom=y+row.ActualHeight;
        }
        if(st.Origin<0||st.Lift.Height<=0)return false;
        st.Active=true;
        st.Gap=st.Origin;
        st.Grip=Math.Max(0,Math.Min(st.Lift.Rows[0].ActualHeight,st.Start.Y+st.StartScroll-st.Lift.Top));
        for(int i=0;i<st.Blocks.Count;i++){
            var b=st.Blocks[i];
            b.Landing=i<=st.Origin?b.Top:b.Bottom-st.Lift.Height;
        }
        st.OldCursor=Mouse.OverrideCursor;
        if(st.Touch==null)Mouse.OverrideCursor=Cursors.SizeAll;
        ToolTipService.SetIsEnabled(st.Handle,false);
        // Use the actual rows as the drag preview. Their typography, marks,
        // spacing and metadata are retained without rasterizing the text.
        st.Handle.Background=Brushes.Transparent;
        st.Lift.Attach();
        foreach(var row in st.Lift.Rows){
            Panel.SetZIndex(row,10);
            var panel=row as Panel;
            if(panel!=null)panel.Background=LiftTint(row,st.Lift.Rows.Count==1);
        }
        st.Clock.Interval=TimeSpan.FromMilliseconds(16);
        st.View.ScrollChanged+=SortScrolled;
        return true;
    }
    Brush LiftTint(FrameworkElement row,bool single){
        var w=Math.Max(5,row.ActualWidth);var h=Math.Max(5,row.ActualHeight);
        var art=new DrawingGroup();
        using(var dc=art.Open()){
            dc.DrawRectangle(paper,null,new Rect(0,0,w,h));
            double gap=single?1:0;
            dc.DrawRoundedRectangle(selected,null,new Rect(0,gap,w,h-2*gap),single?7:2,single?7:2);
            dc.DrawRoundedRectangle(sky,null,new Rect(1,5,2.5,h-10),1.25,1.25);
        }
        return new DrawingBrush(art);
    }
    void SortScrolled(object sender,ScrollChangedEventArgs args){
        var st=sorting;
        if(st!=null&&st.Active&&st.View==sender&&args.VerticalChange!=0)PointSort(st);
    }
    static double SortShift(SortState st,int i){
        if(i>st.Origin&&i<=st.Gap)return -st.Lift.Height;
        if(i<st.Origin&&i>=st.Gap)return st.Lift.Height;
        if(i==st.Origin)return st.Blocks[st.Gap].Landing-st.Lift.Top;
        return 0;
    }
    void PointSort(SortState state){
        if(state==null||state!=sorting||state.Panning)return;
        if((state.Current-state.Start).LengthSquared>=16)state.Dragged=true;
        if(!state.Active&&!LiftSort(state)){EndSort(false);return;}
        var blocks=state.Blocks;var view=state.View;
        double offset=view.ContentVerticalOffset;
        double top=state.Current.Y+offset-state.Grip;
        // The grip follows the pointer immediately. A little hysteresis
        // around the midpoint keeps neighbours still on a hand tremor.
        double min=blocks[0].Landing,max=blocks[blocks.Count-1].Landing;
        var y=Math.Max(min,Math.Min(max,top));
        state.Lift.Motion.Y=y-state.Lift.Top;
        int old=state.Gap,next=old;
        while(next>0 && y<(blocks[next].Landing+blocks[next-1].Landing)*.5-1.4)next--;
        while(next+1<blocks.Count && y>(blocks[next].Landing+blocks[next+1].Landing)*.5+1.4)next++;
        state.Gap=next;state.Target=blocks[next].Root;state.After=next>state.Origin;
        if(next!=old){
            for(int i=Math.Min(old,next);i<=Math.Max(old,next);i++){
                if(i==state.Origin)continue;
                var block=blocks[i];double target=SortShift(state,i);
                if(block.Motion!=null&&Math.Abs(block.Motion.Y-target)<.01&&
                    Math.Abs((double)block.Motion.GetAnimationBaseValue(TranslateTransform.YProperty)-target)<.01)continue;
                block.Attach();
                block.Slide(block.Motion.Y,target,116);
            }
        }
        double edgeZone=Math.Max(16,Math.Min(34,view.ActualHeight*.16));
        double up=(edgeZone-state.Current.Y)/edgeZone;
        double down=(state.Current.Y+edgeZone-view.ActualHeight)/edgeZone;
        double speed=0;
        if(Math.Abs(state.Current.Y-state.Start.Y)>=4&&state.Current.X>=-14&&state.Current.X<=view.ActualWidth+14){
            if(up>0&&offset>0&&offset>min-1)speed=-Math.Min(650,65+up*590);
            if(down>0&&offset<view.ScrollableHeight&&offset+view.ActualHeight<blocks[blocks.Count-1].Bottom+1)
                speed=Math.Min(650,65+down*590);
        }
        state.Speed=speed;
        if(speed==0)state.Clock.Stop();
        else if(!state.Clock.IsEnabled){state.Elapsed.Restart();state.Clock.Start();}
    }

    bool CommitSort(SortState st){
        if(st.Target==null||st.Target==st.Source||st.Gap==st.Origin||
            !db.tasks.Contains(st.Source)||!db.tasks.Contains(st.Target))return false;
        var a=st.Lift;
        var b=st.Blocks[st.Gap];
        if(a.Rows[0].Parent!=st.Panel||b.Rows[0].Parent!=st.Panel)return false;
        int original=db.tasks.IndexOf(st.Source);
        ReorderEntry(st.Source,st.Target,st.After);
        if(original==db.tasks.IndexOf(st.Source))return false;
        dayRowsDirty=true;SaveState();

        // If the last visible branch straddles a page, moving it changes
        // which rows belong on this page. Refresh just that list.
        var tail=st.After?b:a;
        int boundary=tail.First+tail.Rows.Count;
        if(boundary<st.Panel.Children.Count){
            var more=st.Panel.Children[boundary] as Button;
            var refresh=more==null?null:more.Tag as Action;
            if(refresh!=null){
                refresh();
                if(!st.Simple)RepaintList();
                return true;
            }
        }
        // Preserve the ScrollViewer, search field, and every existing row.
        // No clear/rebuild cycle between the drag frame and the settled frame.
        int to=b.First+(st.After?b.Rows.Count-a.Rows.Count:0);
        var children=st.Panel.Children;
        children.RemoveRange(a.First,a.Rows.Count);
        for(int i=0;i<a.Rows.Count;i++)children.Insert(to+i,a.Rows[i]);
        if(!st.Simple)RepaintList();
        return true;
    }
    void FinishSortMotion(){
        var st=settling;if(st==null)return;
        settling=null;
        st.Clock.Stop();
        foreach(var block in st.Blocks){
            if(block.Motion==null)continue;
            block.Motion.BeginAnimation(TranslateTransform.YProperty,null);
            foreach(var row in block.Rows){
                if(row.RenderTransform!=block.Motion)continue;
                row.ClearValue(UIElement.RenderTransformProperty);
                if(block!=st.Lift)continue;
                row.ClearValue(Panel.ZIndexProperty);
                var panel=row as Panel;
                if(panel!=null)panel.Background=Brushes.Transparent;
            }
        }
    }
    void LandSort(SortState st,bool moved){
        settling=st;
        bool animated=false;
        for(int i=0;i<st.Blocks.Count;i++){
            var b=st.Blocks[i];
            if(b.Motion==null)continue;
            double remaining=b.Motion.Y-(moved?SortShift(st,i):0);
            if(Math.Abs(remaining)>.35)animated=true;
            b.Slide(remaining,0,105);
        }
        if(!animated||!SystemParameters.ClientAreaAnimation){FinishSortMotion();return;}
        st.Clock.Interval=TimeSpan.FromMilliseconds(135);
        st.Clock.Start();
    }
    void EndSort(bool commit){
        var state=sorting;if(state==null)return;
        if(commit&&!state.Panning&&(state.Active||state.Touch==null&&Math.Abs(state.Current.Y-state.Start.Y)>=4))
            PointSort(state);
        if(sorting!=state)return;
        sorting=null;
        state.Clock.Stop();
        state.View.ScrollChanged-=SortScrolled;
        if(state.Active){
            ToolTipService.SetIsEnabled(state.Handle,true);
            if(state.Touch==null)Mouse.OverrideCursor=state.OldCursor;
        }
        if(state.Touch!=null)state.Handle.ReleaseTouchCapture(state.Touch);
        else if(state.Handle.IsMouseCaptured)state.Handle.ReleaseMouseCapture();
        Hold(-1);
        if(!state.Active||!state.Dragged){
            if(state.Active)LandSort(state,false);
            if(commit&&!state.Panning&&(state.Current-state.Start).Length<=8)
                Dispatcher.BeginInvoke(new Action(()=>{if(state.Handle.IsLoaded&&db.tasks.Contains(state.Source))Edit(state.Owner,state.Source);}));
            return;
        }
        bool moved=false;
        try{
            if(commit&&state.Current.X>=-14&&state.Current.X<=state.View.ActualWidth+14)
                moved=CommitSort(state);
        }finally{LandSort(state,moved);}
    }
}
