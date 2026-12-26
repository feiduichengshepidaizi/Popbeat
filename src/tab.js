"use strict";
const el=id=>document.getElementById(id);
const control=el("start"), badge=el("badge"), note=el("note");
const bars=Array.from({length:27},()=>el("bar").appendChild(document.createElement("i")));
let live=null, seq=0, failures=0, previousAnimation;
function message(state,text,warn=false) {
  badge.textContent=state;
  note.textContent=text;
  note.classList.toggle("warn",warn);
}
function paint(value) {
  for (let i=0;i<bars.length;i++) {
    const height=(i/bars.length < value) ? (8+value*(13+7*Math.sin(i*4+value*5))) : 4;
    bars[i].style.height=height+"px";
    bars[i].style.background=height>4?"#c3fa76":"#53605b";
  }
}
function end(s,why,warn=false) {
  if (!s || live!==s) return;
  live=null;
  s.unlock?.();
  s.stream?.getTracks().forEach(t=>t.stop());
  s.node?.disconnect();s.src?.disconnect();
  if(s.ctx) s.ctx.close().catch(()=>{});
  if(s.sending) {
    // During page teardown Edge can reject a beacon. The host also expires idle sessions.
    try { navigator.sendBeacon("event",[++seq,Date.now(),0,0,0,0].join(",")); } catch {}
  }
  previousAnimation?.cancel();paint(0);
  document.body.classList.remove("live");
  el("steps").hidden=false;el("connected").hidden=true;
  control.textContent="重新选择视频标签页";
  control.disabled=false;
  el("title").textContent="让小窗跟着视频弹";
  message(warn?"未连接":"已断开",why,warn);
}
// Multiple connection pages for this desktop instance share one loopback origin.
// Hold the lock until end(). Never queue a second stream to take over later.
function claim(s) {
  return new Promise((ready,fail)=>{
    navigator.locks.request("popbeat-audio",{ifAvailable:true},lock=>{
      if(!lock || s!==live){ready(false);return;}
      const held=new Promise(release=>{s.unlock=release;});
      ready(true);
      return held;
    }).catch(fail);
  });
}
async function send(s,d,queued) {
  if(s!==live)return;
  let num=++seq;
  try{
    const resp=await fetch("event",{method:"POST",body:[num,Date.now(),d.force.toFixed(4),d.level.toFixed(4),Math.round(d.bpm),1,queued].join(","),cache:"no-store",signal:AbortSignal.timeout(1600)});
    if(!resp.ok) throw Error("offline");
    const value=Number(await resp.text());
    if(s!==live || num<=s.reply)return;
    s.reply=num;failures=0;
    if(Number.isFinite(value)&&value>=0&&value<=100&&value!==s.sensitivity) {
      s.node.port.postMessage({sensitivity:value/100});
      s.sensitivity=value;
    }
  }catch{
    if(s===live && num>s.reply && ++failures>=5) end(s,"未连接到桌面小窗。请关闭本页，从新版「弹一下」重新连接。",true);
  }
}
function receive(s,d){
  if(s!==live)return;
  // A suspended renderer must not replay stale beats when the tab becomes visible again.
  const queued=Math.max(0,s.ctx.currentTime*1000-d.t);
  if(!Number.isFinite(queued) || queued>180)return;
  s.sending=true;
  send(s,d,Math.round(queued));
  if(d.level>.002)s.last=d.t;
  const audible=d.t-s.last<800;
  if(d.force>0) {
    ++s.hits;
    if(!document.hidden){
      previousAnimation?.cancel();
      const k=d.force;
      previousAnimation=el("mascot").animate([
        {transform:"scale(1)",offset:0},
        {transform:"scale("+(1+.08*k)+","+(1-.235*k)+")",offset:.085},
        {transform:"scale("+(1-.07*k)+","+(1+.20*k)+")",offset:.52},
        {transform:"scale(1.02,.965)",offset:.86},{transform:"scale(1)"}
      ],{duration:Math.max(342,Math.min(590,60000/(d.bpm||142))),easing:"linear"});
    }
  }
  el("count").textContent=s.hits;
  el("tempo").textContent=d.bpm>0?Math.round(d.bpm):"—";
  if(!document.hidden) paint(d.level);
  if(audible!==s.audible){
    s.audible=audible;
    if(audible)message("正在跟拍","节拍已发送到桌面。保留此页即可回到视频，随时可以停止共享。");
    else message("已连接 · 等待声音","没有检测到声音。请确认选中的视频正在播放且未静音。");
  }
}
async function start(){
  if(live){end(live,"共享已停止。需要时可以重新选择标签页。");return;}
  if(!navigator.mediaDevices?.getDisplayMedia){message("无法连接","请在新版 Microsoft Edge 中从桌面工具打开本页。",true);return;}
  const s=live={hits:0,last:-Infinity,reply:0};
  failures=0;control.disabled=true;el("tempo").textContent="—";el("count").textContent=0;
  message("选择标签页","只选播放视频的那个标签页，记得勾选共享标签页音频。");
  try{
    // Start the graph while the user's click is still active.
    try{s.ctx=new AudioContext({latencyHint:"interactive",sinkId:{type:"none"}});}
    catch{s.ctx=new AudioContext({latencyHint:"interactive"});}
    const ctx=s.ctx;
    ctx.resume().catch(()=>{});
    const stream=s.stream=await navigator.mediaDevices.getDisplayMedia({
      video:{displaySurface:"browser",frameRate:{ideal:1,max:2}},
      audio:{suppressLocalAudioPlayback:false,echoCancellation:false,noiseSuppression:false,autoGainControl:false},
      selfBrowserSurface:"exclude",monitorTypeSurfaces:"exclude",surfaceSwitching:"exclude",systemAudio:"exclude"
    });
    const surface=stream.getVideoTracks()[0]?.getSettings().displaySurface;
    // getDisplayMedia requires a video request. Stop it before connecting any media.
    stream.getVideoTracks().forEach(t=>t.stop());
    if(s!==live){stream.getTracks().forEach(t=>t.stop());return;}
    if(surface!=="browser"){end(s,"请选择 Microsoft Edge 标签页。窗口和屏幕共享已关闭。",true);return;}
    const track=stream.getAudioTracks()[0];
    if(!track || track.readyState!=="live"){end(s,"没有取得标签页声音。请重选视频页并勾选「共享标签页音频」。",true);return;}
    track.addEventListener("ended",()=>end(s,"共享已经结束。要继续跟拍，请重新选择标签页。"));
    // Request sharing directly from the user gesture, then arbitrate valid streams.
    if(navigator.locks?.request && !await claim(s)){
      end(s,"已有连接页在跟拍。请先在原来的连接页停止共享，再选择其他视频。",true);return;
    }
    if(s!==live)return;
    // A silent output keeps the metering graph independent of Windows speakers.
    await Promise.race([Promise.all([ctx.audioWorklet.addModule("pulse.js"),ctx.resume()]),
      new Promise((_,fail)=>setTimeout(()=>fail(Error("timeout")),5000))]);
    if(s!==live)return;
    s.src=ctx.createMediaStreamSource(new MediaStream([track]));
    s.node=new AudioWorkletNode(ctx,"popbeat",{numberOfInputs:1,numberOfOutputs:1,outputChannelCount:[1]});
    s.node.onprocessorerror=()=>end(s,"节拍检测已停止，请重新连接。",true);
    s.node.port.onmessage=e=>receive(s,e.data);
    s.src.connect(s.node);s.node.connect(ctx.destination);
    document.body.classList.add("live");
    el("steps").hidden=true;el("connected").hidden=false;
    control.disabled=false;control.textContent="停止共享";
    el("title").textContent="已连接视频标签页";
    message("已连接","正在检测节拍。请保留这个页面，再切回视频。");
  } catch(e) {
    const hint=e.name==="NotAllowedError"||e.name==="AbortError"?"未获得共享授权。需要跟拍时，重新选择视频标签页即可。":
      "无法启动音频分析。请从桌面工具重新连接，并保持视频播放。";
    end(s,hint,true);
  }
}
control.addEventListener("click",start);
window.addEventListener("pagehide",()=>end(live,"已停止"));
