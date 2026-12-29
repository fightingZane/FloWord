(() => {
  "use strict";
  const clamp = x => Math.min(1,Math.max(0,x));
  const reduced = matchMedia("(prefers-reduced-motion: reduce)");
  const {sin,cos,PI} = Math;
  function makeCanvas(width, height) {
    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    return canvas;
  }

  // Bake sunlit billows once. Each cloud is a density field with a rough, multi-scale edge.
  function cloud(seed) {
    const random = () => (seed = (Math.imul(seed,1664525)+1013904223)>>>0) / 4294967296;
    const w = 480, h = 170;
    const buffer = makeCanvas(w,h), c = buffer.getContext("2d");
    const field = new Float32Array(w*h).fill(-100);
    for (let i=0;i<32;i++) {
      const u = i/31;
      const x = 30+420*u;
      const r = 12 + (16+random()*48)*sin(PI*u);
      const y = 125 - r*(.16+random()*.54);
      for (let j=Math.max(0,Math.floor(y-r-30));j<Math.min(h,y+r+24);j++) {
        for (let k=Math.max(0,Math.floor(x-r-30));k<Math.min(w,x+r+30);k++) {
          const d = r - Math.sqrt((k-x)**2 + (j-y)**2);
          field[j*w+k] = Math.max(field[j*w+k],d);
        }
      }
    }
    // Interpolated noise gives contours a different shape at every scale.
    for (let step=32;step>=1;step/=2) {
      const cols = Math.ceil(w/step)+1;
      const noise = Float32Array.from({length:cols*(Math.ceil(h/step)+1)},()=>random()-.5);
      for(let y=0;y<h;y++) {
        const v = y%step/step;
        for(let x=0;x<w;x++) {
          const u = x%step/step, p = (y/step|0)*cols+(x/step|0);
          const a = noise[p]*(1-u) + noise[p+1]*u;
          const b = noise[p+cols]*(1-u) + noise[p+cols+1]*u;
          field[y*w+x] += (a*(1-v)+b*v)*(step**.74)*1.65;
        }
      }
    }
    const pixels = c.createImageData(w,h);
    for(let y=0;y<h;y++) for(let x=0;x<w;x++) {
      const p = y*w+x;
      const d = Math.min(field[p],(158-y)*1.8);
      if (d <= -10) continue;
      const rim = clamp((d-field[Math.max(0,p-21*w-12)])/22);
      const light = clamp(rim*.62 + (1-y/h)*.97 + .23*clamp(1-d/12));
      const fade = clamp((h-9-y)/30)*clamp((h-y)/49)*clamp((Math.min(x,w-x,y)/24));
      pixels.data[p*4] = 161 + 103*light;
      pixels.data[p*4+1] = 202 + 55*light;
      pixels.data[p*4+2] = 247 + 8*light;
      pixels.data[p*4+3] = 255*fade*(.8*clamp((d+2)/5)+.2*clamp((d+10)/20));
    }
    c.putImageData(pixels,0,0);
    return buffer;
  }

  function cloudBand(c,atlas,t,parallax,y,width,height,speed,alpha,phase) {
    const gap = width*(height < 120 ? 1.22 : .80);
    const travel = t*speed + parallax + phase*gap;
    const first = Math.floor(-travel/gap)-1;
    const last = Math.ceil((1680-travel)/gap);
    for(let i=first;i<=last;i++){
      const j = Math.abs(i+phase);
      c.globalAlpha = alpha*(.8+.2*sin(j*17+t*.31));
      const h = height*(1+.24*sin(j*4.7+t*.17));
      const x = i*gap+travel;
      c.drawImage(atlas[j%atlas.length],x,y-h+sin(.18*t+i*4)*height*.21+cos(j*2)*height*.13,width,h);
    }
    c.globalAlpha = 1;
  }

  // Feather the cloud deck into the distant valley without touching the lookout.
  let ridge;
  function lookout() {
    const mask = makeCanvas(1664,936);
    const ctx = mask.getContext("2d");
    ctx.filter = "blur(27px)";
    ctx.beginPath();
    ctx.moveTo(-130,507); ctx.lineTo(293,545); ctx.lineTo(313,675);
    ctx.lineTo(503,754); ctx.lineTo(588,830); ctx.lineTo(840,882);
    ctx.lineTo(973,1040); ctx.lineTo(-130,1040); ctx.fill();
    return mask;
  }
  function atmosphere(c,atlas,scene,t,env) {
    const p = env.progress;
    const summit = scene==="summit", hills = scene==="hills";
    c.save();
    const horizon = hills || summit ? 628 : 446;
    const lift = p*(summit ? 38 : 14);
    // High cirrus and two lower cloud layers move independently of the mountains.
    cloudBand(c,atlas,t,p*55,horizon*.61-lift,420,62,12,.22,3);
    cloudBand(c,atlas,t,p*115,horizon-48-lift,410,105,18,.48,7);
    if (summit) {
      const y = 644-100*p + 5*sin(.36*t);
      const glow = c.createRadialGradient(753,y,4,753,y,262);
      glow.addColorStop(0,"#fffef5e6"); glow.addColorStop(.17,"#ffebaa70");
      glow.addColorStop(1,"#ffe39a00");
      c.fillStyle=glow; c.fillRect(488, y-268,530,536);
      if(y<628) {
        c.globalAlpha = clamp((628-y)/18)*.86;
        c.fillStyle = "#fffef4";
        c.beginPath(); c.arc(753,y,28,0,PI*2); c.fill();
      }
      cloudBand(c,atlas,t,110*p,721-17*p,362,58,12,.61,1);
      cloudBand(c,atlas,t,257*p,892-23*p,582,153,23,.80,9);
      cloudBand(c,atlas,t,435*p,1027-58*p,756,239,37,.96,5);
      c.globalCompositeOperation = "destination-out";
      c.drawImage(ridge ??= lookout(),0,0);
    } else if(hills) {
      cloudBand(c,atlas,t,p*68,706-p*10,284,39,10,.34,6);
      // Windborne seeds follow broad gusts but spin about their own centres.
      for(let i=0;i<21;i++) {
        const x = (i*317.3 + t*(22+i%6*5)+p*245)%1800-68;
        const y = 610+i%7*43+47*sin(t*.7+i*.72)-p*115;
        if(x>1340 && x<1475 && y>543 && y<760) continue;
        c.save();
        c.translate(x,y);
        c.rotate(t*.85+sin(i+t*.72)*1.5);
        c.scale(.64+i%4*.25,.64+i%4*.25);
        c.globalAlpha=.72;
        c.strokeStyle="#fffbed"; c.lineWidth=1.4;
        c.beginPath(); c.moveTo(0,0); c.quadraticCurveTo(-2,3,1,9); c.stroke();
        c.fillStyle="#fffef2";
        c.beginPath(); c.ellipse(0,0,5,1.5,.2,0,PI*2); c.fill();
        c.restore();
      }
    }
    c.restore();
  }

  function nightfall(ctx, t, scroll, meadow) {
    const {width:w,height:h} = ctx.canvas;
    ctx.clearRect(0,0,w,h);
    ctx.fillStyle = "#e5f6ff";
    const count = Math.floor(w / 19);
    for (let i=0;i<count;i++) {
      const x = ((i*0.61804+.04)%1)*w;
      const y = ((i*.3813 + .17 + .21*sin(i*7))%1)*.4*h - scroll*.007;
      const glint = .5+.5*sin(t*(.75+i%5*.2)+i*53);
      const r = .54+(i%7)*.098;
      ctx.globalAlpha = (.19+.65*glint)*clamp((.39*h-y)/(.21*h));
      ctx.beginPath(); ctx.arc(x,y,r,0,PI*2); ctx.fill();
      if(i%8===0){
        ctx.fillRect(x-.5,y-3*glint,1,6*glint);
        ctx.fillRect(x-3*glint,y-.5,6*glint,1);
      }
    }
    const u = (t+1.8)%13-4;
    if (u>0 && u<1.5) {
      const x = w*(.965-.3*u), y = h*(.09+.15*u);
      const tail = ctx.createLinearGradient(x,y,x+94,y-43);
      tail.addColorStop(0,"#fffef3"); tail.addColorStop(1,"#a2dfff00");
      ctx.globalAlpha = Math.sin(u*PI/1.5)*.8;
      ctx.fillStyle = tail;
      ctx.beginPath(); ctx.moveTo(x,y-1); ctx.lineTo(x+99,y-46); ctx.lineTo(x,y+1); ctx.fill();
    }
    for(let i=0; i<14 && meadow>.01;i++) {
      const x = w*((i%2 ? .85 : .14)+.105*sin(i*43+t*.28)) + 24*sin(i*17+t*.83);
      const y = h*(.79+.118*sin(i*2.7+t*.59))+10*cos(i+t*1.09);
      ctx.globalAlpha = (.5+.5*cos(t*1.65+i*4.7))**2 * meadow;
      const glow = ctx.createRadialGradient(x,y,0,x,y,9+i%4);
      glow.addColorStop(0,"#ffffc4"); glow.addColorStop(.16,"#ffe579ef");
      glow.addColorStop(.33,"#ffdb5180"); glow.addColorStop(1,"#ffd55600");
      ctx.fillStyle = glow;
      ctx.fillRect(x-12,y-12,24,24);
    }
    ctx.globalAlpha = 1;
  }

  // 只有进入风景模式才创建画布。只绘制当前一幕，返回、暂停或切到后台时停止。
  const weather = makeCanvas(1672,941);
  const paint = weather.getContext("2d");
  const night = makeCanvas(1,1);
  night.className = "night";
  const lights = night.getContext("2d");
  const env = {x:-1000,y:-1000,wind:0,progress:.38,scroll:0};
  const atlas = [];
  let frame = 0, previous = 0, elapsed = 0, scene, lake, water;
  let playing = false;
  function draw(now) {
    frame = 0;
    if (!scene || document.hidden || reduced.matches) return;
    if (playing) frame = requestAnimationFrame(draw);
    if (playing && now - previous < 33) return;
    if (playing) elapsed += Math.min((now-previous)/1000,.08);
    previous = now;
    const name = scene.dataset.scene;
    if (!atlas.length) atlas.push(cloud(451), cloud(976), cloud(184));
    env.wind *= .94;
    paint.clearRect(0,0,weather.width,weather.height);
    atmosphere(paint,atlas,name,elapsed,env);
    if (name === "lake") water(paint,elapsed,env);
    window.drawGlide(paint,name,elapsed,env);
    window.drawMeadow(paint,name,elapsed,env);
    window.drawWoodland(paint,name,elapsed,env);
    if (document.documentElement.dataset.darkreaderMode === "dynamic") {
      const scale = Math.min(1,1680/Math.max(innerWidth,innerHeight));
      const w = Math.round(innerWidth*scale), h = Math.round(innerHeight*scale);
      if (night.width!==w || night.height!==h) { night.width=w; night.height=h; }
      nightfall(lights,elapsed,0,name==="hills" || name==="desk" ? 1 : 0);
    }
  }

  // 图片与画布使用相同的 object-fit，换算到绘制坐标再处理风和水波。
  function pointer(event) {
    if (!scene || !playing || reduced.matches) return;
    const scale = Math.max(innerWidth/weather.width,innerHeight/weather.height);
    const [x,y] = getComputedStyle(weather).objectPosition.split(" ").map(n => parseFloat(n)/100);
    env.x = (event.clientX-(innerWidth-weather.width*scale)*x)/scale;
    env.y = (event.clientY-(innerHeight-weather.height*scale)*y)/scale;
    if (event.type === "pointerdown") env.wind = 1;
  }
  function schedule() {
    if (frame) cancelAnimationFrame(frame);
    frame = 0;
    if (!scene || document.hidden || reduced.matches) return;
    previous = 0;
    frame = requestAnimationFrame(draw);
  }
  document.addEventListener("pointermove",pointer,{passive:true});
  document.addEventListener("pointerdown",pointer,{passive:true});
  document.documentElement.addEventListener("pointerleave",()=>{ env.x = env.y = -1000; });
  document.addEventListener("visibilitychange",schedule);
  reduced.addEventListener("change",schedule);
  window.paintScenery = (next, animate) => {
    playing = animate;
    if (next !== scene) {
      scene = next;
      weather.remove();
      night.remove();
      if (scene) {
        const name = scene.dataset.scene;
        const wide = name === "hills" || name === "desk";
        weather.width = wide ? 1672 : 1664;
        weather.height = wide ? 941 : 936;
        if (name === "lake" && !water) {
          lake = makeCanvas(weather.width,weather.height);
          scene.append(lake);
          water = window.createLake(lake);
        }
        scene.append(weather);
        scene.parentNode.append(night);
      }
    }
    schedule();
  };
})();
