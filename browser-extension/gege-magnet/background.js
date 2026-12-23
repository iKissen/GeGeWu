// 格格极磁 · 浏览器下载接管（MV3 service worker）
// 设计原则：默认不接管；只有用户在扩展弹窗里勾选同意（enabled=true）并在
// 格格极磁应用里打开「同意接管」、且配对码一致时，才会取消浏览器下载并转发。
const DEFAULT_PORT = 48620;
const handled = new Set();

async function getCfg() {
  return await chrome.storage.local.get({ enabled: false, port: DEFAULT_PORT, code: "" });
}

function base(port) {
  return "http://127.0.0.1:" + port;
}

async function fetchTimeout(url, opts, ms) {
  const ctl = new AbortController();
  const timer = setTimeout(() => ctl.abort(), ms);
  try {
    return await fetch(url, Object.assign({ cache: "no-store", signal: ctl.signal }, opts || {}));
  } finally {
    clearTimeout(timer);
  }
}

async function ping(port) {
  try {
    const r = await fetchTimeout(base(port) + "/ping", null, 800);
    if (!r.ok) return null;
    return await r.json();
  } catch (e) {
    return null;
  }
}

async function badge(text, color) {
  try {
    await chrome.action.setBadgeBackgroundColor({ color: color });
    await chrome.action.setBadgeText({ text: text });
  } catch (e) {}
  if (text) {
    setTimeout(function () { try { chrome.action.setBadgeText({ text: "" }); } catch (e) {} }, 2500);
  }
}

// 读取某个 URL 适用的浏览器 Cookie（含 HttpOnly），拼成 Cookie 请求头。
// 仅用于把当前下载原样转交本机格格极磁，解决需要登录态的下载（如飞书、内网系统）在应用里 401 的问题。
function cookiesForUrl(url) {
  return new Promise(function (resolve) {
    try {
      if (!url || !chrome.cookies || !chrome.cookies.getAll) { resolve(""); return; }
      chrome.cookies.getAll({ url: url }, function (list) {
        try {
          if (chrome.runtime.lastError || !list || !list.length) { resolve(""); return; }
          var parts = [];
          for (var i = 0; i < list.length; i++) parts.push(list[i].name + "=" + list[i].value);
          resolve(parts.join("; "));
        } catch (e) { resolve(""); }
      });
    } catch (e) { resolve(""); }
  });
}

async function cookieHeaderFor(url, referer) {
  var all = [];
  var seen = {};
  var urls = [url];
  if (referer && /^https?:\/\//i.test(referer) && referer !== url) urls.push(referer);
  for (var i = 0; i < urls.length; i++) {
    var h = await cookiesForUrl(urls[i]);
    if (!h) continue;
    h.split(/;\s*/).forEach(function (kv) {
      var eq = kv.indexOf("=");
      if (eq <= 0) return;
      var name = kv.substring(0, eq);
      if (seen[name]) return;
      seen[name] = true;
      all.push(kv);
    });
  }
  return all.join("; ");
}

async function handleDownloadCreated(item) {
  if (!item || handled.has(item.id)) return;
  const cfg = await getCfg();
  if (!cfg.enabled || !cfg.code) return;              // 默认关闭：未同意则完全放行
  const url = item.finalUrl || item.url || "";
  if (!/^https?:\/\//i.test(url)) return;             // data: / blob: 交给浏览器
  if (item.byExtensionId) return;                     // 扩展自己发起的下载不拦

  const info = await ping(cfg.port);
  if (!info || !info.enabled) return;                 // 本地服务没开或应用侧未同意：放行

  handled.add(item.id);
  setTimeout(function () { handled.delete(item.id); }, 60000);

  // 先暂停浏览器下载（可恢复），避免请求失败却已取消导致文件丢失
  let paused = false;
  try { await chrome.downloads.pause(item.id); paused = true; } catch (e) {}
  let name = (item.filename || "").split(/[\\/]/).pop() || "";
  try {
    const cur = await chrome.downloads.search({ id: item.id });
    if (cur && cur[0]) {
      if (cur[0].state === "complete") return;        // 小文件已下完，不重复接管
      if (!name && cur[0].filename) name = (cur[0].filename.split(/[\\/]/).pop() || "");
    }
  } catch (e) {}

  try {
    const cookie = await cookieHeaderFor(url, item.referrer || "");
    const r = await fetchTimeout(base(cfg.port) + "/add", {
      method: "POST",
      headers: { "Content-Type": "application/json", "X-GGW-Key": cfg.code },
      body: JSON.stringify({
        url: url,
        filename: name,
        referer: item.referrer || "",
        ua: navigator.userAgent || "",
        cookie: cookie
      })
    }, 3000);
    if (!r.ok) {
      // 转发失败：恢复浏览器下载，避免丢文件
      if (paused) { try { await chrome.downloads.resume(item.id); } catch (e) {} }
      badge("!", "#d9534f");
    } else {
      // 应用已接收任务，再取消浏览器里的重复下载
      try { await chrome.downloads.cancel(item.id); } catch (e) {}
      try { await chrome.downloads.removeFile(item.id); } catch (e) {}
      badge("↓", "#2f7de1");
    }
  } catch (e) {
    if (paused) { try { await chrome.downloads.resume(item.id); } catch (e2) {} }
    badge("!", "#d9534f");
  }
}

chrome.downloads.onCreated.addListener(function (item) {
  handleDownloadCreated(item).catch(function () {});
});

chrome.runtime.onInstalled.addListener(function (details) {
  if (details.reason === "install") {
    // 首次安装：展示说明与同意页面（不会自动启用）
    try { chrome.tabs.create({ url: chrome.runtime.getURL("welcome.html") }); } catch (e) {}
    badge("?", "#8a94a6");
  }
});

// ---------- 视频嗅探（m3u8 / 常见视频直链）----------
// 只记录、不自动下载：识别到的视频链接存入 local.sniffed，用户在弹窗里点选后才转发给格格极磁。
const VIDEO_RE = /(\.m3u8(?:\?|$)|(?:\.mp4|\.mkv|\.flv|\.webm|\.ts|\.m4v)(?:\?|$)|application\/x-mpegURL|application\/vnd\.apple\.mpegurl|video\/mp4|video\/x-mpegURL)/i;
const sniffDedup = new Set();

async function recordSniff(url, tabId, type) {
  if (!url || !/^https?:\/\//i.test(url)) return;
  if (url.indexOf("127.0.0.1") >= 0 || url.indexOf("localhost") >= 0) return;
  var key = url.split("?")[0];
  if (sniffDedup.has(key)) return;
  sniffDedup.add(key);
  try {
    var store = await chrome.storage.local.get({ sniffed: [] });
    var list = store.sniffed || [];
    var title = "";
    var pageUrl = "";
    try {
      var tab = await chrome.tabs.get(tabId);
      title = tab && tab.title ? tab.title : "";
      pageUrl = tab && tab.url ? tab.url : "";
    } catch (e) {}
    var name = decodeURIComponent((url.split("/").pop() || "video").split("?")[0]) || "video";
    list.unshift({ url: url, name: name, page: title, pageUrl: pageUrl, type: type, at: Date.now() });
    if (list.length > 60) list = list.slice(0, 60);
    await chrome.storage.local.set({ sniffed: list });
    badge("V", "#7b5cff");
    try { chrome.runtime.sendMessage({ type: "sniffed", count: list.length }); } catch (e) {}
  } catch (e) {}
}

// 主框架响应：文档或媒体类型且 URL 命中视频特征
try {
  chrome.webRequest.onHeadersReceived.addListener(function (details) {
    if (details.type !== "main_frame" && details.type !== "xmlhttprequest" && details.type !== "media") return;
    var ct = "";
    (details.responseHeaders || []).forEach(function (h) {
      if (h.name && h.name.toLowerCase() === "content-type") ct = h.value || "";
    });
    if (VIDEO_RE.test(details.url) || VIDEO_RE.test(ct)) {
      recordSniff(details.url, details.tabId, (ct.indexOf("mpegurl") >= 0 || /\.m3u8/i.test(details.url)) ? "m3u8" : "video");
    }
  }, { urls: ["<all_urls>"] }, ["responseHeaders"]);
} catch (e) {}

// 点击弹窗里的「转发」时由 popup 调用：把嗅探到的 URL 交给本地桥
async function forwardVideo(url, name, referer) {
  const cfg = await getCfg();
  if (!cfg.code) return { ok: false, msg: "未配置配对码" };
  const info = await ping(cfg.port);
  if (!info || !info.enabled) return { ok: false, msg: "应用侧未开启接管" };
  try {
    const cookie = await cookieHeaderFor(url, referer || "");
    const r = await fetchTimeout(base(cfg.port) + "/add", {
      method: "POST",
      headers: { "Content-Type": "application/json", "X-GGW-Key": cfg.code },
      body: JSON.stringify({ url: url, filename: name || "", referer: referer || "", ua: navigator.userAgent || "", cookie: cookie, kind: "video" })
    }, 3000);
    return { ok: r.ok, msg: r.ok ? "已转发" : "转发失败" };
  } catch (e) {
    return { ok: false, msg: "无法连接应用" };
  }
}

chrome.runtime.onMessage.addListener(function (msg, sender, reply) {
  if (!msg || !msg.type) return;
  if (msg.type === "sniffed") { renderBadgeCount(msg.count); return; }
  if (msg.type === "clearSniff") { sniffDedup.clear(); return; }
  if (msg.type === "forwardVideo") {
    forwardVideo(msg.url, msg.name, msg.referer).then(function (r) { reply(r); }).catch(function (e) { reply({ ok: false, msg: "异常" }); });
    return true; // 异步回复
  }
});

// 右键菜单：链接 / 视频 / 音频 → 用格格极磁下载
try {
  chrome.runtime.onInstalled.addListener(function () {
    try {
      chrome.contextMenus.removeAll(function () {
        chrome.contextMenus.create({ id: "ggw-dl-link", title: "用格格极磁下载", contexts: ["link", "video", "audio"] });
      });
    } catch (e) {}
  });
  chrome.contextMenus.onClicked.addListener(function (info, tab) {
    if (info.menuItemId !== "ggw-dl-link") return;
    var u = info.linkUrl || info.srcUrl || "";
    if (!u) return;
    var name = decodeURIComponent((u.split("/").pop() || "download").split("?")[0]) || "download";
    forwardVideo(u, name, (tab && tab.url) || info.pageUrl || "").then(function (r) {
      badge(r && r.ok ? "↓" : "!", r && r.ok ? "#2f7de1" : "#d9534f");
    }).catch(function () {});
  });
} catch (e) {}

function renderBadgeCount(n) {
  if (!n) return;
}
