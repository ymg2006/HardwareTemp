const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const test = require('node:test');

// Run the shipped dashboard with a small DOM/canvas adapter, without adding a browser dependency.
function dashboard(sensors) {
  const elements = new Map();
  const context2d = new Proxy({}, { get: (_, key) => key === 'createLinearGradient'
    ? () => ({ addColorStop() {} }) : () => {} });
  function element(id) {
    if (!elements.has(id)) elements.set(id, {
      innerHTML: '', textContent: '', clientWidth: 360, listeners: {},
      classList: { toggle() {} }, getContext: () => context2d,
      addEventListener(name, callback) { this.listeners[name] = callback; },
      querySelector: name => element(id + '/' + name), querySelectorAll: () => [],
    });
    return elements.get(id);
  }
  let interval;
  const window = { __HW_LIVE__: { sensors }, devicePixelRatio: 1, addEventListener() {} };
  let removed = 0;
  const document = {
    getElementById: element,
    createElement: () => ({ remove() { removed++; } }),
    head: { appendChild(tag) { tag.onload(); } },
  };
  const context = vm.createContext({ window, document, console, Date, Math, Map, Set,
    setInterval(callback) { interval = callback; return 1; }, clearInterval() {}, setTimeout() {} });
  vm.runInContext(fs.readFileSync('HardwareMonitorExtension/Assets/app.js', 'utf8'), context);
  interval();
  return { element, update(next) { window.__HW_LIVE__ = { sensors: next }; interval(); },
    removed: () => removed };
}
const cpu = { id: 'cpu-pkg', group: 'CPU', name: 'CPU temperature', short: 'CPU', kind: 'temperature', value: 42, history: [40, 42] };
const gpu = { id: 'gpu-core', group: 'GPU', name: 'GPU temperature', short: 'GPU', kind: 'temperature', value: 50, history: [49, 50] };

test('Deselect All clears every dashboard surface and accepts an empty live snapshot', () => {
  const app = dashboard([cpu, gpu]);
  assert.match(app.element('sensorList').innerHTML, /cpu-pkg/);
  app.update([]);
  for (const id of ['sensorList', 'dock', 'cpuRows', 'gpuRows', 'diskRows', 'miscRows', 'dataTable/tbody'])
    assert.equal(app.element(id).innerHTML, '', id);
  assert.equal(app.element('listCount').textContent, '0');
  assert.equal(app.element('chartTitle').textContent, 'No visible sensors');
  assert.equal(app.element('chartLegend').textContent, '');
  assert.doesNotMatch(app.element('kpis').innerHTML, /42|50/);
  app.update([cpu, gpu]);
  assert.match(app.element('sensorList').innerHTML, /cpu-pkg/);
  assert.match(app.element('dock').innerHTML, /cpu-pkg/);
  assert.equal(app.element('chartTitle').textContent, 'CPU temperature');
});

test('Hidden CPU never falls back to GPU readings in CPU metrics', () => {
  const app = dashboard([cpu, gpu]);
  app.update([gpu]);
  assert.doesNotMatch(app.element('sensorList').innerHTML, /cpu-pkg/);
  assert.equal(app.element('cpuNow').textContent, '—');
  assert.equal(app.element('cpuRows').innerHTML, '');
});

test('Paused dashboard still applies visibility and releases each live script element', () => {
  const app = dashboard([cpu]);
  app.element('pauseBtn').listeners.click();
  app.update([]);
  assert.equal(app.element('chartTitle').textContent, 'No visible sensors');
  assert.equal(app.element('sensorList').innerHTML, '');
  app.update([cpu]);
  assert.match(app.element('sensorList').innerHTML, /cpu-pkg/);
  assert.equal(app.removed(), 3);
});
