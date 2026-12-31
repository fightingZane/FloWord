"use strict";
// A single reusable scene surface. Stop painting on navigation, tab blur, or reduced motion.
const scenicPlayer=(()=>{
 let base,overlay,water,ctx,scene='',view,ticket=0,previous=0,t=0,visible=true;
 const reduce=matchMedia('(prefers-reduced-motion: reduce)'),env={x:-1000,y:-1000,progress:.4,wind:0};
 const observer=new IntersectionObserver(records=>{visible=records.at(-1).isIntersecting;schedule()});
 function draw(now){
  if(!view||!view.isConnected||document.hidden||!visible||reduce.matches)return;
  ticket=requestAnimationFrame(draw);
  if(now-previous<(track.paused?75:36))return;
  t+=Math.min((now-previous)/1000,.14)*(track.paused?.58:1);
  previous=now;env.wind*=.9;env.progress=.34+(.57*(track.currentTime||0)/currentLesson().length);
  ctx.clearRect(0,0,1664,936);ctx.save();
  if(scene==='lake'&&water)water(ctx,t,env);
  window.drawWoodland?.(ctx,scene,t,env);
  window.drawGlide?.(ctx,scene,t,env);
  ctx.restore()
 }
 function schedule(){cancelAnimationFrame(ticket);previous=performance.now();if(view&&visible&&!document.hidden&&!reduce.matches)ticket=requestAnimationFrame(draw)}
 function detach(){observer.disconnect();cancelAnimationFrame(ticket);view=null;base?.remove();overlay?.remove()}
 function attach(parent,name){
  detach();view=parent;scene=name;visible=true;
  if(!overlay){overlay=document.createElement('canvas');overlay.width=1100;overlay.height=619;ctx=overlay.getContext('2d');ctx.scale(1100/1664,619/936)}
  if(name==='lake'){
   if(!base){base=document.createElement('canvas');base.width=832;base.height=468;water=window.createLake?.(base)}
   parent.append(base)
  }
  parent.append(overlay);observer.observe(parent);
  function follow(e){
   const r=overlay.getBoundingClientRect(),scale=Math.max(r.width/1664,r.height/936);
   const offset=innerWidth<=580&&scene==='lake'?.79:.5;
   env.x=(e.clientX-r.left-(r.width-1664*scale)*offset)/scale;
   env.y=(e.clientY-r.top-(r.height-936*scale)/2)/scale;
   if(e.type==='pointerdown')env.wind=1
  }
  parent.parentElement.addEventListener('pointermove',follow,{passive:true});
  parent.parentElement.addEventListener('pointerdown',follow,{passive:true});
  schedule()
 }
 document.addEventListener('visibilitychange',schedule);reduce.addEventListener('change',schedule);
 return {attach,detach}
})();
function traceSelection(src){
 const label=$('.wordTitle h2');
 if(!label||!src||reduced()||walk>=0||!src.isConnected)return;
 const a=src.getBoundingClientRect(),b=label.getBoundingClientRect();
 if(b.top<0||a.top<0||b.top>innerHeight||a.top>innerHeight)return;
 const from=[a.left+a.width/2,a.top+a.height/2],to=[b.left+b.width*.42,b.top+b.height/2];
 const spark=document.createElement('div');spark.className='trace';document.body.append(spark);
 const [dx,dy]=[to[0]-from[0],to[1]-from[1]];
 const path=Array.from({length:24},(_,i)=>{
  const u=i/23;return {transform:`translate(${from[0]+u*dx}px,${from[1]+u*dy-83*Math.sin(u*Math.PI)}px) scale(${.6+Math.sin(u*Math.PI)})`,opacity:Math.sin(Math.PI*u)**.36}
 });
 spark.animate(path,{duration:420,easing:'cubic-bezier(.34,.2,.23,1)'}).onfinish=()=>spark.remove();
 label.animate([{color:'var(--blue)'},{color:'var(--ink)'}],{delay:200,duration:480});
}
function gradeSpark(){
 if(reduced())return;
 const host=$('.feedback.ok');if(!host)return;
 for(let i=0;i<16;i++){
  const p=document.createElement('i');p.className='petal';p.style.background=['#e8aa0a','#6fa9ff','#00b990','#ff8053'][i%4];
  const x=(i%2?1:-1)*(45+(i*167)%192);
  host.append(p);
  p.animate([{transform:'translate(0,0)'},{transform:'translate('+x*.7+'px,'+(-46-i*4)+'px) rotate(118deg)',offset:.42},{opacity:0,transform:'translate('+x+'px,51px) rotate(245deg)'}],{duration:620+(i%4)*83,easing:'cubic-bezier(.21,.66,.39,1)'}).onfinish=()=>p.remove()
 }
}
