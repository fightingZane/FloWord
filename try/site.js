"use strict";

const one = (selector, parent = document) => parent.querySelector(selector);
const all = (selector, parent = document) => [...parent.querySelectorAll(selector)];
const showIcon = (button, symbol) => one("use", button).setAttribute("href", "#" + symbol);
const setLabel = (button, label) => {
  button.title = label;
  button.setAttribute("aria-label", label);
};
const sentence = one("#sentence");
const pronunciation = one("#pronunciation");
const hear = one("#hear-word");
const speech = window.speechSynthesis;
let speechJob, voiceTimer, waitForVoices;
function stopWord() {
  pronunciation.pause();
  clearTimeout(voiceTimer);
  if (waitForVoices) speech?.removeEventListener("voiceschanged", waitForVoices);
  waitForVoices = undefined;
  if (speechJob) {
    speechJob = undefined;
    speech.cancel();
  }
  hear.classList.remove("speaking");
}
function silence() {
  sentence.pause();
  stopWord();
}

const notice = one(".notice");
let noticeTimer;
function notify(text) {
  clearTimeout(noticeTimer);
  notice.textContent = text;
  notice.hidden = false;
  noticeTimer = setTimeout(() => { notice.hidden = true; }, 2100);
}

// 这是固定例句的本地示范。点词和收藏都不访问服务，也不会修改桌面词本。
const meanings = {
  every: ["每一", "限定词", "修饰单数名词 journey，指每一段旅程。"],
  journey: ["旅程", "名词", "和 Every 组成主语，指一段从起点到终点的经历。"],
  begins: ["开始", "动词", "主语是单数，begin 在这里变成 begins。"],
  with: ["以……开始", "介词", "与 begins 搭配，引出旅程的第一步。"],
  a: ["一", "冠词", "和 single 一起限定可数名词 step。"],
  single: ["单独的", "形容词", "修饰 step，强调迈出一步就够了。"],
  step: ["一步", "名词", "这里既指脚步，也指开始行动的第一步。"],
};
const tip = one("#word-tip");
const sounds = { every:"ˈevri", journey:"ˈdʒɝːni", begins:"bɪˈɡɪnz", with:"wɪð", a:"ə", single:"ˈsɪŋɡəl", step:"step" };
const words = all("#reading .phrase button");
let activeWord, leaveTimer;
function hideTip() {
  stopWord();
  clearTimeout(leaveTimer);
  if (activeWord) activeWord.setAttribute("aria-expanded", "false");
  tip.hidden = true;
  activeWord = null;
}
function placeTip() {
  if (!activeWord) return;
  const ref = activeWord.getBoundingClientRect();
  const card = tip.offsetParent.getBoundingClientRect();
  const center = ref.left + ref.width / 2 - card.left;
  const x = Math.max(6, Math.min(center - tip.offsetWidth / 2, card.width - tip.offsetWidth - 8));
  const below = ref.top < tip.offsetHeight + 18;
  tip.classList.toggle("under", below);
  tip.style.left = x + "px";
  tip.style.top = (below ? ref.bottom + 12 : ref.top - tip.offsetHeight - 12) - card.top + "px";
  tip.style.setProperty("--pin", (center - x) + "px");
}
function showWord(word) {
  const toggle = activeWord === word;
  hideTip();
  if (toggle) return;
  notice.hidden = true;
  activeWord = word;
  const key = word.textContent.toLowerCase();
  const [gloss, kind, usage] = meanings[key];
  one("strong", tip).textContent = word.textContent;
  one(".sound-mark", tip).textContent = "/" + sounds[key] + "/";
  one(".gloss", tip).textContent = kind + " · " + gloss;
  one(".usage", tip).textContent = usage;
  one(".voice-error", tip).hidden = true;
  setLabel(hear, "听 " + key + " 的发音");
  tip.hidden = false;
  word.setAttribute("aria-expanded", "true");
  placeTip();
}
function waitForPointer(event) {
  if (event.pointerType !== "mouse") return;
  clearTimeout(leaveTimer);
  leaveTimer = setTimeout(hideTip, 140);
}
for (const word of words) {
  word.setAttribute("aria-controls", tip.id);
  word.setAttribute("aria-expanded", "false");
  word.addEventListener("click", () => showWord(word));
  word.addEventListener("keydown", event => {
    if (word === activeWord && event.key === "Tab" && !event.shiftKey) {
      event.preventDefault();
      hear.focus({preventScroll:true});
    }
  });
  word.addEventListener("pointerenter", () => { if (activeWord === word) clearTimeout(leaveTimer); });
  word.addEventListener("pointerleave", event => { if (activeWord === word) waitForPointer(event); });
}
tip.addEventListener("pointerenter", () => clearTimeout(leaveTimer));
tip.addEventListener("pointerleave", waitForPointer);
function closeOutside(event) {
  if (event.target !== activeWord && !tip.contains(event.target)) hideTip();
}
document.addEventListener("pointerdown", closeOutside);
document.addEventListener("focusin", closeOutside);
document.addEventListener("keydown", event => {
  if (event.key === "Escape" && activeWord) {
    activeWord.focus({preventScroll: true});
    hideTip();
  }
});
window.addEventListener("resize", placeTip);

// 波形取自随页面提供的原句朗读，每根线对应相同的时间区间。
const levels = [5,9,17,24,26,25,17,15,27,32,29,21,11,16,20,23,26,29,30,27,27,27,27,26,26,19,12,21,27,23,12,14,21,27,24,24,25,21,10,10,10,19,23,19,12,23,24,21,12,9,9,10,17,26,27,28,26,22,22,26,27,24,15,10,9,8,7,11,24,26,25,23,22,23,14,7,6,8,8,7,6,5,5,5];
const bars = levels.map(height => {
  const bar = document.createElement("i");
  bar.style.height = height + "px";
  one(".wave").append(bar);
  return bar;
});
const seek = one("#seek");
const play = one(".play");
function progress() {
  if (!sentence.duration) return;
  const fraction = sentence.currentTime / sentence.duration;
  seek.value = Math.round(fraction * seek.max);
  const stamp = t => "0:" + String(Math.round(t)).padStart(2,"0");
  one(".player time").textContent = stamp(sentence.currentTime) + " / " + stamp(sentence.duration);
  seek.setAttribute("aria-valuetext", Math.round(fraction * 100) + "%");
  bars.forEach((bar, i) => bar.classList.toggle("heard", i / bars.length < fraction));
}
async function startAudio(audio) {
  try { await audio.play(); }
  catch (error) { if (error.name !== "AbortError") notify("无法播放，请检查音频文件是否完整"); }
}
play.onclick = () => {
  stopWord();
  if (sentence.paused) startAudio(sentence);
  else sentence.pause();
};
// 仅朗读示例中的固定词。只选本机英语声音，不把页面或用户选词交给云端。
function speakWord(key) {
  function unavailable() {
    stopWord();
    const error = one(".voice-error", tip);
    error.textContent = "本机英语发音不可用，可安装英语语音或听下方原句。";
    error.hidden = false;
    placeTip();
  }
  if (!speech || !window.SpeechSynthesisUtterance) return unavailable();
  function tryVoice() {
    const voices = speech.getVoices().filter(voice => voice.localService && /^en(?:[-_]|$)/i.test(voice.lang));
    const voice = voices.find(v => /^en[-_]US$/i.test(v.lang)) || voices[0];
    if (!voice) return false;
    stopWord();
    const job = new SpeechSynthesisUtterance(key);
    speechJob = job;
    job.voice = voice;
    job.lang = voice.lang;
    job.rate = .86;
    hear.classList.add("speaking");
    job.onend = () => { if (speechJob === job) { speechJob = undefined; hear.classList.remove("speaking"); } };
    job.onerror = () => { if (speechJob === job) unavailable(); };
    try { speech.speak(job); } catch { unavailable(); }
    return true;
  }
  if (tryVoice()) return;
  // 部分浏览器要等 voiceschanged 才能取得本机语音列表。
  waitForVoices = tryVoice;
  speech.addEventListener("voiceschanged", waitForVoices);
  voiceTimer = setTimeout(() => { if (!tryVoice()) unavailable(); }, 1300);
}
hear.onclick = async () => {
  if (!activeWord) return;
  const word = activeWord;
  const key = word.textContent.toLowerCase();
  silence();
  one(".voice-error", tip).hidden = true;
  if (key !== "journey") return speakWord(key);
  try {
    pronunciation.currentTime = 0;
    await pronunciation.play();
  } catch (error) {
    if (activeWord === word && error.name !== "AbortError") speakWord(key);
  }
};
pronunciation.onplay = () => hear.classList.add("speaking");
pronunciation.onpause = () => hear.classList.remove("speaking");
speech?.getVoices();
for (const event of ["play", "pause", "ended"]) {
  sentence.addEventListener(event, () => {
    showIcon(play, sentence.paused ? "play" : "pause");
    setLabel(play, sentence.paused ? "播放原句" : "暂停播放");
  });
}
for (const event of ["loadedmetadata", "timeupdate", "seeked"]) sentence.addEventListener(event, progress);
progress();
seek.oninput = () => {
  if (sentence.duration) sentence.currentTime = sentence.duration * seek.value / seek.max;
  progress();
};
const rates = [1,.8,.6,1.25];
one("#speed").onclick = event => {
  const rate = rates[(rates.indexOf(sentence.playbackRate) + 1) % rates.length];
  sentence.playbackRate = rate;
  event.currentTarget.textContent = (rate === 1 ? "1.0" : rate) + "×";
  setLabel(event.currentTarget, "当前 " + rate + " 倍速，点击切换");
};
one("#loop").onclick = event => {
  sentence.loop = !sentence.loop;
  event.currentTarget.setAttribute("aria-pressed", sentence.loop);
  setLabel(event.currentTarget, sentence.loop ? "关闭循环" : "循环播放");
};
one("#save").onclick = event => {
  const button = event.currentTarget;
  const saved = button.getAttribute("aria-pressed") !== "true";
  button.setAttribute("aria-pressed", saved);
  setLabel(button, saved ? "取消收藏示例" : "收藏示例原句");
  notify(saved ? "已在本页收藏，可以试试填空" : "已取消示例收藏");
};

const practice = one("#practice");
const quiz = one("#quiz");
const choices = all(".choices button");
practice.onclick = () => {
  hideTip();
  notice.hidden = true;
  const testing = quiz.hidden;
  quiz.hidden = !testing;
  one("#reading").hidden = testing;
  practice.firstChild.textContent = testing ? "回到原句 " : "试试填空 ";
  one("#prompt span").textContent = testing ? "哪个词表示「旅程」？" : "点任意单词看释义";
  showIcon(one("#prompt"), testing ? "book" : "tap");
  one("#gap").textContent = "_____";
  one("#feedback").textContent = "";
  for (const button of choices) delete button.dataset.state;
};
for (const button of choices) {
  button.onclick = () => {
    const correct = button.textContent === "journey";
    for (const choice of choices) delete choice.dataset.state;
    button.dataset.state = correct ? "right" : "wrong";
    one("#gap").textContent = correct ? "journey" : "_____";
    one("#feedback").textContent = correct ? "答对了！每一段旅程，都始于脚下的第一步。"
      : button.textContent === "passenger" ? "passenger 是乘客，再试一次。" : "footprint 是脚印，再试一次。";
  };
}

const previews = {
  home: "在首页查词、框选屏幕，或者用一句话猜词义。",
  words: "第二个 can 在这里是动词，表示把桃子装罐。示例使用本地模拟回答。",
  live: "跟随电脑声音或字幕文件。拖动字幕条，移入后切换语言、调整不透明度。",
  pdf: "左边保留 PDF 原页，右边按段翻译。可另存译文，原文件保持不变。",
  review: "用收藏的原句复习，选出这个词在句子里的意思。",
};
function selectShot(key) {
  const img = one(".shot img");
  img.src = "assets/" + key + (key === "pdf" ? ".jpg" : ".png");
  img.alt = "FloWord 桌面版截图。" + previews[key];
  one("figcaption").textContent = previews[key];
  all("[data-shot]").forEach(button => button.setAttribute("aria-pressed", button.dataset.shot === key));
}
function platform(key) {
  one("#windows-steps").hidden = key !== "windows";
  one("#extension-steps").hidden = key !== "extension";
  all("[data-platform]").forEach(button => button.setAttribute("aria-pressed", button.dataset.platform === key));
}
function openPanel(name) {
  silence();
  hideTip();
  if (name === "preview") openExamples();
  else platform(name === "extension" ? "extension" : "windows");
  const dialog = one(name === "preview" ? "#preview" : "#install");
  dialog.showModal();
  dialog.scrollTop = 0;
}
for (const button of all("[data-open]")) button.onclick = () => openPanel(button.dataset.open);
for (const button of all("[data-platform]")) button.onclick = () => platform(button.dataset.platform);
for (const button of all("[data-shot]")) button.onclick = () => selectShot(button.dataset.shot);
for (const dialog of all("dialog")) {
  one(".close",dialog).onclick = () => dialog.close();
  dialog.addEventListener("click", event => {
    if (event.target !== dialog) return;
    const rect = dialog.getBoundingClientRect();
    if (event.clientX < rect.left || event.clientX > rect.right || event.clientY < rect.top || event.clientY > rect.bottom) dialog.close();
  });
}
document.addEventListener("visibilitychange", () => {
  if (document.hidden) { silence(); hideTip(); }
});

// 风景模式沿用原来的四幅插画。首屏只下载山坡图，动画在用户打开后按需加载。
const viewer = one("#viewfinder");
const watch = one(".watch");
const still = one(".still");
const reducedMotion = matchMedia("(prefers-reduced-motion: reduce)");
let sceneryAssets, currentScene = one(".scene.current"), paused = false, requestId = 0;
function loadEffects() {
  if (!sceneryAssets) {
    sceneryAssets = Promise.all(["meadow","glide","woodland","water","scenery"].map(name =>
      new Promise((resolve, reject) => {
        const script = document.createElement("script");
        script.src = name + ".js?v=9";
        script.onload = resolve;
        script.onerror = reject;
        document.head.append(script);
      })));
  }
  return sceneryAssets;
}
async function showScene(key) {
  const request = ++requestId;
  const scene = one('[data-scene="' + key + '"]');
  if (!one("img", scene)) {
    const image = new Image();
    image.alt = "";
    image.src = "assets/" + key + ".webp";
    scene.prepend(image);
  }
  try { await one("img",scene).decode(); }
  catch { return; }
  if (viewer.hidden || request !== requestId) return;
  currentScene.classList.remove("current");
  scene.classList.add("current");
  currentScene = scene;
  for (const button of all("[data-view]")) button.setAttribute("aria-pressed", button.dataset.view === key);
  if (reducedMotion.matches) {
    window.paintScenery?.(null, false);
    return;
  }
  try {
    await loadEffects();
    if (!viewer.hidden && request === requestId) window.paintScenery(scene,!paused);
  } catch { still.hidden = true; }
}
function toggleScenery(open) {
  silence();
  hideTip();
  viewer.hidden = !open;
  document.documentElement.classList.toggle("scenic",open);
  for (const part of all("header,main,footer")) part.inert = open;
  if (open) {
    one(".back-to-site").focus({preventScroll:true});
    showScene("hills");
  } else {
    requestId++;
    window.paintScenery?.(null,false);
    currentScene.classList.remove("current");
    currentScene = one(".sky");
    currentScene.classList.add("current");
    watch.focus({preventScroll:true});
    if (location.protocol !== "file:" && new URLSearchParams(location.search).has("view")) {
      const url = new URL(location.href);
      url.searchParams.delete("view");
      history.replaceState(history.state,"",url);
    }
  }
}
watch.onclick = () => toggleScenery(true);
one(".back-to-site").onclick = () => toggleScenery(false);
for (const button of all("[data-view]")) button.onclick = () => showScene(button.dataset.view);
still.onclick = () => {
  paused = !paused;
  showIcon(still,paused ? "play" : "pause");
  setLabel(still,paused ? "播放风景动画" : "暂停风景动画");
  window.paintScenery?.(currentScene,!paused);
};
document.addEventListener("keydown", event => {
  if (!viewer.hidden && event.key === "Escape") toggleScenery(false);
});
reducedMotion.addEventListener("change", () => {
  if (!viewer.hidden) showScene(currentScene.dataset.scene);
});
if (new URLSearchParams(location.search).get("view") === "scenery") toggleScenery(true);
if (["#preview","#install","#extension"].includes(location.hash))
  window.addEventListener("DOMContentLoaded", () => openPanel(location.hash.slice(1)), { once:true });
