// 《潮汐 1936》GDD 05 / H1  跨区议程试验。所有参数均为架空玩法值。
const {states, score} = require("./diplomacy.js");
const assert = require("node:assert/strict");

// GDD 03 的效用乘 100，避免在“须领先 8 分”的边界处浮点误判。
function utility([g,b,s,p,c,r]) {
  return 35*g + 20*b + 25*s + 20*p - 25*c - 30*r;
}
function pick(current, choices) {
  const best = choices.filter(c => c.allowed).sort((a,b) =>
    b.value - a.value || a.cost - b.cost || a.id.localeCompare(b.id))[0];
  return best && best.value >= current+800 ? best.id : "hold";
}
function action(id, allowed, v) {
  return {id, allowed, cost:v[4], value:utility(v)};
}

const defaults = {
  show:"all", audience:"world", day:7, stance:"neutral",
  verify:0,             // 当日完成公开核验，次晨收到消息。0 表示没有追加核验。
  growth:8,             // 欧陆本地议题每周增长量，与访问无直接关系
  chairs:1,             // 英方能同时主持的高级议程数
  chairDays:21,         // 一项亚洲议程占用的天数，完成后不自动续约
  travel:1,             // 英方复审承诺送达德方的天数
  mandate:true,         // 德方本局有权采取单方行动
  frenchOffer:true,     // 法方有提出复审的授权
  horizon:90
};

function simulate(overrides={}) {
  const cfg = {...defaults,...overrides};
  if (![cfg.growth,cfg.chairs,cfg.travel,cfg.chairDays,cfg.horizon].every(v =>
    Number.isInteger(v) && v>=1)) throw new Error("时间与容量必须是正整数");
  if (cfg.verify && cfg.verify < cfg.day) throw new Error("核验不能早于本试验的首次活动");
  const log=[], votes=[], pending=[], delivered=new Set();
  const streak = states.map(()=>0);
  let pressure=16, asiaUntil=0, asiaDay=null, offerDay=null, britishDay=null;
  let decision="hold", decisionDay=null;
  function fact(day,id,detail) { log.push({day,id,detail}); }
  function send(day,id,lag) { pending.push({arrival:day+lag,id}); }

  for (let d=1; d<=cfg.horizon; d++) {
    // 先送达已发出的文件。迟到的文件仍进档案，不能抹去已发生的决定。
    for (const msg of pending) if (msg.arrival===d) {
      delivered.add(msg.id);
      fact(d,msg.id,"送达");
    }
    if (d===cfg.day) fact(d,"visit",cfg.show);
    if (d===cfg.verify) fact(d,"verified","完成核验");
    if (d%7) continue;
    const view = {...cfg,stance:cfg.verify && d>cfg.verify ? "pledge":cfg.stance};
    const members=[];
    for (const [i,[country]] of states.entries()) {
      const r=score(i,view,d);
      streak[i]=r.ready ? streak[i]+1 : 0;
      if (streak[i]>=2) members.push(country);
    }
    const support=members.length>=3 && members.includes("英国");
    if (asiaDay && d<asiaUntil && !support) {
      asiaUntil=d;
      fact(d,"released","草案失去主持条件");
    }
    const used = Number(d<asiaUntil) + Number(britishDay!==null && decision==="hold");
    // 每个空席独立选取剩余候选，避免“每周只开一个会”形成隐含的第二道限制。
    const uk=[];
    for (let seat=used;seat<cfg.chairs;seat++) {
      const next=pick(utility([50,50,50,50,20,10]),[
        action("asia",support && !asiaDay,[80,55,70,75,25,15]),
        action("europe",delivered.has("request") && !britishDay,[75,45,80,70,25,10])
      ]);
      if (next==="hold") break;
      uk.push(next);
      if (next==="asia") {
        asiaDay=d;
        asiaUntil=d+cfg.chairDays;
        fact(d,"asia",members.join("、"));
      } else {
        britishDay=d;
        send(d,"guarantee",cfg.travel);
        fact(d,"europe",decision==="hold"?"发出复审承诺":"改发事后磋商函");
      }
    }
    if (decision!=="hold") continue;
    pressure=Math.min(100,pressure+cfg.growth);
    if (cfg.frenchOffer && !offerDay && pressure>=48) {
      offerDay=d;
      send(d,"request",1);
      send(d,"proposal",1);
      fact(d,"france","提出条约复审，并邀请英方主持");
    }
    const backed=delivered.has("guarantee");
    const wait=utility([50,50,50,50,20,10]);
    const talks=action("talks",delivered.has("proposal"),
        backed ? [70,50,70,65,25,10] : [38,50,35,40,25,25]);
    const unilateral=action("unilateral",cfg.mandate && pressure>=64,
        [pressure,60,65,70,25,backed?75:25]);
    decision=pick(wait,[talks,unilateral]);
    votes.push({d,pressure,members,uk,backed,wait,talks,unilateral,decision});
    if (decision!=="hold") {
      decisionDay=d;
      fact(d,"decision",decision);
    }
  }
  return {asiaDay,offerDay,britishDay,decisionDay,decision,log,votes};
}

module.exports = {simulate,utility,pick};
if (require.main===module) {
  for(const opt of [{show:"fair"},{show:"fleet"},{},{verify:34},{verify:35},
          {chairs:2},{growth:6},{mandate:false},{frenchOffer:false},{day:28},
          {show:"fair",travel:8},{audience:"2"}]) {
    const r=simulate(opt);
    console.log(opt,r.asiaDay,r.offerDay,r.britishDay,r.decisionDay,r.decision);
  }
}

// 参考年表不接收游戏时钟。null 是未知，false 是已知不成立。
function archive(record, view) {
  const absent = record.unique.filter(k=>view[k]===false);
  if (absent.length) return {state:"原事件前提消失",absent};
  const unknown = [...record.unique,...record.required].filter(k=>view[k]==null);
  const unmet = record.required.filter(k=>view[k]===false);
  let total=0,yes=0,maybe=0;
  for (const [k,w] of Object.entries(record.context)) {
    total+=w;
    if (view[k]===true) yes+=w;
    if (view[k]==null) maybe+=w;
  }
  const range=total ? [Math.floor(100*yes/total),Math.floor(100*(yes+maybe)/total)] : null;
  const state=unmet.length ? "条件未齐" : unknown.length ? "关键情报不足" :
    range && range[0]>=75 ? "背景相近" : "走向未定";
  return {state,unknown,unmet,range};
}

// 各地实际活跃的冲突通过共同交战国连接。名义签约者、贷款方与观察员不计。
function components(conflicts) {
  const groups=[];
  for (const w of conflicts.filter(w=>w.active)) {
    const g={wars:[w.id], countries:new Set(w.fighting), areas:new Set(w.areas)};
    for (let i=groups.length-1;i>=0;i--) {
      const other=groups[i];
      if (![...other.countries].some(x=>g.countries.has(x))) continue;
      groups.splice(i,1);
      g.wars.push(...other.wars);
      other.areas.forEach(x=>g.areas.add(x));
      other.countries.forEach(x=>g.countries.add(x));
    }
    groups.push(g);
  }
  return groups.map(g=>({wars:g.wars.sort(),countries:[...g.countries].sort(),
    areas:[...g.areas].sort(),globalCandidate:g.areas.size>=2 && g.countries.size>=4}))
    .sort((a,b)=>a.wars[0].localeCompare(b.wars[0]));
}

module.exports.archive=archive;
module.exports.components=components;

if (require.main===module) {
  function check(opts,expected) {
    const r=simulate(opts);
    assert.deepEqual([r.asiaDay,r.britishDay,r.decisionDay,r.decision],expected);
  }
  check({},[21,42,42,"unilateral"]);
  const lateReply=simulate().log.filter(e=>["decision","guarantee"].includes(e.id));
  assert.deepEqual(lateReply.map(e=>[e.day,e.id]),[[42,"decision"],[43,"guarantee"]]);
  check({show:"fair"},[null,35,42,"talks"]);
  check({show:"fleet"},[null,35,42,"talks"]);
  check({audience:"2"},[null,35,42,"talks"]);
  check({verify:34},[21,35,42,"talks"]);
  check({verify:35},[21,42,42,"unilateral"]);
  check({chairs:2},[21,35,42,"talks"]);
  check({growth:6},[21,49,56,"talks"]);
  check({mandate:false},[21,42,49,"talks"]);
  check({show:"fair",travel:8},[null,35,42,"unilateral"]);
  check({frenchOffer:false,mandate:false},[21,null,null,"hold"]);
  check({day:28},[49,35,42,"talks"]);
  const bridge={unique:["oldUnits"],required:["contact"],context:{dispute:50,alarm:30,delay:20}};
  assert.equal(archive(bridge,{oldUnits:false}).state,"原事件前提消失");
  assert.equal(archive(bridge,{}).state,"关键情报不足");
  assert.equal(archive(bridge,{oldUnits:true,contact:false}).state,"条件未齐");
  assert.deepEqual(archive(bridge,{oldUnits:true,contact:true,dispute:true,delay:false}).range,[50,80]);
  const observed={oldUnits:true,contact:true,dispute:true,alarm:true,delay:false};
  assert.equal(archive(bridge,observed).state,"背景相近");
  assert.deepEqual(archive({...bridge,date:"1937-07-07"},observed),
                   archive({...bridge,date:"1943-01-01"},observed));
  const west={id:"W",active:true,fighting:["甲","乙"],areas:["西"]};
  const east={id:"E",active:true,fighting:["丙","丁"],areas:["东"]};
  const link={id:"C",active:true,fighting:["乙","丙"],areas:["西"]};
  assert.equal(components([west,east]).length,2);
  assert.ok(components([west,east,link])[0].globalCandidate);
  assert.deepEqual(components([west,east,link]),components([link,east,west]));
  assert.equal(components([west,east,{...link,active:false}]).length,2);
  assert.ok(!components([west,{...east,areas:["西"]},link])[0].globalCandidate);
  assert.ok(!components([west,{...east,fighting:["乙","丙"]}])[0].globalCandidate);
  const counts={};
  let n=0,diff=0;
  for(const show of ["none","fair","fleet","all","archive"])
    for(const day of [1,7,14,21,28,35]) for(const growth of [2,6,8,10])
      for(const chairs of [1,2]) for(const travel of [1,8])
        for(const mandate of [false,true]) for(const frenchOffer of [false,true]) {
          const p={show,day,growth,chairs,travel,mandate,frenchOffer};
          const r=simulate(p), control=simulate({...p,show:"none"});
          assert.deepEqual(r,simulate(p));
          assert.ok(mandate || r.decision!=="unilateral");
          assert.ok(frenchOffer || r.decision!=="talks");
          if (r.decision==="talks")
            assert.ok(r.britishDay && r.decisionDay>=r.britishDay+travel);
          if (chairs===2 && r.decision!==control.decision) throw Error("未隔离议程占用");
          if (r.decision!==control.decision) diff++;
          counts[r.decision]=(counts[r.decision]||0)+1;
          n++;
        }
  assert.equal(n,1920);
  assert.deepEqual(counts,{hold:840,talks:474,unilateral:606});
  assert.equal(diff,6);
  console.log("组合数",n,"结果",counts,"对照组首轮决定不同",diff);
}
