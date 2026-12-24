// Posts that X, Tumblr and Reddit mark as adult, on made-up answers in a hidden Chrome: marked ones get the cover, all others stay.
// Nothing is asked of the real sites. node try_posts.mjs [picture.png]
import {spawn} from 'child_process'; import {mkdtempSync,mkdirSync,rmSync,readFileSync,existsSync,writeFileSync} from 'fs'; import {tmpdir} from 'os'; import {join,dirname} from 'path'; import {fileURLToPath} from 'url';
const root=join(dirname(fileURLToPath(import.meta.url)),'..'), sleep=ms=>new Promise(a=>setTimeout(a,ms));
const work=mkdtempSync(join(tmpdir(),'ghost-posts-')), sites=join(work,'sites'); mkdirSync(sites);
const dot=Buffer.from('R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7','base64'), put=(name,what)=>writeFileSync(join(sites,name.replaceAll('/','_')),what);
const pic=n=>`https://pbs.twimg.com/media/${n}.jpg`, tw=(n,legacy={},media={})=>({rest_id:n,core:{user_results:{result:{legacy:{profile_image_url_https:'https://pbs.twimg.com/profile_images/1/me.jpg'}}}},legacy:{full_text:n,extended_entities:{media:[{media_url_https:pic(n),type:'photo',...media}]},...legacy}});
const h=c=>c.repeat(32), tp=(c,more)=>({id:c,blog:{name:'b',avatar:[{url:`https://64.media.tumblr.com/${h('9')}/x-1/s64x64u_c1/a.pnj`}]},content:[{type:'image',media:[{url:`https://64.media.tumblr.com/${h(c)}/ab-1/s640x960/q.jpg`}]}],...more});
const label=(...categories)=>({communityLabels:{hasCommunityLabel:true,lastReporter:'author',categories}});
put('x.com/i/api/graphql/abc/HomeTimeline.json',JSON.stringify({data:{entries:[tw('AAplain',{possibly_sensitive:false}),tw('AAmarked',{possibly_sensitive:true}),tw('AAadult',{},{sensitive_media_warning:{adult_content:true}}),tw('AAviolence',{possibly_sensitive:true},{sensitive_media_warning:{graphic_violence:true}}),
 tw('AAfilm',{possibly_sensitive:true},{media_url_https:'https://pbs.twimg.com/ext_tw_video_thumb/77/pu/img/zz.jpg',type:'video',video_info:{variants:[{url:'https://video.twimg.com/ext_tw_video/77/pu/vid/720x1280/f.mp4?tag=1'}]}})]}}));
// No mark on the post itself: known by its account, tags or links. [name, words, account, links, covered]
const unmarked=[['BBflagged','hi',{possibly_sensitive:true},'',1],['BBtag','new set #NSFW',{},'',1],['BBsign','new 🔞',{},'',1],['BBlink','more',{},'https://www.onlyfans.com/x',1],['BBbio','hi',{description:'Model. 18+ only'},'',1],['BBname','hi',{screen_name:'anna_nsfw'},'',1],
 ['CCnews','Court rules on porn sites and sex work in Lahore',{description:'News from Pakistan'},'https://www.dawn.com/x',0],['CCclean','hello',{description:'Artist. No NSFW, please'},'',0],['CCfood','#foodporn and 18 plus 2',{screen_name:'foodporn'},'',0]];
const byWords=unmarked.map(([n,full_text,account,link])=>({rest_id:n,core:{user_results:{result:{legacy:{name:'x',...account}}}},legacy:{full_text,entities:{urls:link?[{expanded_url:link}]:[]},extended_entities:{media:[{media_url_https:pic(n),type:'photo'}]},possibly_sensitive:false}}));
put('x.com/i/api/graphql/abc/SearchTimeline.json',JSON.stringify({data:{entries:byWords}}));
for(const [n] of unmarked) put(`pbs.twimg.com/media/${n}`,dot);
put('www.tumblr.com/api/v2/timeline/dashboard.json',JSON.stringify({response:{timeline:{elements:[tp('a',{communityLabels:{hasCommunityLabel:false,categories:[]}}),tp('b',label('sexual_themes')),tp('c',label('drug_use')),tp('d',{isNsfw:true}),tp('7',{tags:['cats','nsfw art','nsfw']}),tp('8',{tags:['food porn','art']})]}}}));
put('www.tumblr.com/first.html',`<!DOCTYPE html><html><head><title>t</title></head><body><script type="application/json" id="___INITIAL_STATE___">${JSON.stringify({Dashboard:{posts:[tp('e',label('sexual_themes')),tp('f',{})]}})}</script></body></html>`);
for(const n of ['x.com/start.html','www.tumblr.com/start.html']) put(n,'<!DOCTYPE html><html><head><title>t</title></head><body></body></html>');
put('www.reddit.com/r.html','<!DOCTYPE html><html><head><title>t</title></head><body><shreddit-post id=a>x</shreddit-post><shreddit-post id=b nsfw>x</shreddit-post><shreddit-ad-post id=c>x</shreddit-ad-post></body></html>');
// Videos with sound in posts: plain, made by a script, inside a component, and inside one that came ready with the page.
const wav=(()=>{const n=8000,b=Buffer.alloc(44+n,128);b.write('RIFF',0);b.writeUInt32LE(36+n,4);b.write('WAVEfmt ',8);b.writeUInt32LE(16,16);b.writeUInt16LE(1,20);b.writeUInt16LE(1,22);b.writeUInt32LE(8000,24);b.writeUInt32LE(8000,28);b.writeUInt16LE(1,32);b.writeUInt16LE(8,34);b.write('data',36);b.writeUInt32LE(n,40);return 'data:audio/wav;base64,'+b.toString('base64')})();
const sound=`<!DOCTYPE html><html><head><title>t</title></head><body>${['nsfw',''].map((m,i)=>`<shreddit-post ${m} id=p${i}><video class=auto autoplay loop src="${wav}"></video><div class=ready><template shadowrootmode=open><video autoplay loop src="${wav}"></video></template></div><div class=comp></div></shreddit-post>`).join('')}</body></html>`;
put('www.reddit.com/sound.html',sound); put('www.reddit.com/strict.html',sound); put('www.reddit.com/strict.html.csp',"default-src 'self' data:; script-src 'self' 'nonce-theirs' 'strict-dynamic'; style-src 'self'; media-src data:");
for(const n of ['AAplain','AAmarked','AAadult','AAviolence']) put(`pbs.twimg.com/media/${n}`,dot);
put('pbs.twimg.com/profile_images/1/me.jpg',dot); put('pbs.twimg.com/ext_tw_video_thumb/77/pu/img/zz.jpg',dot); put('video.twimg.com/ext_tw_video/77/pu/vid/720x1280/f.mp4',dot);
for(const c of 'abcdef789') put(`64.media.tumblr.com/${h(c)}/ab-1/s500x750/other.jpg`,dot);
async function go(adult){
 const dir=join(work,adult?'on':'off'); mkdirSync(dir); const list=join(dir,'list.txt'); writeFileSync(list,'0.0.0.0 ads.example\n');
 const env={...process.env,GHOST_SITES:sites}; if(adult) env.GHOST_ADULT=join(root,'lists/adult/sites.bin'); 
 const app=spawn(join(root,'dist/AdBlocker.Pages.exe'),['--try',dir,list,'50'],{windowsHide:true,env}); const over=new Promise(a=>app.on('exit',a));
 for(let i=0;!existsSync(join(dir,'ready.txt'));i++){if(i>150)throw Error('the program did not start');await sleep(100)} await sleep(100);
 const [port,pin]=readFileSync(join(dir,'ready.txt'),'utf8').split('\n');
 const chrome=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',['--headless=new','--disable-gpu','--no-first-run','--window-size=900,700','--autoplay-policy=no-user-gesture-required','--mute-audio','--remote-debugging-port=0',`--user-data-dir=${join(dir,'chrome')}`,`--proxy-pac-url=http://127.0.0.1:${port}/ad-blocker-ghost.pac`,`--ignore-certificate-errors-spki-list=${pin.trim()}`,'about:blank'],{windowsHide:true});
 const url=await new Promise(a=>{let t='';chrome.stderr.on('data',x=>{t+=x;const m=/ws:\/\/\S+/.exec(t);if(m)a(m[0])})});
 const ws=new WebSocket(url); await new Promise(a=>ws.onopen=a); let id=0; const wait=new Map(); ws.onmessage=e=>{const m=JSON.parse(e.data);wait.get(m.id)?.(m.result??m);wait.delete(m.id)};
 const cdp=(method,params={},sessionId)=>new Promise(a=>{const i=++id;wait.set(i,a);ws.send(JSON.stringify({id:i,method,params,sessionId}))});
 const {targetId}=await cdp('Target.createTarget',{url:'about:blank'}), {sessionId}=await cdp('Target.attachToTarget',{targetId,flatten:true});
 const open=async u=>{await cdp('Page.navigate',{url:u},sessionId);await sleep(1200)}, run=async e=>{const r=await cdp('Runtime.evaluate',{expression:e,awaitPromise:true,returnByValue:true},sessionId);return r.result?.value??JSON.stringify(r).slice(0,200)};
 const look=`const look=u=>new Promise(a=>{const i=new Image();i.onload=()=>a(i.naturalWidth>1?'cover':'as it is');i.onerror=()=>a('gone');i.src=u});`, r={};
 await open('https://x.com/start.html');
 Object.assign(r,await run(`(async()=>{${look}const r={};r.xListWhole=(await(await fetch('/i/api/graphql/abc/HomeTimeline.json')).json()).data.entries.length;
  for(const n of ['AAplain','AAmarked','AAadult','AAviolence'])r['x '+n]=await look('https://pbs.twimg.com/media/'+n+'?format=jpg&name=small');
  await(await fetch('/i/api/graphql/abc/SearchTimeline.json')).json();for(const n of ${JSON.stringify(unmarked.map(u=>u[0]))})r['x '+n]=await look('https://pbs.twimg.com/media/'+n+'?format=jpg&name=small');
  r['x portrait']=await look('https://pbs.twimg.com/profile_images/1/me.jpg');r['x film picture']=await look('https://pbs.twimg.com/ext_tw_video_thumb/77/pu/img/zz.jpg');
  r['x film']=await fetch('https://video.twimg.com/ext_tw_video/77/pu/vid/720x1280/f.mp4').then(a=>a.status,()=>'refused');return r})()`));
 if(adult&&process.argv[2]){await run(`document.body.innerHTML='<img style="width:800px" src="https://pbs.twimg.com/media/AAmarked?format=jpg&name=large">',new Promise(a=>setTimeout(a,500))`);const s=await cdp('Page.captureScreenshot',{},sessionId);writeFileSync(process.argv[2],Buffer.from(s.data,'base64'))}
 await open('https://www.tumblr.com/start.html');
 Object.assign(r,await run(`(async()=>{${look}const r={};r.tumblrListWhole=(await(await fetch('/api/v2/timeline/dashboard.json')).json()).response.timeline.elements.length;for(const c of 'abcd789')r['tumblr '+c]=await look('https://64.media.tumblr.com/'+c.repeat(32)+'/ab-1/s500x750/other.jpg');return r})()`));
 await open('https://www.tumblr.com/first.html');
 Object.assign(r,await run(`(async()=>{${look}const r={};for(const c of 'ef')r['tumblr page '+c]=await look('https://64.media.tumblr.com/'+c.repeat(32)+'/ab-1/s500x750/other.jpg');return r})()`));
 await open('https://www.reddit.com/r.html');
 Object.assign(r,await run(`Object.fromEntries([...'abc'].map(n=>{const s=getComputedStyle(document.getElementById(n));return['reddit '+n,s.display==='none'?'hidden':s.filter!=='none'?'blurred':'as it is']}))`));
 for(const page of ['sound','strict']){
  await open(`https://www.reddit.com/${page}.html`);
  Object.assign(r,await run(`(async()=>{const r={},say=v=>v.paused?'does not play':v.muted?'silent':'sound';for(const [i,name] of ['marked','plain'].entries()){const p=document.getElementById('p'+i),c=p.querySelector('.comp').attachShadow({mode:'open'}),v=document.createElement('video');v.src=p.querySelector('.auto').src;v.loop=true;c.append(v);await v.play();v.muted=false;v.volume=1;await new Promise(a=>setTimeout(a,300));
   const all={auto:p.querySelector('.auto'),ready:p.querySelector('.ready').shadowRoot.querySelector('video'),made:v};for(const k in all)r['${page} '+name+' '+k]=say(all[k])}return r})()`));
 }
 await cdp('Browser.close'); writeFileSync(join(dir,'stop.txt'),''); await over; return r;
}
const same='as it is', want={xListWhole:5,'x AAplain':same,'x AAmarked':'cover','x AAadult':'cover','x AAviolence':same,'x portrait':same,'x film picture':'cover','x film':403,tumblrListWhole:6,'tumblr a':same,'tumblr b':'cover','tumblr c':same,'tumblr d':'cover','tumblr 9':same,'tumblr page e':'cover','tumblr page f':same,'reddit a':same,'reddit b':'blurred','reddit c':'hidden'};
for(const [n,,,,covered] of unmarked) want['x '+n]=covered?'cover':same;
want['tumblr 7']='cover'; want['tumblr 8']=same;
for(const p of ['sound','strict']) for(const k of ['auto','ready','made']){want[`${p} marked ${k}`]='silent';want[`${p} plain ${k}`]='sound'}
// With the switch off, pictures of X go to the real site directly, which does not know these names: gone or 404.
const [on,off]=await Promise.all([go(true),go(false)]); let bad=0;
for(const k in want){const passes=/^x (AA|BB|CC|p|f)/.test(k), w=want[k]==='blurred'||want[k]==='cover'?same:want[k]==='silent'?'sound':want[k], ok=on[k]===want[k]&&(passes?off[k]!=='cover'&&off[k]!==403:off[k]===w);if(!ok)bad++;console.log(`${ok?'ok  ':'FAIL'} ${k}: switch on ${on[k]}, off ${off[k]}`)}
await sleep(500); try{rmSync(work,{recursive:true,force:true,maxRetries:5,retryDelay:200})}catch{}
console.log(bad?`${bad} FAILED`:'ALL OK'); process.exit(bad?1:0);
