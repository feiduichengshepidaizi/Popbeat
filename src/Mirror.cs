using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace Popbeat {
internal static class Native {
 [DllImport("user32.dll")] internal static extern int GetWindowLong(IntPtr h,int index);
 [DllImport("user32.dll")] internal static extern int SetWindowLong(IntPtr h,int index,int flags);
 [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
 [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr h);
 [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
 internal static string Caption(IntPtr hwnd){
  var b=new StringBuilder(512);return GetWindowText(hwnd,b,b.Capacity)>0 ? b.ToString() : "";
 }
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder t,int size);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder t,int size);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
 [DllImport("user32.dll")] static extern bool EnumWindows(Iterate call,IntPtr state);
 delegate bool Iterate(IntPtr h, IntPtr p);
 [DllImport("dwmapi.dll")] internal static extern int DwmRegisterThumbnail(IntPtr dest,IntPtr src,out IntPtr t);
 [DllImport("dwmapi.dll")] internal static extern int DwmUnregisterThumbnail(IntPtr t);
 [DllImport("dwmapi.dll")] internal static extern int DwmQueryThumbnailSourceSize(IntPtr t,out Dim s);
 [DllImport("dwmapi.dll")] internal static extern int DwmUpdateThumbnailProperties(IntPtr t,ref ThumbOptions opts);
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int item,out int val,int bytes);
 // The uncropped DWM preview omits invisible borders. Explicit rcSource
 // coordinates include them on maximized Edge windows.
 internal static Bounds SourceOffset(IntPtr target,Dim size){
  var frame=PlayerLocator.ThumbnailSource(target,size.w,size.h);
  if(frame.IsEmpty)return new Bounds();
  int x=(int)Math.Round(frame.X),y=(int)Math.Round(frame.Y);
  return new Bounds{x1=x,y1=y,x2=x+size.w,y2=y+size.h};
 }
 [StructLayout(LayoutKind.Sequential)] internal struct Dim {public int w,h;}
 [StructLayout(LayoutKind.Sequential)] internal struct Bounds {public int x1,y1,x2,y2;}
 [StructLayout(LayoutKind.Sequential,Pack=1)] internal struct ThumbOptions {
  public uint flags; public Bounds dest,source; public byte alpha;
  public int visible,clientOnly;
 }
 public static Dictionary<IntPtr,string> EdgeWindows(){
  var windows=new Dictionary<IntPtr,string>();
  EnumWindows(delegate(IntPtr h,IntPtr state){
   try{
    if(!IsWindowVisible(h)||IsIconic(h))return true;
    int cloak;
    if(DwmGetWindowAttribute(h,14,out cloak,sizeof(int))==0 && cloak!=0)return true;
    var name=new StringBuilder(512);
    if(GetClassName(h,name,name.Capacity)==0 || !name.ToString().StartsWith("Chrome_WidgetWin_"))return true;
    if(GetWindowText(h,name,name.Capacity)==0)return true;
    uint pid;GetWindowThreadProcessId(h,out pid);
    using(var wo=Process.GetProcessById((int)pid)){
     if(String.Equals(wo.ProcessName,"msedge",StringComparison.OrdinalIgnoreCase)){
       string s=name.ToString();
       windows[h]=s.Length>46?s.Substring(0,45)+"…":s;
     }
    }
   } catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
   return true;
  },IntPtr.Zero);
  return windows;
 }
}
// A live DWM thumbnail is composited by Windows. Nothing is saved from the source.
internal sealed class MirrorWindow : Window {
 IntPtr thumb,source;
 internal IntPtr SourceWindow{get{return source;}}
 internal Rect Crop {get;private set;}
 internal bool Automatic{get;private set;}
 internal bool Pending{get;private set;}
 Native.Dim pixels;
 Native.Bounds region;
 string page="";
 readonly Func<IntPtr,int,int,Rect> locate;
 bool running,rescan;
 long lastScan,lastGuard;
 int generation;
 TextBlock message;
 internal event Action Missing;
 bool reported;
 public double BrowserRatio{get{return pixels.h>0?(double)pixels.w/pixels.h:1;}}
 public double Ratio {get;private set;}
 double lastX=-1,lastY=-1,lastWidth=-1,lastHeight=-1;
 public MirrorWindow():this(PlayerLocator.Locate){}
 internal MirrorWindow(Func<IntPtr,int,int,Rect> locator){
  locate=locator;
  WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowActivated=false;ShowInTaskbar=false;Topmost=true;
  Background=Paint.Black;Cursor=System.Windows.Input.Cursors.SizeAll;Title="弹一下 · 视频小窗";
  message=new TextBlock{Text="等待视频画面",FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=13,
    TextWrapping=TextWrapping.Wrap,Foreground=Paint.White,HorizontalAlignment=HorizontalAlignment.Center,
    TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  Content=message;
  Width=212;Height=120;WindowStartupLocation=WindowStartupLocation.Manual;
  SourceInitialized+=delegate{var handle=new WindowInteropHelper(this).Handle;
   Native.SetWindowLong(handle,-20,Native.GetWindowLong(handle,-20)|0x80|0x08000000);};
  SizeChanged+=delegate{RefreshImage();};
  Closed+=delegate{Disconnect();};
 }
 public void Disconnect(){
  if(thumb!=IntPtr.Zero)Native.DwmUnregisterThumbnail(thumb);
  thumb=source=IntPtr.Zero;lastWidth=-1;generation++;rescan=false;
  Pending=true;Automatic=false;Crop=Rect.Empty;reported=false;pixels=new Native.Dim();Ratio=16.0/9;
 }
 public bool Connect(IntPtr target){
  // A redundant click must not discard a valid manual crop. A new tab or
  // changed size in the same browser window can still be selected afresh.
  if(target==source && thumb!=IntPtr.Zero && SyncSource(false) && !Pending)return true;
  var handle=new WindowInteropHelper(this).EnsureHandle();
  Disconnect();
  if(Native.DwmRegisterThumbnail(handle,target,out thumb)!=0){thumb=IntPtr.Zero;return false;}
  source=target;page=Native.Caption(source);Automatic=true;
  message.Text="正在识别视频…";
  if(!CheckSource()){Disconnect();return false;}
  return true;
 }
 public bool CheckSource(){return SyncSource(true);}
 // Size and title are cheap to guard between the slower UIA scans. A resize
 // invalidates the old crop even if the selected tab's title never changes.
 bool SyncSource(bool scan){
  lastGuard=Stopwatch.GetTimestamp();
  Native.Dim d;
  if(thumb==IntPtr.Zero||!Native.IsWindow(source)||!Native.IsWindowVisible(source)||Native.IsIconic(source)||
     Native.DwmQueryThumbnailSourceSize(thumb,out d)!=0||d.h<1||d.w<1)return false;
  bool changed=d.w!=pixels.w||d.h!=pixels.h;
  pixels=d;
  if(changed){
   Blank(Automatic?"正在识别视频…":"画面尺寸已变，请重新框选");
   generation++;lastScan=0;
   if(!Automatic)Crop=Rect.Empty;
  }
  Guard();
  if(scan && Automatic)Detect();
  return true;
 }
 void Guard(){
  if(source==IntPtr.Zero)return;
  string now=Native.Caption(source);
  if(now==page && now.Length>0){
   if(!Automatic && Pending && !Crop.IsEmpty)Apply(Crop,false);
   return;
  }
  Blank(Automatic?"请切回视频页":"请切回视频页或重新框选");
  if(Automatic && page!=now){page=now;generation++;lastScan=0;}
 }
 void Blank(string text){
  message.Text=text;
  if(Pending)return;
  Pending=true;lastWidth=-1;
  var v=new Native.ThumbOptions{flags=8,visible=0};
  if(thumb!=IntPtr.Zero)Native.DwmUpdateThumbnailProperties(thumb,ref v);
 }
 internal void Detect(bool force=false) {
  if(source==IntPtr.Zero)return;
  if(force){
   Blank("正在识别视频…");generation++;Automatic=true;
   page=Native.Caption(source);reported=false;lastScan=0;
  }
  long stamp=Stopwatch.GetTimestamp();
  if(!Automatic || page.Length==0)return;
  // A generation invalidates a result, never the busy flag. Repeated requests
  // for different windows or sizes share a single follow-up scan.
  if(running){if(lastScan==0)rescan=true;return;}
  if(lastScan!=0 && (stamp-lastScan)<Stopwatch.Frequency*.32)return;
  lastScan=stamp;running=true;rescan=false;
  var target=source;int version=generation;string title=page;var size=pixels;
  Task.Run(delegate{
   Rect box=locate(target,size.w,size.h);
   if(Dispatcher.HasShutdownStarted)return;
   Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
    running=false;
    if(!Automatic||!SyncSource(false))return;
    if(version!=generation||target!=source||title!=page){
     if(rescan)Detect();
     return;
    }
    if(box.IsEmpty||!Apply(box,true)){
     Blank("未找到视频，右键框选");
     if(!reported){reported=true;var handler=Missing;if(handler!=null)handler();}
    }
   }));
  });
 }
 internal bool Apply(Rect r,bool auto){
  if(thumb==IntPtr.Zero || r.IsEmpty || r.Width<=0 || r.Height<=0 ||
     r.X<0 || r.Y<0 || !(r.Right<=1.000001 && r.Bottom<=1.000001))return false;
  // Only DWM receives the crop. Never read, copy or store browser pixels.
  int inset=auto?1:0;
  var b=new Native.Bounds{
    x1=Math.Max(0,(int)Math.Round(r.Left*pixels.w)+inset),
    y1=Math.Max(0,(int)Math.Round(r.Top*pixels.h)+inset),
    x2=Math.Min(pixels.w,(int)Math.Round(r.Right*pixels.w)-inset),
    y2=Math.Min(pixels.h,(int)Math.Round(r.Bottom*pixels.h)-inset)};
  if(b.x2-b.x1<24 || b.y2-b.y1<16)return false;
  var offset=Native.SourceOffset(source,pixels);
  if(offset.x2<=offset.x1||offset.y2<=offset.y1)return false;
  b.x1+=offset.x1;b.x2+=offset.x1;b.y1+=offset.y1;b.y2+=offset.y1;
  if(!auto){generation++;rescan=false;page=Native.Caption(source);}
  Automatic=auto;reported=true;
  if(!Pending&&r==Crop&&b.Equals(region))return true;
  region=b;Crop=r;Pending=false;lastWidth=-1;
  Ratio=(double)(b.x2-b.x1)/(b.y2-b.y1);
  if(IsVisible)RefreshImage();
  return true;
 }
 bool RefreshImage(){
  if(thumb==IntPtr.Zero)return false;
  if(Pending)return true;
  var p=PresentationSource.FromVisual(this);
  if(p==null||p.CompositionTarget==null)return false;
  double k=p.CompositionTarget.TransformToDevice.M11;
  var opts=new Native.ThumbOptions{flags=1|2|4|8,source=region,alpha=255,visible=1,
    dest=new Native.Bounds{x2=(int)Math.Round(Width*k),y2=(int)Math.Round(Height*k)}};
  return Native.DwmUpdateThumbnailProperties(thumb,ref opts)==0;
 }
 public bool Frame(double mid,double top,double side,double motion) {
  if(thumb==IntPtr.Zero||Ratio<=0)return false;
  long stamp=Stopwatch.GetTimestamp();
  if(stamp-lastGuard>Stopwatch.Frequency*.055 && !SyncSource(false))return false;
  double nominal=side*Math.Min(1.68,1.18*Ratio);
  double w=Math.Max(48,Math.Round(nominal*Jelly.Wide(motion)));
  double h=Math.Max(32,Math.Round(nominal/Ratio*Jelly.Tall(motion)));
  double x=Math.Round(mid-w/2),y=Math.Round(top);
  if(lastX==x && lastY==y && lastWidth==w && lastHeight==h)return true;
  lastX=Left=x;lastY=Top=y;lastWidth=Width=w;lastHeight=Height=h;
  if(!IsVisible)Show();
  return RefreshImage();
 }
}
}
