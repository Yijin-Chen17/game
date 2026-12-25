// Synthetic weekly pass: isolate the cost of traversing visible bilateral issues.
// Does not implement diplomacy, simulate future turns or profile Godot.
import assert from 'node:assert/strict';
import os from 'node:os';
import { performance } from 'node:perf_hooks';
const N=200, K=6, rounds=61, loops=20;
const score=(g,b,s,p,c,r)=>35*g+20*b+25*s+20*p-25*c-30*r;
assert.equal(score(80,80,65,75,30,15),6325);
assert.equal(score(65,20,70,55,40,55),2875);
function generate(degree) {
  const flags=new Uint8Array(N*N);
  const rows=Array.from({length:N},()=>[]);
  let seed=1936;
  const rand=()=>seed=(Math.imul(seed,1664525)+1013904223)>>>0;
  const features=Uint8Array.from({length:N*N*K*6},()=>rand()%101);
  for(let a=0;a<N;a++){
    const possible=Array.from({length:N},(_,b)=>b).filter(b=>b!==a);
    for(let n=0;n<degree;n++){
      const b=possible.splice(rand()%possible.length,1)[0];
      rows[a].push(b); flags[a*N+b]=1;
    }
  }
  const index=rows.map(r=>Int32Array.from(r.sort((a,b)=>a-b)));
  return {features,flags,index};
}
function pass(data,indexed,output,reverse=false) {
  const {features:f,flags,index}=data;
  for(let i=0;i<N;i++){
    const a=reverse?N-1-i:i, targets=index[a];
    let best=0,id=-1;
    for(let j=0;j<(indexed?targets.length:N);j++){
      const b=indexed?targets[j]:j;
      const pair=a*N+b;
      if(!indexed&&!flags[pair])continue;
      for(let k=0;k<K;k++){
        const choice=b*K+k, pos=(pair*K+k)*6;
        const value=score(f[pos],f[pos+1],f[pos+2],f[pos+3],f[pos+4],f[pos+5]);
        if(value>best||(value===best&&choice<id)){best=value;id=choice}
      }
    }
    output[2*a]=id;output[2*a+1]=best;
  }
}
const result={machine:os.cpus()[0]?.model,arch:process.arch,node:process.version,unit:'ms per synthetic meeting, samples are batch means',N,K,rounds,loops,rows:[]};
for(const degree of [12,80,199]){
  const data=generate(degree);
  const reference=new Int32Array(2*N),test=new Int32Array(2*N);
  pass(data,false,reference);pass(data,true,test,true);assert.deepEqual(test,reference);
  const times=[[],[]];
  for(let r=-10;r<rounds;r++){
    for(const mode of (r%2?[1,0]:[0,1])){
      const t=performance.now();
      for(let j=0;j<loops;j++)pass(data,!!mode,test);
      const elapsed=(performance.now()-t)/loops;
      assert.deepEqual(test,reference);
      if(r>=0)times[mode].push(elapsed);
    }
  }
  function summary(v){
    v.sort((a,b)=>a-b);
    const quantile=q=>+v[Math.ceil(v.length*q)-1].toFixed(4);
    return {p50:quantile(.5),p95:quantile(.95)};
  }
  result.rows.push({degree,slots:[N*N,N*degree],scores:N*degree*K,scan:summary(times[0]),index:summary(times[1])});
}
console.log(JSON.stringify(result,null,2));
