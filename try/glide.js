(() => {
  "use strict";
  const { sin, cos, PI } = Math;
  const turn = 2 * PI;
  // Coordinates refer to the collar and the hairline in each original painting.
  const travelers = {
    hills:  { neckX: 1408, neckY: 604, hairX: 1414, hairY: 587, scale: 1, phase: 0 },
    lake:   { neckX: 1428, neckY: 598, hairX: 1434, hairY: 580, scale: .94, phase: 1.6 },
    summit: { neckX: 218, neckY: 649, hairX: 214, hairY: 638, scale: -.64, phase: 3.1 }
  };

  // One broad, sunlit upper wing and a cooler inner row of flight feathers.
  // The wrist trails the shoulder through each stroke, folding on the upstroke.
  function wing(ctx, side, beat, power, yaw) {
    const lift = .39 + power * .83 * sin(beat);
    const bend = -.13 + power * .8 * sin(beat - .67);
    const span = side * (1 + side * yaw * .18);
    const wristX = span * (16 - 3 * lift * lift);
    const wristY = -16 * lift;
    const tipX = wristX + span * (17 - 5 * bend * bend);
    const tipY = wristY - 15 * bend;
    ctx.beginPath();
    ctx.moveTo(0, 0);
    ctx.bezierCurveTo(wristX * .35, wristY * .6 - 3, wristX * .75, wristY - 2,
      wristX, wristY - 2);
    ctx.quadraticCurveTo(wristX + 7 * span, wristY - 2, tipX, tipY);
    ctx.quadraticCurveTo(tipX - span * 8, tipY + 3, wristX, wristY + 2);
    ctx.quadraticCurveTo(wristX * .6, wristY + 4, 0, 2);
    ctx.fillStyle = side * yaw > 0 ? "#fffdf2" : "#fffaf1";
    ctx.fill();
    ctx.beginPath();
    ctx.moveTo(0, 1);
    ctx.quadraticCurveTo(wristX * .7, wristY + 1, wristX, wristY + .4);
    ctx.lineTo(tipX, tipY);
    ctx.quadraticCurveTo(tipX - span * 8, tipY + 4, wristX, wristY + 2.7);
    ctx.quadraticCurveTo(wristX * .6, wristY + 4, 0, 2.7);
    ctx.fillStyle = "#bed9ec";
    ctx.fill();
  }

  function gull(ctx, beat, power, yaw) {
    wing(ctx, -1, beat, power, yaw);
    wing(ctx, 1, beat + .09, power, yaw);
    ctx.beginPath();
    ctx.moveTo(-yaw * 10 - 2, 3);
    ctx.lineTo(-yaw * 10 + 2, 4.5);
    ctx.quadraticCurveTo(yaw * 2, 4.5, yaw * 7, 1.4);
    ctx.lineTo(yaw * 10, .5);
    ctx.quadraticCurveTo(yaw * 6, -3.5, 0, -1.5);
    ctx.closePath();
    ctx.fillStyle = "#fffdf1";
    ctx.fill();
  }

  // Birds share a sweeping arc above each shore. Lag and individual lift vary
  // the formation while depth controls size and the amount of atmospheric haze.
  function flock(ctx, t, env, right, height, period, start, count) {
    for (let i = 0; i < count; ++i) {
      const seed = i * 2.7 + start;
      const angle = turn * t / period + start - i * .32 + .052 * sin(t * .85 + seed);
      const depth = .5 + .5 * cos(angle);
      const yaw = (right ? -1 : 1) * cos(angle);
      const inset = 227 + (211 - i * 18) * sin(angle) + 14 * sin(t * .9 + seed);
      const x = right ? 1664 - inset : inset;
      const y = height + 93 * cos(angle) - 58 * sin(angle) + 22 * sin(seed)
        + 12 * sin(1.3 * t + seed) - 17 * env.wind - 38 * env.progress;
      const distance = Math.hypot(env.x - x, env.y - y);
      const evade = Math.max(0, 1 - distance / 175) ** 2;
      const beat = (13.3 + i * .63) * t + seed;
      const power = .05 + .9 * Math.min(1, Math.max(0, 1.9 * sin(1.49 * t + seed) + .43) + evade);
      const size = (.41 + .72 * depth) * (1 - i * .094);
      ctx.save();
      ctx.translate(x, y + 2.5 * power * sin(beat - .6) - 52 * evade);
      ctx.rotate((right ? -1 : 1) * (.44 * sin(angle) + .09 * sin(2.2 * t + seed) - evade * .46));
      ctx.scale(size, size);
      ctx.globalAlpha *= .66 + .34 * depth;
      gull(ctx, beat, power, yaw);
      ctx.restore();
    }
  }

  // The scarf's two tails share a fixed knot. A travelling wave grows toward
  // the hems, with a second, shorter wave catching the trailing edge.
  function ribbon(ctx, t, gust, back) {
    const length = (back ? 56 : 81) + 12 * gust;
    const phase = 4.8 * t + .58 * sin(2.1 * t) + (back ? 1.1 : 0);
    const edge = u => u * ((back ? 16 : 8) - 11 * gust
      + (8 + 5 * gust) * sin(phase - 7.3 * u) + 3 * sin(7.6 * t - 12 * u));
    const thickness = back ? 5 : 7;
    const cloth = ctx.createLinearGradient(0, 0, length, 0);
    cloth.addColorStop(0, back ? "#b65a0d00" : "#df850d00");
    for (let i = 1; i <= 8; i++) {
      const light = .5 + .5 * cos(phase - 7.3 * i / 8);
      cloth.addColorStop(i / 8, back
        ? `rgb(220,${112 + Math.round(36 * light)},18)`
        : `rgb(255,${156 + Math.round(51 * light)},${21 + Math.round(35 * light)})`);
    }
    ctx.beginPath();
    ctx.moveTo(-4, -1);
    for (let i = 1; i <= 24; i++) ctx.lineTo(length * i / 24, edge(i / 24));
    ctx.lineTo(length - 2, edge(1) + thickness * .44);
    ctx.lineTo(length, edge(1) + thickness);
    for (let i = 23; i >= 0; i--) {
      const u = i / 24;
      ctx.lineTo(length * u, edge(u) + thickness * (.84 + .16 * sin(phase - 7.3 * u)));
    }
    ctx.closePath();
    ctx.fillStyle = cloth;
    ctx.fill();
    ctx.beginPath();
    ctx.moveTo(length / 8, edge(1 / 8) + .5);
    for (let i = 4; i <= 24; i++) ctx.lineTo(length * i / 24, edge(i / 24) + .5);
    ctx.strokeStyle = back ? "#f8b42d" : "#ffea86";
    ctx.lineWidth = .95;
    ctx.stroke();
  }

  function traveler(ctx, pose, t, env) {
    const { neckX, neckY, hairX, hairY, scale, phase } = pose;
    const nearby = Math.max(0, 1 - Math.hypot(env.x - neckX, env.y - neckY) / 185);
    const gust = .27 + .19 * sin(t * 1.7 + phase) + .56 * env.wind + .32 * nearby;
    t += phase;
    ctx.save();
    ctx.translate(neckX, neckY);
    ctx.scale(scale, Math.abs(scale));
    ribbon(ctx, t, gust, true);
    ribbon(ctx, t, gust, false);
    ctx.restore();
    ctx.save();
    ctx.translate(hairX, hairY);
    ctx.scale(scale, Math.abs(scale));
    const hair = ctx.createLinearGradient(-3, 0, 29, 0);
    hair.addColorStop(0, "#0b101600");
    hair.addColorStop(.34, "#10151b");
    hair.addColorStop(1, "#18191cbd");
    ctx.fillStyle = hair;
    for (let i = 0; i < 6; i++) {
      const root = (i - 2.5) * 2.1;
      const length = 24 + 8 * sin(2.4 * i) + 5 * gust;
      const wave = 6.1 * t + i * .87 + .63 * sin(t * 2.1);
      const lift = (5 + 3 * gust) * sin(wave - 1.7) - 6 * gust;
      const curl = 4.8 * sin(wave);
      const width = i === 0 || i === 5 ? 1.3 : 2.7;
      ctx.beginPath();
      ctx.moveTo(-3, root);
      ctx.bezierCurveTo(9, root + curl, length - 5, root + lift - 6, length, root + lift);
      ctx.bezierCurveTo(length - 6, root + lift - 4.6, 10, root + curl + width, -3, root + width);
      ctx.fill();
    }
    ctx.restore();
  }

  window.drawGlide = (ctx, scene, t, env) => {
    const pose = travelers[scene];
    if (!pose) return;
    if (scene === "hills") {
      flock(ctx, t, env, false, 267, 14, 1.03, 4);
      flock(ctx, t, env, true, 382, 18, -.27, 3);
    } else if (scene === "summit") {
      flock(ctx, t, env, false, 425, 16, .65, 3);
      flock(ctx, t, env, true, 252, 13, 1.42, 4);
    }
    traveler(ctx, pose, t, env);
  };
})();
