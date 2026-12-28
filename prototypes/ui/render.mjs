// Render local artboards only. No remote images, network dependencies, or existing browser profile.
import {execFileSync} from 'node:child_process';
import {mkdtempSync, mkdirSync} from 'node:fs';
import {fileURLToPath} from 'node:url';
import {join} from 'node:path';
const root=fileURLToPath(new URL('./',import.meta.url));
const profile=mkdtempSync('/private/tmp/tide-ui-');
const pages=['01-map','02-dispatch','03-cabinet','04-telegram','05-world'];
mkdirSync(join(root,'screens'), {recursive:true});
for(const page of pages) {
 const html=new URL('index.html?screen='+page,new URL('./',import.meta.url)).href;
 const args=['--headless','--disable-gpu','--disable-background-networking','--disable-extensions','--no-first-run','--no-default-browser-check','--user-data-dir='+profile,'--hide-scrollbars','--window-size=1920,1080','--force-device-scale-factor=1','--virtual-time-budget=1400'];
 const chrome='/Applications/Google Chrome.app/Contents/MacOS/Google Chrome';
 const dump=execFileSync(chrome,[...args,'--dump-dom',html],{maxBuffer:10000000,timeout:25000,stdio:['ignore','pipe','ignore']}).toString();
 console.log(page,dump.match(/<title>(.*?)<\/title>/)?.[1]);
 if(!dump.includes('data-checked="yes"'))throw Error('页面未渲染成功');
 execFileSync(chrome,[...args,'--screenshot='+join(root,'screens',page+'.png'),html],{timeout:25000,stdio:['ignore','ignore','ignore']});
}
