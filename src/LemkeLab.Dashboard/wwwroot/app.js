'use strict';
const zone = 'Europe/Berlin';
const clock = document.querySelector('#clock');
const today = document.querySelector('#today');
const greeting = document.querySelector('#greeting');
function updateClock() {
  const now = new Date();
  clock.textContent = new Intl.DateTimeFormat('de-DE',{timeZone:zone,hour:'2-digit',minute:'2-digit',hourCycle:'h23'}).format(now);
  today.textContent = new Intl.DateTimeFormat('de-DE',{timeZone:zone,weekday:'short',day:'2-digit',month:'short',year:'numeric'}).format(now);
  const hour = Number(new Intl.DateTimeFormat('de-DE',{timeZone:zone,hour:'2-digit',hourCycle:'h23'}).format(now));
  const phrase = hour < 5 ? 'Gute Nacht' : hour < 11 ? 'Guten Morgen' : hour < 18 ? 'Hallo' : 'Guten Abend';
  greeting.replaceChildren(document.createTextNode(phrase+', René'),Object.assign(document.createElement('span'),{textContent:'.'}));
}
updateClock();
setInterval(updateClock, 15000);
const search = document.querySelector('#search');
const buttons = [...document.querySelectorAll('.filter')];
const services = [...document.querySelectorAll('.service')];
const projects = [...document.querySelectorAll('.project')];
let filter = 'all';
function render() {
  const query = search.value.toLocaleLowerCase('de-DE').trim();
  const match = element => (element.textContent+' '+element.dataset.keywords).toLocaleLowerCase('de-DE').includes(query);
  services.forEach(el => {el.hidden = !(match(el) && (filter === 'all' || el.dataset.category === filter));});
  projects.forEach(el => {el.hidden = !match(el);});
  document.querySelector('#no-services').hidden = services.some(el=>!el.hidden);
  document.querySelector('#no-projects').hidden = projects.some(el=>!el.hidden);
}
buttons.forEach(btn=>btn.addEventListener('click',()=>{
  filter=btn.dataset.filter;
  buttons.forEach(b=>{b.classList.toggle('active',b===btn);b.setAttribute('aria-pressed',String(b===btn));});
  render();
}));
search.addEventListener('input',render);
document.addEventListener('keydown',event=>{
  if(event.key==='/' && !/^(INPUT|TEXTAREA|SELECT)$/.test(document.activeElement.tagName)){event.preventDefault();search.focus();}
  if(event.key==='Escape' && document.activeElement===search){search.value='';render();search.blur();}
});
const nav = [...document.querySelectorAll('.nav-link')];
function updateNav(){
  const hash = location.hash.slice(1) || 'overview';
  nav.forEach(link=>{if(link.dataset.nav===hash){link.setAttribute('aria-current','location');}else{link.removeAttribute('aria-current');}});
}
window.addEventListener('hashchange',updateNav);
updateNav();

// Live values are pushed by the host collector, never obtained from a privileged browser API.
const $ = id => document.getElementById(id);
const finite = n => typeof n === 'number' && Number.isFinite(n);
const fmt = new Intl.NumberFormat('de-DE',{maximumFractionDigits:1});
const gb = bytes => finite(bytes) ? fmt.format(bytes/1073741824)+' GiB' : '—';
const pct = n => finite(n) ? fmt.format(n)+' %' : '—';
const clockFmt = new Intl.DateTimeFormat('de-DE',{timeZone:zone,hour:'2-digit',minute:'2-digit',second:'2-digit'});
const localTime = value => {
  const d = new Date(value);
  return value && !Number.isNaN(d.getTime()) ? clockFmt.format(d) : '—';
};
const duration = seconds => finite(seconds) ? Math.floor(seconds/86400)+' T '+Math.floor(seconds%86400/3600)+' Std.' : '—';
function text(id,value){$(id).textContent=value;}
function meter(id,value){
  const element=$(id);
  element.hidden=!finite(value);
  if(!element.hidden){element.value=Math.max(0,Math.min(100,value));element.classList.toggle('warn',value>=75&&value<90);element.classList.toggle('danger',value>=90);}
}
function ratio(used,total){return finite(used)&&finite(total)&&total>0?used/total*100:null;}
function badge(state,message){$('live-badge').className='live-badge '+state;text('live-state',message);}
const statusLabels={up:'Online',down:'Offline',pending:'Prüfung',maintenance:'Wartung',unknown:'Unbekannt'};
function renderMetrics(s,stale){
  s=s||{};
  text('metric-cpu',pct(s.cpuPercent));meter('meter-cpu',s.cpuPercent);
  const ram=ratio(s.memoryUsedBytes,s.memoryTotalBytes);
  text('metric-ram',pct(ram));meter('meter-ram',ram);
  text('ram-detail',finite(ram)?gb(s.memoryUsedBytes)+' / '+gb(s.memoryTotalBytes):'Keine Daten');
  text('metric-temp',finite(s.temperatureCelsius)?fmt.format(s.temperatureCelsius)+' °C':'—');meter('meter-temp',s.temperatureCelsius);
  const disk=ratio(s.diskUsedBytes,s.diskTotalBytes);
  text('metric-disk',pct(disk));meter('meter-disk',disk);
  text('disk-detail',finite(disk)?gb(s.diskUsedBytes)+' / '+gb(s.diskTotalBytes):'Keine Daten');
  text('metric-host',typeof s.hostname==='string'?s.hostname:'homelab');
  text('metric-uptime',duration(s.uptimeSeconds));
  ['metric-cpu','metric-ram','metric-temp','metric-disk'].forEach(id=>$(id).classList.toggle('stale',stale));
}
function td(tr,value){const cell=document.createElement('td');cell.textContent=value;tr.append(cell);return cell;}
function renderMonitors(response,stale){
  const body=$('monitor-body');body.replaceChildren();
  const monitors=Array.isArray(response.monitors)?response.monitors:[];
  let up=0,down=0,other=0;
  if(response.monitorSourceAvailable&&!stale){
    for(const monitor of monitors){
      const tr=document.createElement('tr');
      const state=Object.hasOwn(statusLabels,monitor.state)?monitor.state:'unknown';
      if(state==='up')up++;else if(state==='down')down++;else other++;
      td(tr,monitor.name||'Unbenannter Monitor');
      const cell=td(tr,'');const pill=document.createElement('span');pill.className='status-pill '+state;pill.textContent=statusLabels[state];cell.append(pill);
      td(tr,state!=='unknown'&&finite(monitor.pingMs)?fmt.format(monitor.pingMs)+' ms':'—');
      td(tr,pct(monitor.uptime24Percent));
      td(tr,localTime(monitor.checkedAt));
      body.append(tr);
    }
  }
  text('count-up',response.monitorSourceAvailable&&!stale?String(up):'—');
  text('count-down',response.monitorSourceAvailable&&!stale?String(down):'—');
  text('count-other',response.monitorSourceAvailable&&!stale?String(other):'—');
  $('monitor-table-wrap').hidden=!(response.monitorSourceAvailable&&!stale&&monitors.length);
  const message=stale?'Keine aktuellen Monitordaten. Status wird nicht als online oder offline gewertet.':!response.monitorSourceAvailable?'Kuma-Statusquelle nicht verfügbar. Prüfe die private Statusseite homelab-live.':!monitors.length?'Noch keine Monitore auf der Kuma-Statusseite ausgewählt.':'';
  text('monitor-notice',message);$('monitor-notice').hidden=!message;
}
let lastResponse=null;
function renderLive(response,offline=false){
  // Server's stale flag is authoritative; local clock check only used after transport failure.
  const stale=offline||response.stale||!response.capturedAt;
  renderMetrics(response.system,stale);
  renderMonitors(response,stale);
  if(offline){badge('error','Verbindung unterbrochen');}
  else if(!response.capturedAt){badge('waiting','Warte auf Messdaten');}
  else if(stale){badge('stale','Messdaten veraltet');}
  else{badge('','Live-Daten empfangen');}
  text('live-time',response.capturedAt?'Letzter Snapshot: '+localTime(response.capturedAt)+(stale?' · nicht aktuell':''):'Noch kein Messwert empfangen');
}
async function poll(){
  try{
    const response=await fetch('/api/dashboard',{cache:'no-store',credentials:'same-origin',redirect:'error',headers:{Accept:'application/json'},signal:AbortSignal.timeout(8000)});
    if(!response.ok)throw new Error('HTTP '+response.status);
    const data=await response.json();
    if(typeof data.stale!=='boolean'||!Array.isArray(data.monitors))throw new Error('Unexpected shape');
    lastResponse=data;renderLive(data);
  }catch{
    renderLive(lastResponse||{stale:true,system:null,monitors:[],monitorSourceAvailable:false},true);
  }finally{setTimeout(poll,15000);}
}
poll();
