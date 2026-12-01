const $ = id => document.getElementById(id);
const port = chrome.runtime.connect({ name: 'redfinder-popup' });
let currentState = 'disconnected';

const fields = ['targetColor','tolerance','minArea','timeout','interval','clickButton','doubleClick','duration','minBend','maxBend','minEvents','maxEvents'];
const defaults = { targetColor:'#EFF3F6', tolerance:1, minArea:150, timeout:15, interval:250, clickButton:'Left', doubleClick:false, duration:0, minBend:0.08, maxBend:0.40, minEvents:2, maxEvents:3 };

function hexToRgb(hex){
  const h = String(hex || '').replace('#','');
  return {
    r: parseInt(h.slice(0,2),16) || 0,
    g: parseInt(h.slice(2,4),16) || 0,
    b: parseInt(h.slice(4,6),16) || 0
  };
}

async function loadSettings(){
  const saved = await chrome.storage.local.get('settings');
  const values = { ...defaults, ...(saved.settings || {}) };
  for (const id of fields) {
    if (id === 'doubleClick') $(id).checked = Boolean(values[id]);
    else $(id).value = values[id];
  }
}
function readSettings(){
  const { r, g, b } = hexToRgb($('targetColor').value);
  return {
    TargetR: r, TargetG: g, TargetB: b,
    ColorTolerance: Number($('tolerance').value),
    MinAreaPx: Number($('minArea').value), SearchTimeoutSeconds: Number($('timeout').value),
    ScanIntervalMs: Number($('interval').value), ClickButton: $('clickButton').value,
    DoubleClick: $('doubleClick').checked, DurationOverride: Number($('duration').value),
    MinBend: Number($('minBend').value), MaxBend: Number($('maxBend').value),
    MinEvents: Number($('minEvents').value), MaxEvents: Number($('maxEvents').value)
  };
}
async function saveSettings(){
  const s = { targetColor:$('targetColor').value, tolerance:+$('tolerance').value, minArea:+$('minArea').value, timeout:+$('timeout').value, interval:+$('interval').value, clickButton:$('clickButton').value, doubleClick:$('doubleClick').checked, duration:+$('duration').value, minBend:+$('minBend').value, maxBend:+$('maxBend').value, minEvents:+$('minEvents').value, maxEvents:+$('maxEvents').value };
  await chrome.storage.local.set({settings:s});
}
function renderStatus(msg){
  currentState = msg.state || 'disconnected';
  $('stateLabel').textContent = ({searching:'Searching', 'target-found':'Target found',running:'Running',done:'Completed',stopped:'Stopped','not-found':'No target',error:'Error',disconnected:'Disconnected'})[currentState] || currentState;
  $('statusMessage').textContent = msg.message || '';
  $('coords').textContent = Number.isFinite(msg.x) ? `X ${msg.x} · Y ${msg.y}` : '';
  $('stateDot').classList.toggle('active',['searching','running','target-found'].includes(currentState));
  $('start').disabled = ['searching','running','target-found'].includes(currentState);
  $('stop').disabled = !['searching','running','target-found'].includes(currentState);
}
port.onMessage.addListener(msg => { if(msg.type==='native-status') renderStatus(msg); });
$('start').addEventListener('click', async()=>{ await saveSettings(); port.postMessage({command:'start',settings:readSettings()}); renderStatus({state:'searching',message:'Starting desktop scan…'}); });
$('stop').addEventListener('click',()=>{port.postMessage({command:'stop'});renderStatus({state:'stopped',message:'Stop requested.'});});
for(const id of fields) $(id).addEventListener('change',saveSettings);
loadSettings();
