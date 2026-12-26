using System;
using System.IO;
using System.Net;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Diagnostics;
namespace Popbeat{
public class Tests{
 static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
 static void CheckBounds(double side){
  var v=new Jelly(false);
  int w=(int)Math.Round(side*1.26),h=(int)Math.Ceiling(side*1.44+28);
  v.Measure(new Size(w,h));v.Arrange(new Rect(0,0,w,h));
  int left=w,top=h,right=-1,foot=-1;
  int[] levels={0,-135,-116,-90,-65,-40,-10,20,65,95,120,135};
  foreach(int t in levels)foreach(int speed in new[]{0,17,-17}){
   v.Frame(3,t*.01,0,0,speed);v.UpdateLayout();
   var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
   bmp.Render(v);var buf=new byte[w*h*4];bmp.CopyPixels(buf,w*4,0);
   int last=-1,px=0;
   for(int y=0;y<h;y++)for(int x=0;x<w;x++){
    if(buf[(y*w+x)*4+3]<64)continue;
    px++;
    left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);last=y;
   }
   Check(px>w*h*.10,"missing sprite");
   Check(last<h-2,"bottom clipped");
   if(foot<0)foot=last;
   Check(Math.Abs(foot-last)<=1,"feet moved");
   if(side==180 && Math.Abs(t)==135 && speed==0){
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
    using(var f=File.Create("char"+t+".png"))png.Save(f);
   }
  }
  Console.WriteLine("Side {0}, {1} poses, margins L={2} R={3} top={4} feet={5}",side,levels.Length*3,left,w-1-right,top,foot);
  Check(left>0 && right<w-1 && top>0,"sprite clipped");
 }
 static void Beat(Uri u,int i){
  using(var wc=new WebClient()){
   wc.Proxy=null;wc.Headers["Content-Type"]="text/plain";
   wc.Headers["Origin"]=u.GetLeftPart(UriPartial.Authority);
   var payload=i+","+TabReceiver.NowMilliseconds()+",0.98,0.73,130,1";
   wc.UploadString(u,"POST",payload);
  }
 }
 [STAThread] public static int Main(){
  try{
   var a=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   foreach(int size in new[]{72,180,440})CheckBounds(size);
   var p=new Pop(true);p.strength.Value=97;p.sense.Value=33;
   ServicePointManager.Expect100Continue=false;
   var u=new Uri(p.tab.Url+"event");
   int sent=0;double lo=0,hi=0;
   var sw=Stopwatch.StartNew();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(12)};
   timer.Tick+=delegate{
    try{
     double elapsed=sw.Elapsed.TotalMilliseconds;
     if(sent<8 && elapsed>=250+sent*60000.0/130)Beat(u,++sent);
     lo=Math.Min(lo,p.engine.Motion);hi=Math.Max(hi,p.engine.Motion);
     if(elapsed>3900){
      Console.WriteLine("Synthetic Edge events {0} sent, {1} received, {2} animated, {3} dropped, {4:F2}ms mean, {5:F2}..{6:F2}",sent,p.tabHits,p.tabDrawn,p.tabDropped,p.averageLag,lo,hi);
      Check(p.style==3&&p.tabHits==8&&p.tabDrawn==8&&p.tabDropped==0&&lo<-.8&&hi>.8,"beat animation");
      p.Pause();Check(p.engine.Motion==0 && p.engine.Velocity==0,"pause");
      timer.Stop();p.Dispose();a.Shutdown(0);
     }
    }catch(Exception e){Console.WriteLine(e);timer.Stop();p.Dispose();a.Shutdown(2);}
   };
   timer.Start();return a.Run();
  }catch(Exception e){Console.WriteLine(e);return 1;}
 }
}
}
