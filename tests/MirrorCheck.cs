using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Popbeat {
// Real DWM thumbnails of two off-screen WPF windows. The locator deliberately
// waits so resize and source changes can race a scan without launching Edge.
public class Tests {
 [DllImport("user32.dll")] static extern IntPtr GetThreadDpiAwarenessContext();
 static IntPtr Context(){
  try{return GetThreadDpiAwarenessContext();}catch(EntryPointNotFoundException){return IntPtr.Zero;}
 }
 static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
 static void Pump(){
  var frame=new DispatcherFrame();
  Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
   new Action(delegate{frame.Continue=false;}));
  Dispatcher.PushFrame(frame);Thread.Sleep(4);
 }
 static long Until(Func<bool> done,string why){
  var t=Stopwatch.StartNew();
  while(!done()){Check(t.ElapsedMilliseconds<3500,why);Pump();}
  return t.ElapsedMilliseconds;
 }
 static Window Source(string title){
  var w=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
   Width=440,Height=260,Title=title,ShowActivated=false,ShowInTaskbar=false,
   WindowStartupLocation=WindowStartupLocation.Manual,Left=-12000,Top=-12000};
  w.Show();w.UpdateLayout();return w;
 }
 [STAThread] public static int Main(){
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  var gate=new ManualResetEventSlim(false);
  try{
   var one=Source("source one");var two=Source("source two");
   var first=new WindowInteropHelper(one).Handle;
   var second=new WindowInteropHelper(two).Handle;
   int calls=0,busy=0,overlap=0,width=0,height=0;
   Rect valid=new Rect(.15,.25,.70,.50),manual=new Rect(.20,.35,.50,.40);
   var mirror=new MirrorWindow(delegate(IntPtr hwnd,int w,int h){
    if(Interlocked.Increment(ref busy)>1)Interlocked.Increment(ref overlap);
    Interlocked.Increment(ref calls);
    gate.Wait(5000);width=w;height=h;
    Interlocked.Decrement(ref busy);
    return hwnd==second?valid:new Rect(.10,.10,.40,.40);
   });
   Func<bool> frame=delegate{return mirror.Frame(-11000,-11000,160,0);};
   Check(mirror.Connect(first)&&frame(),"first thumbnail");
   Until(()=>Volatile.Read(ref calls)==1,"scan did not start");
   for(int i=0;i<12;i++)mirror.Detect(true);
   Check(mirror.Connect(second)&&frame(),"replace source while busy");
   for(int i=0;i<12;i++)mirror.Detect(true);
   gate.Set();
   Until(()=>!mirror.Pending,"latest scan did not complete");
   Check(mirror.Crop==valid && calls==2 && overlap==0,"overlapping or stale scan");
   Console.WriteLine("24 forced requests across two windows: {0} scans, {1} concurrent overlaps",calls,overlap);
   var before=Context();
   var offset=Native.SourceOffset(second,new Native.Dim{w=width,h=height});
   Check(offset.x2-offset.x1==width && offset.y2-offset.y1==height,"thumbnail size");
   Check(before==Context(),"DPI context leaked on valid crop");
   Check(PlayerLocator.ThumbnailSource(second,width+100,height+100).IsEmpty,"resize mismatch");
   Check(before==Context(),"DPI context leaked on invalid crop");
   var maximized=PlayerLocator.ThumbnailFrame(new Rect(-2572,-12,2584,1464),
    new Rect(-2560,0,2560,1440),2560,1440);
   Check(maximized==new Rect(-2560,0,2560,1440),"negative monitor origin");
   Console.WriteLine("DPI context preserved on valid and invalid frames, negative monitor origin OK");
   Check(mirror.Apply(manual,false)&&mirror.Connect(second),"manual crop reselect");
   Check(!mirror.Pending&&!mirror.Automatic&&mirror.Crop==manual,"manual crop was lost");
   two.Title="title changed";
   Until(()=>frame()&&mirror.Pending,"title change did not hide crop");
   two.Title="source two";
   Until(()=>frame()&&!mirror.Pending,"title did not restore crop");
   Check(mirror.Crop==manual,"restored wrong crop");
   two.Width+=140;two.UpdateLayout();
   long delay=Until(()=>frame()&&mirror.Pending,"resize did not blank thumbnail");
   Check(mirror.Crop.IsEmpty&&!mirror.Automatic,"resized manual crop was reused");
   Console.WriteLine("Manual crop survives reselect and title restoration, resize blanked after {0} ms",delay);
   gate.Reset();mirror.Detect(true);
   Until(()=>Volatile.Read(ref busy)==1,"second scan did not start");
   two.Width+=130;two.UpdateLayout();Pump();
   gate.Set();
   Until(()=>Volatile.Read(ref busy)==0,"stale scan did not return");
   for(int i=0;i<10;i++)Pump();
   Check(mirror.Pending&&mirror.Crop.IsEmpty,"stale box committed after resize");
   Check(mirror.CheckSource(),"source unavailable");
   Until(()=>!mirror.Pending,"new size not detected");
   Check(mirror.Crop==valid&&overlap==0,"latest size not committed");
   Console.WriteLine("Stale detection rejected, latest size restored, PASS");
   mirror.Close();one.Close();two.Close();return 0;
  }catch(Exception e){Console.WriteLine(e);return 1;}
  finally{gate.Set();app.Shutdown();}
 }
}
}
