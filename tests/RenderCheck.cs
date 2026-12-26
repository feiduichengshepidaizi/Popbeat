using System;
using System.Windows;
using System.Diagnostics;
namespace Popbeat {
 public class Tests {
  [STAThread] public static int Main(){
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   var p=new Pop(true);
   AppDomain.MonitoringIsEnabled=true;
   Action frame=delegate{
    p.engine.Step(.016,0,.55,true,130);
    p.DrawFrame();p.panel.UpdateLayout();p.floating.UpdateLayout();
   };
   for(int i=0;i<100;i++)frame();
   for(int round=0;round<3;round++){
    GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
    long size=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
    int gen0=GC.CollectionCount(0);
    var timer=Stopwatch.StartNew();
    for(int i=0;i<700;i++)frame();
    timer.Stop();
    Console.WriteLine("700 frames: {0} ms, {1} collections, {2:n0} bytes/frame",timer.ElapsedMilliseconds,GC.CollectionCount(0)-gen0,(AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-size)/700.0);
   }
   p.Dispose();app.Shutdown();return 0;
  }
 }
}
