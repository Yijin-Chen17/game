import {readFileSync} from 'node:fs';
import {runInNewContext} from 'node:vm';
import assert from 'node:assert/strict';
const html=readFileSync(new URL('潮汐1936-界面预览.html',import.meta.url),'utf8');
const code=Array.from(html.matchAll(/<script>([\s\S]+?)<\/script>/g),m=>m[1]).join('\n');
assert.equal(html.match(/data:image\/png;base64/g).length,4);
assert.doesNotMatch(html,/<link |<script src=|url\((?!data:|#)/);
const listeners={};
const listen=(key,fn)=>{listeners[key]=fn};
const stage={style:{},querySelector:()=>null};
runInNewContext(code,{document:{querySelector:()=>stage,addEventListener:listen},window:{addEventListener:listen},innerWidth:1920,innerHeight:1080,location:{search:''},addEventListener:listen,URLSearchParams});
function check(text){assert.ok(stage.innerHTML.includes(text),text)}
function click(k,i){check('data-'+k+'="'+i+'"');listeners.click({target:{closest:()=>({dataset:{[k]:String(i)}})}})}
check('6,000');click('go',1);click('alt',1);check('−4.00');check('3 月 6 日晨');click('go',2);
['统筹','工业','外交','国防','民生','档案'].forEach((v,i)=>{click('minister',i);check('<b>'+v+'</b>')});
click('go',1);check('−4.00');click('alt',0);check('3 月 5 日晨');check('100%');
click('go',3);click('quay',1);check('<b>50</b>');check('<b>30</b>');click('quay',0);check('<b>60</b>');check('<b>35</b>');
listeners.keydown({key:'ArrowRight'});check('伦敦');check('华盛顿');listeners.keydown({key:'ArrowRight'});check('6,000');listeners.keydown({key:'ArrowLeft'});check('民用机车');listeners.keydown({key:'Escape'});check('6,000');
console.log('离线资源、五页切换、两份调度预览、六席会报和两种回电通过脚本检查。');
