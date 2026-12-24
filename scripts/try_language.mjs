// What people see in Chrome in every language: the page in place of a blocked advert server, the one for a blocked 18+ site,
// and the note about a stopped tab, in one hidden Chrome. node try_language.mjs <folder for pictures> [language ...]
import {spawn} from 'child_process'; import {mkdtempSync,rmSync,readFileSync,readdirSync,existsSync,writeFileSync,renameSync} from 'fs'; import {tmpdir} from 'os'; import {join,dirname} from 'path'; import {fileURLToPath} from 'url';
const [out,...some]=process.argv.slice(2), root=join(dirname(fileURLToPath(import.meta.url)),'..'), sleep=ms=>new Promise(a=>setTimeout(a,ms));
const folder=join(root,'src/AdBlocker.Core/Words'), codes=some.length?some:readdirSync(folder).filter(f=>f.endsWith('.txt')).map(f=>f.slice(0,-4));
const work=mkdtempSync(join(tmpdir(),'ghost-lang-'));
const app=spawn(join(root,'dist/AdBlocker.Pages.exe'),['--try',work,join(root,'lists/stevenblack/hosts'),'300'],{windowsHide:true,env:{...process.env,GHOST_ADULT:join(root,'lists/adult/sites.bin')}});
const over=new Promise(a=>app.on('exit',a)); while(!existsSync(join(work,'ready.txt'))) await sleep(100); await sleep(100);
const [port,pin]=readFileSync(join(work,'ready.txt'),'utf8').split('\n');
const chrome=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',['--headless=new','--disable-gpu','--no-first-run','--remote-debugging-port=0',`--user-data-dir=${join(work,'chrome')}`,'--window-size=900,600',`--proxy-pac-url=http://127.0.0.1:${port}/ad-blocker-ghost.pac`,`--ignore-certificate-errors-spki-list=${pin.trim()}`,'about:blank'],{windowsHide:true});
const url=await new Promise(a=>{let t='';chrome.stderr.on('data',x=>{t+=x;const m=/ws:\/\/\S+/.exec(t);if(m)a(m[0])})});
const ws=new WebSocket(url); await new Promise(a=>ws.onopen=a); let id=0; const wait=new Map(); ws.onmessage=e=>{const m=JSON.parse(e.data);wait.get(m.id)?.(m.result??m);wait.delete(m.id)};
const cdp=(method,params={},sessionId)=>new Promise(a=>{const i=++id;wait.set(i,a);ws.send(JSON.stringify({id:i,method,params,sessionId}))});
const {targetId}=await cdp('Target.createTarget',{url:'about:blank'}); const {sessionId}=await cdp('Target.attachToTarget',{targetId,flatten:true});
const ask=async e=>(await cdp('Runtime.evaluate',{expression:e,returnByValue:true,userGesture:true},sessionId)).result?.value;
const go=async u=>{await ask('window.old=1');await cdp('Page.navigate',{url:u},sessionId);for(let i=0;i<100;i++){await sleep(50);if(await ask('!window.old&&document.readyState==="complete"'))return}};
const picture=async n=>writeFileSync(join(out,`${n}.png`),Buffer.from((await cdp('Page.captureScreenshot',{format:'png'},sessionId)).data,'base64'));
let bad=0, fine=0;
for(const code of codes){
  const words=Object.fromEntries(readFileSync(join(folder,`${code}.txt`),'utf8').split(/\r?\n/).filter(Boolean).map(l=>{const at=l.indexOf(' = ');return [l.slice(0,at),l.slice(at+3)]}));
  const say=k=>words[k].replace(/\{([a-z_]+)\}/g,(_,n)=>n==='app'?'Ad Blocker & Porn Blocker':words[n]).replace(/\s+/g,' ');
  const side=['ar','fa','he','ps','sd','ur'].includes(code)?'rtl':'ltr', wrong=[];
  const change=join(work,'language.txt'); writeFileSync(change+'.new',code); renameSync(change+'.new',change); while(existsSync(change)) await sleep(20);
  for(const [host,why,back] of [['ad.doubleclick.net','bp_advert','bp_back'],['pornhub.com','bp_adult','bp_back_adult']]){
    await go(`https://${host}/`); const text=(await ask('document.body.innerText')??'').replace(/\s+/g,' ');
    for(const k of ['bp_title',why,'bp_mistake',back]) if(!text.includes(say(k))) wrong.push(`${host}: ${k}`);
    if(!text.includes(host)||/[{}]/.test(text)) wrong.push(`${host}: places`);
    if(await ask('document.documentElement.dir')!==side) wrong.push(`${host}: direction`);
    if(await ask('document.title')!==say('bp_title')) wrong.push(`${host}: title`);
    if(await ask('document.documentElement.scrollWidth>innerWidth')) wrong.push(`${host}: wider than the window`);
    await picture(`${code}-${why}`);
  }
  await go('https://example.com/?'+code); // a new address, or Chrome shows the page of the language before from its cache
  const script=await ask("[...document.scripts].map(s=>s.textContent).join('')")??'';
  const open=/open\.textContent = (".*?");/.exec(script)?.[1];
  if(!open||JSON.parse(open)!==say('popup_open')||!/^[\x00-\x7F]*$/.test(script)||script.includes("'NOTE'")||!script.includes(`card.dir = '${side}'`)) wrong.push('note about a stopped tab');
  if(some.length){await ask("window.open('https://advert.example.net/x');0"); await sleep(400); await picture(`${code}-note`)}
  if(wrong.length){bad++;console.log(`FAIL ${code}: ${wrong.join(', ')}`)} else fine++;
}
console.log(`${fine} of ${codes.length} languages fine. ${bad?bad+' FAILED':'ALL OK'}`);
await cdp('Browser.close'); writeFileSync(join(work,'stop.txt'),''); await over; await sleep(500);
try{rmSync(work,{recursive:true,force:true})}catch{} process.exit(bad);
