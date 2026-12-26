using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;
using System.Reflection;
using System.Threading;
using Forms=System.Windows.Forms;
using Shapes=System.Windows.Shapes;

[assembly:AssemblyTitle("弹一下 · Popbeat")]
[assembly:AssemblyDescription("桌面悬浮窗跟随 Edge 或系统声音弹跳")]
[assembly:AssemblyVersion("1.3.0.1")]

namespace Popbeat {
internal sealed class Pop : IDisposable {
 internal Window panel;
 internal Floater floating;
 internal MirrorWindow mirror;
 internal readonly Jelly preview=new Jelly(true);
 internal readonly BounceEngine engine=new BounceEngine();
 internal EdgeAudio audio;
 internal int mode=3,style=3;
 internal TabReceiver tab;
 internal int tabHits,tabDrawn,tabDropped;
 internal double measured,level,averageLag,lastPacket=-10;
 internal bool tabLive;
 internal bool paused;
 internal double side=180,mid,top;
 internal Slider strength,sense;
 int bpm=130,sensitivity=56;
 bool changing,testing,disposing,grabbed,dragged,hasStarted;
 double last,lastCheck,lastLoud=-10,dpi,startLeft,startTop,lastUi,notifyUntil;
 System.Drawing.Point startCursor;
 string notice="";
 Stopwatch watch=new Stopwatch();
 DispatcherTimer clock;
 Forms.NotifyIcon tray;
 Forms.MenuItem trayPause;
 System.Drawing.Icon appIcon;
 Brush current=Paint.Ink("#343941");
 Brush amber=Paint.Ink("#FFCD8B");
 Button[] sources,skins;
 readonly string prefs=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Popbeat","prefs.txt");
 internal T Find<T>(string name) where T:class {return panel.FindName(name) as T;}
 Button B(string name){return Find<Button>(name);}
 TextBlock T(string name){return Find<TextBlock>(name);}
 static Stream Asset(string name){return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);}
 internal Pop(bool test){
  testing=test;
  using(var s=Asset("Panel.xaml"))panel=(Window)XamlReader.Load(s);
  var im=new BitmapImage();im.BeginInit();
  using(var st=Asset("brand")){im.StreamSource=st; im.CacheOption=BitmapCacheOption.OnLoad; im.EndInit();}
  im.Freeze();panel.Icon=im;Find<Image>("Brand").Source=im;
  Application.Current.MainWindow=panel;
  floating=new Floater(preview.Rig);mirror=new MirrorWindow();
  Hook(floating);Hook(mirror);
  Find<Grid>("Preview").Children.Add(preview);
  var header=Find<Grid>("Header");
  header.MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){if(e.LeftButton==MouseButtonState.Pressed)panel.DragMove();};
  panel.Closed+=delegate{ if(!disposing)Application.Current.Shutdown(); };
  panel.KeyDown+=delegate(object o,KeyEventArgs e){if(e.Key==Key.Escape){panel.Hide();e.Handled=true;}};
  Find<Grid>("Stage").MouseLeftButtonDown+=delegate{TestKick();};
  B("Minimize").Click+=delegate{panel.WindowState=WindowState.Minimized;};
  B("Addon").Click+=delegate{Guide.Show(panel);};
  B("Exit").Click+=delegate{panel.Close();};
  B("Hide").Click+=delegate{panel.Hide();};
  B("Pause").Click+=delegate{Pause();};
  B("Choose").Click+=delegate{SelectEdge(B("Choose"));};
  B("PickCrop").Click+=delegate{AdjustCrop();};
  B("AutoCrop").Click+=delegate{AutoCrop();};
  mirror.Missing+=delegate{if(style==2)Notify("未识别到完整视频，请点「框选画面」");};
  B("ConnectTab").Click+=delegate{OpenTab();};
  sources=new[]{B("Edge"),B("Mix"),B("Demo"),B("Tab")};
  B("Tab").Click+=delegate{SetMode(3);if(!tabLive)OpenTab();};
  skins=new[]{B("Plain"),B("Lime"),B("Mirror"),B("Character")};
  for(int i=0;i<sources.Length-1;i++){
   int index=i;
   sources[i].Click+=delegate{SetMode(index);};
  }
  for(int i=0;i<skins.Length;i++){
   int index=i;
   skins[i].Click+=delegate{if(index==style)return;if(index==2)SelectEdge(skins[2]);else SetStyle(index);};
  }
  strength=Find<Slider>("Strength");sense=Find<Slider>("Sense");
  strength.ValueChanged+=delegate{SliderText();};
  sense.ValueChanged+=delegate{if(!changing){if(mode==2)bpm=(int)sense.Value;else sensitivity=(int)sense.Value;SliderText();}};
  if(!test)LoadPrefs();
  SetMode(mode);SetStyle(style);
  panel.WindowStartupLocation=WindowStartupLocation.Manual;
  var work=SystemParameters.WorkArea;
  double scale=Math.Min(1,Math.Min((work.Height-26)/642,(work.Width-20)/420));
  if(scale<1)Find<Border>("RootBox").LayoutTransform=new ScaleTransform(Math.Max(.55,scale),Math.Max(.55,scale));
  panel.Left=work.Left+(work.Width-420*scale)*.5-Math.Min(82,Math.Max(0,(work.Width-740)/3));
  panel.Top=work.Top+Math.Max(0,(work.Height-600*scale)/2);
  panel.ShowActivated=!test;
  panel.Show();panel.UpdateLayout();
  dpi=PresentationSource.FromVisual(panel).CompositionTarget.TransformToDevice.M11;
  panel.Top=work.Top+Math.Max(0,(work.Height-panel.ActualHeight)/2);
  PlaceDefault();
  if(!test)CreateTray();
  audio=new EdgeAudio(mode<2);
  tab=new TabReceiver();tab.Sensitivity=sensitivity;
  tab.Sample+=ReceiveTab;
  watch.Start();
  clock=new DispatcherTimer(DispatcherPriority.Render);
  clock.Tick+=Frame;Schedule();clock.Start();
  hasStarted=true;
  DrawFrame();floating.Show();
  UpdateStatus();
 }
 static double Limit(double v,double lo,double hi) {return Math.Max(lo,Math.Min(hi,v));}
 void LoadPrefs(){
  try{
   if(!File.Exists(prefs))return;
   string[] p=File.ReadAllLines(prefs);
   if(p.Length!=6)return;
   var v=Array.ConvertAll(p,Int32.Parse);
   mode=v[0]==1?1:3;
   // Keep saved skins across upgrades. A video source requires a fresh window choice.
   if(v[1]==0 || v[1]==1 || v[1]==3)style=v[1];
   strength.Value=Limit(v[2],10,135);sensitivity=(int)Limit(v[3],0,100);
   bpm=(int)Limit(v[4],60,210);side=Limit(v[5],72,440);
  }catch(Exception){}
 }
 void SavePrefs(){
  try{
   Directory.CreateDirectory(Path.GetDirectoryName(prefs));
   File.WriteAllLines(prefs,Array.ConvertAll(new int[]{mode,style,(int)strength.Value,sensitivity,bpm,(int)side},x=>x.ToString()));
  }catch(Exception){}
 }
 internal void PlaceDefault(){
  var wa=SystemParameters.WorkArea;
  double safe=style==2?.98:style==3?.63:.61;
  top=wa.Top+Math.Max(48,wa.Height*.18);
  mid=wa.Right-48-side*safe;
  if(mid-side*safe<panel.Left+panel.ActualWidth+10){mid=wa.Right-side*safe-12;top=wa.Top+20;}
  Constrain(wa);DrawFrame();
 }
 Rect CurrentArea(){
  return WorkArea(new System.Drawing.Point((int)Math.Round(mid*dpi),(int)Math.Round((top+side*.7)*dpi)));
 }
 Rect WorkArea(System.Drawing.Point p){
  var a=Forms.Screen.FromPoint(p).WorkingArea;
  return new Rect(a.Left/dpi,a.Top/dpi,a.Width/dpi,a.Height/dpi);
 }
 void Constrain(Rect wa){
  Placement.Constrain(wa,style,ref side,ref mid,ref top);
  T("SizeNote").Text=(int)side+" px";
 }
 void CreateTray(){
  using(var stream=Asset("appicon"))using(var ico=new System.Drawing.Icon(stream,32,32))appIcon=(System.Drawing.Icon)ico.Clone();
  tray=new Forms.NotifyIcon{Text="弹一下 · 双击打开控制面板",Icon=appIcon};
  tray.DoubleClick+=delegate{ShowPanel();};
  var menu=new Forms.ContextMenu();
  menu.MenuItems.Add("打开面板",delegate{ShowPanel();});
  trayPause=menu.MenuItems.Add("暂停弹跳",delegate{Pause();});
  menu.MenuItems.Add("小窗归位",delegate{PlaceDefault();});
  menu.MenuItems.Add("-");
  menu.MenuItems.Add("退出",delegate{panel.Close();});
  tray.ContextMenu=menu;tray.Visible=true;
 }
 internal void ShowPanel(){
  if(!panel.IsVisible)panel.Show();panel.WindowState=WindowState.Normal;panel.Activate();
 }
 void TestKick(){
  if(paused)Pause();last=watch.Elapsed.TotalSeconds;engine.Kick();Schedule();
 }
 internal void Pause(){
  paused=!paused;engine.Reset();
  audio.SetEnabled(!paused&&mode<2);last=watch.Elapsed.TotalSeconds;
  T("PauseText").Text=paused?"继续":"暂停";
  Find<Shapes.Path>("PauseMark").Data=Geometry.Parse(paused?"M0 0 L10 6 L0 12 Z":"M0 0 H3 V12 H0 Z M7 0 H10 V12 H7 Z");
  if(trayPause!=null)trayPause.Text=paused?"继续弹跳":"暂停弹跳";
  Schedule();DrawFrame();UpdateStatus();
 }
 void Tabs(Button[] list,int selected){
  for(int i=0;i<list.Length;i++){
   list[i].Background=i==selected?current:Brushes.Transparent;
   list[i].Foreground=i==selected?Paint.Lime:Paint.Muted;
   list[i].FontWeight=i==selected?FontWeights.DemiBold:FontWeights.Normal;
  }
 }
 internal void SetMode(int m){
  mode=m;
  B("ConnectTab").Visibility=mode==3?Visibility.Visible:Visibility.Collapsed;
  engine.Reset();lastLoud=-10;
  changing=true;
  Tabs(sources,mode); T("SenseName").Text=mode==2?"演示速度":"灵敏度";
  sense.Maximum=mode==2?210:100;sense.Minimum=mode==2?60:0;sense.Value=mode==2?bpm:sensitivity;
  changing=false;SliderText();
  if(hasStarted){
   if(paused)Pause();
   audio.SetEnabled(mode<2);last=watch.Elapsed.TotalSeconds;Schedule();DrawFrame();UpdateStatus();
  }
 }
 void SliderText(){
  if(tab!=null)tab.Sensitivity=sensitivity;
  T("Val1").Text=((int)strength.Value)+"%";
  T("Val2").Text=mode==2?bpm+" BPM":sensitivity+"%";
 }
 internal void SetStyle(int index){
  style=index;Tabs(skins,index);
  Find<StackPanel>("CropTools").Visibility=index==2?Visibility.Visible:Visibility.Collapsed;
  T("SizeNote").Visibility=index==2?Visibility.Collapsed:Visibility.Visible;
  T("SizeNote").Text=(int)side+" px";
  if(!hasStarted)return;
  if(index==2)floating.Hide();else{
    mirror.Hide();mirror.Disconnect();
    if(!floating.IsVisible)floating.Show();
  }
  Constrain(CurrentArea());
  if(!paused && mode!=3){last=watch.Elapsed.TotalSeconds;engine.Kick();}
  Schedule();DrawFrame();
 }
 void SelectEdge(Button button){
  var windows=Native.EdgeWindows();
  if(windows.Count==0){
   Notify("请先打开 Edge 窗口，并保持它未最小化");return;
  }
  var menu=new ContextMenu{PlacementTarget=button,Placement=PlacementMode.Bottom,FontFamily=panel.FontFamily,FontSize=13};
  foreach(var w in windows){
   IntPtr target=w.Key;
   if(windows.Count==1){ConnectVideo(target);return;}
   Add(menu,w.Value.Replace("_","__"),delegate{ConnectVideo(target);});
  }
  menu.IsOpen=true;
 }
 internal void ConnectVideo(IntPtr target){
  if(mirror.Connect(target)){
   if(style==2 && !mirror.Pending){
    Notify(mirror.Automatic?"已连接当前视频窗口":"已保留手动选区");return;
   }
   SetStyle(2);Notify("正在定位播放器，右键小窗可重新框选");
  }
  else {SetStyle(0);Notify("未能连接视频，请先恢复 Edge 窗口");}
 }
 void AutoCrop(){
  if(style!=2)return;
  mirror.Detect(true);Notify("正在重新识别播放器");
 }
 void AdjustCrop(){
  if(style!=2)return;
  IntPtr source=mirror.SourceWindow;
  string title=Native.Caption(source);
  Rect box;
  mirror.Topmost=false;
  try{
   var owner=panel.IsVisible && panel.WindowState==WindowState.Normal?panel:mirror;
   if(!CropPicker.Pick(owner,source,mirror.Pending?Rect.Empty:mirror.Crop,out box))return;
   if(style!=2 || source!=mirror.SourceWindow || title!=Native.Caption(source) ||
      !mirror.CheckSource() || !mirror.Apply(box,false)){
     Notify("视频页已变，请重新选择画面");return;
   }
   DrawFrame();Notify("已固定选区，点击「自动识别」可恢复跟随");
  }finally{mirror.Topmost=true;}
 }
 static void Add(ContextMenu cm,string title,Action handler){
  var item=new MenuItem{Header=title};item.Click+=delegate{handler();};cm.Items.Add(item);
 }
 void Hook(Window w){
  w.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
   e.Handled=true;if(e.ClickCount>1){grabbed=false;w.ReleaseMouseCapture();ShowPanel();return;}
   startLeft=mid;startTop=top;startCursor=Forms.Cursor.Position;
   dragged=false;grabbed=w.CaptureMouse();
  };
  w.MouseMove+=delegate(object sender,MouseEventArgs e){
   if(!grabbed || !w.IsMouseCaptured)return;
   var pos=Forms.Cursor.Position;double x=(pos.X-startCursor.X)/dpi, y=(pos.Y-startCursor.Y)/dpi;
   if(!dragged && Math.Abs(x)+Math.Abs(y)<3)return;
   dragged=true;mid=startLeft+x;top=startTop+y;DrawFrame();
  };
  w.MouseLeftButtonUp+=delegate{
   if(!grabbed)return;grabbed=false;w.ReleaseMouseCapture();
   Constrain(dragged?WorkArea(Forms.Cursor.Position):CurrentArea());
   if(!dragged)TestKick();DrawFrame();
  };
  w.LostMouseCapture+=delegate{
   if(!grabbed)return;
   grabbed=false;Constrain(CurrentArea());DrawFrame();
  };
  w.MouseWheel+=delegate(object sender,MouseWheelEventArgs e){
   Placement.Resize(CurrentArea(),style,Math.Pow(1.09,e.Delta/120.0),ref side,ref mid,ref top);
   T("SizeNote").Text=(int)side+" px";
   DrawFrame();e.Handled=true;
  };
  w.MouseRightButtonUp+=delegate{
   var cm=new ContextMenu{PlacementTarget=w,Placement=PlacementMode.MousePoint,FontSize=13,FontFamily=panel.FontFamily};
   Add(cm,"打开面板",ShowPanel);Add(cm,paused?"继续弹跳":"暂停弹跳",Pause);
   if(style!=3)Add(cm,"切换到吐舌团子",delegate{SetStyle(3);});
   if(w==mirror){
    cm.Items.Add(new Separator());
    Add(cm,"框选画面…",AdjustCrop);
    Add(cm,"自动识别视频",AutoCrop);
   }
   Add(cm,"小窗归位",PlaceDefault);cm.Items.Add(new Separator());
   Add(cm,"退出弹一下",delegate{panel.Close();});cm.IsOpen=true;
  };
  w.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
   if(!disposing&&!Application.Current.Dispatcher.HasShutdownStarted){e.Cancel=true;panel.Dispatcher.BeginInvoke(new Action(delegate{ShowPanel();}));}
  };
 }
 void Notify(string msg){
  notice=msg;notifyUntil=watch.Elapsed.TotalSeconds+5;UpdateStatus();
 }
 internal void OpenTab(){
  if(tab==null || tab.Url==""){Notify("本机连接没有启动，请重启工具");return;}
  if(mode!=3)SetMode(3);
  if(tabLive){Notify("请先在 Edge 停止当前共享，再选择其他标签页");return;}
  try{
   string edge=null;
   foreach(string dir in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)}){
    var file=Path.Combine(dir,@"Microsoft\Edge\Application\msedge.exe");
    if(File.Exists(file)){edge=file;break;}
   }
   if(edge==null)throw new FileNotFoundException();
   Process.Start(new ProcessStartInfo{FileName=edge,Arguments=tab.Url,UseShellExecute=false});
   Notify("选中播放视频的标签页，并勾选共享标签页音频");
  }catch(Exception){Notify("无法打开 Microsoft Edge，请检查浏览器是否已安装");}
 }
 void ReceiveTab(long stamp,double force,double amplitude,double speed,bool active){
  if(disposing || panel.Dispatcher.HasShutdownStarted)return;
  panel.Dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(delegate{
    if(disposing)return;
    if(active && !tabLive){
     tabHits=tabDrawn=tabDropped=0;averageLag=0;
     if(mode==3){engine.Reset(); lastLoud=-10;}
    }
    lastPacket=watch.Elapsed.TotalSeconds;tabLive=active;level=amplitude;measured=speed;
    if(!active){
     if(mode==3){engine.Reset();lastLoud=-10;DrawFrame();Schedule();UpdateStatus();}
     return;
    }
    if(mode!=3 || paused)return;
    if(amplitude>.002)lastLoud=lastPacket;
    if(force>0){
     tabHits++;
     long lag=Math.Max(0L,TabReceiver.NowMilliseconds()-stamp);
     if(lag>=180){tabDropped++;return;}
     // Advance the outgoing pose only up to the actual arrival time. Paint
     // immediately so the first hit after silence never waits for the idle timer.
     engine.Step(lastPacket-last,0,sensitivity*.01,false,bpm);
     last=lastPacket;
     engine.TabHit(force,measured,lag*.001);tabDrawn++;
     averageLag+=(lag-averageLag)/tabDrawn;
     DrawFrame();Schedule();
    }
  }));
 }
 void Schedule(){
  bool animate=!paused&&(mode!=3||engine.Animating);
  // Keep a light video guard even during pause. Beats wake the UI directly.
  int ms=animate?15:style==2?56:(paused||!tabLive)?250:125;
  var interval=TimeSpan.FromMilliseconds(ms);
  if(clock.Interval!=interval)clock.Interval=interval;
 }
 void Frame(object sender,EventArgs args){
  double t=watch.Elapsed.TotalSeconds,dt=t-last;last=t;
  if(tabLive && t-lastPacket>1.35){tabLive=false;measured=level=0;if(mode==3)engine.Reset();}
  double peak=mode==1?audio.MixPeak:mode==0?audio.EdgePeak:0;
  if(peak>.001)lastLoud=t;
  if(!paused)engine.Step(dt,peak,sensitivity*.01,mode==2,bpm);
  if(t-lastCheck>.42){
   lastCheck=t;
   if(style==2&&!mirror.CheckSource()){SetStyle(0);Notify("Edge 已关闭或最小化，已恢复白块");}
  }
  if(t-lastUi>.12 && panel.IsVisible && panel.WindowState!=WindowState.Minimized){UpdateStatus();lastUi=t;}
  DrawFrame();Schedule();
 }
 void UpdateStatus(){
  double t=watch.Elapsed.TotalSeconds;
  bool loud=t-lastLoud<.65;
  string label,sub;
  Brush color=Paint.Lime;
  if(paused){label="已暂停";color=Paint.Muted;sub="点击继续或轻点小窗";}
  else if(mode==2){label="节拍演示";sub="无声演示 · "+bpm+" BPM";}
  else if(mode==3){
   label=!tabLive?"等待连接":loud?"单页跟拍":"已连 · 等待声音";
   sub=!tabLive?(tab.Error!=""?tab.Error:"只跟随选中的视频"):!loud?"等待播放":measured>0?Math.Round(measured)+" BPM":"检测节拍中";
   if(!loud||!tabLive)color=Paint.Muted;
  }
  else if(!audio.Ready){label=t<.65?"连接中":"暂无输出";sub=t<.65?"正在检查播放设备":"没有播放设备，可用 Edge 单页";color=amber;}
  else if(mode==0){label=loud?"跟随 Edge":"等待 Edge";sub=loud?"正在跟随浏览器音量":"请在 Edge 播放有声视频";if(!loud)color=Paint.Muted;}
  else{label=loud?"跟随系统":"等待播放";sub=loud?"正在跟随所有播放声音":"请播放有声视频或音乐";if(!loud)color=Paint.Muted;}
  T("Status").Text=label;T("SourceNote").Text=sub;
  B("ConnectTab").Content=tabLive?"已连接":"选择标签页";
  B("ConnectTab").ToolTip=tabLive?"要停止跟拍，请在 Edge 连接页点击停止共享":"选择 Edge 中播放视频的标签页并共享标签页音频";
  T("TapTip").Text=mode==3&&tabLive?tabDrawn+" / "+tabHits+" 拍":"点击试弹";
  Find<Shapes.Ellipse>("Lamp").Fill=color;
  T("Footer").Foreground=t<notifyUntil?amber:Paint.Muted;
  string footer="拖动小窗移位    ·    滚轮缩放    ·    双击小窗返回面板";
  if(mode==3 && tabLive && tabHits>0){
   footer=tabDrawn>0?"识别拍点至动画更新平均 "+Math.Round(averageLag)+" ms    ·    丢弃 "+tabDropped+" 拍":
    "收到的拍点已过期，等待新拍点";
  }
  T("Footer").Text=t<notifyUntil?notice:footer;
 }
 internal void DrawFrame(){
  if(!hasStarted)return;
  double m=engine.Motion*strength.Value*.01;
  double velocity=engine.Velocity*strength.Value*.01;
  if(panel.IsVisible&&panel.WindowState!=WindowState.Minimized)preview.Frame(style,m,engine.Pulse,mode==3&&!paused?level:engine.Level,velocity);
  if(style==2){
   if(!mirror.Frame(mid,top,side,m)){SetStyle(0);Notify("视频已断开，已恢复白块");}
  }else{
   floating.Place(mid,top,side);floating.DrawBox.Frame(style,m,0,0,velocity);
  }
 }
 public void Dispose(){
  if(disposing)return;disposing=true;
  if(clock!=null)clock.Stop();
  if(tray!=null){tray.Visible=false;tray.ContextMenu.Dispose();tray.Dispose();appIcon.Dispose();}
  if(!testing)SavePrefs();
  if(mirror!=null)mirror.Disconnect();
  if(tab!=null){tab.Sample-=ReceiveTab;tab.Dispose();}
  if(audio!=null)audio.Dispose();
 }
}
internal static class Start {
 [STAThread] static void Main(string[] args){
  bool first;
  using(var mutex=new Mutex(true,@"Local\Popbeat.UI.1",out first)){
   if(!first){try{EventWaitHandle.OpenExisting(@"Local\Popbeat.Show.1").Set();}catch(WaitHandleCannotBeOpenedException){}return;}
   using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Popbeat.Show.1")){
    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
    Pop p=null;
    try{
     p=new Pop(false);
     if(Array.IndexOf(args,"--connect")>=0) p.OpenTab();
     else if(Array.IndexOf(args,"--demo")>=0){
      p.SetStyle(3);p.SetMode(2);p.sense.Value=130;
     }
     var reg=ThreadPool.RegisterWaitForSingleObject(show,delegate{app.Dispatcher.BeginInvoke(new Action(p.ShowPanel));},null,Timeout.Infinite,false);
     app.Exit+=delegate{reg.Unregister(null);p.Dispose();};
     app.Run();
    }catch(Exception ex){MessageBox.Show(ex.GetBaseException().Message,"弹一下 · 启动异常",MessageBoxButton.OK,MessageBoxImage.Information);}
    finally{if(p!=null)p.Dispose();}
   }
  }
 }
}
}
