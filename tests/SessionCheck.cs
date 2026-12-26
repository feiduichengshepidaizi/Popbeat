using System;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Windows;
using System.Windows.Threading;

namespace Popbeat {
public class Tests {
 static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
 static int seq;
 static void Send(Uri url,int queued,bool beat,bool live){
  using(var client=new WebClient()){
   client.Proxy=null;
   client.Headers["Content-Type"]="text/plain";
   client.Headers["Origin"]=url.GetLeftPart(UriPartial.Authority);
   var body=String.Format(CultureInfo.InvariantCulture,"{0},{1},{2},0.53,130,{3},{4}",
     ++seq,TabReceiver.NowMilliseconds(),beat?"0.96":"0",live?"1":"0",queued);
   client.UploadString(url,"POST",body);
  }
 }
 static void Snapshot(int cycle){
  GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
  using(var proc=Process.GetCurrentProcess()){
   Console.WriteLine("cycle={0} handles={1} threads={2} managedMB={3:F1} privateMB={4:F1}",
    cycle,proc.HandleCount,proc.Threads.Count,GC.GetTotalMemory(false)/1048576.0,proc.PrivateMemorySize64/1048576.0);
  }
 }
 [STAThread] public static int Main(string[] args){
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  using(var p=new Pop(true)){
   var url=new Uri(p.tab.Url+"event");
   ServicePointManager.Expect100Continue=false;
   Check(Object.ReferenceEquals(p.preview.Rig,p.floating.DrawBox.Rig),"separate character meshes");
   Check(!p.audio.Enabled,"system audio active in tab mode");
   var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(95)};
   int phase=0,cycle=0,cycles=args.Length>0?int.Parse(args[0]):2;
   p.panel.ShowInTaskbar=false;
   p.panel.Left=-12000;p.panel.Top=-12000;
   p.floating.Opacity=0;
   double best=Double.MaxValue,worst=0;
   // Exercise reconnection after a silent gap, pause, late beats, source
   // changes, hidden controls and cleanup. Run with 40 for a longer stress test.
   timer.Tick+=delegate{
    try{
     switch(phase++){
      case 0: Send(url,0,false,true);break;
      case 1: Check(p.tabLive&&p.tabHits==0,"heartbeat");Send(url,0,true,true);break;
      case 2:
       Check(p.tabDrawn==1&&p.tabHits==1&&p.engine.Animating,"first beat lost");
       best=Math.Min(best,p.averageLag);worst=Math.Max(worst,p.averageLag);
       p.Pause();Send(url,0,true,true);break;
      case 3: Check(p.paused&&p.tabHits==1&&p.engine.Motion==0,"paused beat");p.Pause();Send(url,180,true,true);break;
      case 4: Check(p.tabHits==2&&p.tabDrawn==1&&p.tabDropped==1,"late beat");Send(url,0,false,false);break;
      case 5: Check(!p.tabLive&&p.engine.Motion==0,"stop event");p.SetMode(2);p.sense.Value=130;p.SetStyle(1);break;
      case 6:
       Check(p.engine.Animating&&!p.audio.Enabled,"demo");
       p.SetStyle(3);p.panel.Hide();break;
      case 7: Check(p.floating.IsVisible&&p.engine.Animating,"hidden controls");p.SetMode(1);break;
      case 8: Check(p.audio.Enabled,"mix disabled");p.Pause();Check(!p.audio.Enabled,"pause still polls");p.SetMode(0);p.SetStyle(0);break;
      case 9: Check(!p.paused&&p.audio.Enabled,"edge meter");p.SetMode(3);p.SetStyle(3);break;
      case 10: Check(!p.audio.Enabled,"tab still polls");p.panel.Show();Send(url,25,true,true);break;
      case 11:
       Check(p.tabLive&&p.tabDrawn==1&&p.tabHits==1&&p.tabDropped==0&&p.averageLag>=25,"reconnect and queue time");
       Send(url,0,false,false);break;
      case 12:
       Check(!p.tabLive,"disconnect");
       cycle++;phase=0;
       if(cycle==1||cycle%5==0||cycle==cycles)Snapshot(cycle);
       if(cycle>=cycles){
        Console.WriteLine("PASS: {0} sessions, first-hit update {1:F0}..{2:F0} ms",cycles,best,worst);
        timer.Stop();p.Dispose();app.Shutdown(0);
       }
       break;
     }
    }catch(Exception ex){Console.WriteLine("Cycle {0}, phase {1}: {2}",cycle,phase-1,ex);timer.Stop();p.Dispose();app.Shutdown(1);}
   };
   timer.Start();return app.Run();
  }
 }
}
}
