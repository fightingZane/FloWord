(() => {
  "use strict";

  // Coordinates in the original paintings. Each patch follows a contour between
  // two points, with a local depth, tuft count, blade length and prevailing lean.
  const scenes = {
    hills: {
      patches: [
        [0, 697, 260, 759, 70, 12, 124, .41],
        [220, 763, 630, 885, 54, 14, 68, .64],
        [617, 898, 962, 890, 44, 13, 58, .72],
        [935, 895, 1320, 802, 82, 14, 67, .52],
        [1440, 777, 1672, 711, 68, 10, 88, .42],
        [0, 879, 440, 956, 78, 17, 132, .28],
        [440, 958, 1250, 954, 30, 24, 92, .68],
        [1220, 935, 1672, 844, 86, 15, 111, .46],
        [1365, 967, 1672, 947, 21, 11, 126, .23]
      ],
      // x, y, stem length, flower radius, stem lean, gold petals
      flowers: [
        [29, 938, 111, 15, .09], [91, 957, 94, 9, .34, 1],
        [188, 930, 86, 9, -.02, 1], [279, 949, 100, 15, .34],
        [351, 914, 67, 8, .42], [465, 942, 71, 8, .39, 1],
        [543, 952, 57, 7, .63], [981, 944, 73, 6, .46],
        [1203, 940, 101, 10, .43], [1310, 950, 78, 8, .22, 1],
        [1355, 908, 102, 11, .23], [1461, 925, 128, 9, .31, 1],
        [1558, 968, 86, 15, .36], [1646, 927, 69, 11, -.28, 1]
      ],
      // Flight centre, horizontal range, wingspan scale, phase
      flights: [[320, 722, 158, 1, 0], [1214, 793, 111, .74, 3.4]]
    },
    lake: {
      patches: [
        [0, 863, 195, 913, 48, 9, 133, .43],
        [138, 933, 392, 963, 22, 11, 91, .56],
        [0, 958, 235, 957, 14, 10, 104, .19],
        [1397, 948, 1557, 935, 21, 8, 62, .12],
        [1615, 938, 1664, 814, 35, 6, 109, -.36],
        [1550, 961, 1664, 939, 27, 7, 102, -.28]
      ],
      flowers: [
        [14, 947, 99, 11, .25], [105, 953, 57, 9, .16, 1],
        [216, 953, 106, 10, .39], [280, 942, 62, 6, .25, 1],
        [1476, 958, 59, 7, -.13], [1535, 957, 76, 9, -.26, 1],
        [1662, 933, 62, 13, -.22]
      ],
      flights: [[262, 809, 129, .92, 2.9]]
    },
    summit: {
      patches: [
        [0, 761, 127, 801, 30, 8, 112, .38],
        [0, 902, 195, 883, 44, 8, 91, .44],
        [280, 867, 440, 924, 41, 8, 81, .51],
        [425, 939, 737, 964, 16, 12, 79, .75],
        [0, 956, 408, 955, 22, 16, 90, .33]
      ],
      flowers: [
        [11, 871, 95, 9, .12, 1], [47, 948, 88, 12, .06],
        [157, 946, 67, 10, -.07, 1], [214, 953, 88, 9, .43],
        [345, 947, 101, 10, .31, 1], [405, 953, 62, 7, .19]
      ],
      flights: [[433, 744, 112, .9, 1.8]]
    }
  };
  const blades = ["#497e41", "#679835", "#85b13c", "#a6c64a", "#d8df58", "#f3e984"];
  const { sin, cos, PI } = Math;
  let heads;

  // Paint the tiny details only once. Rotate the heads independently of the
  // stems at runtime, so wind can move the tips without distorting the petals.
  function paintHead(kind) {
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = 96;
    const c = canvas.getContext("2d");
    c.translate(48, 48);
    function oval(x, y, w, h, angle, color) {
      c.beginPath();
      c.ellipse(x, y, w, h, angle, 0, PI * 2);
      c.fillStyle = color;
      c.fill();
    }
    if (kind === "oat") {
      c.translate(0, 43);
      c.strokeStyle = "#fff5b6";
      c.lineWidth = 1.6;
      c.beginPath();
      c.moveTo(0, 0);
      c.quadraticCurveTo(0, -50, 12, -86);
      c.stroke();
      for (let i = 0; i < 13; i++) {
        const side = i % 2 ? 1 : -1;
        const x = .066 * i * i + side * 3;
        const y = -5 - 5.5 * i;
        oval(x, y, 2.5, 9, side * .39 + .014 * i, i % 3 ? "#fff5bf" : "#ebbe66");
        oval(x + 1, y - 3, .9, 12, side * .39 + .014 * i, "#fffde4");
      }
    } else {
      const gold = kind === "gold";
      const petals = gold ? 8 : 13;
      for (let i = 0; i < petals; i++) {
        c.rotate(2 * PI / petals);
        oval(0, -24, gold ? 11 : 7.2, 17 + 3 * sin(8 * i), .14, gold ? "#efa72e" : "#d4dfed");
        oval(1, -26, gold ? 9.8 : 6.6, 15 + 3 * sin(8 * i), .14, gold ? "#ffe64f" : "#fffdf1");
        oval(0, -16, 1.4, 10, .09, gold ? "#ffc036" : "#f1edda");
      }
      oval(0, 1, 15, 15, 0, "#b76f23");
      oval(-1, -2, 14, 13, 0, "#f1ac22");
      oval(3, -5, 10, 8, -.2, "#ffda42");
      for (let i = 0; i < 12; i++) {
        oval(10 * cos(i * 2.4), 10 * sin(i * 2.4), 1.5, 1.8, 0, i % 2 ? "#fff68d" : "#e49025");
      }
    }
    return canvas;
  }

  // A fixed seed keeps every root in place across resizes and scene changes.
  function plant(scene) {
    let seed = 27347;
    const random = () => (seed = seed * 16807 % 2147483647) / 2147483647;
    const stems = [];
    for (const [x0, y0, x1, y1, depth, count, length, lean] of scene.patches) {
      for (let i = 0; i < count; i++) {
        const f = (i + random()) / count;
        const x = x0 + (x1 - x0) * f;
        const y = y0 + (y1 - y0) * f + random() * depth;
        const h = length * (.75 + random() * .54);
        const shade = random() * 3;
        const tuft = random() * .42 - .21 + lean;
        for (let j = 0; j < 4; j++) {
          const size = h * (.37 + random() * .53);
          stems.push({
            x: x + random() * 18 - 9, y, h: size,
            lean: tuft + j * .23 - .43 + random() * .22,
            w: size * (.04 + random() * .056), tint: Math.floor(shade + random() * 3),
            phase: random() * 6, kind: "leaf"
          });
        }
        if (random() < .35) {
          stems.push({x, y, h, lean: tuft, phase: random() * 6, kind: "oat", w: h * .33});
        }
      }
    }
    for (const [x, y, h, w, lean, gold] of scene.flowers) {
      stems.push({x, y, h, w, lean, phase: random() * 6, kind: gold ? "gold" : "white"});
    }
    return stems.sort((a, b) => a.y - b.y);
  }

  function sway(c, p, t, env, alpha) {
    const {x, y, h, w, phase, kind} = p;
    const dx = x - env.x, dy = y - h * .8 - env.y;
    const touch = Math.max(0, 1 - (dx * dx + dy * dy) / 38000);
    const wave = sin(t * 2.12 - x * .012 - y * .018);
    const breeze = .19 * wave + .09 * sin(t * 3.48 - x * .023 + y * .012)
      + .04 * sin(t * 5.3 + phase) + .18 * env.wind + .32 * touch * touch;
    const leaf = kind === "leaf";
    const oat = kind === "oat";
    // Two half-length links keep each blade's arc length nearly constant.
    const bend = .68 * Math.tanh(breeze * (leaf ? 1.77 : oat ? 1.56 : .98));
    const base = p.lean * .73 + bend * .45;
    const top = p.lean * 1.29 + bend * 1.57 + (leaf ? .24 : .04);
    const cx = x + .5 * h * sin(base), cy = y - .5 * h * cos(base);
    const tx = cx + .5 * h * sin(top), ty = cy - .5 * h * cos(top);
    c.beginPath();
    c.moveTo(x, y);
    c.quadraticCurveTo(cx, cy, tx, ty);
    if (leaf) {
      c.quadraticCurveTo(cx + w, cy + w * base, x + w * .4, y);
      c.fillStyle = blades[p.tint];
      c.globalAlpha = alpha * (.68 + .1 * wave);
      c.fill();
      if (w > 4) {
        c.strokeStyle = p.tint < 3 ? "#cddd65" : "#fff6a9";
        c.lineWidth = .87;
        c.beginPath();
        c.moveTo(x, y);
        c.quadraticCurveTo(cx, cy, tx, ty);
        c.stroke();
      }
      return;
    }
    c.globalAlpha = alpha * (oat ? .82 : .91);
    c.lineWidth = oat ? 1.25 : 2;
    c.strokeStyle = oat ? "#bdd063" : "#618444";
    c.stroke();
    c.save();
    c.translate(tx, ty);
    if (oat) {
      c.rotate(top);
      c.drawImage(heads.oat, -w * .5, -w * .94, w, w);
    } else {
      c.rotate(bend + .46 * sin(phase) + .09 * sin(4 * t + phase));
      const ry = w * (.86 + .18 * cos(phase + bend));
      c.drawImage(heads[kind], -w * 1.1, -ry * 1.1, w * 2.2, ry * 2.2);
    }
    c.restore();
  }

  function butterfly(c, flight, t) {
    const [x, y, range, scale, phase] = flight;
    const u = t * (.54 + .03 * phase) + phase;
    const wing = sin(25 * t + phase + 2 * sin(3 * t));
    c.save();
    c.translate(x + range * sin(u) + 14 * sin(5.3 * u),
      y + 24 * sin(2.4 * u) + 11 * sin(4.2 * t + phase) + 3 * wing);
    c.rotate(.34 * cos(3 * u) + .2 * sin(t * 3));
    c.scale(scale, scale);
    for (const side of [-1, 1]) {
      c.save();
      c.scale(side * (.6 + .39 * wing + side * .11 * cos(u)), 1);
      c.beginPath();
      c.moveTo(0, 1);
      c.bezierCurveTo(3, -7, 14, -13, 13, -7);
      c.quadraticCurveTo(13, 1, 7, 1);
      c.bezierCurveTo(13, 6, 5, 11, 0, 2);
      c.fillStyle = phase ? "#fffce0" : "#ffdc60";
      c.fill();
      c.strokeStyle = phase ? "#b3a178" : "#c87730";
      c.lineWidth = .9;
      c.stroke();
      c.beginPath();
      c.ellipse(9, -5, 1.6, 2.8, .6, 0, PI * 2);
      c.fillStyle = phase ? "#ffe4a4" : "#fff7c7";
      c.fill();
      c.restore();
    }
    c.fillStyle = "#825731";
    c.beginPath();
    c.ellipse(0, .6, 1, 4, 0, 0, PI * 2);
    c.fill();
    c.restore();
  }

  window.drawMeadow = (ctx, scene, t, env) => {
    const meadow = scenes[scene];
    if (!meadow) return;
    heads ??= {oat: paintHead("oat"), white: paintHead("white"), gold: paintHead("gold")};
    meadow.stems ??= plant(meadow);
    const alpha = ctx.globalAlpha;
    ctx.save();
    ctx.imageSmoothingEnabled = true;
    ctx.imageSmoothingQuality = "medium";
    for (const stem of meadow.stems) sway(ctx, stem, t, env, alpha);
    ctx.globalAlpha = alpha;
    for (const flight of meadow.flights) butterfly(ctx, flight, t);
    ctx.restore();
  };
})();
