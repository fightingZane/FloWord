(() => {
  "use strict";
  // Coordinates match the lake painting. The plane is viewed from above, facing the far shore.
  const vertex = `
    attribute vec2 position;
    varying vec2 uv;
    void main() {
      uv = vec2(position.x, -position.y) * 0.5 + 0.5;
      gl_Position = vec4(position, 0.0, 1.0);
    }`;
  const fragment = `
    precision highp float;
    varying vec2 uv;
    uniform float time;
    uniform float gust;
    uniform vec3 rings[5];
    const vec2 extent = vec2(1664., 936.);

    // Keep the dock, its pilings, the hiker and both banks dry.
    float lakeMask(vec2 p) {
      float y = p.y - 543.;
      float shore = smoothstep(0., 17., y);
      float pier = p.x - 1310. - clamp((p.y - 753.) * 1.08, 0., 178.);
      float cover = min(pier, p.y - 683.);
      float traveler = min(66. - abs(p.x - 1423.), p.y - 548.);
      float left = min(399. - p.x, p.y - 751. - p.x * .50);
      float right = min(p.x - 1260., p.y - 932. + (p.x - 1260.) * .29);
      return shore * (1. - smoothstep(-20., 12., max(max(cover,traveler),max(left,right))));
    }

    // Surface gradient from intersecting directional waves with deep-water dispersion.
    vec2 wave(vec2 p, vec2 direction, float k, float steepness) {
      float phase = dot(p,direction)*k - sqrt(k*73.)*time;
      return direction * (cos(phase) + .19*cos(2.*phase)) * steepness;
    }
    void main() {
      vec2 p = uv * extent;
      float mask = lakeMask(p);
      if(mask < .001) discard;
      float depth = (p.y - 543.) / 393.;
      float distanceFactor = 1. / (.18 + .82*depth);
      vec2 floorPos = vec2((p.x-832.)*distanceFactor, 510.*(1.-distanceFactor));
      vec2 w = floorPos + vec2(5., 3.) * sin(floorPos.yx * .017 + time*.48);
      vec2 slope = wave(w,vec2(.64,.77),.035,.29)
                 + wave(w,vec2(-.21,.98),.052,.26)
                 + wave(w,vec2(-.77,.64),.084,.16)
                 + wave(w,vec2(.31,-.95),.132,.125)
                 + wave(w,vec2(.96,.28),.192,.082)
                 + wave(w,vec2(.16,.99),.29,.05);
      float crest = 0.;
      for(int i=0;i<5;i++){
        float age = time - rings[i].z;
        if(age<0. || age>2.6) continue;
        vec2 offset = (p-rings[i].xy)*vec2(1.,2.7);
        float d = length(offset);
        float front = d-age*89.;
        float amplitude = smoothstep(0.,.12,age) * (1.-smoothstep(.25,2.6,age)) * exp(-front*front*.0013);
        slope += .65*amplitude*cos(front*.24)*offset/max(1.,d);
        crest += sin(front*.24)*amplitude;
      }
      slope *= 1. + gust*.35;
      // Sky, turquoise shallows and sunlit interference patterns on the bed.
      vec3 low = mix(vec3(.19,.56,.88),vec3(.04,.59,.68),smoothstep(.1,.99,depth));
      float sky = smoothstep(-.53,.68,slope.y + slope.x*.21);
      vec3 surface = mix(low,vec3(.77,.973,1.),sky);
      float caustic = abs(sin(floorPos.x*.056 + sin(w.y*.058)+time*.54 + slope.x*.6)
                         + cos(floorPos.y*.052 + sin(w.x*.042)+time*.39 + slope.y*.7));
      float beam = (1.-smoothstep(.015,.135,caustic))*smoothstep(.47,.98,depth);
      float sun = .5 + .5*cos(floorPos.x*.009-time*.39);
      float light = pow(max(0.,dot(normalize(vec3(-slope,1.)),normalize(vec3(.08,-.55,1.)))),115.);
      light *= .58 + .42*sun;
      vec3 color = surface + vec3(.44,.36,.15)*beam + vec3(.65,.61,.38)*light;
      color += vec3(.53,.56,.45)*max(-.16,crest);
      float density = .16 + .20*abs(slope.y) + .59*light + .24*beam + abs(crest)*.36;
      gl_FragColor = vec4(color, mask * min(.87,density));
    }`;

  function createSurface(canvas) {
    const gl = canvas.getContext("webgl", { alpha:true, premultipliedAlpha:false, antialias:false,
      powerPreference:"low-power", depth:false, stencil:false });
    if (!gl) return null;
    const program = gl.createProgram();
    for (const [type, source] of [[gl.VERTEX_SHADER,vertex],[gl.FRAGMENT_SHADER,fragment]]) {
      const shader = gl.createShader(type);
      gl.shaderSource(shader, source);
      gl.compileShader(shader);
      gl.attachShader(program, shader);
      gl.deleteShader(shader);
    }
    gl.linkProgram(program);
    if (!gl.getProgramParameter(program, gl.LINK_STATUS)) {
      console.warn("湖面改用 Canvas 2D", gl.getProgramInfoLog(program));
      gl.deleteProgram(program);
      return null;
    }
    gl.useProgram(program);
    gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
    // Restrict fragment work to the water below the far shore.
    gl.bufferData(gl.ARRAY_BUFFER,new Float32Array([-1,-1,1,-1,-1,-.159,1,-.159]),gl.STATIC_DRAW);
    const index = gl.getAttribLocation(program,"position");
    gl.enableVertexAttribArray(index);
    gl.vertexAttribPointer(index,2,gl.FLOAT,false,0,0);
    const time = gl.getUniformLocation(program,"time");
    const gust = gl.getUniformLocation(program,"gust");
    const rings = gl.getUniformLocation(program,"rings[0]");
    return (t, wind, events) => {
      gl.viewport(0,0,canvas.width,canvas.height);
      gl.clear(gl.COLOR_BUFFER_BIT);
      gl.uniform1f(time,t);
      gl.uniform1f(gust,wind);
      gl.uniform3fv(rings,events);
      gl.drawArrays(gl.TRIANGLE_STRIP,0,4);
    };
  }

  function boat(c,t,env) {
    const x = 320 + 110*Math.sin(t*.102 - .5) + 64*env.progress;
    const y = 624 + 11*Math.sin(t*.13) + 1.5*Math.sin(t*2);
    c.save();
    c.translate(x,y);
    c.lineWidth = 1.5;
    for (let i=0;i<7;i++) {
      const r = (i/7+t*.23)%1;
      c.strokeStyle = 'rgba(240,253,255,' + ((1-r)*.63) + ')';
      c.beginPath();
      c.ellipse(0,1,21+64*r,1+8*r,0,.07,Math.PI*.96);
      c.stroke();
    }
    c.rotate(Math.sin(t*1.74)*.048);
    c.lineWidth = 1.2;
    c.strokeStyle = "#668fa5";
    c.beginPath(); c.moveTo(-2,-1); c.lineTo(-2,-64); c.stroke();
    c.fillStyle = "#fefbf0";
    c.beginPath(); c.moveTo(-4,-62); c.quadraticCurveTo(-24,-37,-25,-13);
    c.lineTo(-4,-10); c.fill();
    c.fillStyle = "#e9f8ff";
    c.beginPath(); c.moveTo(0,-55); c.lineTo(1,-11); c.lineTo(21,-13); c.fill();
    c.fillStyle = "#ffc052";
    c.beginPath(); c.moveTo(-4,-36); c.lineTo(-17,-36); c.lineTo(-21,-28); c.lineTo(-4,-28); c.fill();
    c.fillStyle = "#35739b";
    c.beginPath(); c.moveTo(-27,-7); c.lineTo(28,-8); c.lineTo(17,0); c.lineTo(-21,0); c.fill();
    c.fillStyle = "#fff8d8"; c.fillRect(-25,-8,52,2);
    for(let i=1; i<14; i++) {
      c.globalAlpha = (14-i)*.032;
      c.fillRect(-21+i+Math.sin(i+t*3)*5, i*2.8, 41-2*i,1.8);
    }
    c.restore();
  }

  window.createLake = canvas => {
    const drops = new Float32Array(15).fill(-1000);
    let surface = createSurface(canvas);
    canvas.addEventListener("webglcontextlost", e=>{ e.preventDefault(); surface = null; });
    canvas.addEventListener("webglcontextrestored", ()=>{ surface = createSurface(canvas); });
    let lastX = -1000, lastY = -1000, lastTime = -10, next = 0;
    return (c,t,env) => {
      function ripple(x,y) {
        drops.set([x,y,t],next);
        next = (next + 3) % drops.length;
      }
      const {x,y,wind} = env;
      if (y > 552 && t-lastTime > .2 && Math.hypot(x-lastX,y-lastY) > 42) {
        ripple(x,y);
        lastX=x; lastY=y; lastTime=t;
      }
      if (t-lastTime > 3.5) {
        ripple(1105 + Math.sin(t*2.2)*127,813 + 45*Math.cos(t));
        lastTime = t;
      }
      if (surface) surface(t, wind, drops);
      c.save();
      if (!surface) {
        // Keep expanding wave fronts and reflections even when GPU rendering is disabled.
        c.lineWidth = 1.6;
        for(let i=0;i<drops.length;i+=3) {
          const age = t-drops[i+2];
          if (age>2.5 || age<0 || drops[i]>1260 || drops[i]<285) continue;
          c.strokeStyle = 'rgba(244,255,255,' + (.76-age*.3) + ')';
          c.beginPath();
          c.ellipse(drops[i],drops[i+1],age*76,age*25,0,0,Math.PI*2);
          c.stroke();
        }
      }
      c.fillStyle = '#ffffee';
      for(let i=0;i<(surface?128:400);i++){
        const s = (i*.618034)%1;
        const u = i*317.137%1195+78;
        const v = 545+s*s*382;
        if (u<350 && v>734+u*.5) continue;
        const blink = Math.max(0,Math.sin(i*17+t*(1.7+i%5*.35)));
        const a = blink**6;
        if (a<.035) continue;
        const px=u+8*Math.cos(i+t*.84),py=v+1.6*Math.sin(i+t*1.7);
        const size = a*(4+10*s);
        c.globalAlpha = a*.91;
        c.beginPath(); c.ellipse(px,py,size,1.4,0,0,Math.PI*2); c.fill();
        if(i%6===0){
          c.beginPath(); c.ellipse(px,py,.9,size*.64,0,0,Math.PI*2); c.fill();
        }
      }
      c.restore();
      boat(c,t,env);
    };
  };
})();
