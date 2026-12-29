(() => {
  "use strict";
  const {sin, cos, PI, min, max} = Math;
  const turn = 2 * PI;
  const clamp = n => max(0, min(1, n));
  let seed = 98531;
  function random() {
    seed = Math.imul(seed, 1664525) + 1013904223 >>> 0;
    return seed / 4294967296;
  }

  // Paint small reusable brush textures once. Only their transforms change during a frame.
  function texture(width, height, paint) {
    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    paint(canvas.getContext("2d"));
    return canvas;
  }

  const leaves = [
    ["#235c3c", "#498341", "#96b935"],
    ["#40712b", "#71a133", "#bbd84a"],
    ["#62902a", "#a5c92f", "#e8ec62"],
    ["#89ac2d", "#d8de45", "#fff38b"],
    ["#b89425", "#f5c339", "#fff59f"]
  ].map(([shade, mid, sun]) => texture(112, 72, c => {
    const paint = c.createLinearGradient(16, 52, 76, 8);
    paint.addColorStop(0, shade);
    paint.addColorStop(.53, mid);
    paint.addColorStop(1, sun);
    c.fillStyle = paint;
    c.beginPath();
    c.moveTo(11, 36);
    c.quadraticCurveTo(20, 12, 43, 12);
    c.lineTo(40, 9);
    c.quadraticCurveTo(52, 6, 71, 15);
    c.lineTo(69, 11);
    c.quadraticCurveTo(87, 20, 109, 30);
    c.quadraticCurveTo(91, 33, 76, 49);
    c.lineTo(77, 45);
    c.quadraticCurveTo(64, 57, 48, 59);
    c.lineTo(50, 55);
    c.quadraticCurveTo(28, 63, 11, 36);
    c.fill();
    c.strokeStyle = "#637227";
    c.lineWidth = 2.8;
    c.beginPath();
    c.moveTo(0, 36);
    c.lineTo(14, 36);
    c.stroke();
    c.beginPath();
    c.moveTo(13, 36);
    c.quadraticCurveTo(53, 22, 103, 30);
    c.strokeStyle = "#fffaca9e";
    c.lineWidth = 1.7;
    c.stroke();
    c.fillStyle = "#fffdc629";
    c.fill();
    c.beginPath();
    for (let i = 0; i < 4; i++) {
      const x = 24 + i * 13, y = 32 - i * 1.5;
      c.moveTo(x, y);
      c.quadraticCurveTo(x + 6, y - 9, x + 14, 15);
      c.moveTo(x, y);
      c.quadraticCurveTo(x + 9, y + 9, x + 12, 49 - i);
    }
    c.lineWidth = 1.2;
    c.strokeStyle = "#fffac66b";
    c.stroke();
    for (let i = 0; i < 50; i++) {
      c.fillStyle = i % 3 ? "#ffffbe31" : "#33552022";
      c.fillRect(26 + random() * 52, 17 + random() * 25, 2 + random() * 5, 2.5);
    }
  }));

  function leaf(ctx, image, x, y, length, angle, fold) {
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(angle);
    ctx.scale(1, fold);
    const height = length * 72 / 112;
    ctx.drawImage(image, 0, -height / 2, length, height);
    ctx.restore();
  }

  // Each shoot starts inside foliage in the source artwork. Horizontal lengths are signed.
  function shoot(x, y, dx, dy, sag, size, count) {
    const buds = [];
    for (let i = 0; i < count; i++) {
      const u = (i + .7) / count;
      for (const side of [-1, 1]) {
        const tone = min(3, Math.floor(u * 1.9 + random() * 2 + (side < 0 ? .45 : 0)));
        buds.push({
          u: u + random() * .03, image: leaves[tone],
          angle: side * (.52 + random() * .77) + .21,
          size: size * (.76 + random() * .54), phase: random() * turn
        });
      }
    }
    buds.push({u: 1, image: leaves[3], angle: -.08, size, phase: 0});
    return {x, y, dx, dy, sag, buds};
  }
  const canopies = {
    lake: [
      shoot(8, 32, 112, 132, 24, 34, 5),
      shoot(99, 77, 210, 48, 34, 36, 7),
      shoot(264, 1, 188, 43, 17, 34, 6),
      shoot(1640, 28, -91, 99, 36, 34, 5),
      shoot(1577, 26, -187, 42, 6, 37, 6)
    ],
    desk: [
      shoot(102, 73, 68, 183, 11, 32, 6),
      shoot(211, 55, 164, 103, 20, 33, 6),
      shoot(343, 84, 115, 120, 56, 31, 6),
      shoot(407, 36, 143, 88, 41, 34, 5),
      shoot(512, 7, 163, 34, 19, 29, 6),
      shoot(1217, 18, -160, 61, 4, 30, 6),
      shoot(1335, 52, -156, 87, 36, 36, 6),
      shoot(1384, 70, -43, 113, 36, 31, 5),
      shoot(1531, 92, -131, 82, 45, 32, 5),
      shoot(1599, 113, -73, 137, 23, 33, 5)
    ]
  };

  function breeze(t, x) {
    const a = t * 1.64 - x * .008;
    return sin(a) * (.62 + .28 * sin(t * .93)) + .24 * sin(a * 2.16 + .8) + .16 * sin(t * 4.7 - x * .021);
  }

  function canopy(ctx, branches, t, env, alpha) {
    for (const b of branches) {
      const sign = Math.sign(b.dx);
      const dx = b.x + b.dx - env.x, dy = b.y + b.dy - env.y;
      const touch = clamp(1 - (dx * dx + dy * dy) / 44000);
      const sway = breeze(t, b.x) * (1 + .65 * env.wind) + env.wind * .72;
      const endX = Math.abs(b.dx) + sign * (sway * (5 + b.dy * .08) + dx * touch * .24);
      const endY = b.dy - sign * sway * 16 + dy * touch * .2;
      const bend = b.dy / 2 + b.sag + 4 * sin(t * 2.2 + b.x);
      ctx.save();
      ctx.translate(b.x, b.y);
      ctx.scale(sign, 1);
      ctx.globalAlpha = alpha * .87;
      ctx.beginPath();
      ctx.moveTo(0, 0);
      ctx.quadraticCurveTo(endX / 2, bend, endX, endY);
      ctx.quadraticCurveTo(endX / 2, bend + 2, 0, 3.5);
      ctx.fillStyle = "#615932";
      ctx.fill();
      // Place every petiole on the moving quadratic and rotate it relative to the tangent.
      for (const bud of b.buds) {
        const u = bud.u, v = 1 - u;
        const flutter = sin(t * 4.15 + bud.phase + u * 4);
        const tangent = Math.atan2(2 * (v * bend + u * (endY - bend)), endX);
        const angle = tangent + bud.angle + flutter * .14 - sign * sway * (.16 + u * .24);
        const fold = .79 + .19 * sin(bud.phase + t * 3 + sway) + .1 * flutter;
        ctx.globalAlpha = alpha * (.91 + flutter * .08);
        leaf(ctx, bud.image, endX * u, 2 * u * v * bend + u * u * endY, bud.size, angle, fold);
      }
      ctx.restore();
    }
  }

  // Soft stamps in table perspective, grouped around the existing pools of light.
  function stamp(color, edge) {
    return texture(96, 96, c => {
      const g = c.createRadialGradient(48, 48, 0, 48, 48, 48);
      g.addColorStop(0, color);
      g.addColorStop(edge, color + "ae");
      g.addColorStop(1, color + "00");
      c.fillStyle = g;
      c.fillRect(0, 0, 96, 96);
    });
  }
  const sun = stamp("#fff3ad", .58);
  const shade = stamp("#502d30", .48);
  const vapor = stamp("#fffef8", .24);
  const patches = [[397, 787], [518, 723], [589, 862], [853, 914], [1008, 842],
    [1140, 742], [1388, 819], [1624, 901]].flatMap(([x, y]) =>
    Array.from({length: 15}, (_, i) => ({
      x: x + random() * 276 - 138, y: y + random() * 119 - 60,
      width: 45 + random() * 83, light: i >= 5, phase: random() * turn
    }))
  );
  function deskLight(ctx, t, env, alpha) {
    ctx.save();
    ctx.beginPath();
    ctx.rect(0, 687, 1672, 254);
    ctx.clip();
    for (const p of patches) {
      const wave = breeze(t, p.x + p.y * .53) * (1 + env.wind * .5);
      const flicker = sin(t * 2.21 + wave + p.phase);
      const x = p.x + 25 * wave + 9 * flicker;
      const y = p.y + 8 * sin(p.phase + t * 1.4) - wave * 6;
      const w = p.width * (1 + flicker * .25) * (p.light ? 1 : 1.8);
      const h = w * (.24 + .05 * cos(p.phase + wave));
      ctx.globalAlpha = alpha * (p.light ? .34 : .19) * (.69 + flicker * .31);
      ctx.drawImage(p.light ? sun : shade, x - w / 2, y - h / 2, w, h);
    }
    ctx.restore();
  }

  function steam(ctx, t, env, alpha) {
    for (let i = 0; i < 3; i++) {
      const a = t * 2 + i * 2.15;
      for (let j = 0; j < 39; j++) {
        const u = j / 39;
        const x = 1523 + i * 18 + u * (20 + env.wind * 27 + 17 * sin(a - u * 6)) + 5 * cos(a - u * 11);
        const y = 628 - u * (115 + 13 * sin(a));
        const r = 4 + 17 * u + 2 * cos(a - u * 9);
        ctx.globalAlpha = alpha * .28 * (1 - u) * min(1, u * 12) * (.74 + .26 * sin(a - u * 10));
        ctx.drawImage(vapor, x - r, y - r, 2 * r, 2 * r);
      }
    }
  }

  // A leaf drifts sideways as it rolls. Fade before the table or water to keep the traveler clear.
  function drift(ctx, t, env, desk, alpha) {
    const count = desk ? 10 : 7;
    for (let i = 0; i < count; i++) {
      const right = i % 2;
      const u = (t / (7 + i % 4) + i * .38197 + env.progress * .08) % 1;
      const a = u * turn * 2 + i * 1.67;
      const base = right ? 1360 + i * 23 : 95 + i * 32;
      const x = base + (right ? -85 : 104) * u + 94 * sin(a) + 29 * sin(1.75 * a) + env.wind * 49;
      const y = 40 + u * (desk ? 681 : 518) + 23 * cos(a * 2);
      const distance = (x - env.x) ** 2 + (y - env.y) ** 2;
      const push = clamp(1 - distance / 22500);
      const roll = cos(2.6 * a + i);
      const size = 17 + i * 7 % 20;
      const depth = y + (y - env.y) * push;
      const fade = clamp(((desk ? 666 : 525) - depth) / 72);
      if (!fade) continue;
      ctx.globalAlpha = alpha * .92 * clamp(u * 10) * clamp((1 - u) * 6) * fade;
      leaf(ctx, leaves[2 + i % 3], x + (x - env.x) * push, depth, size, .7 * a + sin(a) + push, roll);
    }
  }

  window.drawWoodland = (ctx, scene, t, env) => {
    const branches = canopies[scene];
    if (!branches) return;
    const alpha = ctx.globalAlpha;
    ctx.save();
    if (scene === "desk") {
      deskLight(ctx, t, env, alpha);
      steam(ctx, t, env, alpha);
    }
    drift(ctx, t, env, scene === "desk", alpha);
    canopy(ctx, branches, t, env, alpha);
    ctx.restore();
  };
})();
