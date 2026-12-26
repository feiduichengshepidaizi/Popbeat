const fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict');
const input=fs.readFileSync(path.join(__dirname,'../addon/meter.js'),'utf8');
const BeatMeter=new Function(input+'\nreturn BeatMeter;')();
for (const dt of [5.333, 8, 10.667, 12, 16]){
 const m=new BeatMeter(48000,2048),arr=new Float32Array(1024).fill(-Infinity);
 const grid=[];
 let t=0,n=0;
 for (const BPM of [130,90,172,104,120,110,150,80,210,130]) {
   const period=60000/BPM;
   const start=t;
   const estimated=[];
   let seen=0;
   for(;t-start<period*18;t+=dt){
    const x=(t-start)%period;
    const env=.08+.8*Math.exp(-x/82)*(1-Math.exp(-x/6));
    arr[4]=20*Math.log10(env);
    arr[103]=20*Math.log10(.1+.55*Math.exp(-(x%(period/4))/20));
    const hit=m.step(arr,t);
    if(hit){
      ++seen;
      estimated.push(m.bpm);
      assert(m.bpm<=260 && Number.isFinite(m.bpm));
    }
   }
   grid.push([BPM,seen,estimated[estimated.length-1]]);
   assert(Math.abs(m.bpm-BPM)<4);
   assert(seen>=17&&seen<=18);
 }
 const mute=t;
 arr.fill(-Infinity);
 while(t-mute<1200){assert.equal(m.step(arr,t),0);t+=dt;}
 assert.equal(m.bpm,0);
 assert.equal(m.level,0);
 console.log('PASS dt =',dt, JSON.stringify(grid));
}
