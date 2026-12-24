// Ordinary sites in a hidden Chrome with a new profile, side by side: without the app and through it. They have to show the same.
// node try_normal.mjs [url ...]
import {spawn} from 'child_process'; import {mkdtempSync,rmSync,readFileSync,existsSync,writeFileSync} from 'fs'; import {tmpdir} from 'os'; import {join,dirname} from 'path'; import {fileURLToPath} from 'url';
const root=join(dirname(fileURLToPath(import.meta.url)),'..'), sleep=ms=>new Promise(a=>setTimeout(a,ms));
const sites=process.argv.slice(2).length?process.argv.slice(2):['https://www.dawn.com/','https://www.bbc.com/news','https://en.wikipedia.org/wiki/Lahore','https://www.w3schools.com/html/html5_video.asp','https://www.imdb.com/title/tt0111161/','https://archive.org/details/night_of_the_living_dead','https://www.daraz.pk/','https://vimeo.com/76979871','https://developer.mozilla.org/en-US/docs/Web/HTML/Element/video','https://www.ted.com/talks'];
const work=mkdtempSync(join(tmpdir(),'ghost-'));
const server=spawn(join(root,'dist/AdBlocker.Pages.exe'),['--try',work,join(root,'lists/stevenblack/hosts'),'75'],{windowsHide:true});
while(!existsSync(join(work,'ready.txt'))||!readFileSync(join(work,'ready.txt'),'utf8').includes('\n'))await sleep(100);
const [port,pin]=readFileSync(join(work,'ready.txt'),'utf8').trim().split(/\r?\n/);
async function run(flags){
 const dir=mkdtempSync(join(tmpdir(),'ghost-n-'));
 const c=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',['--headless=new','--disable-gpu','--no-first-run','--mute-audio','--remote-debugging-port=0',...flags,`--user-data-dir=${dir}`,`--window-size=1400,${process.env.TALL??900}`,'--user-agent=Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36','about:blank'],{windowsHide:true});
 const url=await new Promise(a=>{let t='';c.stderr.on('data',x=>{t+=x;const m=/ws:\/\/\S+/.exec(t);if(m)a(m[0])})});
 const ws=new WebSocket(url); await new Promise(a=>ws.onopen=a); let id=0; const w=new Map(), errors=new Map();
 ws.onmessage=e=>{const m=JSON.parse(e.data);if(m.method==='Runtime.exceptionThrown'){const d=m.params.exceptionDetails;errors.get(m.sessionId)?.push((d.exception?.description??d.text).split('\n')[0].slice(0,110))}w.get(m.id)?.(m.result??m);w.delete(m.id)};
 const cdp=(method,params={},sessionId)=>new Promise(a=>{const i=++id;w.set(i,a);setTimeout(()=>a({}),9000);ws.send(JSON.stringify({id:i,method,params,sessionId}))});
 await cdp('Browser.setDownloadBehavior',{behavior:'deny'}); const out={};
 const one=async site=>{const {targetId}=await cdp('Target.createTarget',{url:'about:blank'});const {sessionId:s}=await cdp('Target.attachToTarget',{targetId,flatten:true});errors.set(s,[]);
  await cdp('Runtime.enable',{},s);await cdp('Page.navigate',{url:site},s);if(process.env.SCROLL){await sleep(3000);for(let i=0;i<+process.env.SCROLL;i++){await cdp('Runtime.evaluate',{expression:'scrollBy(0,innerHeight*0.9)'},s);await sleep(350)}await sleep(2000)}else await sleep(+(process.env.W??9000));
  const r=(await cdp('Runtime.evaluate',{returnByValue:true,expression:"({title:document.title,text:document.body.innerText.length,links:document.links.length,pictures:[...document.images].filter(i=>i.naturalWidth>1).length,videos:document.querySelectorAll('video,iframe').length})"},s)).result?.value??{title:'?',text:0,links:0};
  out[site]={...r,errors:errors.get(s)};await cdp('Target.closeTarget',{targetId})};
 for(let i=0;i<sites.length;i+=5)await Promise.all(sites.slice(i,i+5).map(one));
 await cdp('Browser.close');await sleep(500);try{rmSync(dir,{recursive:true,force:true,maxRetries:5,retryDelay:200})}catch{} return out;
}
const [plain,app]=await Promise.all([process.env.ONLY?{}:run([]),run([`--proxy-pac-url=http://127.0.0.1:${port}/ad-blocker-ghost.pac`,`--ignore-certificate-errors-spki-list=${pin}`])]);
let bad=0;
if(process.env.ONLY)for(const s of sites)plain[s]=app[s]; // only through the app
for(const s of sites){const a=plain[s],b=app[s],same=a.title===b.title||b.text>a.text*0.7, ok=same&&b.links>=a.links*0.7&&b.text>=a.text*0.6;bad+=!ok;
 const fresh=[...new Set(b.errors)].filter(e=>!a.errors.includes(e));
 console.log(ok?'ok  ':'FAIL',s,`| text ${a.text} -> ${b.text}, links ${a.links} -> ${b.links}, pictures ${a.pictures} -> ${b.pictures}, players ${a.videos} -> ${b.videos}`,fresh.length?'| new errors: '+fresh.slice(0,3).join(' ; '):'')}
writeFileSync(join(work,'stop.txt'),'');await new Promise(a=>{server.on('exit',a);setTimeout(a,5000)});try{console.log(readFileSync(join(work,'cleaned.txt'),'utf8'))}catch{}try{rmSync(work,{recursive:true,force:true})}catch{}
console.log(bad?`${bad} FAILED`:'ALL OK');process.exit(bad);
