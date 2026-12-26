using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Windows.Controls;
namespace Popbeat {
public class Tests {
 static void Img(FrameworkElement e,string fname){
  e.UpdateLayout();var target=new RenderTargetBitmap((int)Math.Ceiling(e.ActualWidth),(int)Math.Ceiling(e.ActualHeight),96,96,PixelFormats.Pbgra32);
  target.Render(e);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(target));using(var f=File.Create(fname+".png"))png.Save(f);
 }
 static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
 static void Click(Pop p,string key){
  var b=p.Find<Button>(key);
  b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 }
 [STAThread] public static int Main(){
  try {
   var frame=PlayerLocator.ThumbnailFrame(new Rect(-8,-8,1936,1056),new Rect(0,0,1920,1040),1920,1040);
   var page=new Rect(0,120,1920,920);
   var auto=PlayerLocator.Normalize(frame,page,new Rect(237,333,990,557));
   Check(Math.Round(auto.Left*1920)==237&&Math.Round(auto.Top*1040)==333&&Math.Round(auto.Height*1040)==557,"maximized browser");
   Check(PlayerLocator.Normalize(frame,page,new Rect(237,90,990,557)).IsEmpty,"partial visibility");
   Check(PlayerLocator.ThumbnailFrame(frame,Rect.Empty,1280,720).IsEmpty,"during resize");
   var a=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   var p=new Pop(true);var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(245)};
   int i=0;double min=0,max=0;
   var sample=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(14)};
   sample.Tick+=delegate{min=Math.Min(min,p.engine.Motion);max=Math.Max(max,p.engine.Motion);};
   timer.Tick+=delegate{
    try{switch(i++){
     case 0: Console.WriteLine("WPF {0} x {1}. Video windows available: {2}",p.panel.ActualWidth,p.panel.ActualHeight,Native.EdgeWindows().Count);
       Check(p.style==3 && p.floating.IsVisible,"character on startup");
       Img(p.panel,"DollPanel");Img(p.floating,"DollIdle");
       var guide=Guide.Make(p.panel);guide.ShowActivated=false;guide.Show();guide.UpdateLayout();Img(guide,"GuideTest");guide.Close();
       string root=Guide.Extract("ExtractTest");Check(root==Guide.Extract("ExtractTest"),"repeat extraction");
       Console.WriteLine("Packaged extension files: "+Directory.GetFiles(root).Length);
       Click(p,"Demo");break;
     case 1: Check(p.mode==2,"demo");p.sense.Value=160; Img(p.panel,"PanelTest");Img(p.floating,"FloatingTest");Click(p,"Lime");break;
     case 2: Check(p.style==1,"lime");Img(p.panel,"LimeTest");Img(p.floating,"Lime2");Click(p,"Pause");break;
     case 3: Check(p.paused && p.engine.Motion==0,"pause");Click(p,"Mix");break;
     case 4: Check(!p.paused&&p.mode==1,"resume");Click(p,"Character");Check(p.style==3,"restore character");Click(p,"Plain");Click(p,"Edge");break;
     case 5: Check(p.mode==0&&p.style==0,"restore");Click(p,"Hide");break;
     case 6: Check(!p.panel.IsVisible&&p.floating.IsVisible,"min");p.ShowPanel();break;
     case 7: Check(p.panel.IsVisible,"show");Img(p.panel,"PanelIdle");Console.WriteLine("Ready {0}, audio: {1}. Motion low {2}, high {3}",p.audio.Ready,p.audio.Error,min,max);
       Check(p.mirror.Connect(new WindowInteropHelper(p.panel).Handle),"DWM attach");p.SetStyle(2);break;
     case 8: Check(p.mirror.IsVisible&&p.mirror.CheckSource()&&p.mirror.Pending,"no whole window fallback");
       Check(!p.mirror.Apply(new Rect(0,0,2,2),false),"reject bounds");
       Check(p.mirror.Apply(new Rect(.1,.2,.8,.3),false),"manual crop");p.DrawFrame();break;
     case 9: Check(!p.mirror.Pending && !p.mirror.Automatic && p.mirror.Ratio>1.5,"manual ratio");Img(p.panel,"VideoTest");
       var box=p.mirror.Crop;
       Click(p,"Mirror");p.ConnectVideo(new WindowInteropHelper(p.panel).Handle);
       Check(!p.mirror.Pending && !p.mirror.Automatic && p.mirror.Crop==box,"repeat selection lost crop");
       Console.WriteLine("DWM {0} ratio {1} {2}x{3}",p.mirror.IsVisible,p.mirror.Ratio,p.mirror.Width,p.mirror.Height);
       Click(p,"AutoCrop");Check(p.mirror.Automatic&&p.mirror.Pending,"return to auto");p.panel.Hide();break;
     case 13: Check(p.style==0&&p.floating.IsVisible,"closed source fallback");Click(p,"Character");break;
     case 14: Check(p.style==3 && p.floating.IsVisible,"restore after mirror");
       timer.Stop();p.Dispose();a.Shutdown(0);Console.WriteLine("PASS");break;
    }}catch(Exception ex){Console.WriteLine(ex);timer.Stop();p.Dispose();a.Shutdown(1);}
   };sample.Start();timer.Start();return a.Run();
  }catch(Exception ex){Console.WriteLine(ex);return 2;}
 }
}
}
