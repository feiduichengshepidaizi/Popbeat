// Executed only when the user clicks the extension. Return a small handshake
// result so no audio capture starts unless there is a live page-side listener.
(() => new Promise(resolve => {
  let video, motion, port, watchdog, timeout, hint, missingSince;
  let active = false, ended = false;

  function toast(text, warning = false) {
    hint?.remove();
    const host = hint = document.createElement("div");
    host.style.cssText = "all:initial;position:fixed;z-index:2147483647;left:50%;top:24px;transform:translateX(-50%);pointer-events:none";
    const root = host.attachShadow({mode:"closed"});
    const pill = document.createElement("div");
    pill.style.cssText = "display:flex;align-items:center;gap:10px;white-space:nowrap;background:#17191ef7;color:#f8fafb;box-shadow:0 6px 24px #0003;border:1px solid #ffffff21;font:500 14px/20px 'Microsoft YaHei UI',sans-serif;padding:11px 18px;border-radius:24px";
    const icon = document.createElement("span");
    icon.style.cssText = "display:inline-block;width:15px;height:17px;border-radius:4px;transform-origin:50% 0%;background:" + (warning ? "#FFAB89" : "#C3FA76");
    pill.append(icon, text);
    root.append(pill);
    const fs = document.fullscreenElement;
    (fs && fs.tagName !== "VIDEO" ? fs : document.documentElement).append(host);
    icon.animate([{scale:"1 1"},{scale:"1.18 .52"},{scale:".9 1.18"},{scale:"1 1"}], {duration:430,easing:"ease-in-out"});
    pill.animate([{opacity:0,transform:"translateY(-6px)"},{opacity:1,transform:"none",offset:.09},{opacity:1,offset:.85},{opacity:0}], {duration:2200,fill:"forwards"});
    setTimeout(() => host.remove(), 2240);
  }

  function selectPlayer() {
    const fs = document.fullscreenElement;
    let winner = null, best = 0;
    for (const v of document.querySelectorAll("video")) {
      if (fs && !fs.contains(v)) continue;
      const r = v.getBoundingClientRect();
      const w = Math.min(r.right, innerWidth) - Math.max(0, r.left);
      const h = Math.min(r.bottom, innerHeight) - Math.max(0, r.top);
      if (w < 64 || h < 36) continue;
      if (v.checkVisibility && !v.checkVisibility({checkVisibilityCSS: true, checkOpacity: true})) continue;
      const score = w * h * (!v.paused && !v.ended ? 5 : 1) * (v.muted ? 0.45 : 1);
      if (score > best) {
        winner = v;
        best = score;
      }
    }
    if (winner !== video) {
      reset();
      video = winner;
      if (video) video.addEventListener("pause", cancel);
    }
    if (video) missingSince = 0;
    else if (!missingSince) missingSince = performance.now();
    else if (performance.now() - missingSince > 5000) cleanup("视频已离开画面，已停止");
    return video;
  }

  function cancel() {
    motion?.cancel();
    motion = null;
  }
  function reset() {
    cancel();
    video?.removeEventListener("pause", cancel);
  }

  function bounce(f) {
    if (document.hidden) return;
    if (!video?.isConnected || video.paused || video.ended) selectPlayer();
    if (!video || video.paused || video.ended) return;
    // Keep both axes within the player. A new beat begins from the actual
    // interpolated size, avoiding a jump back to full size between hits.
    let from = "1 1";
    if (motion?.playState === "running") {
      const current = getComputedStyle(video).scale;
      if (current && current !== "none") from = current;
    }
    cancel();
    const frame = (ms, x, y) => ({
      offset: ms / 840,
      scale: (1 - f * x).toFixed(4) + " " + (1 - f * y).toFixed(4),
      transformOrigin: "50% 0%",
      easing: "cubic-bezier(.37,0,.52,1)"
    });
    motion = video.animate([
      { ...frame(0,0,0), scale:from },
      frame(85, 0, .39),
      frame(245, .155, .005),
      frame(393, .028, .275),
      frame(517, .105, .07),
      frame(633, .055, .155),
      frame(840, 0, 0)
    ], {duration:840});
  }

  function cleanup(note = "") {
    if (ended) return;
    ended = true;
    clearTimeout(timeout);
    clearInterval(watchdog);
    reset();
    document.removeEventListener("fullscreenchange", selectPlayer);
    window.removeEventListener("pagehide", leaving);
    try { port?.disconnect(); } catch {}
    if (note) toast(note, !active);
    resolve("closed");
  }
  function leaving() { cleanup(); }

  if (!selectPlayer()) {
    toast("未找到视频，请先打开视频详情页", true);
    resolve("missing");
    return;
  }
  window.addEventListener("pagehide", leaving, {once:true});
  document.addEventListener("fullscreenchange", selectPlayer);
  timeout = setTimeout(() => cleanup("启动超时，请刷新页面重试"), 7000);
  port = chrome.runtime.connect({name:"popbeat-video"});
  port.onDisconnect.addListener(() => {
    void chrome.runtime.lastError;
    cleanup(active ? "弹一下已停止" : "未能接入音频，请检查扩展图标提示");
  });
  port.onMessage.addListener(({type, force}) => {
    if (ended) return;
    if (type === "ready") resolve("ready");
    if (type === "playing") {
      clearTimeout(timeout);
      active = true;
      toast("弹一下已开启　再点图标停止");
      watchdog = setInterval(() => { if (!document.hidden) selectPlayer(); }, 750);
    }
    if (type === "bounce") bounce(force);
    if (type === "error") cleanup("音频连接中断，已停止");
    if (type === "stop") cleanup(active ? "弹一下已停止" : "未能接入音频，请检查扩展图标提示");
  });
}))();
