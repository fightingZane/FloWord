// Restricted to the /try/ learning page. Do not cache files opened by visitors or their text.
const version='fw-desk-1231-v2';
const scope=self.registration.scope;
const files=['./','assets/floword.svg','assets/lake.webp','assets/desk.webp','assets/summit.webp','assets/hills.webp',
 'glide.js','woodland.js','water.js','lab/lexicon.js?v=57806','lab/peach.webp','lab/tin.webp',
 'lab/lake.mp3','lab/orchard.mp3','lab/ridge.mp3','assets/word.mp3',
 'lab/paper-0.webp','lab/paper-1.webp','lab/paper-2.webp',
 ...['base.js','listen.js','sources.js','practice.js','motion.js','lessons.js','scheduler.js','paper.js','look.css'].map(n=>'lab/'+n+'?v=desk01'),
 ...['data.js','rooms.js','shell.js','native.js','tools.js','settings.js','focus.js','coach.js','shell.css','app.css','compact.css'].map(n=>'desktop/'+n+'?v=desk01'),
 'lab/panels.css?v=night02',
 'desktop/research-0.webp','desktop/research-1.webp','desktop/research-2.webp'];
const urls=new Set(files.map(p=>new URL(p,scope).href));
const extra=['lab/runtime/worker.min.js','lab/runtime/tesseract.min.js','lab/runtime/tesseract-core-lstm.wasm.js',
 'lab/runtime/eng.traineddata.gz','lab/runtime/pdf.min.mjs','lab/runtime/pdf.worker.min.mjs','lab/Field-Notes.pdf'];
for(const f of extra)urls.add(new URL(f,scope).href);
self.addEventListener('install',e=>e.waitUntil((async()=>{
 const cache=await caches.open(version);
 await cache.addAll(files.map(f=>new Request(new URL(f,scope),{cache:'reload',credentials:'omit'})));
 await self.skipWaiting()
})()));
self.addEventListener('activate',e=>e.waitUntil(self.clients.claim()));
async function serve(req){
 const cache=await caches.open(version),url=new URL(req.url);
 if(req.mode==='navigate'){
  try{
   const live=await fetch(req);
   if(live.ok)return live;
   return await cache.match(scope)||live
  }catch{return await cache.match(scope)||Response.error()}
 }
 const stored=await cache.match(url.href);
 if(!stored){
  const online=await fetch(req);
  if(online.ok&&online.status===200&&online.type==='basic')await cache.put(url.href,online.clone()).catch(()=>{});
  return online
 }
 const range=req.headers.get('range');
 if(!range)return stored;
 const pair=range.match(/^bytes=(\d+)-(\d*)$/);
 if(!pair)return fetch(req);
 const bytes=await stored.arrayBuffer(),start=+pair[1],end=pair[2]?Math.min(+pair[2],bytes.byteLength-1):bytes.byteLength-1;
 if(start>end)return new Response(null,{status:416,headers:{'Content-Range':'bytes */'+bytes.byteLength}});
 return new Response(bytes.slice(start,end+1),{status:206,headers:{'Content-Type':stored.headers.get('content-type')||'audio/mpeg','Content-Length':String(end-start+1),'Accept-Ranges':'bytes','Content-Range':'bytes '+start+'-'+end+'/'+bytes.byteLength}})
}
self.addEventListener('fetch',e=>{
 if(e.request.method!=='GET')return;
 const url=new URL(e.request.url);
 const home=e.request.mode==='navigate'&&[scope,new URL('index.html',scope).href].includes(url.origin+url.pathname);
 if(home||urls.has(url.href))e.respondWith(serve(e.request))
});
