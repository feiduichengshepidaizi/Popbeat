const fs=require('fs'),path=require('path'),assert=require('assert/strict');
const source=fs.readFileSync(path.join(__dirname,'../addon/meter.js'),'utf8')+'\n'+fs.readFileSync(path.join(__dirname,'../src/pulse.js'),'utf8')+'\n';
function run(rate,BPM,ampl=.3,sensitivity=.56,echo=.15){
 let ticks=[],beats=[],tempo=[];
 const f=new Function('sampleRate','registerProcessor','AudioWorkletProcessor','let currentTime=0;\n'+source+'\nreturn(t)=>{currentTime=t};');
 const Work=class{constructor(){this.port={postMessage:o=>{if(o.force){ticks.push(o.t);tempo.push(o.bpm)}}}}};
 let meter;
 const setTime=f(rate,(_,ctor)=>meter=new ctor(),Work);meter.meter.sensitivity=sensitivity;
 const samples= new Float32Array(128), output=new Float32Array(128);
 const T=60/BPM,n=18,lim=(n+1)*T;
 const sine=Math.sin;
 let rnd=13014061;
 for(let i=0;i/rate<lim;i+=128){
   setTime(i/rate);
   for(let k=0;k<128;k++){
     const t=(i+k)/rate,x=t%T,h=t%(T/2),s=t%(T/4);
     const env=Math.exp(-x*13);
     rnd=Math.imul(rnd,1664525)+1013904223>>>0;
     const hat=(rnd/2**32-.5)*Math.exp(-s*60);
     samples[k]=t<T?0:ampl*(env*.80*sine(2*Math.PI*(58*x-6*Math.exp(-x*20)))+.2*env*sine(2*Math.PI*187*x)+.31*hat+.10*sine(2*Math.PI*441*t)*sine(2*Math.PI*1.4*t)+echo*sine(2*Math.PI*73*h)*Math.exp(-h*12));
   }
   meter.process([[samples]],[[output]]);
 }
 const skew=ticks.map((t,i)=>Math.round(t-(i+1)*T*1000));
 const est=tempo[tempo.length-1];
 if(ticks.length!==n||Math.abs(est-BPM)>3||Math.max(...skew)>50||Math.min(...skew)<0){
   console.log({BPM,rate,sensitivity,ampl,valid:ticks.length,est,skew});return false;
 }
 return [Math.min(...skew),Math.max(...skew)];
}
let tests=0,pass=0,lo=Infinity,hi=0;
for(let fs of [44100,48000,96000])for(let bpm of [80,90,115,120,130,145,160,185,210])for(let sen of [.33,.56,.85]){
 const result=run(fs,bpm,.2,sen);tests++;
 if(result){pass++;lo=Math.min(result[0],lo);hi=Math.max(result[1],hi);}
}
console.log({tests,pass,lo,hi});
assert.equal(pass,tests,"audio worklet regression");
