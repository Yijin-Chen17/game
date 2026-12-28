const stage=document.querySelector('main');
const pages=['01-map','02-dispatch','03-cabinet','04-telegram','05-world'];
const q=new URLSearchParams(location.search);
let board=Math.max(0,pages.indexOf(q.get('screen'))), minister=4, alt=false, quay=0;
const faces=[
 ['麒麟','国家协调委员会主席','统筹','先保住春耕窗口，再安排下一批粮运。','上海港已有足额燃油。需要协调的是同一条铁路上相向发车的两笔订单。'],
 ['精卫','工业建设主管','工业','两列油车都排进日历，才能赶上。','主干线每日可发 1,060 份。扣除例行粮运，恰好还可发出一列满载油车。'],
 ['青鸟','外交事务主管','外交','油船已经卸货，下一份合同还在谈。','昨晚的 5,000 份已经移交。新的船期尚未确定，别把下一船油算进库存。'],
 ['白虎','国防事务主管','国防','护航已结束，舰队可以另派。','护航已经完成。接下来是国内调拨，需要核对铁路的可用载量。'],
 ['应龙','农业与民生主管','民生','油船到了，农区的油罐还是空的。','今天和明天各发一列，才赶得上 3 月 5 日的播种。只到一列，就有一半地块错过农时。'],
 ['白泽','科研教育主管','档案','到站当晚还不能用，记得留出一夜。','预计 3 月 4 日晚到齐，次晨可用。如果最后一列推迟一天，春耕保障率就只剩一半。']
];
const glyph={
 globe:'M12 2a10 10 0 1 0 .01 0 M2 12h20 M4 6.5q8 3 16 0M4 17.5q8-3 16 0M12 2C6 7 6 17 12 22C18 17 18 7 12 2',
 map:'M2 5l7-3 6 3 7-3v17l-7 3-6-3-7 3z M9 2v17M15 5v17',
 rail:'M7 3h10q2 0 2 2v11q0 2-2 2H7q-2 0-2-2V5q0-2 2-2M5 11h14M7 14.5h2M15 14.5h2M7 18l-3 4M17 18l3 4M10 6h4',
 cabinet:'M2 9L12 2l10 7zM3 19h18M1 22h22M5 12v5M10 12v5M14 12v5M19 12v5',
 letter:'M2 5h20v14H2zM2 5l10 8 10-8M2 19l7-8M22 19l-7-8',
 shield:'M12 2l9 3v6q-1 7-9 11Q4 18 3 11V5zM12 6v11M8 9h8',
 star:'M12 2l3 6.5 7 1-5 5 .9 7L12 18l-6 3.5 1-7-5-5 7-1z',
 energy:'M14 1L3 14h7l-1 9 12-14h-8z',
 grain:'M12 22v-7M12 9C8 7 10 4 12 1C14 4 16 7 12 9M12 15Q5 14 5 8Q11 9 12 15Q13 9 19 8Q19 14 12 15M12 21Q5 20 4 14Q10 15 12 21Q14 15 20 14Q19 20 12 21',
 oil:'M12 2Q5 10 5 14a7 7 0 0 0 14 0Q19 10 12 2M8.5 14q0 3 3 3.5',
 plant:'M2 21V10l7-4v5l7-5v6h2l1-10h3v19zM6 16h1M11 16h1M16 16h1',
 people:'M12 4a4 4 0 1 0 .01 0M4 21q0-7 8-7t8 7M4 5q-5 3 0 6M20 5q5 3 0 6',
 wave:'M2 7q3-2 5 0t5 0 5 0 5 0M2 12q3-2 5 0t5 0 5 0 5 0M2 17q3-2 5 0t5 0 5 0 5 0',
 arrow:'M3 12h18m-7-7 7 7-7 7', back:'M21 12H3l7 7M3 12l7-7',
 check:'M4 13l5 5L21 5',time:'M12 2a10 10 0 1 0 .01 0M12 6v6l4 2',
 dock:'M12 2a3 3 0 1 0 .01 0M12 8v14M7 11h10M2 15q2 7 10 7t10-7M2 19v-4h4M22 19v-4h-4',
 store:'M2 9l10-6 10 6v12H2zM7 21V11h10v10M7 15h10M7 18h10',
 layers:'M1 7l11-5 11 5-11 5zM2 12l10 5 10-5M2 17l10 5 10-5',
 warn:'M12 2L1 21h22zM12 9v5M12 17v.2',
 pause:'M8 5v14M16 5v14',plus:'M4 12H20M12 4v16', minus:'M4 12H20',
 compass:'M12 2a10 10 0 1 0 .01 0M7 17l3-7 7-3-3 7z',
 eye:'M1 12q11-16 22 0Q12 28 1 12M12 9a3 3 0 1 0 .01 0',
 ship:'M2 14l10-4 10 4-4 6H6zM6 12V7h12v5M10 7V3h4v4M12 10v8',
 calendar:'M3 5h18v16H3zM3 10h18M8 2v5M16 2v5M8 15h2M14 15h2',
 chev:'M9 5l7 7-7 7',close:'M5 5l14 14M5 19L19 5',
};
const icon=(g,n=24)=>'<svg width="'+n+'" height="'+n+'" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="'+glyph[g]+'"/></svg>';
const mark='<svg width="58" height="58" viewBox="0 0 60 60" fill="none" stroke="currentColor" stroke-width="2"><circle cx="30" cy="30" r="27"/><circle cx="30" cy="30" r="23" stroke-dasharray="1 3"/><path d="M10 33Q18 24 30 33T51 33 M11 39Q18 30 30 39T49 39 M15 44Q19 37 30 44T45 44"/><path fill="currentColor" d="M18 26A12 12 0 1 1 42 29Q31 27 18 26"/></svg>';
const portrait=(i,size=72)=>'<div class="portrait p'+i+'" style="width:'+size+'px;height:'+size+'px"></div>';
const btn=(data,label,cls='')=>'<button '+data+' class="'+cls+'">'+label+'</button>';
const go=(i,label,cls='')=>btn('data-go="'+i+'"',label,cls);
function hud(){
 const first=board===3;
 return '<header>'+go(0,mark+'<span>潮汐<small>1936</small></span>','brand')+'<div class="stats">'+
 [['grain','粮食',first?'1,600':board===4?'1,660':'2,660'],['oil','燃油保障','≥ 30 天'],['energy','电力余量','+30'],['plant','工业开工','100%'],['people','民生满意度',first?'75.00':board===4?'75.50':'78.00']].map(([g,l,n])=>'<div>'+icon(g,30)+'<span>'+l+'<b>'+n+'</b></span></div>').join('')+
 '</div><div class="clock"><strong>1936 <i>/</i> '+(first?'01':board===4?'01':'03')+' <i>/</i> '+(board===4?'11':'01')+'</strong><span>'+icon('pause',21)+' 暂停</span><div class="speeds">1　2　<em>3</em>　4　5</div></div></header>'+
 '<nav>'+[['globe','地图'],['rail','调度'],['cabinet','内阁'],['letter','来电'],['eye','世界']].map(([g,l],i)=>go(i,icon(g,32)+l,board===i?'active':'')).join('')+'</nav>';
}
function title(tag,heading,sub){return '<div class="heading"><div><small>'+tag+'</small><h1>'+heading+'</h1></div><p>'+sub+'</p>'+go(0,icon('back',19)+' 返回地图','outline')+'</div>'}
function background(){return '<div class="base"></div>'}
function draw(){
 stage.className='view'+board;
 stage.innerHTML=background()+hud()+[map,dispatch,cabinet,telegram,world][board]();
 fit();
}
function fit(){stage.style.transform='translate(-50%,-50%) scale('+Math.min(innerWidth/1920,innerHeight/1080)+')'}
addEventListener('resize',fit);
document.addEventListener('click',e=>{
 const b=e.target.closest('button'); if(!b)return;
 const d=b.dataset;
 if(d.go!=null)board=+d.go;
 if(d.quay!=null)quay=+d.quay;
 if(d.minister!=null)minister=+d.minister;
 if(d.alt!=null)alt=!!+d.alt;
 draw();
 const key=Object.keys(d)[0];
 const replacement=stage.querySelector('[data-'+key+'="'+d[key]+'"]');
 if(e.detail===0)replacement?.focus({preventScroll:true});
});
addEventListener('keydown',e=>{
 if(e.key==='Escape')board=0;
 else if(e.key==='ArrowRight'||e.key==='ArrowLeft')board=(board+(e.key==='ArrowRight'?1:pages.length-1))%pages.length;
 else return;
 draw();
});
function map(){
 const labels=[['北京',635,137],['天津',701,172],['武汉',654,524],['南昌',750,606],['长沙',593,652],['广州',542,842],['福州',848,709],['台北',936,772],['釜山',1238,356],['长崎',1290,545],['青岛',830,250],['西安',394,333]];
 const dot=(g,name,x,y,cls='')=>go(1,icon(g,cls==='port'?34:27)+'<span>'+name+'</span>','node '+cls+' n'+x);
 return '<div class="ocean"></div><section class="maplabels">'+labels.map(([n,x,y])=>'<b style="left:'+x+'px;top:'+y+'px">'+n+'</b>').join('')+
 '<div class="land china">中　 国</div><div class="sea huang">黄 海</div><div class="sea dong">东　海</div><div class="sea pac">西 太 平 洋</div></section>'+
 '<svg class="routes" viewBox="0 0 1920 1080"><defs><path id="main" d="M982 519L923 482 886 438 873 377 761 337 704 337 598 302"/><path id="spur" d="M598 302L664 395 723 406 794 441 872 475 923 482 982 519"/><path id="ship" d="M982 519Q1157 545 1073 758 T992 1104"/></defs><use href="#spur" stroke="#f4ebbe" stroke-width="7"/><use href="#spur" stroke="#1b413a" stroke-width="4"/><use href="#main" stroke="#fff3bf" stroke-width="14"/><use href="#main" stroke="#853b20" stroke-width="10"/><use href="#main" stroke="#ffba48" stroke-dasharray="13 7" stroke-width="5"/><use href="#ship" stroke="#09232e" stroke-width="7"/><use href="#ship" stroke="#9fe1db" stroke-width="3"/><g stroke="#fff4cf" stroke-width="4"><path d="M818 348l-12 5 6 12 M945 513l-8-15 17-2 M1064 757l10-10 4 16"/></g></svg>'+
 dot('grain','内陆农区',598,302,'farm')+dot('plant','江淮工厂',794,441)+dot('dock','上海港',982,519,'port')+
 '<div class="lineNote">'+icon('rail',20)+' 直达 · 2 天</div><div class="shipNote">'+icon('ship',23)+' 油船已抵港</div>'+
 '<div class="legend ink">'+icon('layers')+'<span>运输图层</span><b></b>已发运<b class="plan"></b>计划发运</div>'+
 '<aside class="mapaside ink"><div class="kicker">'+icon('compass',21)+' 东亚　/　长三角 <i></i> S · 01</div><h1>上海港</h1><div class="eyeline">中国　·　港口与铁路枢纽</div><div class="scene"></div>'+
 '<div class="bal">'+icon('oil',28)+' 燃油实存<strong>6,000</strong><small>份</small></div><div class="meter"></div><div class="split"><span>可调拨　4,000</span><span>春耕预留　2,000</span></div>'+
 '<div class="agenda"><b>今日发车</b><span>03 / 01</span></div><div class="pair">'+icon('rail',24)+'上海港 '+icon('arrow',26)+' 内陆农区</div><div class="note">燃油 1,000 份　·　预计 3 月 3 日晚到站</div>'+go(1,'查看车次 '+icon('arrow'),'gold')+'</aside>'+
 go(2,portrait(4,82)+'<div><h3>应龙 <i>春耕提醒</i></h3><span>今天和明天各发一列油车，才能按时播种。</span></div>'+icon('chev',24),'toast ink')+
 '<div class="chartlabel">'+icon('compass',35)+' 东亚海陆图 <i></i> 运输态势</div>';
}
function dispatch(){
 const tab=(i,l)=>btn('data-alt="'+i+'"',l,alt===!!i?'sel':'');
 const timeline=(n,date)=>'<div class="journey '+(n===2&&alt?'late':'')+'"><b>0'+n+'</b><div><strong>3 月 '+date+' 日</strong><span>上海港发车</span></div><em>1,000 份</em><div><strong>3 月 '+(date+2)+' 日晚</strong><span>内陆农区到站</span></div>'+icon('chev',22)+'<div><strong>3 月 '+(date+3)+' 日晨</strong><span>'+(n===2&&alt?'晚到一天':'可用于播种')+'</span></div></div>';
 return '<section class="content">'+title('运输调度　 /　 AG-01','春耕用油','上海港至内陆农区　·　主干铁路')+
 '<div class="dispatch"><article class="manifest paper"><div class="wideTrain"></div><div class="manifestbody"><div class="pair">'+icon('rail',28)+' 直达车次 <i></i><small>双向日载量　1,060 份</small></div>'+
 timeline(1,1+Number(alt))+timeline(2,2+Number(alt))+'<div class="cargo">'+icon('grain',24)+(alt?'3 月 1 日先运 1,060 份粮食，当日无空余载量。':'例行粮运每日占用 60 份，余下 1,000 份可用于油车。')+'</div></div></article>'+
 '<aside class="schedule ink"><div class="kicker">'+icon('calendar',23)+' 执行预览<i></i>03 / 05　晨</div><h2>比较发车顺序</h2><div class="tabs">'+tab(0,'春耕优先')+tab(1,'加运粮食')+'</div>'+
 '<div class="arrival">到期可用燃油</div><div class="num">'+(alt?'1,000':'2,000')+' <span> / 2,000 份</span></div><div class="bar '+(alt?'half':'')+'"></div>'+
 '<div class="outcome"><span>春耕保障率</span><b>'+(alt?'50%':'100%')+'</b></div><div class="outcome"><span>误期扣减满意度</span><b>'+(alt?'−4.00':'0.00')+'</b></div>'+
 '<div class="advice">'+portrait(4,70)+'<span><b>应龙</b>'+(alt?'第二列晚到一天，一半地块将错过播种。':'3 月 4 日晚到齐，次日清晨正好能用。')+'</span></div>'+
 go(2,'查看内阁意见 '+icon('arrow',23),'gold')+'</aside></div></section>';
}
function cabinet(){
 const f=faces[minister];
 return '<section class="content">'+title('国家协调委员会　 /　 第 61 日','内阁晨会','春耕燃油调拨　·　六席到会')+
 '<div class="roll">'+faces.map(([n,position,short],i)=>btn('data-minister="'+i+'"',portrait(i,264)+'<span><strong>'+n+'</strong><small>'+position+'</small></span>',i===minister?'chosen':'')).join('')+'</div>'+
 '<article class="memo paper"><div class="filehead"><span>'+icon('letter',24)+' 会报摘录</span><b>'+f[2]+'</b><small>一九三六年三月一日</small></div>'+
 '<div class="quote"><span>'+f[0]+'　/　'+f[1]+'</span><h2>'+f[3]+'</h2><p>'+f[4]+'</p></div>'+
 '<div class="summary"><small>本次议题</small><h3>春耕用油　2,000 份</h3><p>3 月 5 日晨需用</p>'+go(1,'比较调度方案 '+icon('arrow'),'green')+'</div></article></section>';
}
function telegram(){
 const item=(i,n,t)=>btn('data-quay="'+i+'"','<span class="radio"></span><div><strong>'+n+'</strong><small>'+t+'</small></div>',quay===i?'checked':'');
 return '<section class="dispatchletter"><div class="harbour"><div class="photofooter">'+icon('ship',25)+' 黄浦江口　 /　 1936 年 1 月 1 日</div></div>'+
 '<div class="page paper"><div class="efile">'+icon('letter',25)+' 上海港务来电 <i></i> <span>沪港　001</span></div><div class="stamp">急电</div>'+
 '<h1>第一封回电</h1><p>清晨，一艘陌生的客轮请求领港。船长说，昨夜地图上还没有这些高楼。他想知道，眼前的城市是否仍叫上海。</p>'+
 '<div class="advice">'+portrait(2,75)+'<div><b>青鸟　·　外交事务主管</b>两种安排都能接回旅客。船长一旦接受采访，消息就会传到海外。</div></div>'+
 '<div class="choiceLabel">拟定回复</div>'+item(0,'允许进港，接受采访','供应方信任 +10　　东亚危机 +5　　出现目击报道')+item(1,'外港接驳，先安置旅客','供应方信任不变　　东亚危机不变')+
 '<div class="foot"><span>预览　　信任 <b>'+(quay?'50':'60')+'</b>　 危机 <b>'+(quay?'30':'35')+'</b></span>'+go(0,'返回地图 '+icon('arrow'),'green')+'</div></div></section>';
}
draw();
window.addEventListener('load',async()=>{
 await document.fonts.ready;
 const original=[board,minister,alt,quay];
 const errors=[];
 const check=()=>{
  for (const el of stage.querySelectorAll('button:not(.node):not(.chosen),h1,h2,strong,article,aside,.page,nav,.quote,.summary,.roll span,.node span,.advice')) {
   if(el.clientWidth>0 && (el.scrollWidth>el.clientWidth+3 || el.scrollHeight>el.clientHeight+3))errors.push(el.className+' '+el.textContent.slice(0,10));
  }
 };
 const count=[1,2,6,2,1][board];
 for(let i=0;i<count;i++){
  if(board===1)alt=!!i;
  if(board===2)minister=i;
  if(board===3)quay=i;
  draw();check();
 }
 [board,minister,alt,quay]=original;
 draw();
 document.title='潮汐 1936 · '+pages[board]+' '+(errors.length?'检查 '+errors.join(','):count+' 种状态已排版');
 document.body.dataset.checked=errors.length?'review':'yes';
});
