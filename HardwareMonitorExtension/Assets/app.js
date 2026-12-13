// Hardware Monitor data dashboard.
// Prefer live-data.js written by the extension (window.__HW_LIVE__); use local demo data when no live snapshot exists.

(() => {
  "use strict";

  const N = 90;
  const TH = { warm: 70, hot: 80, crit: 90 };
  const COLORS = {
    cpu: "#5ad1ff", load: "#7dcfff", power: "#f7768e",
    gpu: "#c792ea", hot: "#bb9af7", gload: "#9a88f5",
    disk: "#f6c177", act: "#e0af68", rw: "#ff9e64",
    fan: "#9ece6a", board: "#f7768e", mem: "#7dcfff",
    freq: "#c0caf5", volt: "#73daca",
  };

  function mk(id, group, name, short, kind, unit, value, source) {
    return { id, group, name, short, kind, unit, value, source, history: [], drift: kind === "temperature" ? 0.8 : 1.5 };
  }

  const demoSensors = () => [
    mk("cpu-pkg", "CPU", "CPU package temperature", "CPU package", "temperature", "°C", 48, "Demo · simulated"),
    mk("cpu-core", "CPU", "CPU average core temperature", "CPU core", "temperature", "°C", 46, "Demo · simulated"),
    mk("cpu-load", "CPU", "CPU total load", "CPU", "load", "%", 18, "Demo · simulated"),
    mk("cpu-ppt", "CPU", "CPU package power", "CPU power", "power", "W", 28, "Demo · simulated"),
    mk("cpu-freq", "CPU", "CPU core clock", "CPU clock", "clock", "MHz", 3200, "Demo · simulated"),
    mk("gpu-core", "GPU", "GPU core temperature", "GPU core", "temperature", "°C", 44, "Demo · simulated"),
    mk("gpu-hot", "GPU", "GPU Hot Spot", "GPU hot spot", "temperature", "°C", 52, "Demo · simulated"),
    mk("gpu-load", "GPU", "GPU core load", "GPU", "load", "%", 12, "Demo · simulated"),
    mk("gpu-power", "GPU", "GPU power", "GPU power", "power", "W", 22, "Demo · simulated"),
    mk("ssd-temp", "Storage", "SSD temperature", "SSD temperature", "temperature", "°C", 37, "Demo · simulated"),
    mk("ssd-read", "Storage", "SSD read rate", "SSD read", "data", "MB/s", 12, "Demo · simulated"),
    mk("mb-temp", "Motherboard", "Motherboard temperature", "Motherboard", "temperature", "°C", 35, "Demo · simulated"),
    mk("cpu-fan", "Motherboard", "CPU fan speed", "CPU fan", "fan", "RPM", 900, "Demo · simulated"),
    mk("mem-load", "Memory", "Memory load", "Memory", "load", "%", 42, "Demo · simulated"),
  ];

  const state = {
    sensors: demoSensors(),
    live: false,
    lastLiveTs: 0,
    selected: null,
    pinned: ["cpu-pkg", "cpu-load", "cpu-ppt", "gpu-core", "ssd-temp", "mem-load"],
    compact: false,
    paused: false,
    stress: false,
    ms: 1000,
    timer: null,
    last: null,
  };
  state.selected = "cpu-pkg";

  const $ = (id) => document.getElementById(id);
  const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
  const randn = () => {
    let u = 0, v = 0;
    while (!u) u = Math.random();
    while (!v) v = Math.random();
    return Math.sqrt(-2 * Math.log(u)) * Math.cos(2 * Math.PI * v);
  };

  function normalizeKind(k) {
    const s = String(k || "").toLowerCase();
    if (s.includes("temp")) return "temperature";
    if (s.includes("load") || s === "level") return "load";
    if (s.includes("power")) return "power";
    if (s.includes("fan")) return "fan";
    if (s.includes("clock")) return "clock";
    if (s.includes("data") || s.includes("throughput")) return "data";
    if (s.includes("volt")) return "voltage";
    return s || "other";
  }

  function shortOf(s) {
    if (s.short) return s.short;
    const n = s.name || s.id || "Reading";
    return n.length > 10 ? n.slice(0, 10) : n;
  }

  function applyLive() {
    const live = window.__HW_LIVE__;
    if (!live || !Array.isArray(live.sensors)) return false;

    const next = live.sensors.map((s) => ({
      id: s.id,
      group: s.group || "Other",
      name: s.name || s.id,
      short: shortOf(s),
      kind: normalizeKind(s.kind),
      unit: s.unit || "",
      value: Number(s.value) || 0,
      source: s.source || "PawnIO/LHM",
      history: Array.isArray(s.history) ? s.history.map(Number) : [],
      drift: 0,
    }));

    // Preserve accumulated local history when the live history is shorter.
    const prev = new Map(state.sensors.map((x) => [x.id, x]));
    for (const s of next) {
      const old = prev.get(s.id);
      if (state.paused && old) {
        s.value = old.value;
        s.history = old.history;
        continue;
      }
      if (old && old.history.length > s.history.length) {
        const tail = old.history.slice(0, old.history.length - s.history.length);
        s.history = tail.concat(s.history).slice(-N);
      }
      if (s.history.length < 2) {
        // Ensure at least two points for plotting.
        while (s.history.length < 2) s.history.unshift(s.value);
      }
      if (s.history.length > N) s.history = s.history.slice(-N);
    }

    state.sensors = next;
    state.live = true;
    state.lastLiveTs = Date.now();
    state.last = live.timestamp ? new Date(live.timestamp) : new Date();
    if (!state.sensors.some((s) => s.id === state.selected))
      state.selected = state.sensors[0]?.id || null;
    if (state.pinned.length === 0)
      state.pinned = state.sensors.filter((s) => s.kind === "temperature").slice(0, 6).map((s) => s.id);
    return true;
  }

  function reloadLive() {
    const tag = document.createElement("script");
    tag.src = "live-data.js?t=" + Date.now();
    tag.onload = () => {
      tag.remove();
      if (applyLive()) render();
      // Mark data stale after eight seconds without updates, while retaining the last snapshot.
      if (state.live && Date.now() - state.lastLiveTs > 8000) {
        $("metaLine").textContent = "Live updates stopped (keep the extension running) · Last update " +
          (state.last ? state.last.toLocaleTimeString("en-US", { hour12: false }) : "—");
      }
    };
    tag.onerror = () => { tag.remove(); };
    document.head.appendChild(tag);
  }

  function fmt(s) {
    switch (s.kind) {
      case "temperature": return `${Math.round(s.value)}°C`;
      case "load": return `${Math.round(s.value)}%`;
      case "clock": return `${Math.round(s.value)} MHz`;
      case "power": return s.value >= 100 ? `${Math.round(s.value)} W` : `${s.value.toFixed(1)} W`;
      case "fan": return `${Math.round(s.value)} RPM`;
      case "data": return `${s.value.toFixed(1)} ${s.unit || ""}`.trim();
      case "voltage": return `${s.value.toFixed(2)} V`;
      default: return `${s.value.toFixed(1)}${s.unit ? " " + s.unit : ""}`;
    }
  }

  function heat(v) {
    if (v >= TH.crit) return "crit";
    if (v >= TH.hot) return "hot";
    if (v >= TH.warm) return "warn";
    return "";
  }

  function targets() {
    const cpuLoad = state.sensors.find((s) => s.id === "cpu-load")?.value || 18;
    const stress = state.stress ? 1 : 0;
    return {
      "cpu-pkg": 42 + stress * 30 + cpuLoad * 0.25,
      "cpu-core": 40 + stress * 28 + cpuLoad * 0.22,
      "cpu-load": stress ? 78 : 16,
      "cpu-ppt": 12 + 65 * (cpuLoad / 100) + stress * 20,
      "cpu-freq": stress ? 4800 : 3200,
      "gpu-core": 40 + stress * 28,
      "gpu-hot": 48 + stress * 30,
      "gpu-load": stress ? 82 : 10,
      "gpu-power": stress ? 140 : 22,
      "ssd-temp": 36 + stress * 4,
      "ssd-read": stress ? 380 : 12,
      "mb-temp": 34 + stress * 6,
      "cpu-fan": 700 + cpuLoad * 12 + stress * 400,
      "mem-load": 42,
    };
  }

  function sampleDemo() {
    if (state.paused || state.live) return;
    const t = targets();
    for (const s of state.sensors) {
      const target = t[s.id] ?? s.value;
      const next = s.value + (target - s.value) * 0.22 + randn() * s.drift * 0.35;
      s.value = s.kind === "load" ? clamp(next, 0, 100)
        : s.kind === "temperature" ? clamp(next, 28, 105)
        : s.kind === "fan" ? clamp(next, 400, 4000)
        : s.kind === "clock" ? clamp(next, 800, 6000)
        : Math.max(0, next);
      s.history.push(s.value);
      if (s.history.length > N) s.history.shift();
    }
    state.last = new Date();
  }

  function setupCanvas(c, h) {
    const dpr = window.devicePixelRatio || 1;
    const w = c.clientWidth || 360;
    const hh = h || 110;
    c.width = Math.floor(w * dpr);
    c.height = Math.floor(hh * dpr);
    const ctx = c.getContext("2d");
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, w, hh);
    return { ctx, w, h: hh };
  }

  const stickyY = new Map(); // id -> {min,max}; the range only expands.

  function stickyRange(id, pts) {
    if (!pts || pts.length < 2) return null;
    const finite = pts.filter((v) => Number.isFinite(v));
    if (!finite.length) return null;
    let mn = Math.min(...finite);
    let mx = Math.max(...finite);
    if (mx - mn < 1e-9) { mn -= 0.5; mx += 0.5; }

    const old = stickyY.get(id);
    if (!old) {
      // Add visual padding on the first observation.
      const span = Math.max(mx - mn, 1);
      const pad = span * 0.04;
      const range = { min: mn - pad, max: mx + pad };
      stickyY.set(id, range);
      return range;
    }

    // Expand only when data crosses a boundary; otherwise retain the range without shrinking or adding padding.
    let lo = old.min;
    let hi = old.max;
    if (mn < lo) lo = mn;
    if (mx > hi) hi = mx;
    if (hi - lo < 1) {
      const mid = (lo + hi) / 2;
      lo = mid - 0.5;
      hi = mid + 0.5;
    }
    const range = { min: lo, max: hi };
    stickyY.set(id, range);
    return range;
  }

  function drawSeries(ctx, pts, color, w, h, pad, forced) {
    if (!pts || pts.length < 2) return;
    const data = pts.slice(-N);
    let mn, mx;
    if (forced) {
      mn = forced.min;
      mx = forced.max;
    } else {
      mn = Math.min(...data);
      mx = Math.max(...data);
      if (mx - mn < 1) mx = mn + 1;
    }
    if (mx - mn < 1e-9) mx = mn + 1;
    const xAt = (i) => pad + (i / (N - 1)) * (w - pad * 2);
    const yAt = (v) => pad + (1 - (v - mn) / (mx - mn)) * (h - pad * 2);

    ctx.beginPath();
    data.forEach((v, i) => {
      const x = xAt(i + (N - data.length));
      const y = yAt(v);
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    });
    const x0 = xAt(N - data.length), x1 = xAt(N - 1);
    ctx.lineTo(x1, h - pad);
    ctx.lineTo(x0, h - pad);
    ctx.closePath();
    const g = ctx.createLinearGradient(0, pad, 0, h - pad);
    g.addColorStop(0, color + "44");
    g.addColorStop(1, color + "05");
    ctx.fillStyle = g;
    ctx.fill();

    ctx.beginPath();
    data.forEach((v, i) => {
      const x = xAt(i + (N - data.length));
      const y = yAt(v);
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    });
    ctx.strokeStyle = color;
    ctx.lineWidth = 1.8;
    ctx.lineJoin = "round";
    ctx.stroke();
    ctx.beginPath();
    ctx.arc(x1, yAt(data[data.length - 1]), 3, 0, Math.PI * 2);
    ctx.fillStyle = color;
    ctx.fill();
  }

  function grid(ctx, w, h) {
    ctx.strokeStyle = "rgba(255,255,255,.05)";
    ctx.lineWidth = 1;
    for (let i = 0; i <= 3; i++) {
      const y = (h * i) / 3;
      ctx.beginPath(); ctx.moveTo(0, y); ctx.lineTo(w, y); ctx.stroke();
    }
  }

  function drawMain() {
    const s = state.sensors.find((x) => x.id === state.selected) || state.sensors[0];
    const g = setupCanvas($("mainChart"), 240);
    if (!s) {
      $("chartTitle").textContent = "No visible sensors";
      $("chartStats").textContent = "Configure sensor visibility in the extension settings.";
      $("chartLegend").textContent = "";
      return;
    }
    grid(g.ctx, g.w, g.h);
    const color = s.kind === "temperature" ? COLORS.cpu : s.kind === "power" ? COLORS.power : COLORS.load;
    const forced = stickyRange(s.id, s.history);
    drawSeries(g.ctx, s.history, color, g.w, g.h, 8, forced);
    $("chartTitle").textContent = s.name;
    const mn = Math.min(...s.history), mx = Math.max(...s.history);
    $("chartStats").textContent = `${fmt(s)} · ${mn.toFixed(0)}–${mx.toFixed(0)} · ${s.history.length} points`;
    $("chartLegend").innerHTML = `<span><i style="background:${color}"></i>${s.short}</span><span>${s.source}</span>`;
  }

  function drawMini(canvasId, ids) {
    const g = setupCanvas($(canvasId), 110);
    grid(g.ctx, g.w, g.h);
    const palette = [COLORS.cpu, COLORS.load, COLORS.power];
    ids.forEach((id, i) => {
      const s = state.sensors.find((x) => x.id === id);
      if (!s) return;
      drawSeries(g.ctx, s.history, palette[i % palette.length], g.w, g.h, 4);
    });
  }

  function rowHtml(s) {
    const lv = s.kind === "temperature" ? heat(s.value) : "";
    return `<div class="row ${lv} ${s.id === state.selected ? "sel" : ""}" data-id="${s.id}">
      <div>
        <div class="name">${s.short}</div>
        <div class="sub">${s.group} · ${s.source}</div>
      </div>
      <div class="val">${fmt(s)}</div>
    </div>`;
  }

  function pick(id) { return state.sensors.find((s) => s.id === id); }
  function pickByGroup(group, kind, n) {
    return state.sensors.filter((s) => s.group === group && (!kind || s.kind === kind)).slice(0, n);
  }

  function render() {
    const cpuT = pick("cpu-pkg") || pickByGroup("CPU", "temperature")[0];
    const cpuP = pick("cpu-ppt") || pickByGroup("CPU", "power")[0];
    const cpuL = pick("cpu-load") || pickByGroup("CPU", "load")[0];
    const gpuT = pick("gpu-core") || pickByGroup("GPU", "temperature")[0];
    const diskT = pick("ssd-temp") || pickByGroup("Storage", "temperature")[0];
    const fan = pick("cpu-fan") || state.sensors.find((s) => s.kind === "fan");
    const mb = pick("mb-temp") || pickByGroup("Motherboard", "temperature")[0];
    const mem = pick("mem-load") || pickByGroup("Memory", "load")[0];

    const kpis = [
      ["CPU temp", cpuT, COLORS.cpu],
      ["CPU power", cpuP, COLORS.power],
      ["CPU load", cpuL, COLORS.load],
      ["GPU temp", gpuT, COLORS.gpu],
      ["SSD temp", diskT, COLORS.disk],
      ["Fan", fan, COLORS.fan],
      ["Motherboard", mb, COLORS.board],
      ["Memory", mem, COLORS.mem],
    ];
    $("kpis").innerHTML = kpis.map(([label, s, c]) =>
      `<div class="kpi"><b style="color:${c}">${s ? fmt(s) : "—"}</b><small>${label}</small></div>`
    ).join("");

    const mode = state.live ? "Live data · PawnIO/LHM" : "Demo data (live-data.js not detected)";
    $("metaLine").textContent = (state.last ? `Updated ${state.last.toLocaleTimeString("en-US", { hour12: false })} · ` : "") +
      `${state.sensors.length} sensors · ${mode}${state.paused ? " · Paused" : ""}`;
    $("listCount").textContent = String(state.sensors.length);
    $("dockMode").textContent = state.compact ? "Compact" : "Default";

    const pinIds = state.pinned.filter((id) => state.sensors.some((s) => s.id === id));
    if (pinIds.length === 0) pinIds.push(...state.sensors.filter((s) => s.kind === "temperature").slice(0, 6).map((s) => s.id));

    $("dock").innerHTML = pinIds
      .map((id) => pick(id))
      .filter(Boolean)
      .map((s) => {
        const lv = s.kind === "temperature" ? heat(s.value) : "";
        return `<div class="band ${lv} ${s.id === state.selected ? "sel" : ""}" data-id="${s.id}">
          <div class="n">${s.short}</div>
          <div class="v">${fmt(s)}</div>
        </div>`;
      }).join("");

    let list = state.sensors;
    if (state.compact) {
      list = state.sensors.filter((s) =>
        ["temperature", "load", "power"].includes(s.kind) &&
        ["CPU", "GPU", "Storage", "Motherboard", "Memory"].includes(s.group)
      ).slice(0, 16);
    }
    $("sensorList").innerHTML = list.map(rowHtml).join("");

    drawMain();

    const fillRows = (elId, items) => {
      $(elId).innerHTML = items.filter(Boolean).map((s) =>
        `<div class="r"><span>${s.short}</span><span>${fmt(s)}</span></div>`
      ).join("");
    };

    const cpuItems = pickByGroup("CPU").slice(0, 6);
    drawMini("cpuMini", cpuItems.map((s) => s.id));
    fillRows("cpuRows", cpuItems);
    $("cpuNow").textContent = cpuT ? fmt(cpuT) : "—";

    const gpuItems = pickByGroup("GPU").slice(0, 6);
    drawMini("gpuMini", gpuItems.map((s) => s.id));
    fillRows("gpuRows", gpuItems);
    $("gpuNow").textContent = gpuT ? fmt(gpuT) : "—";

    const diskItems = pickByGroup("Storage").slice(0, 6);
    drawMini("diskMini", diskItems.map((s) => s.id));
    fillRows("diskRows", diskItems);
    $("diskNow").textContent = diskT ? fmt(diskT) : "—";

    const miscItems = [
      mb, fan, mem,
      ...state.sensors.filter((s) => s.group === "Motherboard" || s.group === "Memory").slice(0, 6)
    ].filter(Boolean);
    const miscUnique = [];
    const seen = new Set();
    for (const s of miscItems) { if (!seen.has(s.id)) { seen.add(s.id); miscUnique.push(s); } }
    drawMini("miscMini", miscUnique.map((s) => s.id));
    fillRows("miscRows", miscUnique.slice(0, 8));
    $("miscNow").textContent = fan ? fmt(fan) : "—";

    $("dataTable").querySelector("tbody").innerHTML = state.sensors.map((s) => {
      const pinned = state.pinned.includes(s.id);
      return `<tr data-id="${s.id}">
        <td>${s.name}</td>
        <td>${s.group}</td>
        <td>${s.kind}</td>
        <td class="mono">${fmt(s)}</td>
        <td style="color:var(--muted);font-size:11px">${s.source}</td>
        <td><button type="button" class="pin ${pinned ? "on" : ""}" data-pin="${s.id}">${pinned ? "Pinned" : "Pin"}</button></td>
      </tr>`;
    }).join("");
  }

  function tick() {
    if (state.live) reloadLive();
    else sampleDemo();
    render();
  }

  function restart() {
    if (state.timer) clearInterval(state.timer);
    state.timer = setInterval(tick, state.live ? 1500 : state.ms);
  }

  $("sizeSeg").addEventListener("click", (e) => {
    const b = e.target.closest("button[data-size]");
    if (!b) return;
    state.compact = b.dataset.size === "compact";
    [...$("sizeSeg").querySelectorAll("button")].forEach((x) => x.classList.toggle("active", x === b));
    render();
  });
  $("stressBtn").addEventListener("click", () => {
    state.stress = !state.stress;
    $("stressBtn").classList.toggle("on", state.stress);
  });
  $("pauseBtn").addEventListener("click", () => {
    state.paused = !state.paused;
    $("pauseBtn").classList.toggle("on", state.paused);
    $("pauseBtn").textContent = state.paused ? "Resume" : "Pause";
    render();
  });
  $("sensorList").addEventListener("click", (e) => {
    const row = e.target.closest(".row[data-id]");
    if (!row) return;
    state.selected = row.dataset.id;
    render();
  });
  $("dock").addEventListener("click", (e) => {
    const band = e.target.closest(".band[data-id]");
    if (!band) return;
    state.selected = band.dataset.id;
    render();
  });
  $("dataTable").addEventListener("click", (e) => {
    const pin = e.target.closest("[data-pin]");
    if (pin) {
      const id = pin.dataset.pin;
      state.pinned = state.pinned.includes(id)
        ? state.pinned.filter((x) => x !== id)
        : [...state.pinned, id];
      render();
      return;
    }
    const tr = e.target.closest("tr[data-id]");
    if (tr) { state.selected = tr.dataset.id; render(); }
  });
  window.addEventListener("resize", () => render());

  // Start with live data if available, otherwise seed the demo.
  if (applyLive()) {
    restart();
  } else {
    for (let i = 0; i < 45; i++) sampleDemo();
    render();
    restart();
  }
  // Request live data once more after startup; synchronous loading may already have populated it.
  setTimeout(reloadLive, 200);
})();
