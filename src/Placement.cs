using System;
using System.Windows;

namespace Popbeat {
internal static class Placement {
 // Jelly draws the feet at 10 + side * Ground, and the floater starts at top - 10.
 internal const double Ground=1.424;

 static double Clamp(double value,double min,double max){
  return Math.Max(min,Math.Min(max,value));
 }
 static double FitSize(Rect wa,double value){
  return Clamp(value,72,Math.Min(440,Math.Min(wa.Height/1.7,wa.Width/2)));
 }
 static void FitPosition(Rect wa,int style,double side,ref double mid,ref double top){
  // The widest pose can use almost the full 1.26 * side character canvas.
  double margin=side*(style==2?.95:style==3?.63:.57)+3;
  mid=Clamp(mid,wa.Left+margin,wa.Right-margin);
  // A fixed gap below the shoes keeps their anchor stable next to the taskbar.
  double extent=style==3?side*Ground+13:side*(style==2?1.57:1.44)+5;
  top=Clamp(top,wa.Top+4,wa.Bottom-extent);
 }
 internal static void Constrain(Rect wa,int style,ref double side,ref double mid,ref double top){
  side=FitSize(wa,side);
  FitPosition(wa,style,side,ref mid,ref top);
 }
 internal static void Resize(Rect wa,int style,double factor,ref double side,ref double mid,ref double top){
  double next=FitSize(wa,Math.Round(side*factor));
  if(style==3)top+=(side-next)*Ground;
  side=next;
  FitPosition(wa,style,side,ref mid,ref top);
 }
}
}
