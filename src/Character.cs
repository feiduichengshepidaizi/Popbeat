using System;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Popbeat {
// Project the supplied portrait onto a soft 3D relief. The camera is
// orthographic so the resting pose exactly matches the transparent artwork.
internal sealed class Character {
 const int Cols=40, Rows=48;
 const double Center=620.0, Ground=1202.0, Unit=1137.0;
 struct Joint {
  public double X,Y,Z,Foot,Face,Loose,Hands,Leg,Belly;
 }
 static double Blend(double a,double b,double x){
  double s=Math.Max(0,Math.Min(1,(x-a)/(b-a)));return s*s*(3-2*s);
 }
 static double Volume(double x,double y){
  double q=Math.Max(0,1-x*x-y*y);
  return q*(1.75-.75*q);
 }
 static ImageBrush MakeSkin(){
  var image=new BitmapImage();
  using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Blep.png")){
   image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
   image.StreamSource=s;image.EndInit();
  }
  image.Freeze();
  var brush=new ImageBrush(image){Stretch=Stretch.Fill,TileMode=TileMode.None};
  RenderOptions.SetBitmapScalingMode(brush,BitmapScalingMode.HighQuality);
  brush.Freeze();return brush;
 }
 static readonly ImageBrush skin=MakeSkin();
 readonly Joint[] joints=new Joint[(Cols+1)*(Rows+1)];
 readonly MeshGeometry3D mesh=new MeshGeometry3D();
 readonly Point3D[] points=new Point3D[(Cols+1)*(Rows+1)];
 readonly Model3DGroup scene=new Model3DGroup();
 double lastMotion=double.NaN,lastSpeed;
 internal Character(){
  var tex=new PointCollection();var tri=new Int32Collection();
  var normals=new Vector3DCollection();
  for(int j=0;j<=Rows;j++){
   for(int i=0;i<=Cols;i++){
    double u=i/(double)Cols,v=j/(double)Rows;
    double x=(u*1254-Center)/Unit,y=(Ground-v*1254)/Unit;
    double r=Math.Abs(x+.016);
    double head=Volume((x+.016)/.42,(y-.678)/.346);
    double torso=Volume((x+.016)/.14,(y-.235)/.195);
    double shoe=Volume((r-.052)/.064,(y-.05)/.081);
    double loose=Blend(.168,.320,r)*(1-Blend(.32,.58,y));
    double hands=Blend(.095,.158,r)*(1-Blend(.167,.209,r))*(1-Blend(.22,.359,y));
    int n=j*(Cols+1)+i;
    joints[n]=new Joint{
     X=x,Y=y,Z=.266*head+.107*torso+.073*shoe-.037*loose,
     Foot=Blend(.056,.205,y),Face=Blend(.292,.56,y),Hands=hands,
     Leg=Blend(.055,.1,y)*(1-Blend(.103,.19,y)),Loose=loose,
     Belly=Blend(.08,.324,y)*(1-Blend(.33,.55,y))
    };
    points[n]=new Point3D(x,y,joints[n].Z);tex.Add(new Point(u,v));
    normals.Add(new Vector3D(0,0,1));
    if(j==Rows||i==Cols)continue;
    int bottom=n+Cols+1;
    tri.Add(n);tri.Add(bottom);tri.Add(n+1);
    tri.Add(n+1);tri.Add(bottom);tri.Add(bottom+1);
   }
  }
  normals.Freeze();tex.Freeze();tri.Freeze();
  mesh.TextureCoordinates=tex;mesh.Normals=normals;
  mesh.TriangleIndices=tri;mesh.Positions=new Point3DCollection(points);
  var model=new GeometryModel3D(mesh,new DiffuseMaterial(skin));
  scene.Children.Add(new AmbientLight(Colors.White));scene.Children.Add(model);
 }
 // Each view has its own camera and viewport, but both display the same pose.
 internal Viewport3DVisual CreateView(){
  var surface=new Viewport3DVisual();
  surface.Children.Add(new ModelVisual3D{Content=scene});
  // Leave space above the head for maximum extension and around the hair.
  surface.Camera=new OrthographicCamera(new Point3D(0,.675,3),new Vector3D(0,0,-1),new Vector3D(0,1,0),1.28)
   {NearPlaneDistance=.1,FarPlaneDistance=5};
  return surface;
 }
 internal void Pose(Viewport3DVisual surface,double cx,double floor,double height,double motion,double velocity){
  var viewport=new Rect(cx-.64*height,floor-1.385*height,1.28*height,1.42*height);
  if(surface.Viewport!=viewport)surface.Viewport=viewport;
  double m=Math.Max(-1.35,Math.Min(1.35,motion));
  double speed=Math.Max(-1.25,Math.Min(1.25,velocity/14));
  if(m==lastMotion && speed==lastSpeed)return;
  lastMotion=m;lastSpeed=speed;
  double strain=m*(m<0?.348:.225);
  double widen=-strain*.379;
  double pitch=.092*m-.062*speed;
  double roll=-.031*m+.036*speed;
  double yaw=.027*m-.052*speed;
  double cp=Math.Cos(pitch),sp=Math.Sin(pitch),cr=Math.Cos(roll),sr=Math.Sin(roll);
  double cy=Math.Cos(yaw),sy=Math.Sin(yaw);
  double neck=.64+strain*.584/.944;
  for(int n=0;n<joints.Length;n++){
   Joint p=joints[n];
   // Shoes keep a fixed, level contact patch. Knees fold sideways on impact.
   double side=p.X+.016<0?-1:1;
   double x=p.X+(p.X+.016)*widen*p.Foot+side*.009*p.Leg*Math.Max(0,-m);
   double y=p.Y+strain*Math.Max(0,p.Y-.056)/.944;
   double z=p.Z*(1+widen);
   // Nodding about the head centre adds a little forward motion to the face.
   double dx=x+.016,dy=y-neck,dz=z-.11;
   double ry=cp*dy-sp*dz,rz=sp*dy+cp*dz;
   double rx=cy*dx+sy*rz;
   x+=p.Face*(cr*rx-sr*ry-dx);
   y+=p.Face*(sr*rx+cr*ry-dy);
   z+=p.Face*(cy*rz-sy*dx-dz);
   // Hands and hair trail the torso's velocity, then settle on the rebound.
   double loose=p.Loose, hand=p.Hands*p.Foot;
   x+=side*(loose*(.009*speed-.008*m)+hand*(.012*speed-.009*m));
   y-=loose*(.029*speed+.012*m)+hand*(.018*speed+.008*m);
   z+=loose*.032*speed+.011*hand*speed;
   points[n]=new Point3D(x,y,z);
  }
  // Publish one geometry update, rather than notifying WPF per vertex.
  mesh.Positions=new Point3DCollection(points);
 }
}
}
