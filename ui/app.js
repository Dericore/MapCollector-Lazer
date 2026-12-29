const host=window.chrome.webview, $=id=>document.getElementById(id), send=(cmd,i)=>host.postMessage(i===undefined?{cmd}:{cmd,i}), post=(cmd,data)=>host.postMessage({cmd,...data});
const esc=s=>String(s).replace(/[&<>"']/g,c=>'&#'+c.charCodeAt(0)+';');
const STATUS={0:'Unknown',1:'Not submitted',2:'Pending / graveyard',4:'Ranked',5:'Approved',6:'Qualified',7:'Loved'}, MODE=['osu!','taiko','catch','mania'];
const CARD=190, GAP=10;
let rows=[],broken=0,maps=[],mine=[],imports=[],view=null,picked=new Map,marked=new Set,anchor=-1,dirty=false,baseline=[],known={},ignored=new Set,scores={},byHash=new Map,groups=[],cols=1,log=[],inColl=new Set,selected=null,bgs={},asked=new Set,playing=-1;
const audio=new Audio;audio.volume=.3;
let large={},askedLarge=new Set,blob=null;
let autoplay=localStorage.getItem('autoplay')==='on';
const time=s=>Math.floor(s/60)+':'+String(Math.floor(s%60)).padStart(2,'0');
const num=n=>n.toLocaleString('en-US');
const key=m=>m.setId>0?'s'+m.setId:'f'+m.folder;

const GRADES=['SS (silver)','SS','S (silver)','S','A','B','C','D'];
const ms=t=>t?(t-621355968000000000)/10000:0;
const plural=(n,w)=>num(n)+' '+w+(n===1?'':'s');
const coll=c=>({name:c.name,hashes:c.hashes});
function calc(c){
  if(!c.cache){const has=[],missing=[];for(const h of c.hashes){const m=byHash.get(h);m?has.push(m):missing.push(h)}const lost=missing.filter(h=>!ignored.has(h));c.cache={maps:has,missing:lost,ignored:missing.length-lost.length,sets:new Set(has.map(key)).size,set:new Set(c.hashes)}}
  return c.cache;
}
function updateImportBtn(count,exe){
  const btn=$('importLazer');if(!btn)return;
  btn.textContent=count?`Import ${num(count)} to osu!lazer`:'Import to osu!lazer';
  btn.disabled=!count||!exe;
}
function load(d){
  maps=d.maps.map((a,i)=>({i,md5:a[0],artist:a[1],title:a[2],diff:a[3],mapper:a[4],folder:a[5],id:a[6],setId:a[7],status:a[8],mode:a[9],objects:a[10],length:a[11]/1000,ar:a[12],cs:a[13],hp:a[14],od:a[15],star:a[16],bpm:a[17],played:ms(a[18])}));
  rows=maps;broken=maps.length;maps=maps.filter(m=>m.md5!=='d41d8cd98f00b204e9800998ecf8427e');broken-=maps.length;
  scores=d.scores;
  for(const m of maps){
    m.text=(m.artist+' '+m.title+' '+m.diff+' '+m.mapper+' '+m.id+' '+m.setId).toLowerCase();
    const list=scores[m.md5];
    m.best=list?Math.max(...list.map(s=>s[1])):0;m.lastScore=list?ms(Math.max(...list.map(s=>s[5]))):0;m.grade=list?Math.min(...list.map(s=>s[7])):null;
  }
  byHash=new Map(maps.map(m=>[m.md5,m]));
  mine=d.collections.map(coll);imports=d.imports.map(f=>({file:f.file,collections:f.collections.map(coll)}));
  bgs={};large={};asked.clear();askedLarge.clear();selected=null;view=null;marked.clear();picked.clear();stop();playing=-1;rebase();
  known=d.known;ignored=new Set(d.ignored);
  $('songsPath').textContent=d.songs;
  $('exePath').textContent=d.exe||'Not found — click Change to select osu!.exe';
  updateImportBtn(d.pendingOsz||0,d.exe);
  $('video').value=d.video?'on':'off';$('rpc').value=d.rpc?'on':'off';$('folderPath').textContent=d.folder||'';log=[];
  $('warn').textContent=d.warning||'';
  side();refresh();details();sendRpc();
  if(autoplay&&groups.length){const m=groups[Math.floor(Math.random()*groups.length)].list[0];select(m,true);play(m);}
}
function rebase(){baseline=mine.map(c=>({c,name:c.name,maps:c.hashes.join()}));checkDirty()}
function checkDirty(){
  const added=mine.filter(c=>!baseline.some(b=>b.c===c)).map(c=>c.name);
  const edited=baseline.filter(b=>mine.includes(b.c)&&(b.c.name!==b.name||b.c.hashes.join()!==b.maps)).map(b=>b.c.name);
  const deleted=baseline.filter(b=>!mine.includes(b.c)).map(b=>b.name);
  dirty=added.length+edited.length+deleted.length>0;post('dirty',{value:dirty});$('savebar').classList.toggle('show',dirty);
  $('savebar').querySelector('small').textContent='Not saved to osu!(lazer) yet. '+[['New',added],['Changed',edited],['Deleted',deleted]].filter(x=>x[1].length).map(x=>x[0]+': '+x[1].join(', ')).join(' · ');
  $('status').textContent=num(maps.length)+' maps · '+plural(mine.length,'collection')+(broken?' · '+plural(broken,'empty map file')+' hidden':'');
}
const same=(a,b)=>{const x=new Set(a.hashes),y=new Set(b.hashes);return x.size===y.size&&[...x].every(h=>y.has(h))};
const added=c=>mine.some(o=>same(o,c));
function note(t){$('warn').textContent=t;if(log.length<30&&!log.includes(t))log.push(t)}
function side(){
  const info=c=>{const k=calc(c),total=c.hashes.length,own=total?(total-k.missing.length)/total*100:0,skip=k.ignored?` · ${num(k.ignored)} ignored`:'';
    return `<small>${plural(total,'map')} · ${plural(k.sets,'set')}${k.missing.length?` · <em>${num(k.missing.length)} missing</em>`:total?' · complete':''}${skip}</small><div class=bar><i style="width:${own}%"></i></div>`};
  const card=(c,group,n,extra,close)=>`<div class="col ${view&&view.c===c?'on':''} ${marked.has(c)?'pick':''}" data-f="${group}" data-c="${n}"><div class=top><b title="${esc(c.name)}">${esc(c.name)}</b>${group<0?'<button class=mini data-menu title=Options>⋮</button>':close}</div>${info(c)}${extra}</div>`;
  const addButton=(c,i,n)=>added(c)?'<button class=add disabled>✓ In my collections</button>':`<button class=add data-take="${i},${n}">＋ Add to my collections</button>`;
  const x=i=>`<button class=mini data-close="${i}" title="Remove from this list">✕</button>`;
  let h=`<div class="col ${view?'':'on'}" data-all><div class=top><b>All maps</b></div><small>${plural(maps.length,'map')} · ${plural(new Set(maps.map(key)).size,'set')}</small></div><div class=head><span class=label>My collections</span><button data-new>＋ New</button></div>`;
  h+=mine.map((c,n)=>card(c,-1,n,'','')).join('')||'<div class=sub style="margin:6px">No collections yet.</div>';
  if(imports.length)h+='<div class=head><span class=label>Imported from files</span></div>'+imports.map((f,i)=>{
    if(f.collections.length===1)return card(f.collections[0],i,0,addButton(f.collections[0],i,0),x(i));
    const left=f.collections.filter(c=>!added(c)).length;
    return `<div class=group><div class=top><b title="${esc(f.file)}">${esc(f.file)}</b>${x(i)}</div>${f.collections.map((c,n)=>card(c,i,n,addButton(c,i,n),'')).join('')}${left>1?`<button class="add primary" data-takeall="${i}">Add all ${left}</button>`:''}</div>`}).join('');
  const y=$('colls').scrollTop;$('colls').innerHTML=h;$('colls').scrollTop=y;
}
const ICON={ranked:'<svg viewBox="0 0 12 12"><path d="M2.5 6 6 2.5 9.5 6M2.5 10 6 6.5 9.5 10" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"/></svg>',loved:'<svg viewBox="0 0 12 12"><path d="M6 10.8 1.9 6.7C.2 5 .9 1.9 3.4 1.9c1.2 0 2.1.7 2.6 1.6.5-.9 1.4-1.6 2.6-1.6 2.5 0 3.2 3.1 1.5 4.8Z" fill="currentColor"/></svg>',
  pending:'<svg viewBox="0 0 12 12"><path d="M3.6 4a2.4 2.4 0 1 1 3.6 2.1C6.400 6.600 6 7 6 7.900" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/><circle cx="6" cy="10.600" r="1.1" fill="currentColor"/></svg>',
  maps:'<svg viewBox="0 0 12 12"><path d="M1.8 6.4 4.7 9.3 10.2 3" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"/></svg>',
  list:'<svg viewBox="0 0 12 12"><path d="M2 2.5h8M2 6h8M2 9.5h8" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/></svg>'};
const LOST=`<i class="st missing">${ICON.pending}</i>`, icon=k=>`<i class="st ${k}">${ICON[k]}</i>`;
const GROUP={ranked:[4,5],loved:[7],pending:[2]};
const tag=k=>`<span class="st ${k}">${ICON[k]}${{ranked:'Ranked',loved:'Loved',pending:'P/W/G'}[k]}</span>`;
const setStatus=list=>['ranked','loved','pending'].find(k=>list.some(m=>GROUP[k].includes(m.status)));
function banner(){
  const m=selected&&inColl.has(selected.i)?selected:null,c=view&&view.c,name=c?c.name:'All maps',img=m&&(large[m.i]||bgs[m.i]);
  const chip=(k,v)=>`<span>${k} <b>${v}</b></span>`;
  $('banner').style.backgroundImage=img?`url("${img}")`:'none';
  $('banner').innerHTML=`<div class=label>${m?'Selected map':view&&view.file?'Imported collection':'Collection'}</div><h1>${esc(m?m.title:name)}</h1><p>${m?esc(m.artist+' · mapped by '+m.mapper):view&&view.file?(added(c)?'Already in My collections.':'Not in your game yet. Add it to My collections, then save.'):'Click a map to see its details.'}</p><div class=chips>${chip(icon('list')+'Collection',esc(name))}${chip(icon('maps')+'Maps',num(c?c.hashes.length:maps.length))}${[['ranked',ICON.ranked+'Ranked'],['loved',ICON.loved+'Loved'],['pending',ICON.pending+'Pending / WIP / Graveyard']].map(([k,n])=>`<span class="st ${k}">${n} <b>${num((c?calc(c).maps:maps).filter(m=>GROUP[k].includes(m.status)).length)}</b></span>`).join('')}${c?calc(c).missing.length?`<button data-list title="See which maps are missing">${LOST}Missing <b>${num(calc(c).missing.length)}</b> ▸</button>`:chip(LOST+'Missing',0):''}${c&&calc(c).missing.length?`<button class=primary data-get ${busy?'disabled':''}>⤓ Download ${num(calc(c).missing.length)} missing</button>`:''}</div>`;
}
const NUMS=[['star','Stars'],['ar','AR'],['cs','CS'],['od','OD'],['hp','HP'],['bpm','BPM'],['length','Length (s)'],['best','Best score']];
const CHOICES={status:['Status',[4,7,6,5,2,1,0].map(v=>[v,STATUS[v]])],mode:['Mode',MODE.map((n,i)=>[i,n])],grade:['Best local rank',[['SS','SS'],['S','S'],['A','A'],['B','B'],['C','C'],['D','D'],['none','No score']]]};
const WHEN=[['','Any time'],['7','Last 7 days'],['30','Last 30 days'],['365','Last year'],['old','Over a year ago'],['never','Never']];
let F;const resetF=()=>F={status:new Set,mode:new Set,grade:new Set,played:'',lastScore:'',range:{}};resetF();
const gradeKey=g=>g===null?'none':['SS','SS','S','S','A','B','C','D'][g];
function when(value,rule){
  if(!rule)return true;if(rule==='never')return !value;if(!value)return false;
  const days=(Date.now()-value)/864e5;return rule==='old'?days>365:days<=+rule;
}
function filter(){
  const tests=$('q').value.toLowerCase().split(/\s+/).filter(Boolean).map(w=>{
    const f=w.match(/^(star|stars|ar|cs|od|hp|bpm|length)(>=|<=|!=|>|<|=)(\d+(\.\d+)?)$/);
    if(!f)return m=>m.text.includes(w);
    const k=f[1]==='stars'?'star':f[1],v=+f[3],op=f[2];
    return m=>{const x=Math.round(m[k]*100)/100;return op==='>'?x>v:op==='<'?x<v:op==='>='?x>=v:op==='<='?x<=v:op==='='?x===v:x!==v}});
  if(F.status.size)tests.push(m=>F.status.has(String(m.status)));
  if(F.mode.size)tests.push(m=>F.mode.has(String(m.mode)));
  if(F.grade.size)tests.push(m=>F.grade.has(gradeKey(m.grade)));
  if(F.played)tests.push(m=>when(m.played,F.played));
  if(F.lastScore)tests.push(m=>when(m.lastScore,F.lastScore));
  for(const [k,[min,max]] of Object.entries(F.range)){
    if(min!=='')tests.push(m=>Math.round(m[k]*100)/100>=+min);
    if(max!=='')tests.push(m=>Math.round(m[k]*100)/100<=+max);
  }
  return m=>tests.every(t=>t(m));
}
function filterCount(){
  const n=['status','mode','grade'].filter(k=>F[k].size).length+(F.played?1:0)+(F.lastScore?1:0)+Object.values(F.range).filter(r=>r[0]!==''||r[1]!=='').length;
  $('filterBtn').textContent=n?'Filters ('+n+')':'Filters';$('filterBtn').classList.toggle('on',n>0);
}
function filterPanel(){
  const pills=k=>`<div class=fg><div class=label>${CHOICES[k][0]}</div><div class=pills>${CHOICES[k][1].map(([v,n])=>`<button data-k="${k}" data-v="${v}" class="${F[k].has(String(v))?'on':''}">${n}</button>`).join('')}</div></div>`;
  const pick=(k,n)=>`<label><span>${n}</span><select data-when="${k}">${WHEN.map(([v,t])=>`<option value="${v}" ${F[k]===v?'selected':''}>${t}</option>`).join('')}</select></label>`;
  $('filters').innerHTML=pills('status')+pills('grade')+pills('mode')+`<div class=fg><div class=label>Activity</div><div class=ranges>${pick('played','Played')}${pick('lastScore','Last score')}</div></div><div class=fg><div class=label>Difficulty and score (min / max)</div><div class=ranges>${NUMS.map(([k,n])=>{const r=F.range[k]||['',''];return `<label><span>${n}</span><input type=number step=any data-r="${k}" data-n=0 value="${r[0]}" placeholder=min><input type=number step=any data-r="${k}" data-n=1 value="${r[1]}" placeholder=max></label>`}).join('')}</div></div><button data-reset>Reset filters</button> <button data-done class=primary>Done</button>`;
}
let desc=false;
function order(){
  const k=$('sort').value,sign=desc?-1:1;
  if(k==='title'||k==='artist'||k==='mapper'){const text=g=>k==='title'?g.list[0].title:k==='artist'?g.list[0].artist+' '+g.list[0].title:g.list[0].mapper+' '+g.list[0].title;groups.sort((a,b)=>sign*text(a).localeCompare(text(b)));return}
  for(const g of groups){const v=g.list.map(m=>m[k]).filter(x=>x!==null&&(x||k==='grade'));g.v=v.length?(k==='grade'?Math.min(...v):Math.max(...v)):null}
  groups.sort((a,b)=>a.v===null?(b.v===null?0:1):b.v===null?-1:sign*(a.v-b.v));
}
function refresh(){
  const source=view?calc(view.c).maps:maps, pass=filter();
  inColl=new Set(source.map(m=>m.i));
  const g=new Map;
  for(const m of source){if(!pass(m))continue;const k=key(m);(g.get(k)||g.set(k,[]).get(k)).push(m)}
  groups=[...g].map(([k,list])=>({k,list}));order();
  const shown=groups.reduce((n,g)=>n+g.list.length,0);
  $('count').textContent=plural(shown,'map')+' · '+plural(groups.length,'set');
  picked.clear();anchor=-1;selbar();filterCount();$('list').scrollTop=0;banner();draw();
}
function selbar(){
  $('selbar').classList.toggle('show',picked.size>0);
  $('selbar').querySelector('span').textContent=plural(picked.size,'set')+' selected';
  $('selbar').querySelector('[data-s=remove]').hidden=!(view&&!view.file);
}
let all=null,allFor=null;
function siblings(k){ if(allFor!==maps){all=new Map;for(const m of maps){const x=key(m);(all.get(x)||all.set(x,[]).get(x)).push(m)}allFor=maps} return all.get(k).slice().sort((a,b)=>b.star-a.star); }
function draw(){
  const list=$('list'),width=list.clientWidth-4;if(width<=0)return;
  cols=Math.max(2,Math.floor((width+GAP)/(216+GAP)));
  const w=(width-GAP*(cols-1))/cols,row=CARD+GAP;
  $('space').style.height=Math.ceil(groups.length/cols)*row+'px';
  const first=Math.max(0,Math.floor(list.scrollTop/row))*cols,last=Math.min(groups.length,(Math.ceil((list.scrollTop+list.clientHeight)/row))*cols);
  let html='';
  for(let n=first;n<last;n++){
    const g=groups[n],m=g.list[0],st=g.list.map(x=>x.star),a=Math.min(...st),b=Math.max(...st),total=siblings(g.k).length,status=setStatus(g.list);
    if(!asked.has(m.i)){asked.add(m.i);send('bg',m.i)}
    html+=`<div class="card ${selected&&key(selected)===g.k?'on':''} ${picked.has(g.k)?'pick':''}" style="left:${(n%cols)*(w+GAP)}px;top:${Math.floor(n/cols)*row}px;width:${w}px" data-g="${n}"><div class=th data-bg="${m.i}" ${bgs[m.i]?`style="background-image:url('${bgs[m.i]}')"`:''}></div><div class=t><div><b>${esc(m.title)}</b></div><div><small>${esc(m.artist)}</small></div><div class=meta>${status?tag(status):''}<span>★ ${a===b?a.toFixed(2):a.toFixed(2)+'–'+b.toFixed(2)}</span><span>${total} diff${total>1?'s':''}</span></div></div></div>`;
  }
  if(!groups.length){const k=view&&calc(view.c);html=`<div class=empty>${k&&!k.maps.length&&k.missing.length?'You do not have any map from this collection yet.':'No maps to show.'}</div>`}
  $('space').innerHTML=html;
}
function details(){
  const m=selected;
  if(!m){$('info').innerHTML='<div class=empty>Select a map to see its details and play its song.</div>';return}
  const kv=(k,v)=>`<div class=kv><span>${k}</span><b>${esc(v)}</b></div>`, box=(k,v)=>`<div><small>${k}</small>${v}</div>`;
  const top5=(scores[m.md5]||[]).slice().sort((a,b)=>b[1]-a[1]).slice(0,5);
  const date=t=>t?new Date(t).toLocaleDateString('en-GB'):'Never';
  const img=large[m.i]||bgs[m.i];
  $('info').innerHTML=`<div id=bg ${img?`style="background-image:url('${img}')"`:''}></div><h3>${esc(m.title)}</h3><div class=sub>${esc(m.artist)} · [${esc(m.diff)}]</div>
  <div class=g>${box('Stars',m.star.toFixed(2))}${box('BPM',m.bpm)}${box('Length',time(m.length))}${box('Objects',num(m.objects))}${box('AR',+m.ar.toFixed(1))}${box('CS',+m.cs.toFixed(1))}${box('OD',+m.od.toFixed(1))}${box('HP',+m.hp.toFixed(1))}</div>
  <div class=label>Difficulties</div>${siblings(key(m)).map(d=>`<div class="df ${d===m?'on':''}" data-m="${d.i}"><em>${view&&inColl.has(d.i)?'✓':''}</em><b>${esc(d.diff)}</b><span>★ ${d.star.toFixed(2)}</span></div>`).join('')}
  <div class=acts><button data-a=add class=primary>＋ Add to collection</button>${view&&!view.file&&inColl.has(m.i)?'<button data-a=remove>Remove</button>':''}</div>
  <div class=acts><button data-a=web ${m.id>0?'':'disabled'}>Web page</button><button data-a=showfolder>File</button></div>
  <div class=label style="margin-top:14px">Info</div>${kv('Mapper',m.mapper)}${kv('Status',STATUS[m.status]||'Unknown')}${kv('Mode',MODE[m.mode]||'?')}${kv('Last played',date(m.played))}${kv('In collections',mine.filter(c=>calc(c).set.has(m.md5)).map(c=>c.name).join(', ')||'None')}
  <div class=label style="margin-top:14px">Local scores</div>${top5.length?top5.map(s=>kv(GRADES[s[7]]+' · '+s[2]+'x · '+s[3]+' miss · '+s[0],num(s[1]))).join(''):'<div class=sub>No scores on this map.</div>'}`;
}
function select(m,silent){selected=m;playLabel();if(!askedLarge.has(m.i)){askedLarge.add(m.i);send('bglarge',m.i)}details();banner();draw();if(!silent&&autoplay&&(playing<0||!rows[playing]||key(rows[playing])!==key(m)))play(m)}
function sendRpc(){post('rpc',{i:playing,cur:audio.currentTime||0,dur:audio.duration||0,paused:audio.paused||!audio.src,name:view&&view.c?view.c.name:''})}
function stop(){audio.pause();audio.removeAttribute('src');if(blob)URL.revokeObjectURL(blob);blob=null}
function problem(title,text){note(text);$('banner').innerHTML=`<h1>${esc(title)}</h1><p>${esc(text)}</p><div class=chips><button data-go=reload>Try again</button><button data-go=settings>Open Settings</button></div>`}
function play(m){stop();playing=m.i;$('now').textContent='♫ '+m.artist+' — '+m.title;send('audio',m.i)}
function step(d){if(!groups.length)return;let n=groups.findIndex(g=>selected&&key(selected)===g.k);n=n<0?(d>0?0:groups.length-1):(n+d+groups.length)%groups.length;const l=$('list'),y=Math.floor(n/cols)*(CARD+GAP);if(y<l.scrollTop||y+CARD>l.scrollTop+l.clientHeight)l.scrollTop=y;select(groups[n].list[0],true);play(selected)}

host.addEventListener('message',e=>{const d=e.data;
  if(d.type==='update'){$('update').textContent='Outdated, click to update (v'+d.version+')';$('update').hidden=false}
  else if(d.type==='data')load(d);
  else if(d.type==='loading')$('banner').innerHTML='<h1>Loading your maps…</h1>';
  else if(d.type==='version')document.querySelectorAll('.ver').forEach(x=>x.textContent=d.text);
  else if(d.type==='nofolder')problem('osu!(lazer) was not found','Open Settings and choose your client.realm folder.');
  else if(d.type==='error')problem('Could not load your maps',d.text);
  else if(d.type==='bg'&&rows[d.i]&&rows[d.i].md5===d.md5){
    if(!d.url){if(d.error&&log.length<30&&!log.includes(d.error))log.push(d.error);return}
    (d.large?large:bgs)[d.i]=d.url;
    if(!d.large)document.querySelectorAll(`[data-bg="${d.i}"]`).forEach(x=>x.style.backgroundImage=`url("${d.url}")`);
    if(selected&&selected.i===d.i){if($('bg'))$('bg').style.backgroundImage=`url("${large[d.i]||d.url}")`;banner()}}
  else if(d.type==='audio'&&d.i===playing){
    if(!d.content){note('Audio file not found for: '+rows[d.i].title);return}
    stop();blob=URL.createObjectURL(new Blob([Uint8Array.from(atob(d.content),c=>c.charCodeAt(0))],{type:d.mime}));
    audio.src=blob;audio.play().catch(x=>note('Could not play: '+x.message))}
  else if(d.type==='imported'){imports=d.imports.map(f=>({file:f.file,collections:f.collections.map(coll)}));const f=imports.find(f=>f.file===d.opened);tab();if(f&&f.collections.length){show({c:f.collections[0],file:f.file});const el=document.querySelector('#colls .col.on');(el.closest('.group')||el).scrollIntoView({block:'nearest'})}else side()}
  else if(d.type==='saved'){rebase();side();note(d.backup?'Saved to client.realm. A backup was kept (Settings > Collection backups).':'Saved.')}
  else if(d.type==='savefail')ask('Not saved',esc(d.text),['OK']);
  else if(d.type==='known'){known=d.known}
  else if(d.type&&d.type.startsWith('dl'))downloadEvent(d);
  else if(d.type==='window')$('max').textContent=d.max?'❐':'☐';
});
$('list').addEventListener('scroll',draw);addEventListener('resize',draw);
function show(v){view=v;side();refresh();details();sendRpc()}
$('space').addEventListener('click',e=>{const c=e.target.closest('[data-g]');if(!c)return;const n=+c.dataset.g,g=groups[n];
  if(e.shiftKey&&anchor>=0){for(let i=Math.min(n,anchor);i<=Math.max(n,anchor);i++)picked.set(groups[i].k,groups[i].list)}
  else if(e.ctrlKey){picked.has(g.k)?picked.delete(g.k):picked.set(g.k,g.list);anchor=n}
  else{picked.clear();anchor=n;selbar();select(g.list[0]);return}
  selbar();draw()});

let done=null;
function ask(title,html,buttons,setup){
  close(null);const box=$('modal');box.querySelector('h3').textContent=title;box.querySelector('.body').innerHTML=html;
  box.querySelector('.foot').innerHTML=buttons.map((b,i)=>`<button data-b="${i}" class="${i===buttons.length-1?'primary':''}">${b}</button>`).join('');
  box.classList.add('show');if(setup)setup(box.querySelector('.body'));
  return new Promise(r=>done=r);
}
function close(v){$('modal').classList.remove('show');const r=done;done=null;if(r)r(v)}
$('modal').addEventListener('click',e=>{const b=e.target.closest('[data-b]');if(b){const i=$('modal').querySelector('input[type=text]');close({button:+b.dataset.b,text:i&&i.value.trim()})}});
const sure=async(title,text,yes)=>{const r=await ask(title,text,['Cancel',yes]);return !!r&&r.button===1};
async function askName(title,value){
  const r=await ask(title,`<input type=text maxlength=100 value="${esc(value)}">`,['Cancel','OK'],b=>{const i=b.querySelector('input');i.focus();i.select()});
  return r&&r.button===1&&r.text?r.text:null;
}
function free(name){const used=new Set(mine.map(c=>c.name));let n=name,i=2;while(used.has(n))n=name+' ('+i++ +')';return n}
function changed(){for(const c of mine)c.cache=null;checkDirty();side();refresh();details()}
function create(name,hashes){const c={name:free(name),hashes:[...new Set(hashes)]};mine.push(c);marked.clear();return c}
function addHashes(c,list){const has=new Set(c.hashes);let n=0;for(const h of list)if(!has.has(h)){has.add(h);c.hashes.push(h);n++}return n}
async function addTo(list){
  const all=list.flatMap(m=>siblings(key(m)));
  const body=(list.length===1&&siblings(key(list[0])).length>1?'<label style="display:block;margin-bottom:8px"><input type=checkbox id=whole checked> All difficulties of this set</label>':'')+mine.map((c,i)=>`<button data-to="${i}">${esc(c.name)}</button>`).join('')+'<button data-to=new>＋ New collection…</button>';
  let target=null,whole=true;
  await ask('Add to collection',body,['Cancel'],b=>b.onclick=e=>{const t=e.target.closest('[data-to]');if(!t)return;const w=b.querySelector('#whole');whole=!w||w.checked;target=t.dataset.to;b.onclick=null;close(null)});
  $('modal').querySelector('.body').onclick=null;
  if(target===null)return;
  const chosen=(list.length===1?(whole?all:list):list).map(m=>m.md5);
  let c=mine[+target];
  if(target==='new'){const name=await askName('New collection','');if(!name)return;c=create(name,[])}
  const n=addHashes(c,chosen);changed();note(plural(n,'map')+' added to '+c.name+'.');
}
function removeFrom(list){
  if(!view||view.file)return;const gone=new Set(list.map(m=>m.md5)),before=view.c.hashes.length;
  view.c.hashes=view.c.hashes.filter(h=>!gone.has(h));const n=before-view.c.hashes.length;changed();note(plural(n,'map')+' removed. Nothing changes in the game until you save.');
}
const pickedMaps=()=>[...picked.values()].flat();
$('selbar').addEventListener('click',e=>{const a=e.target.dataset.s;if(a==='add')addTo(pickedMaps());else if(a==='remove')removeFrom(pickedMaps());else if(a==='clear'){picked.clear();selbar();draw()}});

function combined(kind,list){
  const sets=list.map(c=>new Set(c.hashes)),every=[...new Set(list.flatMap(c=>c.hashes))];
  if(kind==='Merged')return every;
  if(kind==='Shared maps')return every.filter(h=>sets.every(s=>s.has(h)));
  if(kind==='Unshared maps')return every.filter(h=>sets.filter(s=>s.has(h)).length===1);
  return maps.map(m=>m.md5).filter(h=>!sets.some(s=>s.has(h)));
}
async function combine(kind,list){
  const name=await askName('Name of the new collection',free(kind));if(!name)return;
  const c=create(name,combined(kind,list));changed();show({c,file:null});
}
function menu(x,y,items,foot){
  const m=$('menu');m.innerHTML=items.map((it,i)=>`<button data-i="${i}">${it[0]}${it[2]?`<small>${it[2]}</small>`:''}</button>`).join('')+(foot?`<p>${foot}</p>`:'');m.style.display='block';
  m.style.left=Math.min(x,innerWidth-m.offsetWidth-6)+'px';m.style.top=Math.min(y,innerHeight-m.offsetHeight-6)+'px';
  m.onclick=e=>{const b=e.target.closest('[data-i]');if(b){m.style.display='none';items[+b.dataset.i][1]()}};
}
addEventListener('mousedown',e=>{if(!e.target.closest('#menu'))$('menu').style.display='none'});
const exportList=(name,list)=>post('export',{name,collections:list.map(coll)});
function options(c,fileIndex,x,y){
  if(fileIndex>=0)return menu(x,y,[...missingItems(c),['Export…',()=>exportList(c.name,[c]),'Save a copy of this collection as a .db file']]);
  if(marked.size>1&&marked.has(c)){const list=mine.filter(o=>marked.has(o)),n=k=>plural(combined(k,list).length,'map');return menu(x,y,[
    ['Merge',()=>combine('Merged',list),'Every map from all of them, without repeats · '+n('Merged')],
    ['Only shared maps',()=>combine('Shared maps',list),'Maps that are in every one of them · '+n('Shared maps')],
    ['Only unshared maps',()=>combine('Unshared maps',list),'Maps that are in just one of them · '+n('Unshared maps')],
    ['Download missing maps',()=>getMissing(list),'From all selected collections'],
    ['Export selected…',()=>exportList('collections',list)],
    ['Delete selected',async()=>{if(await sure('Delete collections','Delete '+list.length+' collections? The maps themselves are not deleted.','Delete')){mine=mine.filter(o=>!marked.has(o));if(view&&marked.has(view.c))view=null;marked.clear();changed()}}]],
    'The first three create a new collection. The selected ones stay as they are.')}
  menu(x,y,[
    ['Rename',async()=>{const name=await askName('Rename collection',c.name);if(name&&name!==c.name){c.name=free(name);changed()}}],
    ['Duplicate',()=>{create(c.name,c.hashes);changed()}],
    ['New collection with all other maps',()=>combine('Other maps',[c]),'Every map you have that is not in this one · '+plural(combined('Other maps',[c]).length,'map')],
    ...missingItems(c),
    ['Export…',()=>exportList(c.name,[c]),'Save a copy as a .db file'],
    ['Export all my collections…',()=>exportList('collections',mine)],
    ['Delete',async()=>{if(await sure('Delete collection','Delete "'+esc(c.name)+'"? The maps themselves are not deleted.','Delete')){mine=mine.filter(o=>o!==c);if(view&&view.c===c)view=null;marked.delete(c);changed()}}]]);
}
const at=el=>{const f=+el.dataset.f;return {f,c:(f<0?mine:imports[f].collections)[+el.dataset.c]}};
function take(list){
  for(const c of list)create(c.name,c.hashes);changed();
  note(plural(list.length,'collection')+' added to My collections. Press Save to osu! to put '+(list.length===1?'it':'them')+' in osu!(lazer).');
}
$('colls').addEventListener('click',async e=>{
  tab();
  const t=e.target.closest('[data-take]');if(t){const [i,n]=t.dataset.take.split(',').map(Number);return take([imports[i].collections[n]])}
  const all=e.target.closest('[data-takeall]');if(all)return take(imports[+all.dataset.takeall].collections.filter(c=>!added(c)));
  if(e.target.closest('[data-new]')){const name=await askName('New collection','');if(name){const c=create(name,[]);changed();show({c,file:null})}return}
  const x=e.target.closest('[data-close]');
  if(x){const i=+x.dataset.close,f=imports[i];if(await sure('Remove imported file','Remove "'+esc(f.file)+'" from the list? The file you downloaded is not deleted.','Remove')){post('unimport',{file:f.file});imports.splice(i,1);if(view&&view.file===f.file)show(null);else side()}return}
  if(e.target.closest('[data-all]')){marked.clear();return show(null)}
  const el=e.target.closest('[data-c]');if(!el)return;const {f,c}=at(el);
  if(e.target.closest('[data-menu]')){const r=el.getBoundingClientRect();return options(c,f,r.right-30,r.bottom)}
  if(e.ctrlKey&&f<0){if(!marked.size&&view&&!view.file)marked.add(view.c);marked.has(c)?marked.delete(c):marked.add(c);return side()}
  marked.clear();show({c,file:f<0?null:imports[f].file});
});
$('colls').addEventListener('contextmenu',e=>{const el=e.target.closest('[data-c]');if(!el)return;e.preventDefault();const {f,c}=at(el);options(c,f,e.clientX,e.clientY)});
addEventListener('contextmenu',e=>e.preventDefault());
addEventListener('keydown',e=>{
  if(e.key==='Escape'){close(null);$('menu').style.display='none';$('filters').classList.remove('show')}
  if(e.key==='Enter'&&done){const i=$('modal').querySelector('input[type=text]');if(i)close({button:1,text:i.value.trim()})}
  if(e.ctrlKey&&e.key==='a'&&e.target.tagName!=='INPUT'){e.preventDefault();for(const g of groups)picked.set(g.k,g.list);selbar();draw()}
});

$('info').addEventListener('click',e=>{const d=e.target.closest('[data-m]');if(d){const y=$('info').scrollTop;select(rows[+d.dataset.m]);$('info').scrollTop=y;return}
  const a=e.target.dataset.a;if(!a||!selected)return;if(a==='add')addTo([selected]);else if(a==='remove')removeFrom([selected]);else send(a,selected.i)});

$('filterBtn').onclick=()=>{if($('filters').classList.toggle('show'))filterPanel()};
$('filters').addEventListener('click',e=>{const t=e.target;
  if(t.dataset.k){const set=F[t.dataset.k],v=t.dataset.v;set.has(v)?set.delete(v):set.add(v);t.classList.toggle('on');refresh()}
  else if('reset' in t.dataset){resetF();filterPanel();refresh()}
  else if('done' in t.dataset)$('filters').classList.remove('show')});
$('filters').addEventListener('input',e=>{const t=e.target;
  if(t.dataset.when)F[t.dataset.when]=t.value;else if(t.dataset.r){(F.range[t.dataset.r]||(F.range[t.dataset.r]=['','']))[+t.dataset.n]=t.value}
  clearTimeout(wait);wait=setTimeout(refresh,250)});
$('sort').onchange=()=>{desc=!['title','artist','mapper','grade'].includes($('sort').value);$('dir').textContent=desc?'↓':'↑';refresh()};
$('dir').onclick=()=>{desc=!desc;$('dir').textContent=desc?'↓':'↑';refresh()};

let busy=false,paused=false,samples=[],active=0,last=0;
function setBusy(v){busy=v;$('dlstats').innerHTML='';$('dl').classList.toggle('show',v);if(!v){paused=false;$('dlpause').textContent='Pause'}banner()}
function dlText(text,part){$('dl').querySelector('small').textContent=text;$('dl').querySelector('.bar i').style.width=part*100+'%'}
function getMissing(list){
  if(busy)return note('A download is already running.');
  const hashes=[...new Set(list.flatMap(c=>calc(c).missing))];if(!hashes.length)return;
  setBusy(true);dlText('Searching '+plural(hashes.length,'missing map')+'…',0);post('find',{hashes});
}
$('banner').addEventListener('click',e=>{const go=e.target.closest('[data-go]');if(go)return go.dataset.go==='reload'?send('reload'):$('tabSet').click();if(e.target.closest('[data-list]')&&view)return showMissing(view.c);if(e.target.closest('[data-get]')&&view)getMissing([view.c])});
async function downloadEvent(d){
  if(d.type==='dlsearch')dlText(`Searching: ${num(d.done)} of ${num(d.total)} maps · ${plural(d.sets,'set')} found`,d.done/d.total);
  else if(d.type==='dlprogress')progress(d);
  else if(d.type==='dlcancel')setBusy(false);
  else if(d.type==='dlerror'){setBusy(false);ask('Download problem',esc(d.text),['OK'])}
  else if(d.type==='dlfound'){
    const lost=(d.notFound?`<p>${plural(d.notFound,'map')} not found on any mirror (not submitted, or updated since).</p>`:'')+(d.unchecked_?`<p>${plural(d.unchecked_,'map')} could not be checked because the mirrors did not answer.</p>`:'');
    if(!d.sets){setBusy(false);return ask('Nothing to download',lost||'No maps were found.',['OK'])}
    dlText('Waiting for your confirmation…',0);
    const r=await ask('Download missing maps',`<p>Found <b>${plural(d.sets,'set')}</b> with ${plural(d.maps,'missing map')}.</p>${lost}<p>They are saved to your Downloads folder. Videos: ${$('video').value==='on'?'included':'not included'}.</p>`,['Cancel','Download']);
    if(r&&r.button===1){dlText('Starting…',0);samples=[];active=0;last=0;send('download')}else setBusy(false);
  }
  else if(d.type==='dldone'){
    setBusy(false);
    const line=(n,t)=>n?`<p>${num(n)} ${t}</p>`:'';
    const btns=d.canImport?['Close','Import to osu!lazer']:['OK'];
    const r=await ask(d.stopped?'Download stopped':d.cancelled?'Download cancelled':'Download finished',
      (d.stopped?`<p>${esc(d.stopped)}</p>`:'')+line(d.saved,'downloaded')+line(d.present,'already in osu!lazer or Downloads folder')+line(d.outdated,'downloaded with a different version of a map')+
      (d.failed.length?`<p>${num(d.failed.length)} failed. Set ids: ${d.failed.slice(0,30).join(', ')}${d.failed.length>30?'…':''}</p>`:'')+
      (d.canImport?'<p>Click <b>Import to osu!lazer</b> to send these beatmaps into the game.</p>':(d.saved?'<p>Set osu!.exe in Settings (or drag the .osz files into osu!lazer) to import them, then use Settings, Reload.</p>':'')),btns);
    if(d.canImport&&r&&r.button===1)send('importlazer');
  }
}
const clock=s=>s<60?Math.ceil(s)+' s':s<3600?Math.round(s/60)+' min':Math.floor(s/3600)+' h '+Math.round(s%3600/60)+' min';
function progress(d){
  const now=Date.now();
  if(last&&!paused)active+=(now-last)/1000;last=now;
  samples.push([now,d.bytes]);while(samples.length>10)samples.shift();
  const [t,b]=samples[0],speed=now>t?(d.bytes-b)/((now-t)/1000):0,got=d.saved+d.failed;
  dlText(`${paused?'Paused':'Downloading'}: ${num(d.done)} of ${num(d.total)} sets${d.mirror?' · '+d.mirror:''}`,d.done/d.total);
  const stat=(k,v)=>`<span>${k}<b>${v}</b></span>`;
  $('dlstats').innerHTML=stat('Speed',paused?'–':(speed/1048576).toFixed(2)+' MB/s')+stat('Time left',paused?'–':got<2?'…':clock(active/got*(d.total-d.done)))+stat('Skipped',num(d.skipped))+stat('Failed',num(d.failed));
}

const STATE={notfound:'Not found on the mirrors (not submitted, or updated since)',found:'Found on a mirror, not downloaded yet',downloaded:'Downloaded. Import to osu!lazer, then Reload',different:'Downloaded, but the mirror only has a different version',failed:'Download failed'};
function showMissing(c){
  const list=calc(c).missing;
  const rows=list.slice(0,300).map(h=>{const k=known[h]||{};
    return `<div class=miss><div>${k.name?esc(k.name)+(k.diff?' ['+esc(k.diff)+']':''):k.set?'Beatmap set '+k.set:'Unknown map · code '+h.slice(0,10)}<small>${STATE[k.state]||'Not searched yet. Use Download missing to look it up.'}</small></div>${k.set?`<button data-set="${k.set}">Page</button>`:''}</div>`}).join('');
  ask(plural(list.length,'missing map'),rows+(list.length>300?`<p>…and ${num(list.length-300)} more.</p>`:''),['Ignore these','Close'],b=>b.onclick=e=>{const s=e.target.closest('[data-set]');if(s)send('webset',+s.dataset.set)}).then(r=>{if(r&&r.button===0)ignore(c)});
}
function recount(){for(const c of [...mine,...imports.flatMap(f=>f.collections)])c.cache=null;side();refresh()}
function ignore(c){
  const all=calc(c).missing,list=all.filter(h=>!(known[h]&&known[h].state==='downloaded')),kept=all.length-list.length;
  if(!list.length)return ask('Nothing to ignore','These maps are already downloaded. Import them into osu!(lazer), then use Settings, Reload.',['OK']);
  sure('Ignore missing maps',`Stop counting ${plural(list.length,'map')} as missing? Nothing is deleted and you can undo this from the ⋮ menu.${kept?' '+plural(kept,'downloaded map')+' will stay, waiting to be imported.':''}`,'Ignore').then(ok=>{
    if(!ok)return;for(const h of list)ignored.add(h);post('ignore',{hashes:list,value:true});recount()});
}
function restore(c){const list=c.hashes.filter(h=>ignored.has(h));for(const h of list)ignored.delete(h);post('ignore',{hashes:list,value:false});recount()}
function missingItems(c){
  const k=calc(c),items=[];
  if(k.missing.length)items.push(['Show missing maps',()=>showMissing(c)],['Download missing maps',()=>getMissing([c]),plural(k.missing.length,'map')],['Ignore missing maps',()=>ignore(c),'Stop counting them. Nothing is deleted']);
  if(k.ignored)items.push(['Count ignored maps again',()=>restore(c),plural(k.ignored,'map')]);
  return items;
}
$('dlpause').onclick=()=>{paused=!paused;post('pause',{value:paused});$('dlpause').textContent=paused?'Resume':'Pause';if(paused)note('Paused. Files already downloading will finish first.')};
$('dlstop').onclick=()=>{send('stop');dlText('Cancelling…',0);if($('modal').classList.contains('show')){close(null);setBusy(false)}};
$('video').onchange=()=>post('video',{value:$('video').value==='on'});
$('rpc').onchange=()=>{post('rpcset',{value:$('rpc').value==='on',name:view&&view.c?view.c.name:''});if($('rpc').value==='on')sendRpc()};
$('save').onclick=()=>post('save',{collections:mine.map(coll)});
const safely=async cmd=>{if(!dirty||await sure('Unsaved changes','Your unsaved collection changes will be lost.','Continue'))send(cmd)};
$('discard').onclick=()=>safely('reload');
const tab=p=>{for(const [id,cls] of [['tabLib',''],['tabSet','prefs'],['tabHelp','help']]){$(id).classList.toggle('on',(p||'')===cls);if(cls)document.body.classList.toggle(cls,p===cls)}if(!p)draw()};
$('tabLib').onclick=()=>tab();$('tabSet').onclick=()=>tab('prefs');$('tabHelp').onclick=()=>tab('help');
$('report').onclick=()=>host.postMessage({cmd:'report',i:selected?selected.i:-1,log:log.join('\n')});
let wait;$('q').addEventListener('input',()=>{clearTimeout(wait);wait=setTimeout(refresh,200)});
for(const id of ['folder','exe','songs','reload'])$(id).onclick=()=>safely(id);
for(const id of ['min','max','close','backups'])$(id).onclick=()=>send(id);
$('importLazer').onclick=()=>send('importlazer');
const bar=document.querySelector('header'),grab=e=>e.button===0&&!e.target.closest('button,input');
bar.addEventListener('mousedown',e=>{if(grab(e))send(e.detail===2?'max':'drag')});
$('top').addEventListener('mousedown',e=>{if(e.button===0)send('sizetop')});
$('open').onclick=()=>send('openfile');
$('update').onclick=()=>send('update');$('source').onclick=()=>send('source');
$('mybackup').onclick=()=>send('mybackup');$('restore').onclick=()=>send('restore');
$('play').onclick=()=>{if(selected&&(playing!==selected.i||!audio.src))play(selected);else if(audio.src)audio.paused?audio.play():audio.pause()};
function playLabel(){$('play').textContent=audio.src&&!audio.paused&&(!selected||selected.i===playing)?'⏸ Pause song':'▶ Play song'}
$('prev').onclick=()=>step(-1);$('next').onclick=()=>step(1);
audio.onplay=()=>{playLabel();sendRpc()};audio.onpause=()=>{playLabel();sendRpc()};audio.onloadedmetadata=sendRpc;audio.onseeked=sendRpc;
audio.onended=()=>{if(autoplay)step(1)};
function autoLabel(){$('auto').classList.toggle('on',autoplay)}
$('auto').onclick=()=>{
  autoplay=!autoplay;
  localStorage.setItem('autoplay',autoplay?'on':'off');
  autoLabel();
  if(autoplay){
    if(audio.src&&audio.paused&&(!selected||(rows[playing]&&key(rows[playing])===key(selected)))) audio.play();
    else if(!audio.src||audio.paused){
      const m=selected||(groups.length?groups[Math.floor(Math.random()*groups.length)].list[0]:null);
      if(m){if(!selected)select(m,true);play(m);}
    }
  }
};
autoLabel();
audio.onerror=()=>{if(audio.src&&blob)note('Audio error '+(audio.error&&audio.error.code))};
audio.ontimeupdate=()=>{$('cur').textContent=time(audio.currentTime);$('dur').textContent=time(audio.duration||0);$('seek').value=audio.duration?audio.currentTime/audio.duration*1000:0};
$('seek').oninput=e=>{if(audio.duration)audio.currentTime=e.target.value/1000*audio.duration};
$('vol').oninput=e=>audio.volume=e.target.value/100;
details();send('ready');