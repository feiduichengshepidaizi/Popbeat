using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using Condition=System.Windows.Automation.Condition;

namespace Popbeat {
// Read bounds from the selected Edge window only. Called on a background MTA
// worker because the accessibility provider runs in another process.
internal static class PlayerLocator {
 [StructLayout(LayoutKind.Sequential)]
 struct Box { public int L,T,R,B; }
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Box rect);
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out Box rect,int bytes);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
 [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
 [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

 static IntPtr EnterPhysicalPixels(){
  try {
   IntPtr old=SetThreadDpiAwarenessContext(new IntPtr(-4));
   return old!=IntPtr.Zero?old:SetThreadDpiAwarenessContext(new IntPtr(-3));
  }catch(EntryPointNotFoundException){return IntPtr.Zero;}
 }
 static Rect VisibleFrame(IntPtr hwnd){
  Box b;
  return DwmGetWindowAttribute(hwnd,9,out b,16)==0 && b.R>b.L && b.B>b.T?
   new Rect(b.L,b.T,b.R-b.L,b.B-b.T):Rect.Empty;
 }

 static readonly string[] KnownNames={
  "哔哩哔哩播放器","哔哩哔哩视频播放器","哔哩哔哩 HTML5 播放器","哔哩哔哩 HTML5 视频播放器",
  "bilibili播放器","bilibili 视频播放器","视频播放器","影片播放器","Video player","Video Player"
 };

 static Rect WindowBounds(IntPtr hwnd) {
  Box r;
  if(hwnd==IntPtr.Zero || IsIconic(hwnd) || !IsWindowVisible(hwnd) ||
     !GetWindowRect(hwnd,out r) || r.R<=r.L || r.B<=r.T)return Rect.Empty;
  return new Rect(r.L,r.T,r.R-r.L,r.B-r.T);
 }
 static Rect VisibleBounds(AutomationElement el) {
  if(el==null || el.Current.IsOffscreen)return Rect.Empty;
  Rect r=el.Current.BoundingRectangle;
  return r.Width>0 && r.Height>0 && !double.IsInfinity(r.Width+r.Height) ? r : Rect.Empty;
 }
 static bool Inside(Rect r, Rect outer) {
  return !r.IsEmpty && !outer.IsEmpty && r.Left>=outer.Left-2 && r.Top>=outer.Top-2 &&
   r.Right<=outer.Right+2 && r.Bottom<=outer.Bottom+2;
 }
 static bool Same(Rect a, Rect b) {
  return Math.Abs(a.Left-b.Left)<=2 && Math.Abs(a.Top-b.Top)<=2 &&
   Math.Abs(a.Right-b.Right)<=2 && Math.Abs(a.Bottom-b.Bottom)<=2;
 }
 static bool NativeVideo(AutomationElement item) {
  string role=item.Current.LocalizedControlType;
  return role=="视频" || role=="影片" || String.Equals(role,"video",StringComparison.OrdinalIgnoreCase);
 }

 // Keep the document and player in the same coordinate space. Never use an
 // intersection with the viewport as a substitute for a fully visible player.
 internal static Rect Normalize(Rect frame, Rect page, Rect player) {
  if(!Inside(player,frame)||!Inside(player,page)||player.Width<120||player.Height<72||
     player.Width/player.Height<.22||player.Width/player.Height>5)return Rect.Empty;
  Rect r=Rect.Intersect(frame,player);
  if(r.IsEmpty)return r;
  return new Rect((r.X-frame.X)/frame.Width,(r.Y-frame.Y)/frame.Height,
                  r.Width/frame.Width,r.Height/frame.Height);
 }

 static AutomationElement MainDocument(AutomationElement root,Rect frame) {
  var documents=root.FindAll(TreeScope.Descendants,
   new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document));
  AutomationElement chosen=null;
  double first=0,second=0;
  foreach(AutomationElement d in documents){
   Rect r=VisibleBounds(d);
   if(!Inside(r,frame) || r.Width<frame.Width*.32 || r.Height<frame.Height*.3)continue;
   double size=r.Width*r.Height;
   if(size>first){second=first;first=size;chosen=d;}
   else if(size>second)second=size;
  }
  return second>=first*.8?null:chosen;
 }

 static Condition CandidateCondition() {
  var labels=new List<Condition>();
  foreach(string s in KnownNames) labels.Add(new PropertyCondition(AutomationElement.NameProperty,s));
  foreach(string s in new[]{"视频","影片","video","Video"})
   labels.Add(new PropertyCondition(AutomationElement.LocalizedControlTypeProperty,s));
  return new OrCondition(labels.ToArray());
 }

 // Some Bilibili builds expose a group for the video and a second strip
 // underneath for the comment composer. Use the measured child, not a
 // fixed toolbar height. Equal-sized transparent overlay groups are ignored.
 static Rect VideoInGroup(AutomationElement group, Rect outer, Rect page) {
  var kinds=new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Group),
                            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Pane),
                            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Custom),
                            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Image));
  var children=group.FindAll(TreeScope.Descendants,kinds);
  Rect video=Rect.Empty;
  foreach(AutomationElement child in children) {
   Rect r=VisibleBounds(child);
   if(!Inside(r,outer) || !Inside(r,page) || r.Height<outer.Height*.65 ||
      Math.Abs(r.Top-outer.Top)>3 || Math.Abs(r.Left-outer.Left)>3 ||
      Math.Abs(r.Right-outer.Right)>3 || Same(outer,r))continue;
   if(!video.IsEmpty && !Same(video,r))return Rect.Empty;
   video=r;
  }
  if(!video.IsEmpty)return video;
  // An exact cinema frame or a full-page player can itself be the media
  // region. Do not invent a crop for a wrapper of indeterminate height.
  if(Math.Abs(outer.Height-outer.Width*9/16)<=3 || Same(outer,page))return outer;
  return Rect.Empty;
 }

 internal static Rect ThumbnailFrame(Rect window,Rect visible,int width,int height){
  if(window.IsEmpty||width<=0||height<=0)return Rect.Empty;
  if(window.Width==width && window.Height==height)return window;
  if(visible.Width==width && visible.Height==height)return visible;
  // A maximized Chromium window includes invisible resize handles in
  // GetWindowRect. Reject unrelated sizes while a resize is in progress.
  double dx=window.Width-width,dy=window.Height-height;
  if(dx<0||dy<0||dx>64||dy>64)return Rect.Empty;
  return new Rect(window.X+dx/2,window.Y+dy/2,width,height);
 }
 // Query both rectangles in physical pixels, just like the UIA worker. Never
 // change the WPF thread's DPI context across layout or dispatcher callbacks.
 internal static Rect ThumbnailSource(IntPtr hwnd,int width,int height){
  var old=EnterPhysicalPixels();
  try{
   var window=WindowBounds(hwnd);
   if(window.IsEmpty)return Rect.Empty;
   var frame=ThumbnailFrame(window,VisibleFrame(hwnd),width,height);
   if(frame.IsEmpty)return Rect.Empty;
   frame.Offset(-window.X,-window.Y);
   return frame;
  }finally{if(old!=IntPtr.Zero)SetThreadDpiAwarenessContext(old);}
 }
 internal static Rect Locate(IntPtr hwnd,int width,int height) {
  IntPtr old=IntPtr.Zero;
  try{
   // UIA rectangles are in physical screen pixels even for scaled monitors.
   old=EnterPhysicalPixels();
   Rect frame=WindowBounds(hwnd);
   if(frame.IsEmpty)return Rect.Empty;
   var root=AutomationElement.FromHandle(hwnd);
   if(root==null)return Rect.Empty;
   var document=MainDocument(root,frame);
   Rect page=VisibleBounds(document);
   if(page.IsEmpty)return Rect.Empty;
   var found=document.FindAll(TreeScope.Descendants,CandidateCondition());
   Rect native=Rect.Empty, wrapper=Rect.Empty;
   AutomationElement group=null;
   foreach(AutomationElement e in found){
    Rect r=VisibleBounds(e);
    if(r.Width<120||r.Height<72)continue;
    if(NativeVideo(e)){
     if(!Inside(r,page)||(!native.IsEmpty&&!Same(native,r)))return Rect.Empty;
     native=r;
    }else{
     ControlType type=e.Current.ControlType;
     if(type!=ControlType.Group && type!=ControlType.Pane && type!=ControlType.Custom)continue;
     if(!wrapper.IsEmpty && !Same(wrapper,r))return Rect.Empty;
     group=e;wrapper=r;
    }
   }
   Rect image=native;
   if(group!=null){
    if(!image.IsEmpty && !Inside(image,wrapper))return Rect.Empty;
    if(image.IsEmpty)image=VideoInGroup(group,wrapper,page);
   }
   if(image.IsEmpty || !Same(frame,WindowBounds(hwnd)) || !Same(page,VisibleBounds(document)))return Rect.Empty;
   return Normalize(ThumbnailFrame(frame,VisibleFrame(hwnd),width,height),page,image);
  }catch(Exception){return Rect.Empty;}
  finally{if(old!=IntPtr.Zero)SetThreadDpiAwarenessContext(old);}
 }
}
}
