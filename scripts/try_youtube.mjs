// YouTube's note about ad blockers, on a made-up page in a hidden Chrome. The real YouTube is never asked. Needs ffmpeg. node try_youtube.mjs
import {spawn,execFileSync} from 'child_process'; import {mkdtempSync,mkdirSync,rmSync,readFileSync,existsSync,writeFileSync} from 'fs'; import {tmpdir} from 'os'; import {join,dirname} from 'path'; import {fileURLToPath} from 'url';
const root=join(dirname(fileURLToPath(import.meta.url)),'..'), sleep=ms=>new Promise(a=>setTimeout(a,ms));
const work=mkdtempSync(join(tmpdir(),'ghost-yt-')), sites=join(work,'sites'); mkdirSync(sites);
const put=(n,w)=>writeFileSync(join(sites,('www.youtube.com/'+n).replaceAll('/','_')),w);
execFileSync('ffmpeg',['-v','error','-y','-f','lavfi','-i','color=blue:s=320x240:r=10:d=30',join(sites,'www.youtube.com_v.webm')],{windowsHide:true});
const page=inside=>`<!DOCTYPE html><html><head><title>t</title></head><body><div id=movie_player><video class=html5-main-video src=/v.webm muted autoplay></video></div><script nonce=theirs>
 const v=document.querySelector('video');window.allowed=0;
 function note(){const n=document.createElement('ytd-enforcement-message-view-model');n.innerHTML='<button id=allow>Allow YouTube Ads</button>';n.firstChild.onclick=()=>allowed++;v.pause();
  if(${inside}){document.getElementById('movie_player').append(n);return}
  const d=document.createElement('tp-yt-paper-dialog'),b=document.createElement('tp-yt-iron-overlay-backdrop');d.opened=true;d.close=()=>{d.opened=false;d.style.display='none'};d.append(n);document.body.append(b,d);
  window.seen=getComputedStyle(d).display!=='none'}
</script></body></html>`;
for(const [n,i] of [['note.html',false],['wall.html',true]]){put(n,page(i));put(n+'.csp',"script-src 'nonce-theirs'; object-src 'none'")}
async function go(on){
 const dir=join(work,on?'on':'off'); mkdirSync(dir); const list=join(dir,'list.txt'); writeFileSync(list,'0.0.0.0 ads.example\n');
 const app=spawn(join(root,'dist/AdBlocker.Pages.exe'),['--try',dir,list,'50',...(on?[]:['--no-youtube'])],{windowsHide:true,env:{...process.env,GHOST_SITES:sites}}), over=new Promise(a=>app.on('exit',a));
 for(let i=0;!existsSync(join(dir,'ready.txt'));i++){if(i>150)throw Error('the program did not start');await sleep(100)} await sleep(100);
 const [port,pin]=readFileSync(join(dir,'ready.txt'),'utf8').split('\n');
 const chrome=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',['--headless=new','--disable-gpu','--no-first-run','--autoplay-policy=no-user-gesture-required','--remote-debugging-port=0',`--user-data-dir=${join(dir,'chrome')}`,`--proxy-pac-url=http://127.0.0.1:${port}/ad-blocker-ghost.pac`,`--ignore-certificate-errors-spki-list=${pin.trim()}`,'about:blank'],{windowsHide:true});
 const url=await new Promise(a=>{let t='';chrome.stderr.on('data',x=>{t+=x;const m=/ws:\/\/\S+/.exec(t);if(m)a(m[0])})});
 const ws=new WebSocket(url); await new Promise(a=>ws.onopen=a); let id=0; const wait=new Map(); ws.onmessage=e=>{const m=JSON.parse(e.data);wait.get(m.id)?.(m.result??m);wait.delete(m.id)};
 const cdp=(method,params={},sessionId)=>new Promise(a=>{const i=++id;wait.set(i,a);ws.send(JSON.stringify({id:i,method,params,sessionId}))});
 const r={};
 for(const name of ['note','wall']){
  const {targetId}=await cdp('Target.createTarget',{url:'about:blank',newWindow:true}),{sessionId}=await cdp('Target.attachToTarget',{targetId,flatten:true});
  await cdp('Page.navigate',{url:`https://www.youtube.com/${name}.html`},sessionId);
  const run=async e=>(await cdp('Runtime.evaluate',{expression:e,awaitPromise:true,returnByValue:true},sessionId)).result?.value;
  for(let i=0;i<60&&!(await run('document.querySelector("video")?.currentTime>0.5'));i++)await sleep(100);
  r[name]=await run(`(async()=>{const w=ms=>new Promise(a=>setTimeout(a,ms)),v=document.querySelector('video'),s=[],shown=()=>[...document.querySelectorAll('ytd-enforcement-message-view-model')].some(n=>n.getClientRects().length),say=t=>s.push(t+': '+(v.paused?'stopped':'plays')+', note '+(shown()?'shown':'gone')+', shade '+document.querySelectorAll('tp-yt-iron-overlay-backdrop').length);
   await w(800);say('before');note();await w(1200);say('after');if('${name}'==='note'){v.pause();await w(2600);say('own pause');v.play();note();await w(1200);say('again')}return s.concat('allowed '+allowed+', seen '+!!window.seen)})()`);
 }
 await cdp('Browser.close'); writeFileSync(join(dir,'stop.txt'),''); await over; return r;
}
const [on,off]=await Promise.all([go(true),go(false)]); let bad=0;
const check=(w,is,want)=>{const ok=JSON.stringify(is)===JSON.stringify(want);bad+=!ok;console.log(ok?'ok  ':'FAIL',w,JSON.stringify(is),ok?'':'| wanted '+JSON.stringify(want))};
check('on  note',on.note,['before: plays, note gone, shade 0','after: plays, note gone, shade 0','own pause: stopped, note gone, shade 0','again: plays, note gone, shade 0','allowed 0, seen false']);
check('on  wall',on.wall,['before: plays, note gone, shade 0','after: stopped, note shown, shade 0','allowed 0, seen false']);
check('off note',off.note.slice(0,2),['before: plays, note gone, shade 0','after: stopped, note shown, shade 1']); // switched off: YouTube as it is
await sleep(300);try{rmSync(work,{recursive:true,force:true,maxRetries:5,retryDelay:200})}catch{} console.log(bad?`${bad} FAILED`:'ALL OK');process.exit(bad?1:0);
