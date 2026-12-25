// 《潮汐 1936》GDD 06。N1 与 N2 均为独立的架空剧本，权重不代表真实情报能力。
"use strict";
const assert = require("node:assert/strict");
const D = require("./diplomacy.js");
const names = D.states.map(([n])=>n);
const fields = "AEMFL";
const count = (rows,k) => rows.filter(r=>r.k[fields.indexOf(k)]>=60).length;

// N1 同一场活动允许多个指定对象。其他国家仍按 D1 的新闻假设接收转述。
function plan({show="fair", day=7, guests=["英国","美国"], stance="neutral", end=42}={}) {
  const invited = new Set(guests);
  assert.ok(invited.size && guests.every(n=>names.includes(n)));
  assert.ok(Object.hasOwn(D.displays,show) && day>=1 && Number.isInteger(day));
  const streak=names.map(()=>0), meetings=[];
  let first=null, market=null, rows;
  for(let d=1;d<=end;d++){
    rows=names.map((name,i)=>D.score(i,{show,day,stance,audience:invited.has(name)?"world":"-"},d));
    if (!market && count(rows,"E")>=2) market=d;
    if(d%7===0) {
      const support=names.filter((_,i)=>(streak[i]=rows[i].ready?streak[i]+1:0)>=2);
      if(!first && support.length>=3) first=d;
      meetings.push({day:d,support});
    }
  }
  const others=rows.filter(r=>!invited.has(r.name));
  return {market,first,meetings,rows,industry:count(rows,"E"),military:count(rows,"M"),
    future:count(rows,"F"),outside:count(others,"E"),support:meetings.at(-1)?.support.length||0};
}

// N1b 只测同一产品交付主张的证据。非受邀方只能见到简讯，另设一份越权转交。
function receipt({day=7,guests=["英国","美国"],forwardTo=null,forwardDay=18,news=18,end=42}={}) {
  const trial=[];
  assert.ok(!forwardTo || (names.includes(forwardTo)&&!guests.includes(forwardTo)&&forwardDay>=day+2));
  for(let d=1;d<=end;d++){
    const k=names.map(name=>{
      const rows=[[12,"ship",[18]],[21,"goods",[30]],[35,"port",[30]],
        [day+9,"receipt",[news]]];
      if(guests.includes(name)) rows.push([day+1,"receipt",[88]]);
      if(forwardTo===name) rows.push([forwardDay,"receipt",[88]]);
      return D.confidence(rows,0,d);
    });
    trial.push({day:d,k,buyers:k.filter(x=>x>=60).length,
      others:k.filter((x,i)=>x>=60&&!guests.includes(names[i])).length});
  }
  return trial;
}

// 同一受众、同一主张。纠错按接收方实际收到的版本执行，旧副本保留在输入流水。
function belief(records,day,viewer,claim) {
  const latest=new Map();
  for (const r of records) {
    if(r.to!==viewer || r.claim!==claim || r.arrival>day) continue;
    if((latest.get(r.id)?.version??-1)<r.version) latest.set(r.id,r);
  }
  const weights=[new Map(),new Map()];
  for(const r of latest.values()) {
    const age=day-(r.firstCirculated??r.arrival);
    if(r.revoked || day>(r.until??Infinity) || (r.rumour && age>=28)) continue;
    const w=r.rumour && age>=14 ? Math.floor(r.weight/2) : r.weight;
    const bank=weights[Number(!!r.against)];
    bank.set(r.root,Math.max(bank.get(r.root)||0,w));
  }
  const [S,B]=weights.map(bank=>{
    const [a=0,b=0,c=0]=[...bank.values()].sort((a,b)=>b-a);
    return Math.min(100,a+Math.floor(b/2)+Math.floor(c/4));
  });
  return {S,D:B,K:Math.max(0,S-Math.floor(3*B/4)),disputed:S>=50&&B>=50};
}

function track(records,end,viewer,claim) {
  let accepted=false,low=0;
  const history=[];
  for(let d=1;d<=end;d++) {
    const b=belief(records,d,viewer,claim);
    const corrected=records.some(r=>r.to===viewer&&r.claim===claim&&r.arrival===d&&r.signedCorrection);
    low=b.K<50?low+1:0;
    if(corrected) accepted=false;
    if(!b.disputed && b.K>=60) accepted=true;
    if(low>=7) accepted=false;
    history.push({...b,accepted,canBind:accepted&&!b.disputed,day:d});
  }
  return history;
}

// N2 两份互不混用的材料。通过后的授权接收方只得到约定版本。
// 并行者已在试验前完成共同委托，未共享的国家不得直接累加工作量。
function packet({start=12,mode="copy",teams=2,guardFrom=Infinity}={}) {
  assert.ok(["none","brief","copy"].includes(mode)&&[0,1,2,3].includes(teams));
  const daily=[];
  let work=0, lead=null, fragment=null, copy=null;
  if(mode==="copy") for(let d=start;d<start+5;d++){
    work+=Math.max(0,teams*2-(d>=guardFrom?3:0));
    if(!lead && work>=6) lead=d;
    if(!fragment && work>=14) fragment=d;
    if(!copy && work>=24) copy=d;
    daily.push(work);
  }
  return {mode,work,daily,lead,fragment,copy,
    fragmentAt:fragment?fragment+2:null,copyAt:copy?copy+2:null,
    agreedAt:mode==="none"?null:start+5};
}

function pair({tech="copy",archive="copy",t=2,f=2,guard="T",lag=0}={}) {
  assert.ok(["T","F","none","stagger"].includes(guard));
  const T=packet({teams:t,mode:tech,guardFrom:guard==="T"||guard==="stagger"?12+lag:Infinity});
  const start=guard==="stagger"?19:12;
  const F=packet({teams:f,mode:archive,start,guardFrom:guard==="F"||guard==="stagger"?start+lag:Infinity});
  const both=[T,F];
  return {T,F,met:both.filter(x=>x.mode==="copy"&&x.agreedAt<=17).length,
    lost:both.filter(x=>x.fragment).length,full:both.filter(x=>x.copy).length};
}

// 观察与研判要分别占用容量。每项仅占一个工作位，同组按截止日、编号顺序排队。
function schedule(n,slots,days,travel) {
  return Array.from({length:n},(_,i)=>(Math.floor(i/slots)+1)*days+travel);
}

// 片段外流、实际持有、理解和我方得知是四个不同日期。只汇总同版本的已读内容。
function contents(records,day,holder,edition) {
  const owned=records.filter(r=>r.holder===holder && r.edition===edition && r.arrival<=day);
  const known=owned.filter(r=>r.read<=day);
  return {copies:owned.length,parts:[...new Set(known.flatMap(r=>r.parts))].sort()};
}
function caseView(replies,day) {
  return replies.filter(r=>r.received<=day).map(r=>r.report);
}
module.exports={plan,receipt,belief,track,packet,pair,schedule,contents,caseView};
if(require.main===module){
  const options=[{}, {show:"none"}, {guests:["英国"]}, {guests:names}, {show:"fleet",guests:names},
    {show:"all"}, {show:"all",guests:names}, {show:"all",guests:names,stance:"pledge"},
    {show:"archive"}, {day:28}];
  for (const opts of options) {
    const r=plan(opts);
    console.log(opts.show||"fair",opts.guests?.length??2,opts.stance||"neutral",opts.day||7,
      [r.market,r.industry,r.outside,r.military,r.future,r.support,r.first],r.rows[1].k);
  }
  const recent=plan({day:7});
  assert.equal(recent.market,8);
  assert.equal(plan({show:"all",guests:names}).first,21);
  assert.equal(plan({show:"all",guests:names,stance:"pledge"}).first,null);
  let tested=0,ok=0,restricted=0;
  for(const show of Object.keys(D.displays)) for(const day of [7,14,21,28,35])
    for(const stance of ["neutral","pledge"]) for(let mask=1;mask<128;mask++) {
      const guests=names.filter((_,i)=>mask&(1<<i));
      const r=plan({show,day,stance,guests});
      tested++;
      if(guests.length===1 || guests.length===7){
        const single=D.simulate({show,day,stance,audience:guests.length===7?"world":String(names.indexOf(guests[0])),end:42});
        assert.deepEqual(r.rows,single.countries);
        assert.equal(r.first,single.first);
      }
      if(r.market && r.market<=28 && !r.military && !r.future && !r.first){
        ok++;
        if(r.outside===0 && guests.length===2) restricted++;
      }
    }
  console.log({tested,ok,restricted});
  assert.deepEqual([tested,ok,restricted],[6350,720,0]);
  assert.equal(plan({guests:["英国"]}).market,35);
  const clean=receipt(),sent=receipt({forwardTo:"法国"});
  assert.equal(clean[7].buyers,2);
  assert.equal(clean[41].others,0);
  assert.equal(clean[41].k[4],49);
  assert.deepEqual(clean.slice(0,17),sent.slice(0,17));
  assert.equal(sent[17].others,1);
  assert.equal(sent[41].others,1);
  const cutoff=Array.from({length:89},(_,news)=>news).find(news=>receipt({news})[41].others>0);
  assert.equal(cutoff,38);
  console.log("验收单",clean[41],sent[41],"简讯临界值",cutoff);
  const row={to:"甲",claim:"港务",arrival:1,root:"船",id:1,version:1,weight:58};
  const reports=[row,{...row,id:2,weight:55},{...row,id:3,root:"验收",weight:44},
    {...row,id:4,root:"异议",weight:52,against:true,arrival:3}];
  const trace=track(reports,9,"甲","港务");
  assert.equal(trace[0].K,80);
  assert.equal(trace[2].K,41);
  assert.ok(trace[2].disputed && trace[2].accepted && !trace[2].canBind);
  assert.ok(trace[7].accepted && !trace[8].accepted);
  assert.equal(belief(reports,9,"乙","港务").K,0);
  assert.equal(belief(reports,9,"甲","工业").K,0);
  const rev=[row,{...row,id:2,root:"复验",weight:75,arrival:2},
    {...row,id:2,root:"复验",arrival:3,version:2,revoked:true,signedCorrection:true}];
  assert.deepEqual(track(rev,3,"甲","港务").map(x=>x.accepted),[false,true,false]);
  assert.deepEqual([14,15,29].map(d=>belief([{...row,rumour:true}],d,"甲","港务").K),[58,29,0]);
  const relay={...row,rumour:true,arrival:20,firstCirculated:1};
  assert.deepEqual([19,20,29].map(d=>belief([relay],d,"甲","港务").K),[0,29,0]);
  const leaked={holder:"丙",edition:"服务版",parts:["乙"],arrival:pair({guard:"F"}).T.fragmentAt,read:20};
  const files=[leaked,{...leaked,arrival:21,read:21},{...leaked,edition:"旧版",parts:["甲"]}];
  const replies=[{received:24,report:"丙持有乙页"}];
  assert.deepEqual(contents(files,16,"丙","服务版"),{copies:0,parts:[]});
  assert.deepEqual(contents(files,17,"丙","服务版"),{copies:1,parts:[]});
  assert.deepEqual(contents(files,20,"丙","服务版"),{copies:1,parts:["乙"]});
  assert.deepEqual(contents(files,23,"丙","服务版"),{copies:2,parts:["乙"]});
  assert.deepEqual(contents(files,23,"丁","服务版"),{copies:0,parts:[]});
  assert.deepEqual(caseView(replies,23),caseView([],23));
  assert.deepEqual(caseView(replies,24),["丙持有乙页"]);
  assert.deepEqual(schedule(6,3,1,1),[2,2,2,3,3,3]);
  assert.deepEqual(schedule(6,1,2,2),[4,6,8,10,12,14]);
  let trials=0;
  for(const t of [0,1,2,3]) for(const f of [0,1,2,3])
    for(const tech of ["none","brief","copy"]) for(const archive of ["none","brief","copy"])
      for(const guard of ["none","T","F","stagger"]) for(const lag of [0,1,2,3,4,5]){
        const x=pair({t,f,tech,archive,guard,lag});
        assert.ok(x.full<=x.lost && x.lost<=2 && x.met<=2);
        assert.ok(tech==="copy"||!x.T.fragment);
        assert.ok(archive==="copy"||!x.F.fragment);
        assert.ok(!x.T.fragment||x.T.fragmentAt>x.T.fragment);
        assert.ok(x.T.work<=packet({teams:t}).work && x.F.work<=packet({teams:f}).work);
        trials++;
      }
  for(const opts of [{guard:"none"},{},{guard:"F"},{guard:"stagger"},{archive:"brief"},
       {guard:"F",f:3},{guard:"F",f:3,lag:3}]) {
    const r=pair(opts);
    console.log(opts,[r.T.work,r.F.work,r.met,r.lost,r.full],r.F.daily,r.F.fragmentAt,r.F.copyAt);
  }
  assert.equal(pair({guard:"stagger"}).lost,0);
  assert.equal(pair({guard:"stagger"}).met,1);
  assert.equal(pair().lost,1);
  assert.equal(pair({guard:"F",f:3}).F.copy,null);
  assert.equal(pair({guard:"F",f:3,lag:3}).F.copyAt,18);
  assert.equal(trials,3456);
  console.log({trials});
}
