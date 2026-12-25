// 《潮汐 1936》GDD 03 公开计划试验。所有权重均为架空剧本参数。
const Diplomacy = (() => {
  // 名称、地区利害、商业兴趣、组织集体行动的政治成本
  const states = [
    ["日本", 30, 8, 4], ["苏联", 26, 12, 4], ["英国", 22, 18, 3],
    ["美国", 16, 22, 6], ["法国", 14, 14, 4], ["德国", 12, 20, 3],
    ["意大利", 10, 10, 5]
  ];
  // 异常、工业、军事、未来知识、对外依赖。一次活动只产生一个独立来源。
  const displays = {
    none: [0,0,0,0,0], fair: [75,88,0,0,25], fleet: [65,22,92,0,0],
    archive: [85,20,0,80,0], all: [90,85,92,78,55]
  };
  const clip = v => Math.min(100, Math.max(0, v));
  const floor = Math.floor;
  function confidence(reports, field, day) {
    const sources = new Map();
    for (const [start, root, values] of reports) {
      if (start > day) continue;
      sources.set(root, Math.max(values[field], sources.get(root) || 0));
    }
    const [a=0,b=0,c=0] = [...sources.values()].sort((x,y) => y-x);
    return clip(a + floor(b/2) + floor(c/4));
  }
  function reportsFor(i, p) {
    const rows = [[4,"border",[32,0,0,0,0]], [12,"ship",[42,18,0,0,8]],
      [21,"goods",[36,30,0,0,12]], [35,"port",[40,30,0,0,18]]];
    if (i < 2) rows.push([1,"border",[72,0,0,0,0]]);
    const invited = p.audience === "world" || String(i) === p.audience;
    if (p.show !== "none") {
      const v = displays[p.show];
      rows.push([p.day + (invited ? 1 : 9), "visit",
                 v.map(x => invited ? x : floor(x * 0.45))]);
      rows.push([p.day + 13, "visit", v.map(x => floor(x * 0.3))]);
    }
    return rows;
  }
  function score(i, p, day) {
    const [name, stake, interest, cost] = states[i];
    const reports = reportsFor(i,p);
    const k = [0,1,2,3,4].map(j => confidence(reports,j,day));
    const [a,e,m,f,l] = k;
    const stance = day >= p.day+1 ? p.stance : "neutral";
    const change = {neutral:0, pledge:-18, exclusion:12, rupture:30}[stance];
    const risk = clip(stake + floor((42*m + 12*e + 10*f + 8*l)/100) + change);
    const trade = clip(interest + floor((55*e + 15*l)/100) +
        ({neutral:0,pledge:12,exclusion:-10,rupture:-25}[stance]));
    const vote = clip(risk - cost - floor(trade/5));
    const ready = a >= 60 && vote >= 60;
    const act = a < 30 ? "未获悉" : a < 60 ? "派员核实" :
        ready ? "支持联署" : trade >= 50 ? "商谈合作" :
        risk >= 45 ? "要求保证" : "保持接触";
    return {name,k,risk,trade,vote,ready,act};
  }
  function simulate(p) {
    const days = [];
    let streak = Array(7).fill(0), first = null;
    for (let d=7; d<=p.end; d+=7) {
      const eligible=[];
      states.forEach((s,i) => {
        const r = score(i,p,d);
        streak[i] = r.ready ? streak[i]+1 : 0;
        if (streak[i]>=2) eligible.push(s[0]);
      });
      if (eligible.length>=3 && first===null) first=d;
      days.push({d,eligible});
    }
    const countries = states.map((s,i) => score(i,p,p.end));
    const eligible = days.at(-1)?.eligible || [];
    return {countries,days,first,eligible};
  }
  // 同一议题、同一文本版本。发起条件与实际批准分开判定。
  function charter(result,offers) {
    const votes = offers.filter(o=>result.eligible.includes(o.name) && o.sameText &&
        o.acceptable && o.mandate && o.channel && !o.veto);
    const unique = [...new Map(votes.map(o=>[o.name,o])).values()];
    if (unique.length < 3) return {sign:[], pact:[], atWar:[], dispatched:[]};
    const sign = unique.map(o=>o.name);
    const ratified = unique.filter(o=>o.defense && o.deposit);
    const pact = ratified.length >= 2 ? ratified : [];
    const atWar = pact.filter(o=>o.incident && o.consulted && o.warVote && !o.ceasefire);
    return {sign, pact:pact.map(o=>o.name), atWar:atWar.map(o=>o.name),
      dispatched:atWar.filter(o=>o.route && o.reserve).map(o=>o.name)};
  }
  return {states,displays,confidence,score,simulate,charter};
})();
if (typeof module !== "undefined") module.exports = Diplomacy;

if (typeof require !== "undefined" && require.main === module) {
  const assert = require("node:assert/strict");
  const {states, displays, confidence, simulate, charter} = Diplomacy;
  const run = (show,stance="neutral",audience="world",day=7,end=42) =>
      simulate({day,end,show,stance,audience});
  for(const [show,stance,count] of [
    ["none","neutral",0],["fair","neutral",0],["fleet","neutral",2],
    ["all","neutral",3],["fleet","exclusion",5],["fleet","rupture",7],["all","pledge",0]
  ]) {
    const r = run(show,stance);
    assert.equal(r.eligible.length,count);
    console.log(show,stance,r.first,r.eligible.join("、")||"无",r.countries.map(c=>c.vote));
  }
  assert.equal(confidence([[1,"x",[80]],[3,"x",[90]],[2,"y",[30]]],0,2),95);
  assert.equal(confidence([[1,"x",[80]],[3,"x",[90]],[2,"y",[30]]],0,3),100);
  assert.deepEqual(run("none").countries[2].k,[71,49,0,0,26]);
  assert.deepEqual(run("all","neutral","2").eligible,["英国"]);
  assert.deepEqual(run("all","neutral","2").countries[3].k,[72,60,41,35,36]);
  assert.equal(run("all").first,21);
  assert.deepEqual(run("fleet","exclusion").days.map(row=>row.eligible.length),[0,0,4,5,5,5]);
  assert.deepEqual(run("all").countries.map(c=>c.k),run("all","pledge").countries.map(c=>c.k));
  assert.deepEqual(run("all").countries.map(c=>c.vote),[75,70,66,56,58,55,53]);
  assert.equal(run("all","neutral","world",28).first,42);
  assert.equal(run("all","neutral","world",35).first,null);
  const proposals=states.map(([name],i)=>({name,sameText:true,acceptable:true,
    channel:true,mandate:i<5,defense:i<4,deposit:i<3,incident:true,consulted:true,
    warVote:i<2,route:i===0,reserve:true}));
  const summit=run("fleet","rupture");
  const tally=offers=>Object.values(charter(summit,offers)).map(a=>a.length);
  assert.deepEqual(tally(proposals),[5,3,2,1]);
  assert.deepEqual(tally(proposals.map(o=>({...o,incident:false}))),[5,3,0,0]);
  assert.deepEqual(tally(proposals.map(o=>({...o,ceasefire:true}))),[5,3,0,0]);
  assert.deepEqual(tally([proposals[0],proposals[1],proposals[1]]),[0,0,0,0]);
  let combos = 0;
  for(const show of Object.keys(displays)) for(const stance of ["pledge","neutral","exclusion","rupture"])
    for(const audience of ["world",...states.map((s,i)=>String(i))]) for(let day=1;day<=42;day++) {
      const r=run(show,stance,audience,day);
      assert.ok(r.countries.every(c=>[...c.k,c.vote,c.risk,c.trade].every(n=>Number.isInteger(n)&&n>=0&&n<=100)));
      assert.ok(!r.first || r.first%7===0 && r.first>=14);
      if(day>=35) assert.equal(r.first,null);
      combos++;
    }
  console.log(combos,"plans checked");
}
