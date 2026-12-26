// Run with Node. Simulate two connection pages without using Edge or any devices.
const fs=require('node:fs'),path=require('node:path'),vm=require('node:vm');
const assert=require('node:assert/strict');
const source=fs.readFileSync(path.join(__dirname,'../src/tab.js'),'utf8');
const events=[], held=new Set();
const flush=()=>new Promise(done=>setImmediate(done));
const locks={
  async request(name,options,callback){
    assert.equal(options.ifAvailable,true);
    if(held.has(name))return callback(null);
    held.add(name);
    try{return await callback({name});}finally{held.delete(name);}
  }
};

function page(name,webLocks=locks) {
  let click,hide,ctx,node,track,video,ended,closed=0;
  const elements={};
  const element=()=>({
    style:{},classList:{add(){},remove(){},toggle(){}},
    addEventListener(k,f){if(k==='click')click=f;},appendChild(e){return e;}
  });
  const document={hidden:true,body:element(),createElement:element,
    getElementById(k){return elements[k]??=element();}};
  function post(body){
    const fields=body.split(',').map(Number);
    assert(fields.every(Number.isFinite));
    events.push({name,fields});
  }
  const env={
    document,window:{addEventListener(key,fn){if(key==='pagehide')hide=fn;}},
    setTimeout(){},AbortSignal:{timeout(){}},
    AudioContext:class{
      constructor(){ctx=this;this.audioWorklet={addModule:async()=>{}};}
      async resume(){} async close(){closed++;}
      createMediaStreamSource(){return {connect(){},disconnect(){}};}
    },
    AudioWorkletNode:class{
      constructor(){node=this;this.port={postMessage(){}};}
      connect(){} disconnect(){}
    },
    MediaStream:class{},
    async fetch(_url,{body}){post(body);return {ok:true,text:async()=>'56'};},
    navigator:{locks:webLocks,sendBeacon(_url,body){post(body);},mediaDevices:{
      async getDisplayMedia(){
        track={readyState:'live',addEventListener(k,fn){if(k==='ended')ended=fn;},
          stop(){this.readyState='ended';}};
        video={getSettings(){return {displaySurface:'browser'};},stop(){this.stopped=true;}};
        return {getTracks:()=>[video,track],getAudioTracks:()=>[track],getVideoTracks:()=>[video]};
      }
    }}
  };
  vm.runInNewContext(source,env);
  return {
    click:()=>click(),hide:()=>hide(),ended:()=>ended(),
    get stopped(){return track.readyState==='ended';},
    get closed(){return closed;},get note(){return elements.note.textContent;},
    sample(delay,force=.9){
      assert.equal(video.stopped,true);
      ctx.currentTime=1;
      node.port.onmessage({data:{force,level:force,bpm:130,t:1000-delay}});
    }
  };
}

(async()=>{
  const a=page('A'),b=page('B');
  await a.click();
  a.sample(155);
  assert.deepEqual(events.at(-1).fields.slice(2),[.9,.9,130,1,155]);
  a.sample(181);
  assert.equal(events.length,1,'discard stale beats');
  a.sample(-2,0);
  assert.deepEqual(events.at(-1).fields.slice(2),[0,0,130,1,0],'silent heartbeat, no negative lag');
  await b.click();
  assert(b.stopped && b.closed===1 && b.note.includes('停止共享'));
  assert(!a.stopped && held.size===1 && events.length===2,'denied page cannot reset active session');
  a.ended();
  a.sample(7);
  await flush();
  assert.equal(events.length,3,'ignore callbacks after stop');
  assert.deepEqual(events.at(-1).fields.slice(2),[0,0,0,0]);
  assert.equal(held.size,0);
  await b.click();
  b.sample(17);b.hide();
  await flush();
  assert.equal(events.at(-2).name,'B');
  assert.equal(events.at(-2).fields[6],17);
  assert(b.stopped && held.size===0);
  const legacy=page('legacy',null);
  await legacy.click();
  legacy.sample(4);
  assert.equal(events.at(-1).name,'legacy');
  await legacy.click();
  assert(legacy.stopped);
  console.log('PASS tab timing, exclusivity, silent heartbeat, stop and reconnect');
})().catch(e=>{console.error(e);process.exitCode=1;});
