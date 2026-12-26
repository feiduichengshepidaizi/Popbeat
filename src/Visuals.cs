using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Effects;
using System.Windows.Input;
using System.Windows.Interop;

namespace Popbeat {
internal static class Paint {
 internal static SolidColorBrush Ink(string c) { var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze();return b; }
 internal static Pen Stroke(Brush b,double w) { var p=new Pen(b,w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};p.Freeze();return p; }
 internal static readonly Brush Lime=Ink("#C3FA76"), Muted=Ink("#A8AFBA"), White=Ink("#F6F8FD"), Black=Ink("#161B1A"), Gray=Ink("#353941");
}
internal sealed class Jelly : FrameworkElement {
 static readonly Brush whiteFill=Gradient("#FCFDFF","#F1F3F9");
 static readonly Brush faceFill=Gradient("#D4FF88","#AEEF66");
 static readonly Brush rosy=Paint.Ink("#FFAD87"), grid=Paint.Ink("#235E6976"), trail=Paint.Ink("#87B0CC91"), dim=Paint.Ink("#545A6771"), glass=Paint.Ink("#3A000000");
 static readonly Pen bright=Paint.Stroke(Paint.Ink("#A6FFFFFF"),1), slim=Paint.Stroke(trail,1.6), accent=Paint.Stroke(Paint.Lime,1.9);
 static readonly Brush monitor=Paint.Ink("#323945");
 static readonly Geometry smile=FrozenGeometry("M-9 4 C-7 13 7 13 9 4");
 static readonly Geometry star=FrozenGeometry("M0 -1 C0 -.34 .27 -.08 .85 0 C.27 .09 0 .32 0 1 C0 .34 -.26 .1 -.85 0 C-.24 -.07 0 -.34 0 -1 Z");
 static readonly Pen grin=Paint.Stroke(Paint.Black,3.4);
 static readonly Drawing dots=DrawGrid();
 static Drawing DrawGrid(){
  var drawing=new DrawingGroup();
  using(var d=drawing.Open()){
   for(int i=-10;i<=10;i++)for(int j=-4;j<=4;j++){
    if((j< -2&&i< -2)||(j>2&&i>4)||(j<-2&&i>5))continue;
    d.DrawEllipse(grid,null,new Point(16*i,16*j),1,1);
   }
  }
  drawing.Freeze();return drawing;
 }
 static Brush Gradient(string a,string b) {var p=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a),(Color)ColorConverter.ConvertFromString(b),88); p.Freeze();return p;}
 static Geometry FrozenGeometry(string data) {var g=Geometry.Parse(data);g.Freeze();return g;}
 double motion,pulse,level,velocity;
 internal readonly Lazy<Character> Rig;
 Viewport3DVisual view;
 protected override int VisualChildrenCount {get{return skin==3 && view!=null?1:0;}}
 protected override Visual GetVisualChild(int index){
  if(index==0&&skin==3&&view!=null)return view;
  throw new ArgumentOutOfRangeException("index");
 }
 int skin;
 readonly bool preview;
 public Jelly(bool isPreview,Lazy<Character> rig=null) {
  Rig=rig??new Lazy<Character>(()=>new Character());
  preview=isPreview;IsHitTestVisible=!isPreview;
 }
 public void Frame(int style, double m, double p, double l,double speed=0) {
  if(skin==style && Math.Abs(motion-m)<.0004 && (style!=3 || Math.Abs(velocity-speed)<.02)
   && (!preview || (Math.Abs(pulse-p)<.007 && Math.Abs(level-l)<.007)))return;
  if(skin!=style){
   if(skin==3)RemoveVisualChild(view);
   skin=style;
   if(skin==3){
    if(view==null)view=Rig.Value.CreateView();
    AddVisualChild(view);
   }
  }
  motion=m;pulse=p;level=l;velocity=speed;InvalidateVisual();
 }
 internal static double Wide(double motion) {return 1-.078*motion;}
 internal static double Tall(double motion) {return 1+.235*motion;}
 void Spark(DrawingContext d, double x, double y, double size, Brush brush) {
  d.PushTransform(new MatrixTransform(size,0,0,size,x,y));
  d.DrawGeometry(brush,null,star);d.Pop();
 }
 protected override void OnRender(DrawingContext d) {
  double w=ActualWidth,h=ActualHeight;
  if(w<1 || h<1)return;
  double mid=w*.5, y=preview?36:10;
  double baseWidth=preview?(skin==2?145:81):w/1.26;
  double bw=baseWidth*Wide(motion), bh=baseWidth*(skin==2?.57:1.081)*Tall(motion);
  double x=mid-bw/2;
  if(skin==3){
   double height=preview?103:baseWidth*1.036;
   double ground=preview?151:10+baseWidth*Placement.Ground;
   Rig.Value.Pose(view,mid,ground,height,motion,velocity);
   bw=height*(.94-.11*motion);bh=height*(1+(motion<0?.348:.225)*motion);y=ground-bh;
  }
  if(preview) {
   d.PushTransform(new TranslateTransform(mid,h*.5));d.DrawDrawing(dots);d.Pop();
   d.DrawEllipse(glass,null,new Point(mid,151),skin==3?37-motion*6:bw*.48+motion*9,skin==3?3.7-motion:3.4+motion*.7);
   Spark(d,mid-101,81+4*motion,6.5+pulse*2.4,Paint.Lime);
   Spark(d,mid+94,54-3*motion,9+2*pulse,Paint.Lime);
   Spark(d,mid+108,67-motion*3,3.6,trail);
   Spark(d,mid-81,121,3.6,trail);
   double ext=.5*bw+13;
   for(int q=-1;q<=1;q+=2) {
    double dx=mid+ext*q, dy=y+bh*.58;
    d.DrawLine(slim,new Point(dx,dy-10),new Point(dx+1*q,dy+7));
    d.DrawLine(accent,new Point(dx+6*q,dy-2),new Point(dx+7*q,dy+5+pulse*5));
   }
   for(int i=0;i<14;i++) {
    double magnitude=Math.Max(level*.95,pulse);
    double x2=w-16-(13-i)*4;
    double amp=i/14.0<magnitude ? 4+(7+4*Math.Sin(i*3.9+5*pulse))*magnitude : 4;
    d.DrawRoundedRectangle(i/14.0<magnitude ? Paint.Lime:dim,null,new Rect(x2,21-amp/2,2.3,amp),1,1);
   }
  }
  if(skin==3)return;
  double r=baseWidth*(skin==1?.28:.052);
  if(preview)d.DrawRoundedRectangle(glass,null,new Rect(x,y+4,bw,bh),r,r);
  d.DrawRoundedRectangle(skin==1?faceFill:skin==2?monitor:whiteFill,skin==2?slim:bright,new Rect(x,y,bw,bh),r,r);
  if(skin==1) {
   d.PushTransform(new MatrixTransform(bw/100,0,0,bh/100,mid,y+bh*.5));
   for(int q=-1;q<=1;q+=2) {
    d.DrawEllipse(Paint.Black,null,new Point(q*17,-5),5.2,9.2);
    d.DrawEllipse(rosy,null,new Point(q*29,6),6,3.2);
   }
   d.DrawGeometry(null,grin,smile);d.Pop();
  } else if(skin==2) {
   d.PushTransform(new MatrixTransform(bw/100,0,0,bh/65,mid,y+bh*.5));
   d.DrawGeometry(Paint.Lime,null,play);
   d.DrawRoundedRectangle(dim,null,new Rect(-39,23,78,2),1,1); d.DrawRoundedRectangle(Paint.Lime,null,new Rect(-39,23,43,2),1,1);
   d.Pop();
  }
 }
 static readonly Geometry play=FrozenGeometry("M -5 -10 L9 -1 L-5 8 Z");
}
internal class Floater : Window {
 public readonly Jelly DrawBox;
 double lastMid=double.NaN,lastTop,lastSide;
 protected override void OnSourceInitialized(EventArgs e){
  base.OnSourceInitialized(e);var h=new WindowInteropHelper(this).Handle;
  Native.SetWindowLong(h,-20,Native.GetWindowLong(h,-20) | 0x80 | 0x08000000);
 }
 internal Floater(Lazy<Character> rig=null){
  DrawBox=new Jelly(false,rig);
  Title="弹一下 · 桌面小窗"; ResizeMode=ResizeMode.NoResize;WindowStyle=WindowStyle.None;
  ShowInTaskbar=false;ShowActivated=false;Topmost=true;AllowsTransparency=true;
  Background=Brushes.Transparent;Content=DrawBox;Cursor=Cursors.SizeAll;
  DrawBox.Effect=new DropShadowEffect{Opacity=.24,Direction=270,ShadowDepth=3,BlurRadius=11,Color=Colors.Black};
  WindowStartupLocation=WindowStartupLocation.Manual;
 }
 public void Place(double mid,double top,double side){
  if(mid==lastMid && top==lastTop && side==lastSide)return;
  lastMid=mid;lastTop=top;lastSide=side;
  Width=side*1.26; Height=side*1.44+28;Left=mid-Width*.5;Top=top-10;
 }
}
}
