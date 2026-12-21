// 格格极磁 · 弹窗逻辑：读取/保存同意状态，检查本地服务
const DEFAULT_PORT = 48620;

async function cfg() {
  return await chrome.storage.local.get({ enabled: false, port: DEFAULT_PORT, code: "" });
}

function setMsg(text, cls) {
  const m = document.getElementById("msg");
  m.textContent = text || "";
  m.className = "msg " + (cls || "");
}

async function ping(port) {
  try {
    const r = await fetch("http://127.0.0.1:" + port + "/ping", { cache: "no-store" });
    return r.ok ? await r.json() : null;
  } catch (e) { return null; }
}

async function verify(port, code) {
  try {
    const r = await fetch("http://127.0.0.1:" + port + "/verify", {
      headers: { "X-GGW-Key": code },
      cache: "no-store"
    });
    return r.ok;
  } catch (e) { return false; }
}

async function refreshState() {
  const c = await cfg();
  const dot = document.getElementById("dot");
  const txt = document.getElementById("stateText");
  const info = await ping(c.port);
  if (!info) {
    dot.className = "dot off";
    txt.textContent = "本地服务未运行（请先打开格格坞 → 格格极磁）";
    return false;
  }
  if (!info.enabled) {
    dot.className = "dot on";
    txt.textContent = "本地服务在线 · 应用侧尚未同意接管";
    return true;
  }
  if (c.enabled && c.code) {
    dot.className = "dot on";
    txt.textContent = "本地服务在线 · 已同意接管";
  } else {
    dot.className = "dot on";
    txt.textContent = "本地服务在线 · 等待你同意";
  }
  return true;
}

async function load() {
  const c = await cfg();
  document.getElementById("code").value = c.code || "";
  document.getElementById("agree").checked = !!c.enabled;
  document.getElementById("save").textContent = c.enabled ? "保存修改" : "保存并启用";
  await refreshState();
}

document.getElementById("save").addEventListener("click", async function () {
  const c = await cfg();
  const code = document.getElementById("code").value.trim().toUpperCase();
  const agree = document.getElementById("agree").checked;
  if (agree && !code) { setMsg("请先填写配对码。", "bad"); return; }
  const online = await refreshState();
  if (agree && online) {
    const ok = await verify(c.port, code);
    if (!ok) { setMsg("配对码不正确，或应用侧还没勾选「同意接管」。", "bad"); return; }
  }
  await chrome.storage.local.set({ enabled: agree, code: code, port: DEFAULT_PORT });
  document.getElementById("save").textContent = agree ? "保存修改" : "保存并启用";
  setMsg(agree ? (online ? "已同意并启用接管。" : "已保存；本地服务启动后生效。") : "已保存（未同意，不接管）。", "ok");
  await refreshState();
});

document.getElementById("off").addEventListener("click", async function () {
  await chrome.storage.local.set({ enabled: false });
  document.getElementById("agree").checked = false;
  document.getElementById("save").textContent = "保存并启用";
  setMsg("已暂停接管，浏览器下载恢复默认行为。", "ok");
  await refreshState();
});

document.getElementById("agree").addEventListener("change", function () {
  if (this.checked) setMsg("请确认配对码后点击「保存并启用」。", "");
  else setMsg("", "");
});

// ---------- 嗅探视频列表 ----------
function esc(s) { return (s || "").replace(/[<>&"]/g, function (c) { return { "<":"&lt;", ">":"&gt;", "&":"&amp;", '"':"&quot;" }[c]; }); }

async function renderSniff() {
  const store = await chrome.storage.local.get({ sniffed: [] });
  const list = store.sniffed || [];
  document.getElementById("sniffCount").textContent = "(" + list.length + ")";
  const box = document.getElementById("sniffList");
  if (!list.length) {
    box.innerHTML = '<div class="sniffEmpty">浏览网页时会自动识别 m3u8 / 视频直链，只记录不下载。</div>';
    return;
  }
  var html = "";
  list.forEach(function (v, i) {
    var tag = v.type === "m3u8" ? '<span class="tag">m3u8</span>' : '<span class="tag" style="background:#e8f2ff;color:#2f7de1">video</span>';
    html += '<div class="sniffItem"><div class="sniffName">' + tag + esc(v.name) + '</div>' +
            '<div class="sniffMeta" title="' + esc(v.url) + '">' + esc(v.page || v.url) + '</div>' +
            '<span class="sniffSend" data-i="' + i + '">转发下载</span></div>';
  });
  box.innerHTML = html;
  box.querySelectorAll(".sniffSend").forEach(function (btn) {
    btn.addEventListener("click", async function () {
      var v = list[parseInt(btn.getAttribute("data-i"), 10)];
      btn.textContent = "转发中…";
      const r = await chrome.runtime.sendMessage({ type: "forwardVideo", url: v.url, name: v.name, referer: v.pageUrl || "" });
      btn.textContent = r && r.ok ? "已转发" : (r && r.msg) || "失败";
      setTimeout(renderSniff, 1200);
    });
  });
}

document.getElementById("sniffClear").addEventListener("click", async function () {
  await chrome.storage.local.set({ sniffed: [] });
  sniffDedupClear();
  await renderSniff();
});

function sniffDedupClear() {
  try { chrome.runtime.sendMessage({ type: "clearSniff" }); } catch (e) {}
}

document.addEventListener("DOMContentLoaded", function () { load(); renderSniff(); });
