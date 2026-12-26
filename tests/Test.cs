using System;
using Popbeat;

class Test
{
  static int fails;
  static void Assert(bool condition, string s) { if(!condition){ Console.WriteLine("FAIL: "+s); fails++; } }
  static double tiny, tallest;
  static int TestTrack(string id, int bpm, double dt, bool jitter, bool demo, double sensitivity, Func<double,double> signal, bool exact)
  {
    Random random = new Random(971);
    tiny=1; tallest=-1;
    double t=0, T=60.0/bpm;
    int count=0; var engine=new BounceEngine();
    double error=0, maxStep=0; bool inBounds=true;
    while (t<16*T-0.0001)
    {
      double prev=engine.Pulse, old=engine.Motion;
      double d=dt*(jitter?0.68+random.NextDouble()*0.64:1);
      engine.Step(d,signal(t/T%1.0),sensitivity,demo,bpm);
      if (engine.Pulse>prev) { count++; error+=Math.Abs(t-T*Math.Round(t/T)); }
      tiny=Math.Min(tiny,engine.Motion); tallest=Math.Max(tallest,engine.Motion);
      maxStep=Math.Max(maxStep, Math.Abs(old-engine.Motion));
      inBounds &= engine.Motion>=-1 && engine.Motion<=1 && engine.Level>=0 && engine.Level<=1 && engine.Pulse>=0 && engine.Pulse<=1;
      t+=d;
    }
    Console.WriteLine("{0,-14} {1,3} {2,3}ms   {3,2}/16    low={4,5:F2} high={5,5:F2} maxstep={6:F2} err={7:F1}ms", id,bpm,(int)(dt*1000),count,tiny,tallest,maxStep,error*1000/Math.Max(count,1));
    Assert(inBounds, id+" bounds");
    if(exact) { Assert(count==16,id+" count "+bpm); Assert(tiny<-.7 && tallest>.7,id+" motion "+bpm);}
    return count;
  }
  static int Main()
  {
    foreach(int bpm in new int[]{72,90,110,120,130,145,153,180,200})
    {
      double dt=bpm%2==0?.015:.025;
      bool jitter=true;
      TestTrack("demo",bpm,dt,jitter,true,.55,t=>0,true);
      TestTrack("drum",bpm,dt,jitter,false,.55,t=>.03+.83*Math.Exp(-t*9),true);
      TestTrack("loud",bpm,dt,jitter,false,.55,t=>.93+(t<.18?.04:0),true);
      TestTrack("quiet",bpm,dt,jitter,false,.55,t=>.003+(t<.18?.003:0),true);
      TestTrack("sine",bpm,dt,jitter,false,.55,t=>.25-.25*Math.Cos(t*Math.PI*2),true);
      TestTrack("clipped",bpm,dt,jitter,false,.55,t=>t<.72?1:.91,true);
      TestTrack("subdivisions",bpm,dt,jitter,false,.55,t=>.35+.45*Math.Exp(-t*10)+.09*Math.Exp(-(t*4%1)*5),false);
    }
    Assert(TestTrack("constant",150,.015,false,false,.5,t=>.4,false)==1,"monotone");
    Assert(TestTrack("zero",150,.015,false,false,.5,t=>0,false)==0,"silence");
    Assert(TestTrack("quiet",150,.015,false,false,.5,t=>.0003,false)==0,"gate");
    Assert(TestTrack("light jitter",150,.015,false,false,.5,t=>.89+.004*Math.Sin(24*Math.PI*t),false)==1,"jitter");
    var e=new BounceEngine();
    e.Kick();
    for(int i=0;i<95;i++){ e.Step(.015,0,.55,false,153); if(i%4==0) Console.Write("{0:F2} ",e.Motion); }
    Console.WriteLine();
    Assert(e.Motion==0 && e.Pulse<.001,"settle");
    e.Reset();
    Assert(e.Motion==0 && e.Level==0 && e.Pulse==0,"reset");
    Console.WriteLine("total failures "+fails);
    return fails;
  }
}

