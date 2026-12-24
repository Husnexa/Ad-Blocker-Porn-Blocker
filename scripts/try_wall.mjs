// The questions with which sites look for an ad blocker, asked on a real page in a hidden Chrome with a profile of its own:
// once with adverts refused, once with the empty files. node try_wall.mjs
import {spawn} from 'child_process'; import {mkdtempSync,rmSync,readFileSync,existsSync,writeFileSync} from 'fs'; import {tmpdir} from 'os'; import {join,dirname} from 'path'; import {fileURLToPath} from 'url';
const root=join(dirname(fileURLToPath(import.meta.url)),'..'), sleep=ms=>new Promise(a=>setTimeout(a,ms));
const ask=`(async()=>{
 const load=(tag,src)=>new Promise(a=>{const e=document.createElement(tag);e.onload=()=>a(true);e.onerror=()=>a(false);e.src=src;document.body.append(e);setTimeout(()=>a('late'),6000)});
 const box=(css,cls)=>{const d=document.createElement('div');d.className=cls;d.style.cssText=css;d.innerHTML='&nbsp;';document.body.append(d);const ok=d.offsetHeight>0&&getComputedStyle(d).display!=='none';d.remove();return ok};
 const f=(u,o)=>fetch(u,o).then(r=>r.type==='opaque'||r.ok,()=>false);
 const r={};
 [r.adsense,r.gpt,r.taboola,r.analytics,r.image,r.head,r.cors,r.post]=await Promise.all([load('script','https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js'),load('script','https://securepubads.g.doubleclick.net/tag/js/gpt.js'),load('script','https://cdn.taboola.com/libtrc/x/loader.js'),load('script','https://www.google-analytics.com/analytics.js'),load('img','https://ad.doubleclick.net/x.gif'),f('https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js',{method:'HEAD',mode:'no-cors'}),f('https://static.doubleclick.net/instream/ad_status.js'),f('https://securepubads.g.doubleclick.net/x',{method:'POST',headers:{'content-type':'application/json'},body:'{}',credentials:'include'})]);
 r.baitOutside=box('position:absolute;left:-9999px;width:1px;height:1px','ad-banner adsbygoogle'); r.baitAdsbox=box('','adsbox ad-banner');
 try{r.adsenseWorks=window.adsbygoogle.loaded===true&&window.adsbygoogle.push({})===1}catch{r.adsenseWorks=false}
 try{let ran=0;googletag.cmd.push(()=>{const s=googletag.defineSlot('/1/a',[1,1],'x').addService(googletag.pubads());googletag.pubads().enableSingleRequest();googletag.pubads().setTargeting('a','b').collapseEmptyDivs();googletag.enableServices();googletag.display('x');ran=1});r.gptWorks=ran===1}catch{r.gptWorks=false}
 r.counted=await new Promise(a=>{try{ga('send','event',{hitCallback:()=>a(true)});setTimeout(()=>a(false),500)}catch{a(false)}});
 try{r.emptyVast=(await(await fetch('https://pubads.g.doubleclick.net/gampad/ads?output=vast')).text()).includes('<VAST')}catch{r.emptyVast=false}
 r.realAdHidden=!box('width:300px;height:250px','ad-banner');
 return r})()`;
async function go(more){
 const work=mkdtempSync(join(tmpdir(),'ghost-wall-')), home=join(work,'chrome');
 const app=spawn(join(root,'dist/AdBlocker.Pages.exe'),['--try',work,join(root,'lists/stevenblack/hosts'),'50',...more],{windowsHide:true});
 const over=new Promise(a=>app.on('exit',a));
 while(!existsSync(join(work,'ready.txt'))) await sleep(100); await sleep(100);
 const [port,pin]=readFileSync(join(work,'ready.txt'),'utf8').split('\n');
 const chrome=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',['--headless=new','--disable-gpu','--no-first-run','--remote-debugging-port=0',`--user-data-dir=${home}`,`--proxy-pac-url=http://127.0.0.1:${port}/ad-blocker-ghost.pac`,`--ignore-certificate-errors-spki-list=${pin.trim()}`,'about:blank'],{windowsHide:true});
 const url=await new Promise(a=>{let t='';chrome.stderr.on('data',x=>{t+=x;const m=/ws:\/\/\S+/.exec(t);if(m)a(m[0])})});
 const ws=new WebSocket(url); await new Promise(a=>ws.onopen=a); let id=0; const wait=new Map(); ws.onmessage=e=>{const m=JSON.parse(e.data);wait.get(m.id)?.(m.result??m);wait.delete(m.id)};
 const cdp=(method,params={},sessionId)=>new Promise(a=>{const i=++id;wait.set(i,a);ws.send(JSON.stringify({id:i,method,params,sessionId}))});
 const {targetId}=await cdp('Target.createTarget',{url:'https://example.com/'}); const {sessionId}=await cdp('Target.attachToTarget',{targetId,flatten:true}); await sleep(3500);
 const got=await cdp('Runtime.evaluate',{expression:ask,awaitPromise:true,returnByValue:true},sessionId);
 const text=async u=>{await cdp('Page.navigate',{url:u},sessionId);await sleep(1500);return (await cdp('Runtime.evaluate',{expression:'document.body.innerText',returnByValue:true},sessionId)).result?.value??''};
 const typed=(await text('https://ad.doubleclick.net/')).includes('Blocked by Ad Blocker & Porn Blocker');
 await cdp('Browser.close'); writeFileSync(join(work,'stop.txt'),''); await over; await sleep(500); try{rmSync(work,{recursive:true,force:true,maxRetries:5,retryDelay:200})}catch{}
 return {...(got.result?.value??{problem:JSON.stringify(got).slice(0,300)}),typed};
}
const [before,after]=await Promise.all([go(['--refuse']),go([])]); let bad=0;
for(const k of Object.keys(after)){const ok=after[k]===true;if(!ok)bad++;console.log(`${ok?'ok  ':'FAIL'} ${k}: refused ${before[k]}, empty file ${after[k]}`)}
console.log(bad?`${bad} FAILED`:'ALL OK'); process.exit(bad?1:0);
