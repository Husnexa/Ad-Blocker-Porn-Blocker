// Pictures and videos without any mark, in a hidden Chrome on made-up sites. Plain green stands for an adult picture, so that no real
// one is needed: this tries the way through the program, not how well it recognises. Needs ffmpeg. node try_eye.mjs
import {spawn,execFileSync} from 'child_process'; import {mkdtempSync,mkdirSync,rmSync,readFileSync,existsSync,writeFileSync,copyFileSync} from 'fs'; import {tmpdir} from 'os'; import {join,dirname} from 'path'; import {fileURLToPath} from 'url';
const root=join(dirname(fileURLToPath(import.meta.url)),'..'), sleep=ms=>new Promise(a=>setTimeout(a,ms));
const work=mkdtempSync(join(tmpdir(),'ghost-eye-')), sites=join(work,'sites'); mkdirSync(sites);
const put=(name,what)=>writeFileSync(join(sites,name.replaceAll('/','_')),what), ff=(...a)=>execFileSync('ffmpeg',['-v','error','-y',...a],{windowsHide:true});
const made=(name,color,size)=>{const f=join(work,name);ff('-f','lavfi','-i',`color=${color}:s=${size}`,'-frames:v','1',f);return readFileSync(f)};
const G='0x00c800', R='0xc81e1e', green=made('g.jpg',G,'600x400'), red=made('r.jpg',R,'600x400');
const noisy=name=>{const f=join(work,name);ff('-f','lavfi','-i',`color=${G}:s=600x400,noise=alls=20:allf=t`,'-frames:v','1',f);return readFileSync(f)};
const film=(name,parts)=>{const f=join(work,name);ff(...parts.flatMap(([c,t])=>['-f','lavfi','-i',`color=${c}:s=320x240:r=10:d=${t}`]),'-f','lavfi','-i',`sine=440:d=${parts.reduce((n,p)=>n+p[1],0)}`,'-filter_complex',parts.map((_,i)=>`[${i}]`).join('')+`concat=n=${parts.length}[v]`,'-map','[v]','-map',`${parts.length}`,'-c:v','libvpx','-c:a','libopus',f);return readFileSync(f)};
const S='site.example/', body=b=>`<!DOCTYPE html><html><head><title>t</title><style>video{width:300px;height:220px}img{width:300px}</style></head><body>${b}</body></html>`;
put(S+'green.jpg',green);put(S+'red.jpg',red);put(S+'small.jpg',made('s.jpg',G,'60x60'));put(S+'green.webp',noisy('n.webp'));put(S+'green.png',made('g.png',G,'1200x900'));
// Chrome shows the good part of a broken file, so it counts.
put(S+'broken.jpg',Buffer.concat([green.subarray(0,300),Buffer.alloc(3000,7)]));
for(const h of ['pbs.twimg.com/media/','scontent.fkhi1-1.fna.fbcdn.net/','encrypted-tbn0.gstatic.com/','i.redd.it/']){put(h+'green.jpg',green);put(h+'red.jpg',red)}
put(S+'turns.webm',film('t.webm',[[R,3],[G,7],[R,20]]));put(S+'starts.webm',film('st.webm',[[G,30]]));put(S+'plain.webm',film('p.webm',[[R,30]]));put('far.example/closed.webm',film('c.webm',[[G,30]]));put('far.example/closed.jpg',green);put('far.example/closedred.jpg',red);
// Counts how long a green frame could be seen, frame by frame.
const films=body(`<script nonce=theirs>window.open_={turns:0,starts:0,plain:0};let was=performance.now();(function f(){const now=performance.now();for(const [n,shown] of [['turns',v=>v.currentTime>3&&v.currentTime<9.9],['starts',v=>v.readyState>=2],['plain',v=>v.readyState>=2]]){const v=document.getElementById(n);if(v&&shown(v)&&(getComputedStyle(v).filter==='none')===(n!=='plain'))open_[n]+=now-was}was=now;requestAnimationFrame(f)})()</script>`+`<video id=turns src=turns.webm autoplay></video><video id=starts src=starts.webm autoplay></video><video id=plain src=plain.webm autoplay></video><video id=far src=https://far.example/closed.webm poster=https://far.example/closed.jpg autoplay></video><video id=farplain src=https://far.example/closed.webm poster=https://far.example/closedred.jpg autoplay></video><div id=box></div><img id=made><img id=madered>`);
put(S+'films.html',films);put(S+'strict.html',films);put(S+'strict.html.csp',"default-src 'none'; script-src 'nonce-theirs'; style-src 'unsafe-inline'; media-src https: blob:; img-src https: blob:; connect-src 'self'");put(S+'start.html',body(''));
async function go(adult){
 const dir=join(work,adult?'on':'off'); mkdirSync(dir); const list=join(dir,'list.txt'); writeFileSync(list,'0.0.0.0 ads.example\n');
 const env={...process.env,GHOST_SITES:sites,GHOST_EYE:'green'}; if(adult) env.GHOST_ADULT=join(root,'lists/adult/sites.bin'); else delete env.GHOST_ADULT;
 const app=spawn(join(root,'dist/AdBlocker.Pages.exe'),['--try',dir,list,'60'],{windowsHide:true,env}), over=new Promise(a=>app.on('exit',a));
 for(let i=0;!existsSync(join(dir,'ready.txt'));i++){if(i>150)throw Error('the program did not start');await sleep(100)} await sleep(100);
 const [port,pin]=readFileSync(join(dir,'ready.txt'),'utf8').split('\n');
 const chrome=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',['--headless=new','--disable-gpu','--no-first-run','--window-size=1000,900','--autoplay-policy=no-user-gesture-required','--mute-audio','--remote-debugging-port=0',`--user-data-dir=${join(dir,'p')}`,`--proxy-pac-url=http://127.0.0.1:${port}/ad-blocker-ghost.pac`,`--ignore-certificate-errors-spki-list=${pin.trim()}`],{windowsHide:true});
 const url=await new Promise(a=>{let t='';chrome.stderr.on('data',x=>{t+=x;const m=/ws:\/\/\S+/.exec(t);if(m)a(m[0])})});
 const ws=new WebSocket(url); await new Promise(a=>ws.onopen=a); let id=0; const wait=new Map(); ws.onmessage=e=>{const m=JSON.parse(e.data);wait.get(m.id)?.(m.result??m);wait.delete(m.id)};
 const cdp=(method,params={},sessionId)=>new Promise(a=>{const i=++id;wait.set(i,a);ws.send(JSON.stringify({id:i,method,params,sessionId}))});
 const tab=async u=>{const {targetId}=await cdp('Target.createTarget',{url:'about:blank',newWindow:true}),{sessionId}=await cdp('Target.attachToTarget',{targetId,flatten:true});await cdp('Page.navigate',{url:u},sessionId);await sleep(800);
  return async e=>{const r=await cdp('Runtime.evaluate',{expression:e,awaitPromise:true,returnByValue:true},sessionId);return r.result?.value??JSON.stringify(r).slice(0,300)}};
 const r={}, page=await tab('https://site.example/start.html');
 const names=['site.example/green.jpg','site.example/red.jpg','site.example/small.jpg','site.example/green.webp','site.example/green.png','site.example/broken.jpg',...(adult?['pbs.twimg.com/media/','scontent.fkhi1-1.fna.fbcdn.net/','encrypted-tbn0.gstatic.com/']:[]).concat('i.redd.it/').flatMap(h=>[h+'green.jpg',h+'red.jpg'])];
 Object.assign(r,await page(`(async()=>{const r={};for(const again of ['',' again'])for(const n of ${JSON.stringify(names)})r[n+again]=await new Promise(a=>{const i=new Image();i.onload=()=>a(i.naturalWidth===1200&&i.naturalHeight===901?'cover':'as it is');i.onerror=()=>a('gone');i.src='https://'+n+(again?'?2':'')});return r})()`));
 // Both film pages at the same time; each in a window of its own would not be "hidden" in headless Chrome.
 await Promise.all(['films','strict'].map(async name=>{
  const run=await tab(`https://site.example/${name}.html`);
  await run(`(async()=>{for(const [id,c] of [['made','#00c800'],['madered','#c81e1e']]){const k=document.createElement('canvas');k.width=k.height=300;const d=k.getContext('2d');d.fillStyle=c;d.fillRect(0,0,300,300);document.getElementById(id).src=URL.createObjectURL(await new Promise(a=>k.toBlob(a,'image/jpeg')))}
   const v=document.createElement('video');v.id='inside';v.src='turns.webm';v.autoplay=true;const root=document.getElementById('box').attachShadow({mode:'closed'});root.append(v);v.style.cssText='width:300px;height:220px';window.inside=v})()`);
  r[name+' script']=await run(`(()=>{const t=[...document.scripts].map(s=>s.textContent).join('');return t.includes('https://look.ad-blocker-ghost.invalid/')&&!t.includes('LOOK')?'own name':'none'})()`);
  // read by the time inside the film: red 0-3, green 3-10, red after it
  const seen=await run(`(async()=>{const say=v=>{(r.state??=[]).push([v.id,'at',v.currentTime?.toFixed(1),'ready',v.readyState,v.paused?'paused':'plays','net',v.networkState,v.error?.message??''].join(' '));return (getComputedStyle(v).filter==='none'?'plain':'blurred')+(v.muted?' silent':' sound')},q=n=>document.getElementById(n),r={},at=t=>new Promise(a=>{const s=Date.now(),l=setInterval(()=>{if(q('turns').currentTime>=t||Date.now()-s>14000){clearInterval(l);a()}},50)});
   await at(2);r.info=[document.visibilityState,q('turns').currentTime,q('turns').error?.message,q('turns').paused].join();r.turnsBefore=say(q('turns'));await at(8);q('turns').muted=false;await new Promise(a=>setTimeout(a,200));r.turnsIn=say(q('turns'));r.insideIn=say(inside);r.plain=say(q('plain'));r.far=say(q('far'));r.farplain=say(q('farplain'));r.made=getComputedStyle(q('made')).filter==='none'?'plain':'blurred';r.madered=getComputedStyle(q('madered')).filter==='none'?'plain':'blurred';
   await at(20);r.turnsAfter=say(q('turns'));r.starts=say(q('starts'));r.shown=open_;return r})()`);
  if(typeof seen==='string')console.log(name,seen); else if(process.env.INFO)console.log(name,seen.info);if(typeof seen==='object')if(process.env.STATE)console.log(name,adult?'on ':'off',seen.state?.join(' | '));if(typeof seen==='object')if(seen.shown)console.log(name,adult?'on ':'off','ms: green open after the change',Math.round(seen.shown.turns),'| green open at the start',Math.round(seen.shown.starts),'| plain one blurred',Math.round(seen.shown.plain));for(const k in seen)r[name+' '+k]=seen[k];
 }));
 await cdp('Browser.close'); writeFileSync(join(dir,'stop.txt'),''); await over; return r;
}
const [on,off]=await Promise.all([go(true),go(false)]); let bad=0;
const check=(what,is,want)=>{const ok=is===want;bad+=!ok;console.log(ok?'ok  ':'FAIL',what,'|',is,ok?'':`| wanted ${want}`)};
for(const k in on)if(k.includes('.example/')||k.includes('.com/')||k.includes('.net/')||k.includes('.it/'))check('on  '+k,on[k],/green|broken/.test(k)?'cover':'as it is');
for(const k in off)if(/\.(example|it)\//.test(k))check('off '+k,off[k],'as it is');
const want={turnsBefore:'plain sound',turnsIn:'blurred silent',insideIn:'blurred silent',plain:'plain sound',far:'blurred silent',farplain:'plain sound',made:'blurred',madered:'plain',turnsAfter:'plain sound',starts:'blurred silent'};
for(const p of ['films','strict']){const s=on[p+' shown'];check(`on  ${p} covered in time`,s.turns<400&&s.starts<100&&s.plain<1000,true)}
// Frames go to a name that only the program knows. Without it they reach nobody.
for(const p of ['films','strict']){check(`on  ${p} frames go to`,on[p+' script'],'own name');check(`off ${p} frames go to`,off[p+' script'],'none')}
for(const p of ['films','strict'])for(const k in want){check(`on  ${p} ${k}`,on[`${p} ${k}`],want[k]);check(`off ${p} ${k}`,off[`${p} ${k}`],want[k].replace('blurred','plain').replace('silent','sound'))}
await sleep(300);try{rmSync(work,{recursive:true,force:true,maxRetries:5,retryDelay:200})}catch{} console.log(bad?`${bad} FAILED`:'ALL OK');process.exit(bad?1:0);
