// Executable reference for the fuel ledger only, not a second production engine.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
const load = name => JSON.parse(readFileSync(new URL('./mods/relief/'+name, import.meta.url), 'utf8'));
const manifest = load('manifest.json'), changes = load('routes.json');
function fields(value, names) {
  assert.deepEqual(Object.keys(value).sort(), names.split(' ').sort());
}
// Tiny closed subset of the GDD 10 content compiler. Only the two fixed example files are read.
function compile(m, ops) {
  fields(m,'id version api requires content');
  assert.match(m.id,/^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$/);
  assert.match(m.version,/^\d+\.\d+\.\d+$/);
  assert.equal(m.api,1);
  assert.deepEqual(m.requires,{base:'1.0.0'});
  assert.deepEqual(m.content,['routes.json']);
  const out = new Map();
  for(const row of ops) {
    fields(row,'op type id value');
    assert.equal(row.op,'add'); assert.equal(row.type,'route');
    assert.ok(row.id.startsWith(m.id+':') && /^[a-z][a-z0-9_]*$/.test(row.id.slice(m.id.length+1)));
    assert.ok(!out.has(row.id));
    const v=row.value;
    fields(v,'from to cargo capacity days');
    assert.equal(v.from,'base:shanghai');assert.equal(v.to,'base:farm');assert.equal(v.cargo,'base:fuel');
    for(const [n,max] of [[v.capacity,100000],[v.days,365]])assert.ok(Number.isSafeInteger(n)&&n>0&&n<=max);
    out.set(row.id,Object.freeze({...v}));
  }
  return out;
}
const routes=compile(manifest,changes);
const relief=routes.get('example.relief:reserve_train');
assert.ok(relief);
assert.throws(()=>compile({...manifest,api:2},changes));
assert.throws(()=>compile(manifest,changes.concat(changes)));
for(const bad of [{days:0},{capacity:-1},{from:'base:missing'},{script:'extra'}])
  assert.throws(()=>compile(manifest,[{...changes[0],value:{...changes[0].value,...bad}}]));
const initial = () => ({day:0,S:9000,A:0,held:0,transit:[],lack:0,first:0,planted:0,imported:0,paid:0,consumed:0});
function advance(s,plan) {
  const d=++s.day, {project,escort,grain,extra}=plan;
  const L=d<=31?31:d<=60?29:30, k=d<=31?d:d<=60?d-31:d-60;
  const q=project==='rail'&&d>=32?2000:3000;
  const demand=40+Math.floor(q*k/L)-Math.floor(q*(k-1)/L);
  if(d===32&&escort){s.S-=2000;s.paid+=2000}
  if(d===61){s.held=2000;assert.ok(s.S>=s.held)}
  s.S+=40;
  const used=Math.min(demand,s.S-s.held);
  s.S-=used;s.consumed+=used;s.lack+=demand-used;
  if(used<demand&&!s.first)s.first=d;
  if(d===65){s.planted=Math.min(2000,s.A);s.A-=s.planted}
  function dispatch(capacity,days){
    const n=Math.min(capacity,s.held);
    if(n>0){s.S-=n;s.held-=n;s.transit.push({n,due:d+days})}
  }
  dispatch(1060-60-(grain&&d===61?1000:0),2);
  if(extra)dispatch(extra.capacity,extra.days);
  for(const batch of s.transit)if(batch.due===d)s.A+=batch.n;
  s.transit=s.transit.filter(b=>b.due>d);
  if((d===60&&project==='port')||(d===46&&project==='small')){
    const n=escort?5000:2000;s.S+=n;s.imported+=n;
  }
  assert.ok(s.S>=s.held&&s.held>=0&&s.A>=0);
  assert.equal(s.S+s.A+s.transit.reduce((a,b)=>a+b.n,0),
    9000+d*40+s.imported-s.paid-s.consumed-s.planted);
}
const cases=[
  ['port',true,false,null,[6000,6000,4900,1000,0,2000]],
  ['port',false,false,null,[6000,5000,3900,0,0,2000]],
  ['rail',true,false,null,[6000,2000,1000,0,2000,2000]],
  ['rail',false,false,null,[6000,4000,2934,0,0,2000]],
  ['small',false,false,null,[6000,5000,3900,0,0,2000]],
  ['port',true,true,null,[6000,6000,5900,1000,0,1000]],
  ['port',true,true,relief,[6000,6000,5400,1000,0,2000]]
];
for(const [project,escort,grain,extra,expected] of cases){
  const plan={project,escort,grain,extra};
  const days=[initial()];
  for(let d=1;d<=90;d++){
    const s=structuredClone(days[d-1]);advance(s,plan);days.push(s);
  }
  const last=days[90];
  const actual=[...[31,60,61,90].map(d=>days[d].S),last.lack,last.planted];
  assert.deepEqual(actual,expected);assert.equal(last.first,last.lack?61:0);
  for(const stop of [60,62]){
    const resumed=JSON.parse(JSON.stringify(days[stop]));
    for(let d=stop+1;d<=90;d++){advance(resumed,plan);assert.deepEqual(resumed,days[d])}
  }
  console.log(project,escort?'escort':'stay',grain?'extra-grain':'normal',extra?'relief':'base',actual,'end S+A',last.S+last.A);
}
console.log('7 fuel paths, daily conservation, 14 JSON resumes and 6 invalid pack cases passed');
