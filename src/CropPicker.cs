using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Popbeat {
// DWM draws its thumbnail over the WPF surface. A separate transparent popup
// keeps the selection marks above the thumbnail without copying browser pixels.
internal sealed class CropPicker : Window {
 readonly IntPtr source;
 IntPtr thumb;
 readonly Border preview=new Border{Background=Brushes.Black,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
 readonly Grid area=new Grid{Margin=new Thickness(20,0,20,0)};
 readonly TextBlock size=new TextBlock{FontSize=13,Foreground=Paint.Lime,VerticalAlignment=VerticalAlignment.Center};
 readonly Button apply;
 readonly SelectorLayer layer=new SelectorLayer();
 readonly Popup overlay;
 readonly DispatcherTimer monitor=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
 readonly Rect initial;
 Rect result=Rect.Empty;
 bool ready;

 internal static bool Pick(Window owner,IntPtr source,Rect initialNormalized,out Rect resultNormalized) {
  resultNormalized=initialNormalized;
  if(source==IntPtr.Zero||!Native.IsWindowVisible(source)||Native.IsIconic(source))return false;
  var picker=new CropPicker(owner,source,initialNormalized);
  try{
   if(picker.ShowDialog()!=true || picker.result.IsEmpty)return false;
   resultNormalized=picker.result;return true;
  } finally {picker.Release();}
 }

 CropPicker(Window owner,IntPtr selected,Rect start) {
  source=selected;initial=start;
  Title="弹一下 · 框选视频";Background=Paint.Ink("#181A1F");Foreground=Paint.White;FontSize=14;
  FontFamily=new FontFamily("Microsoft YaHei UI");WindowStyle=WindowStyle.None;
  ResizeMode=ResizeMode.NoResize;ShowInTaskbar=owner==null;UseLayoutRounding=true;Topmost=true;
  if(owner!=null && owner.IsVisible)Owner=owner;
  Rect work=SystemParameters.WorkArea;
  if(owner!=null){
   var p=PresentationSource.FromVisual(owner);
   if(p!=null && p.CompositionTarget!=null){
    var a=System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(owner).Handle).WorkingArea;
    var transform=p.CompositionTarget.TransformFromDevice;
    work=Rect.Transform(new Rect(a.X,a.Y,a.Width,a.Height),transform);
   }
  }
  Width=Math.Min(1080,work.Width*.94);Height=Math.Min(786,work.Height*.93);
  WindowStartupLocation=WindowStartupLocation.Manual;
  Left=work.Left+(work.Width-Width)/2;Top=work.Top+(work.Height-Height)/2;
  var root=new DockPanel();
  var heading=new StackPanel{Margin=new Thickness(20,14,20,12)};
  heading.Children.Add(new TextBlock{Text="框选视频画面",FontSize=20,FontWeight=FontWeights.Bold});
  heading.Children.Add(new TextBlock{Text="拖出选框，拖边缘调整大小。方向键平移，按住 Shift 微调左上角，按住 Ctrl 微调右下角。",
   TextWrapping=TextWrapping.Wrap,FontSize=13,Foreground=Paint.Muted,Margin=new Thickness(0,5,0,0)});
  DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
  var bottom=new DockPanel{Margin=new Thickness(20,14,20,16)};
  var buttons=new StackPanel{Orientation=Orientation.Horizontal};
  var reset=ActionButton("重新框选",false);reset.Click+=delegate{layer.ClearSelection();};
  var cancel=ActionButton("取消",false);cancel.Click+=delegate{DialogResult=false;};
  apply=ActionButton("确认裁剪",true);apply.IsEnabled=false;apply.Click+=delegate{Accept();};
  buttons.Children.Add(reset);buttons.Children.Add(cancel);buttons.Children.Add(apply);
  DockPanel.SetDock(buttons,Dock.Right);bottom.Children.Add(buttons);bottom.Children.Add(size);
  DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
  area.Children.Add(preview);root.Children.Add(area);
  Content=new Border{BorderThickness=new Thickness(1),BorderBrush=Paint.Gray,Child=root};
  overlay=new Popup{AllowsTransparency=true,StaysOpen=true,PlacementTarget=preview,
   Placement=PlacementMode.Relative,Child=layer,PopupAnimation=PopupAnimation.None};
  layer.Changed=delegate{
   var box=layer.Box;
   apply.IsEnabled=layer.Valid;
   size.Text=box.IsEmpty?"拖动鼠标，选中要保留的区域":layer.Valid?
     String.Format("{0:0} × {1:0} px",box.Width,box.Height):"选框过小，请再拉大一些";
  };
  PreviewKeyDown+=delegate(object obj,KeyEventArgs e){
   if(e.Key==Key.Escape){e.Handled=true;DialogResult=false;}
   else if(e.Key==Key.Enter){e.Handled=true;Accept();}
   else if(layer.Adjust(e.Key,Keyboard.Modifiers))e.Handled=true;
  };
  ContentRendered+=delegate{
   if(ready)return;
   if(Native.DwmRegisterThumbnail(new WindowInteropHelper(this).Handle,source,out thumb)!=0||!Refresh()){
    DialogResult=false;return;
   }
   ready=true;overlay.IsOpen=IsActive;monitor.Start();
  };
  monitor.Tick+=delegate{if(!Refresh())DialogResult=false;};
  Activated+=delegate{if(ready)overlay.IsOpen=true;};
  Deactivated+=delegate{overlay.IsOpen=false;};
  Closed+=delegate{Release();};
 }

 static Button ActionButton(string title,bool primary) {
  var border=new FrameworkElementFactory(typeof(Border));
  border.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));
  border.SetValue(Border.BackgroundProperty,primary?Paint.Lime:Paint.Gray);
  var content=new FrameworkElementFactory(typeof(ContentPresenter));
  content.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
  content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
  border.AppendChild(content);
  var b=new Button{Content=title,Width=primary?112:94,Height=40,Margin=new Thickness(9,0,0,0),
   Foreground=primary?Paint.Black:Paint.White,FontWeight=FontWeights.DemiBold,Cursor=Cursors.Hand,
   Template=new ControlTemplate(typeof(Button)){VisualTree=border}};
  b.IsEnabledChanged+=delegate{b.Opacity=b.IsEnabled?1:.4;};
  b.MouseEnter+=delegate{if(b.IsEnabled)b.Opacity=.83;};
  b.MouseLeave+=delegate{b.Opacity=b.IsEnabled?1:.4;};
  return b;
 }
 bool Refresh(){
  Native.Dim d;
  if(thumb==IntPtr.Zero||!Native.IsWindowVisible(source)||Native.IsIconic(source)||
    Native.DwmQueryThumbnailSourceSize(thumb,out d)!=0||d.w<32||d.h<24)return false;
  if(ready && layer.Pixels.Width==d.w && layer.Pixels.Height==d.h)return true;
  if(ready)overlay.IsOpen=false;
  double scale=Math.Min(area.ActualWidth/d.w,area.ActualHeight/d.h);
  if(scale<=0)return false;
  preview.Width=d.w*scale;preview.Height=d.h*scale;UpdateLayout();
  layer.Width=preview.ActualWidth;layer.Height=preview.ActualHeight;
  layer.SetSize(d.w,d.h,ready?Rect.Empty:initial);
  var pos=preview.TranslatePoint(new Point(),this);
  var matrix=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice;
  var a=matrix.Transform(pos);
  var b=matrix.Transform(new Point(pos.X+layer.Width,pos.Y+layer.Height));
  var opts=new Native.ThumbOptions{flags=1|4|8,visible=1,alpha=255,
    dest=new Native.Bounds{x1=(int)Math.Round(a.X),y1=(int)Math.Round(a.Y),
      x2=(int)Math.Round(b.X),y2=(int)Math.Round(b.Y)}};
  if(Native.DwmUpdateThumbnailProperties(thumb,ref opts)!=0)return false;
  if(ready && IsActive)overlay.IsOpen=true;
  return true;
 }
 void Accept(){
  if(!ready||!Refresh()||!layer.Valid)return;
  Rect r=layer.Box;Size dim=layer.Pixels;
  result=new Rect(r.Left/dim.Width,r.Top/dim.Height,r.Width/dim.Width,r.Height/dim.Height);
  DialogResult=true;
 }
 void Release(){
  ready=false;monitor.Stop();overlay.IsOpen=false;
  if(thumb!=IntPtr.Zero)Native.DwmUnregisterThumbnail(thumb);
  thumb=IntPtr.Zero;
 }

 sealed class SelectorLayer:FrameworkElement {
  const int L=1,T=2,R=4,B=8,Move=16;
  static readonly Brush tint=Paint.Ink("#A4101318"),hit=Paint.Ink("#01000000");
  static readonly Pen line=Paint.Stroke(Paint.Lime,2);
  internal Rect Box=Rect.Empty;
  internal Size Pixels;
  internal bool Valid{get{return !Box.IsEmpty && Box.Width>=32 && Box.Height>=24;}}
  internal Action Changed;
  Point anchor; Rect original;int operation;
  static double Bound(double n,double lo,double hi){return Math.Max(lo,Math.Min(hi,n));}
  internal void SetSize(int w,int h,Rect initial){
   if(IsMouseCaptured)ReleaseMouseCapture();
   Pixels=new Size(w,h);Box=Rect.Empty;
   if(!initial.IsEmpty && initial.Width>0 && initial.Height>0){
    Rect r=Rect.Intersect(initial,new Rect(0,0,1,1));
    if(!r.IsEmpty && r.Width*r.Height<.999) {
     Box=new Rect(new Point(Math.Round(r.Left*w),Math.Round(r.Top*h)),
       new Point(Math.Round(r.Right*w),Math.Round(r.Bottom*h)));
    }
   }
   if(!Valid)Box=Rect.Empty;
   Cursor=Cursors.Cross;UpdateBox();
  }
  internal void ClearSelection(){Box=Rect.Empty;UpdateBox();}
  void UpdateBox(){InvalidateVisual();Changed();}
  Point Pixel(Point p){
   return new Point(Bound(Math.Round(p.X*Pixels.Width/Width),0,Pixels.Width),
     Bound(Math.Round(p.Y*Pixels.Height/Height),0,Pixels.Height));
  }
  Rect SurfaceBox(){
   return new Rect(Box.X*Width/Pixels.Width,Box.Y*Height/Pixels.Height,
     Box.Width*Width/Pixels.Width,Box.Height*Height/Pixels.Height);
  }
  protected override void OnRender(DrawingContext d){
   var frame=new Rect(0,0,Width,Height);d.DrawRectangle(hit,null,frame);
   if(Box.IsEmpty)return;
   Rect r=SurfaceBox();
   var areas=new GeometryGroup{FillRule=FillRule.EvenOdd};
   areas.Children.Add(new RectangleGeometry(frame));areas.Children.Add(new RectangleGeometry(r));
   d.DrawGeometry(tint,null,areas);d.DrawRectangle(null,line,r);
   foreach(Point corner in new[]{r.TopLeft,r.TopRight,r.BottomLeft,r.BottomRight})
    d.DrawRectangle(Paint.Lime,null,new Rect(corner.X-3,corner.Y-3,6,6));
  }
  int Locate(Point p){
   if(!Valid)return 0;
   Rect r=SurfaceBox();if(!Rect.Inflate(r,6,6).Contains(p))return 0;
   int side=Math.Abs(r.Left-p.X)<=6?L:Math.Abs(r.Right-p.X)<=6?R:0;
   side|=Math.Abs(r.Top-p.Y)<=6?T:Math.Abs(r.Bottom-p.Y)<=6?B:0;
   return side!=0?side:r.Contains(p)?Move:0;
  }
  static Cursor Pointer(int m){
   if(m==Move)return Cursors.SizeAll;
   if(m==L||m==R)return Cursors.SizeWE;
   if(m==T||m==B)return Cursors.SizeNS;
   if(m==(L|T)||m==(R|B))return Cursors.SizeNWSE;
   return m==0?Cursors.Cross:Cursors.SizeNESW;
  }
  protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
   var p=e.GetPosition(this);
   operation=Locate(p);anchor=Pixel(p);original=Box;
   if(CaptureMouse() && operation==0)ClearSelection();
   e.Handled=true;
  }
  protected override void OnMouseMove(MouseEventArgs e){
   var p=e.GetPosition(this);
   if(IsMouseCaptured){Drag(Pixel(p));return;}
   Cursor=Pointer(Locate(p));
  }
  protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){
   if(!IsMouseCaptured)return;
   Drag(Pixel(e.GetPosition(this)));ReleaseMouseCapture();
   if(!Valid){Box=original;UpdateBox();}
   e.Handled=true;
  }
  void Drag(Point p){
   if(operation==0)Box=new Rect(anchor,p);
   else Box=Change(original,operation,p-anchor);
   UpdateBox();
  }
  Rect Change(Rect r,int op,Vector delta){
   if(op==Move)return new Rect(Bound(r.X+delta.X,0,Pixels.Width-r.Width),Bound(r.Y+delta.Y,0,Pixels.Height-r.Height),r.Width,r.Height);
   double l=(op&L)==0?r.Left:Bound(r.Left+delta.X,0,r.Right-32);
   double t=(op&T)==0?r.Top:Bound(r.Top+delta.Y,0,r.Bottom-24);
   double right=(op&R)==0?r.Right:Bound(r.Right+delta.X,r.Left+32,Pixels.Width);
   double bottom=(op&B)==0?r.Bottom:Bound(r.Bottom+delta.Y,r.Top+24,Pixels.Height);
   return new Rect(l,t,right-l,bottom-t);
  }
  internal bool Adjust(Key key,ModifierKeys mods){
   if(!Valid||IsMouseCaptured)return false;
   var delta=new Vector(key==Key.Left?-1:key==Key.Right?1:0,key==Key.Up?-1:key==Key.Down?1:0);
   if(delta.LengthSquared==0)return false;
   int mode=(mods&ModifierKeys.Shift)!=0?L|T:(mods&ModifierKeys.Control)!=0?R|B:Move;
   Box=Change(Box,mode,delta);UpdateBox();return true;
  }
 }
}
}
