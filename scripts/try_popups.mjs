// The tricks of movie sites on a pretended site, in a hidden Chrome with a profile of its own: without and with popups.js.
// node try_popups.mjs [picture.png]
import http from 'http'; import {readFileSync,writeFileSync,mkdtempSync,rmSync} from 'fs'; import {spawn} from 'child_process'; import {tmpdir} from 'os'; import {join,dirname} from 'path'; import {fileURLToPath} from 'url';
const guard=readFileSync(join(dirname(fileURLToPath(import.meta.url)),'../src/AdBlocker.Pages/popups.js'),'utf8');
const box='position:absolute;left:100px;top:100px;width:200px;height:60px;';
const below=`<button style="${box}" onclick="window.done=1">Play</button>`, over='position:fixed;inset:0;z-index:9999;background:#fff;', fake='<h2>One more step</h2><p>Please go to CAPTCHA to access the site</p><label>Verify you are human</label>';
const AD='http://advert.test:PORT/ad';
// [name, html, tabs a person should get with the guard]
const cases=[
 ['tab on every click',`<button style="${box}">Play</button><script>document.addEventListener('click',()=>window.open('${AD}'))</script>`,0],
 ['three tabs at once',`<button style="${box}">Play</button><script>document.addEventListener('mousedown',()=>window.open('${AD}'));document.addEventListener('mouseup',()=>window.open('${AD}2'));document.addEventListener('click',()=>window.open('${AD}3'))</script>`,0],
 ['empty tab, address later',`<button style="${box}">Play</button><script>document.addEventListener('click',()=>{const w=window.open('about:blank');w.location.href='${AD}'})</script>`,0],
 ['empty tab, location set',`<button style="${box}">Play</button><script>document.addEventListener('click',()=>{const w=window.open('');w.location='${AD}'})</script>`,0],
 ['link made by the page',`<button style="${box}">Play</button><script>document.addEventListener('click',e=>{if(!e.isTrusted)return;const a=document.createElement('a');a.href='${AD}';a.target='_blank';a.click()})</script>`,0],
 ['link by a made event',`<button style="${box}">Play</button><script>document.addEventListener('click',e=>{if(!e.isTrusted)return;const a=document.createElement('a');a.href='${AD}';a.target='_blank';document.body.append(a);a.dispatchEvent(new MouseEvent('click',{bubbles:true}))})</script>`,0],
 ['invisible link over the page',`<button style="${box}">Play</button><a href="${AD}" target="_blank" style="position:fixed;inset:0;z-index:9999"></a>`,0],
 ['link changed under the finger',`<a id=a href="/film" target="_blank" style="${box}">Film</a><script>a.addEventListener('mousedown',()=>a.href='${AD}')</script>`,1],
 ['open from an empty frame',`<button style="${box}">Play</button><iframe id=f></iframe><script>document.addEventListener('click',()=>f.contentWindow.open('${AD}'))</script>`,0],
 ['form sent to a new tab',`<button style="${box}">Play</button><script>document.addEventListener('click',()=>{const f=document.createElement('form');f.action='${AD}';f.target='_blank';document.body.append(f);f.submit()})</script>`,0],
 ['empty tab, advert written into it',`<button style="${box}">Play</button><script>document.addEventListener('click',()=>{const w=window.open('about:blank');w.document.write('<script>location.href="${AD}"<\\/script>');w.document.close()})</script>`,0],
 ['empty tab, refresh written into it',`<button style="${box}">Play</button><script>document.addEventListener('click',()=>{const w=window.open('');w.document.write('<meta http-equiv="refresh" content="0;url=${AD}">')})</script>`,0],
 ['empty tab, address through its document',`<button style="${box}">Play</button><script>document.addEventListener('click',()=>{const w=window.open('');w.document.location.href='${AD}'})</script>`,0],
 ['empty tab, only touched',`<button style="${box}">Play</button><script>document.addEventListener('click',()=>{const w=window.open('');w.document.title='x';setTimeout(()=>{w.location='${AD}'},200)})</script>`,0],
 ['invisible sheet, button below',`<button style="${box}" onclick="window.done=1">Unlock</button><div id=s style="position:absolute;inset:0;z-index:2147483647"></div><script>s.addEventListener('click',()=>window.open('${AD}'))</script>`,0,1],
 ['invisible sheet that comes back',`<button style="${box}" onclick="window.done=1">Unlock</button><script>const put=()=>{const s=document.createElement('div');s.style='position:fixed;inset:0;z-index:99999';s.onmousedown=()=>{window.open('${AD}');};s.onclick=()=>{s.remove();put()};document.body.append(s)};put()</script>`,0,1],
 // adverts dressed up as a check for robots: once gone, the click reaches the button below
 ['FAKE check over the page',`${below}<script>setTimeout(()=>{const d=document.createElement('div');d.style='${over}';d.innerHTML='${fake}';d.onclick=()=>window.open('${AD}');document.body.append(d)},200)</script>`,0,1],
 ['FAKE check in a closed component',`${below}<script>setTimeout(()=>{const h=document.createElement('div');document.body.append(h);const r=h.attachShadow({mode:'closed'});r.innerHTML='<style>${'.a{color:red}'.repeat(80)}</style><div style="${over}">${fake}</div>';r.lastChild.onclick=()=>window.open('${AD}')},200)</script>`,0,1],
 ['FAKE check in an empty frame',`${below}<script>setTimeout(()=>{const f=document.createElement('iframe');f.style='${over}width:900px;height:600px;border:0';document.body.append(f);f.contentDocument.body.innerHTML='${fake}';f.contentDocument.onclick=()=>window.open('${AD}')},200)</script>`,0,1],
 ['FAKE check in a written frame',`${below}<script>setTimeout(()=>{const f=document.createElement('iframe');f.style='${over}width:900px;height:600px;border:0';f.srcdoc='<body>${fake}';f.onload=()=>{f.contentDocument.onclick=()=>window.open('${AD}')};document.body.append(f)},200)</script>`,0,1],
 ['FAKE check, words come later, in Spanish',`${below}<script>setTimeout(()=>{const d=document.createElement('div');d.style='${over}';d.onclick=()=>window.open('${AD}');const p=document.createElement('p');d.append(p);document.body.append(d);setTimeout(()=>p.textContent='No soy un robot',200)},100)</script>`,0,1],
 // must keep working
 ['GOOD real check of a known service',`${below}<div style="${over}" onclick="window.open('/film')">${fake}<div class="g-recaptcha" data-sitekey="x"></div></div>`,1,0],
 ['GOOD sign-in box that names the check',`${below}<div style="${over}" onclick="window.open('/film')"><input type=email>Confirm you are not a robot</div>`,1,0],
 ['GOOD box with other words',`${below}<div style="${over}" onclick="window.open('/film')"><h2>Sale on robot vacuums</h2>Verify your email. Protected by reCAPTCHA</div>`,1,0],
 ['GOOD article about it in the page',`<div style="position:relative;z-index:50" onclick="window.open('/film')"><p style="height:300px">How a CAPTCHA works: verify you are human</p></div>`,1],
 ['GOOD sheet behind a menu',`<button style="${box}" onclick="window.done=1">Below</button><div id=s style="position:fixed;inset:0;z-index:1000" onclick="this.remove();window.open('/film')"></div>`,1,0],
 ['GOOD real link to another site',`<a href="http://other.test:PORT/x" target="_blank" style="${box}">Other site</a>`,1],
 ['GOOD own page in a new tab',`<button style="${box}" onclick="window.open('/film')">Film</button>`,1],
 ['GOOD own page on a subdomain',`<button style="${box}" onclick="window.open('http://player.movies.test:PORT/film')">Film</button>`,1],
 ['GOOD sign-in window',`<button style="${box}" onclick="window.open('http://accounts.google.com:PORT/x','login','width=500,height=600')">Sign in</button>`,1],
 ['GOOD print window',`<button style="${box}" onclick="const w=window.open('');w.document.write('<p>ticket</p>');w.document.close()">Print</button>`,1],
 ['GOOD print window, built and printed',`<button style="${box}" onclick="const w=window.open('','','width=400,height=300');w.document.body.innerHTML='<h1>ticket</h1>';w.focus();w.print&&0">Print</button>`,1],
 ['GOOD own page written with its script',`<button style="${box}" onclick="const w=window.open('');w.document.write('<div id=app></div><script src=/app.js><\\/script>');w.document.close()">Tool</button>`,1],
 ['GOOD sign-in, address later',`<button style="${box}" onclick="const w=window.open('');setTimeout(()=>{w.location.href='http://accounts.google.com:PORT/x'},300)">Sign in</button>`,1],
];
let port;
const page=(i,on)=>`<!DOCTYPE html><html><head>${on?`<script>${guard}</script>`:''}<title>t</title></head><body>${cases[i][1].replaceAll('PORT',port)}</body></html>`;
const server=http.createServer((q,s)=>{const m=/^\/case\/(\d+)\/(\d)/.exec(q.url);s.setHeader('content-type','text/html');s.end(m?page(+m[1],m[2]==='1'):`<title>${q.headers.host}</title>`)});
await new Promise(a=>server.listen(0,'127.0.0.1',a)); port=server.address().port;
const home=mkdtempSync(join(tmpdir(),'ghost-pop-')); let bad=0;
const chrome=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',['--headless=new','--disable-gpu','--no-first-run','--remote-debugging-port=0','--no-proxy-server','--disable-features=HttpsUpgrades,HttpsFirstBalancedModeAutoEnable',`--user-data-dir=${home}`,'--window-size=900,600','--host-resolver-rules=MAP * 127.0.0.1','about:blank'],{windowsHide:true});
const url=await new Promise(a=>{let t='';chrome.stderr.on('data',x=>{t+=x;const m=/ws:\/\/\S+/.exec(t);if(m)a(m[0])})});
const ws=new WebSocket(url); await new Promise(a=>ws.onopen=a);
let id=0; const wait=new Map(); ws.onmessage=e=>{const m=JSON.parse(e.data);wait.get(m.id)?.(m.result??m);wait.delete(m.id)};
const cdp=(method,params={},sessionId)=>new Promise(a=>{const i=++id;wait.set(i,a);ws.send(JSON.stringify({id:i,method,params,sessionId}))});
const sleep=ms=>new Promise(a=>setTimeout(a,ms));
const tabs=async c=>(await cdp('Target.getTargets')).targetInfos.filter(t=>t.type==='page'&&t.browserContextId===c);
async function run(i,on){
  const {browserContextId}=await cdp('Target.createBrowserContext');
  const {targetId}=await cdp('Target.createTarget',{url:`http://movies.test:${port}/case/${i}/${on?1:0}`,browserContextId,width:900,height:600});
  const {sessionId}=await cdp('Target.attachToTarget',{targetId,flatten:true}); await sleep(900);
  for(const type of ['mousePressed','mouseReleased']) await cdp('Input.dispatchMouseEvent',{type,x:200,y:130,button:'left',clickCount:1},sessionId);
  await sleep(1300);
  const done=(await cdp('Runtime.evaluate',{expression:'window.done||0',returnByValue:true},sessionId)).result?.value;
  const all=await tabs(browserContextId), more=all.filter(t=>t.targetId!==targetId), home=all.find(t=>t.targetId===targetId);
  if(on&&i===0&&process.argv[2]){const p=await cdp('Page.captureScreenshot',{format:'png'},sessionId);if(p.data)writeFileSync(process.argv[2],Buffer.from(p.data,'base64'))}
  await cdp('Target.disposeBrowserContext',{browserContextId});
  return {done,n:more.length,adverts:more.filter(t=>t.url.includes('advert.test')).length,stayed:home?.url.includes('/case/')};
}
let next=0;
await Promise.all([0,1,2,3].map(async()=>{while(next<cases.length){const i=next++,[name,,want,done]=cases[i];
  const off=await run(i,false), on=await run(i,true);
  const ok=(done===undefined||on.done===done)&&on.n===want&&on.adverts===0&&on.stayed&&(name.startsWith('GOOD')?off.n===1:off.n>0); if(!ok)bad++;
  console.log(`${ok?'ok  ':'FAIL'} ${name}: ${off.n} tab without, ${on.n} with (${on.adverts} adverts)`);
}}));
console.log(bad?`${bad} FAILED`:'ALL OK');
await cdp('Browser.close'); server.close(); await sleep(700); try{rmSync(home,{recursive:true,force:true,maxRetries:5,retryDelay:200})}catch{} process.exit(bad?1:0);
