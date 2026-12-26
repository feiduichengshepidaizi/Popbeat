const fs=require("fs"), path=require("path"), vm=require("vm"), assert=require("assert");
const src=fs.readFileSync(path.join(__dirname,"../addon/meter.js"),"utf8")+"\n"+fs.readFileSync(path.join(__dirname,"../src/pulse.js"),"utf8");
function harness(rate) {
 let ctor, events=[];
 const env={sampleRate:rate, currentTime:0,
   AudioWorkletProcessor:class {constructor(){this.port={postMessage:e=>events.push(e)}}},
   registerProcessor(name,f){assert.equal(name,'popbeat');ctor=f}};
 vm.runInNewContext(src,env);
 const node=new ctor();
 const run=(seconds,signal,frames=128,channels=2)=>{
   const total=Math.floor(rate*seconds/frames);
   const mono=new Float32Array(frames);
   const output=new Float32Array(frames);
   const input=Array.from({length:channels},()=>mono);
   for(let k=0;k<total;k++) {
     for(let j=0;j<frames;j++)mono[j]=signal((k*frames+j)/rate);
     output.fill(.125);
     assert.equal(node.process([input],[[output]]),true);
     assert(output.every(v=>v===0));
     env.currentTime+=frames/rate;
   }
 };
 return {node,events,run};
}
for(let sr of [44100,48000,96000]){
 const {node,events,run}=harness(sr);
 node.port.onmessage({data:{sensitivity:-1}}); assert.equal(node.meter.sensitivity,0);
 node.port.onmessage({data:{sensitivity:.56}});
 run(.6,t=>Math.sin(2*Math.PI*sr*6/2048*t));
 const highest=node.db.indexOf(Math.max(...node.db));
 assert.equal(highest,6);assert(Math.abs(node.db[highest]-20*Math.log10(.21))<.02);
 run(.7,()=>NaN,256,1);run(.8,()=>0,64,0);
 const last=events.at(-1);
 assert.equal(last.force,0);assert.equal(last.level,0);
 assert(last.t>1950);
 for(let i=0;i<events.length;i++){
   let e=events[i];
   assert(Object.keys(e).sort().join()==='bpm,force,level,t');
   for(let x of Object.values(e))assert(Number.isFinite(x));
   if(i)assert(e.t-events[i-1].t<107);
 }
 console.log("FFT & disconnect",sr,"PASS");
}
for(let sr of [44100,48000,96000]){
 for(let tempo of [88,114,130,153,181]){
  const {node,events,run}=harness(sr);
  const period=60/tempo;
  const now=performance.now();
  run(14*period,t=>{
    const p=t%period;
    return .5*Math.sin(2*Math.PI*p*90)*Math.exp(-p*32);
  });
  const cost=performance.now()-now;
  const kicks=events.filter(e=>e.force>0);
  const late=kicks.map((e,i)=>Math.round(e.t-i*period*1000));
  console.log("sr",sr,"bpm",tempo,"pulses",kicks.length,"detected",kicks.at(-1)?.bpm,"latency",Math.min(...late),Math.max(...late),"ms","cpu%",(cost*100/(14*period*1000)).toFixed(1));
  assert.equal(kicks.length,14);
  assert(Math.max(...late)<50);
 }
}
