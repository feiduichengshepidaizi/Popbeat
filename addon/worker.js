// One audio document at a time. Its state outlives service worker suspension.
const page = "listen.html";
const defaultTitle = "弹一下 · 跟随当前视频";
let queue = Promise.resolve();
function serial(action) {
  queue = queue.then(action, action).catch(() => {});
}

async function documentOpen() {
  const list = await chrome.runtime.getContexts({
    contextTypes: ["OFFSCREEN_DOCUMENT"],
    documentUrls: [chrome.runtime.getURL(page)]
  });
  return list.length > 0;
}

function audio(command, detail = {}) {
  return chrome.runtime.sendMessage({ receiver: "meter", command, ...detail });
}

async function badge(tabId, text = "", title = defaultTitle) {
  if (tabId == null) return;
  await Promise.allSettled([
    chrome.action.setBadgeText({ tabId, text }),
    chrome.action.setTitle({ tabId, title }),
    chrome.action.setBadgeBackgroundColor({
      tabId, color: text === "!" ? "#FFAB89" : "#C3FA76"
    })
  ]);
}

async function closeAudio() {
  try { await audio("stop"); } catch {}
  try { await chrome.offscreen.closeDocument(); } catch {}
}

async function toggle(tab) {
  const tabId = tab.id;
  let message = "需要支持标签页音频的新版 Edge";
  try {
    if (await documentOpen()) {
      const previous = await audio("owner").catch(() => null);
      await closeAudio();
      await badge(previous);
      if (previous === tabId) return;
    }
    if (!chrome.offscreen || !chrome.tabCapture) throw Error();
    if (tab.mutedInfo?.muted) {
      message = "当前标签页已静音，请先取消静音再开启";
      throw Error();
    }
    await chrome.offscreen.createDocument({
      url: page, reasons: ["USER_MEDIA"],
      justification: "在本机检测用户选中标签页的音频节拍，并将声音传回扬声器。"
    });
    message = "请打开普通视频网页，再点击扩展图标";
    const [{ result }] = await chrome.scripting.executeScript({
      target: { tabId }, files: ["video.js"]
    });
    if (result !== "ready") {
      if (result === "missing") message = "没找到可见视频，请打开视频详情页";
      else message = "无法连接播放器，请刷新页面重试";
      throw Error();
    }
    message = "无法获取此页音频，请关闭其他标签页录制或共享后重试";
    const streamId = await chrome.tabCapture.getMediaStreamId({targetTabId: tabId});
    const started = await audio("start", { streamId, tabId });
    if (!started) throw Error();
    await badge(tabId, "ON", "弹一下 · 点击停止并恢复画面");
  } catch {
    await closeAudio();
    await badge(tabId, "!", message);
  }
}

chrome.action.onClicked.addListener(tab => serial(() => toggle(tab)));
chrome.tabs.onUpdated.addListener((tabId, change) => {
  // Chromium can report its own temporary capture routing as a mute.
  if (!change.mutedInfo?.muted || change.mutedInfo.reason === "capture") return;
  serial(async () => {
    if (await documentOpen() && await audio("owner") === tabId) {
      await closeAudio();
      await badge(tabId);
    }
  });
});
chrome.runtime.onMessage.addListener((event, sender) => {
  if (sender.url !== chrome.runtime.getURL(page) || event?.receiver !== "worker") return;
  serial(async () => {
    // A new click might already have opened another session.
    if (await documentOpen()) {
      const owner = await audio("owner").catch(() => null);
      if (owner === event.tabId) return;
      if (owner == null) await closeAudio();
    }
    await badge(event.tabId);
  });
});
