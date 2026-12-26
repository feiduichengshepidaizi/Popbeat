let session = null;

function finish(s, notify, failed = false) {
  if (!s || session !== s) return;
  session = null;
  clearInterval(s.timer);
  s.media?.getTracks().forEach(track => track.stop());
  s.context?.close().catch(() => {});
  try {
    s.port.postMessage({ type: failed ? "error" : "stop" });
    s.port.disconnect();
  } catch {}
  if (notify) {
    chrome.runtime.sendMessage({ receiver: "worker", tabId: s.tabId }).catch(() => {});
  }
}

chrome.runtime.onConnect.addListener(port => {
  if (port.name !== "popbeat-video" || !port.sender?.tab || port.sender.frameId !== 0 || session) {
    port.disconnect();
    return;
  }
  const s = session = { port, tabId: port.sender.tab.id };
  port.onDisconnect.addListener(() => finish(s, true));
  port.postMessage({ type: "ready" });
});

async function start(s, streamId) {
  try {
    const media = await navigator.mediaDevices.getUserMedia({
      audio: { mandatory: { chromeMediaSource: "tab", chromeMediaSourceId: streamId } },
      video: false
    });
    if (session !== s) {
      media.getTracks().forEach(t => t.stop());
      return false;
    }
    s.media = media;
    const track = media.getAudioTracks()[0];
    if (!track || track.readyState !== "live") throw Error();
    track.addEventListener("ended", () => finish(s, true));

    // Browser tab capture mutes the original route. Keep a direct, unmodified
    // output and a separate analysis branch; tear down capture on any failure.
    const context = s.context = new AudioContext({latencyHint: "interactive"});
    const source = context.createMediaStreamSource(media);
    source.connect(context.destination);
    const analyser = context.createAnalyser();
    analyser.fftSize = 2048;
    analyser.smoothingTimeConstant = 0;
    source.connect(analyser);
    await Promise.race([
      context.resume(),
      new Promise(resolve => setTimeout(resolve, 1000))
    ]);
    if (session !== s || context.state !== "running") throw Error();
    context.onstatechange = () => {
      if (context.state !== "running") finish(s, true, true);
    };
    const meter = new BeatMeter(context.sampleRate, analyser.fftSize);
    const bins = new Float32Array(analyser.frequencyBinCount);
    s.port.postMessage({type: "playing"});
    s.timer = setInterval(() => {
      try {
        analyser.getFloatFrequencyData(bins);
        const force = meter.step(bins, performance.now());
        if (force) s.port.postMessage({type: "bounce", force});
      } catch { finish(s, true, true); }
    }, 16);
    return true;
  } catch {
    finish(s, false, true);
    return false;
  }
}

chrome.runtime.onMessage.addListener((m, sender, reply) => {
  if (m?.receiver !== "meter" || sender.tab || sender.id !== chrome.runtime.id) return;
  if (m.command === "owner") {
    reply(session?.tabId ?? null);
  } else if (m.command === "stop") {
    finish(session, false);
    reply(true);
  } else if (m.command === "start" && session && m.tabId === session.tabId) {
    start(session, m.streamId).then(reply);
    return true;
  } else {
    reply(false);
  }
});

window.addEventListener("pagehide", () => finish(session, false));
