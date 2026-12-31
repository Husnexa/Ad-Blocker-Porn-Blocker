// Windows that a pretended site opens on its own address and that then send on to a blocked site, through the real program,
// in a hidden Chrome with a profile of its own. node try_windows.mjs [AdBlocker.Pages.exe]
import {spawn} from 'child_process'; import {mkdtempSync,rmSync,readFileSync,existsSync,writeFileSync,mkdirSync} from 'fs'; import {tmpdir} from 'os'; import {join,dirname} from 'path'; import {fileURLToPath} from 'url';
const root=join(dirname(fileURLToPath(import.meta.url)),'..'), sleep=ms=>new Promise(a=>setTimeout(a,ms));
const work=mkdtempSync(join(tmpdir(),'ghost-win-')), sites=join(work,'sites'); mkdirSync(sites);
const AD='https://ad.doubleclick.net/x', size="'width=900,height=600'";
// [name, what a click does, windows left open, tabs the page says were stopped]
const cases=[
 ['window that sends on to an advert',`window.open('/go.html','',${size})`,0,1],
 ['tab that sends on to an advert',`window.open('/go.html')`,0,1],
 ['window to an advert at once',`window.open('${AD}','',${size})`,0,1],
 ['GOOD link the person clicked still shows the blocked page',`const a=document.createElement('a');a.href='/go.html';a.target='_blank';document.body.append(a);a.click()`,1,0],
 ['GOOD own page in a window',`window.open('/film.html','',${size})`,1,0],
 ['GOOD window that sends on to a site that is not blocked',`window.open('/other.html','',${size})`,1,0],
];
const put=(name,html)=>writeFileSync(join(sites,name),'<!DOCTYPE html><html><head><title>t</title></head><body>'+html+'</body></html>');
cases.forEach(([,js],i)=>put(`movies.test_case${i}.html`,`<button style="position:absolute;left:100px;top:100px;width:200px;height:60px" onclick="${js}">Play</button>`));
put('movies.test_go.html',`<script>location.replace('${AD}')</script>`); put('movies.test_other.html',`<script>location.replace('https://other.test/film.html')</script>`);
put('movies.test_film.html','film'); put('other.test_film.html','other');
const app=spawn(process.argv[2]??join(root,'dist/AdBlocker.Pages.exe'),['--try',work,join(root,'lists/stevenblack/hosts'),'50'],{windowsHide:true,env:{...process.env,GHOST_SITES:sites}});
const over=new Promise(a=>app.on('exit',a));
while(!existsSync(join(work,'ready.txt'))) await sleep(100); await sleep(100);
const [port,pin]=readFileSync(join(work,'ready.txt'),'utf8').split('\n');
const chrome=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',['--headless=new','--disable-gpu','--no-first-run','--remote-debugging-port=0',`--user-data-dir=${join(work,'chrome')}`,`--proxy-pac-url=http://127.0.0.1:${port}/ad-blocker-ghost.pac`,`--ignore-certificate-errors-spki-list=${pin.trim()}`,'about:blank'],{windowsHide:true});
const url=await new Promise(a=>{let t='';chrome.stderr.on('data',x=>{t+=x;const m=/ws:\/\/\S+/.exec(t);if(m)a(m[0])})});
const ws=new WebSocket(url); await new Promise(a=>ws.onopen=a); let id=0; const wait=new Map(); ws.onmessage=e=>{const m=JSON.parse(e.data);wait.get(m.id)?.(m.result??m);wait.delete(m.id)};
const cdp=(method,params={},sessionId)=>new Promise(a=>{const i=++id;wait.set(i,a);ws.send(JSON.stringify({id:i,method,params,sessionId}))});
let bad=0;
await Promise.all(cases.map(async([name,,want,said],i)=>{
  const {browserContextId}=await cdp('Target.createBrowserContext');
  const {targetId}=await cdp('Target.createTarget',{url:`https://movies.test/case${i}.html`,browserContextId});
  const {sessionId}=await cdp('Target.attachToTarget',{targetId,flatten:true});
  // The note is in a closed component, so its box is counted.
  const look=expression=>cdp('Runtime.evaluate',{expression,returnByValue:true},sessionId).then(r=>r.result?.value);
  for(let i=0;i<100&&!await look(`document.readyState==='complete'&&!!document.querySelector('button')`);i++) await sleep(100);
  await sleep(300);
  for(const type of ['mousePressed','mouseReleased']) await cdp('Input.dispatchMouseEvent',{type,x:200,y:130,button:'left',clickCount:1},sessionId);
  // A slow PC needs longer, so it waits for the end of the way, not for a time. What has to stay open is looked at a second later again.
  let notes,more,ok;
  const see=async()=>{
    notes=await look(`[...document.documentElement.children].filter(e=>e.localName==='div').length`);
    more=(await cdp('Target.getTargets')).targetInfos.filter(t=>t.type==='page'&&t.browserContextId===browserContextId&&t.targetId!==targetId);
    ok=more.length===want&&notes===said&&more.every(t=>/^https:.*\/(film\.html|x)$/.test(t.url));
  };
  const start=Date.now(); await sleep(500);
  for(await see();!ok&&Date.now()-start<15000;await see()) await sleep(200);
  if(ok&&want){await sleep(1000);await see()}
  if(!ok)bad++;
  console.log(`${ok?'ok  ':'FAIL'} ${name}: ${more.length} left open, ${notes} note, ${Date.now()-start} ms ${more.map(t=>t.title+' '+t.url).join()}`);
}));
await cdp('Browser.close'); writeFileSync(join(work,'stop.txt'),''); await over; await sleep(500); try{rmSync(work,{recursive:true,force:true,maxRetries:5,retryDelay:200})}catch{}
console.log(bad?`${bad} FAILED`:'ALL OK'); process.exit(bad?1:0);
