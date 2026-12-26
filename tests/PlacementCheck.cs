using System;
using System.Windows;

namespace Popbeat {
public class Tests {
 static void Equal(double got,double want,string label){
  if(!(Math.Abs(got-want)<1e-6))
   throw new Exception(label+": got "+got+", expected "+want);
 }
 static void Edges(Rect wa,double max){
  double s=900,x=wa.Right+500,y=wa.Bottom+500;
  Placement.Constrain(wa,3,ref s,ref x,ref y);
  Equal(s,max,"largest size");
  Equal(x+.63*s,wa.Right-3,"right edge");
  double ground=y+1.424*s;
  Equal(ground,wa.Bottom-13,"above taskbar");
  // Zoom from the lower right corner all the way down and back up.
  Placement.Resize(wa,3,.01,ref s,ref x,ref y);
  Equal(s,72,"smallest size");
  Equal(y+1.424*s,ground,"shrink anchor");
  Placement.Resize(wa,3,10,ref s,ref x,ref y);
  Equal(s,max,"capped zoom");
  Equal(y+1.424*s,ground,"grow anchor");
  x=wa.Left-300;y=wa.Top-300;s=180;
  Placement.Constrain(wa,3,ref s,ref x,ref y);
  Placement.Resize(wa,3,1.09,ref s,ref x,ref y);
  Equal(s,196,"wheel rounding");
  Equal(x-.63*s,wa.Left+3,"left edge");
  Equal(y,wa.Top+4,"top edge takes precedence over anchor");
 }
 static void OtherStyles(Rect wa,int style,double margin,double height){
  double s=180,x=wa.Left-1,y=wa.Bottom+1;
  Placement.Constrain(wa,style,ref s,ref x,ref y);
  Equal(x,wa.Left+margin*s+3,"legacy margin");
  Equal(y,wa.Bottom-height*s-5,"legacy height");
  double oldY=y;
  Placement.Resize(wa,style,.8,ref s,ref x,ref y);
  Equal(y,oldY,"legacy top anchor");
 }
 public static int Main(){
  var primary=new Rect(0,0,1920,1040);
  Edges(primary,440);
  Edges(new Rect(-1280,-680,1280,680),400);
  Edges(new Rect(1920,-190.4,510.4,900),255.2);
  foreach(int i in new[]{0,1})OtherStyles(primary,i,.57,1.44);
  OtherStyles(primary,2,.95,1.57);
  double s=180,x=-600,y=-490;
  var upper=new Rect(-1280,-680,1280,680);
  Placement.Resize(upper,3,1.09,ref s,ref x,ref y);
  Equal(x,-600,"horizontal anchor");
  Equal(y+1.424*s,-490+1.424*180,"vertical anchor");
  Placement.Constrain(primary,3,ref s,ref x,ref y);
  Equal(x,3+.63*s,"relocate to primary");
  Equal(y,4,"relocate vertically");
  Console.WriteLine("PASS: 3 work areas, 4 styles, placement and anchored zoom");
  return 0;
 }
}
}
