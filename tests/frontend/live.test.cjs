'use strict';
const {test}=require('node:test');
const assert=require('node:assert/strict');
const vm=require('node:vm');
const fs=require('node:fs');
const path=require('node:path');
const code=fs.readFileSync(path.join(__dirname,'../../src/LemkeLab.Dashboard/wwwroot/app.js'),'utf8');
function makeElement(tag='div'){
  const classes=new Set();
  return {tagName:tag.toUpperCase(),children:[],textContent:'',hidden:false,value:'',className:'',dataset:{},
    classList:{toggle:(name,on)=>{if(on)classes.add(name);else classes.delete(name);},contains:name=>classes.has(name)},
    replaceChildren(...v){this.children=v;},append(...v){this.children.push(...v);},setAttribute(){},removeAttribute(){},addEventListener(){},focus(){},blur(){}};
}
function fixture(){
  const elements=new Map();
  const get=id=>{if(!elements.has(id))elements.set(id,makeElement());return elements.get(id);};
  const document={querySelector:s=>get(s.slice(1)),querySelectorAll:()=>[],getElementById:get,
    createElement:tag=>makeElement(tag),createTextNode:text=>({textContent:text}),addEventListener(){},activeElement:makeElement()};
  const ctx=vm.createContext({document,window:{addEventListener(){}},location:{hash:''},setInterval(){},setTimeout(){},
    Intl,Date,AbortSignal,fetch:()=>new Promise(()=>{})});
  vm.runInContext(code,ctx);
  const data={capturedAt:new Date().toISOString(),stale:false,monitorSourceAvailable:true,
    system:{hostname:'homelab',cpuPercent:22.5,memoryUsedBytes:1073741824,memoryTotalBytes:2147483648,temperatureCelsius:48,diskUsedBytes:1,diskTotalBytes:4,uptimeSeconds:90000},
    monitors:[{id:'1',name:'Public',state:'up',pingMs:144,uptime24Percent:99.5,checkedAt:new Date().toISOString()},
      {id:'2',name:'Private',state:'down',pingMs:null,uptime24Percent:95,checkedAt:new Date().toISOString()}]};
  const render=(payload=data,offline=false)=>{ctx.payload=payload;ctx.offline=offline;vm.runInContext('renderLive(payload,offline)',ctx);};
  return {data,get,render};
}
test('real snapshot fills metrics, meters, counts',()=>{
  const f=fixture();f.render();assert.equal(f.get('metric-cpu').textContent,'22,5 %');
  assert.equal(f.get('metric-ram').textContent,'50 %');assert.equal(f.get('meter-disk').value,25);
  assert.equal(f.get('count-up').textContent,'1');assert.equal(f.get('count-down').textContent,'1');
  assert.equal(f.get('monitor-body').children.length,2);
});
test('stale snapshot never claims current online state',()=>{
  const f=fixture();f.render({...f.data,stale:true});
  assert.equal(f.get('count-up').textContent,'—');assert.equal(f.get('monitor-table-wrap').hidden,true);
  assert.equal(f.get('live-state').textContent,'Messdaten veraltet');
});
test('offline transport keeps last value marked stale, not current',()=>{
  const f=fixture();f.render(f.data,true);
  assert.equal(f.get('metric-cpu').textContent,'22,5 %');
  assert.equal(f.get('metric-cpu').classList.contains('stale'),true);
  assert.equal(f.get('count-up').textContent,'—');
});
test('no data shows unknown, not zero',()=>{
  const f=fixture();f.render({capturedAt:null,stale:true,system:null,monitors:[],monitorSourceAvailable:false});
  assert.equal(f.get('metric-cpu').textContent,'—');assert.equal(f.get('meter-cpu').hidden,true);
  assert.equal(f.get('live-state').textContent,'Warte auf Messdaten');
});
test('source unavailable handled separately from host metrics',()=>{
  const f=fixture();f.render({...f.data,monitors:[],monitorSourceAvailable:false});
  assert.equal(f.get('metric-cpu').textContent,'22,5 %');assert.equal(f.get('count-down').textContent,'—');
  assert.match(f.get('monitor-notice').textContent,/nicht verfügbar/);
});
test('monitor name is emitted as text, not markup',()=>{
  const f=fixture();f.data.monitors[0].name='<img src=x onerror=alert(1)>';f.render();
  assert.equal(f.get('monitor-body').children[0].children[0].textContent,f.data.monitors[0].name);
});
