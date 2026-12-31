"use strict";

// 演示只修改当前对话框中的样例，不读取真实的字幕、PDF、词本或服务配置。
const exampleCaptions = {
  captions: "点左上的按钮切换字幕风格，拖动滑块调节译文字号。",
  document: "点右侧段落看译文，或展开下方的框选提问示例。",
  dictionary: "点词条切换释义，回到当时收藏的那句话。",
  recall: "根据原句判断词义。这里的作答不会写入复习记录。",
  guide: "按用途选择翻译方式。正式使用时，保存配置才会生效。",
};
function chooseDemo(key) {
  for (const tab of all("[data-demo]")) tab.setAttribute("aria-pressed", tab.dataset.demo === key);
  for (const view of all("[data-panel]")) view.hidden = view.dataset.panel !== key;
  one(".sample-caption").textContent = exampleCaptions[key];
}
function openExamples() {
  one("#previous-shots").hidden = true;
  one("#preview-demos").hidden = false;
  one("#preview-title").textContent = "新版功能预览";
  one("#preview-mode").textContent = "查看早期截图";
  chooseDemo("captions");
}
one("#preview-mode").onclick = () => {
  if (one("#preview-demos").hidden) return openExamples();
  one("#preview-demos").hidden = true;
  one("#previous-shots").hidden = false;
  one("#preview-title").textContent = "早期界面截图";
  one("#preview-mode").textContent = "返回新版预览";
  selectShot("home");
};
for (const tab of all("[data-demo]")) tab.onclick = () => chooseDemo(tab.dataset.demo);

const movieMode = one("#movie-mode");
movieMode.onclick = () => {
  const cinematic = movieMode.getAttribute("aria-pressed") !== "true";
  movieMode.setAttribute("aria-pressed", cinematic);
  one(".movie-line").dataset.cinema = cinematic;
};
one("#movie-size").oninput = event => {
  one(".movie-tools output").value = event.target.value;
  one(".movie-line").style.fontSize = event.target.value + "px";
};

const fragments = all(".fragment");
for (const [index, fragment] of fragments.entries()) {
  const original = fragment.textContent;
  const left = all(".paper article p")[index];
  function focus(active) { left.classList.toggle("located", active); }
  fragment.onpointerenter = fragment.onfocus = () => focus(true);
  fragment.onpointerleave = fragment.onblur = () => focus(false);
  fragment.onclick = () => {
    const translated = fragment.getAttribute("aria-pressed") !== "true";
    fragment.setAttribute("aria-pressed", translated);
    fragment.textContent = translated ? fragment.dataset.translation : original;
    one("#translated-count").textContent = all('.fragment[aria-pressed="true"]').length + " / 2 段";
  };
  fragment.setAttribute("aria-pressed", false);
}
one("#ask-example").onclick = event => {
  const answer = one("#ask-answer");
  answer.hidden = !answer.hidden;
  event.currentTarget.setAttribute("aria-expanded", !answer.hidden);
  const line = one(".paper article p:last-child");
  const text = line.textContent;
  const mark = document.createElement("mark");
  mark.textContent = "final stretch";
  if (answer.hidden) line.textContent = text;
  else line.replaceChildren("The ", mark, text.slice("The final stretch".length));
};

for (const button of all(".word-picks button")) button.onclick = () => {
  for (const sibling of all(".word-picks button")) sibling.setAttribute("aria-pressed", sibling === button);
  const term = button.textContent;
  const [meaning, kind] = meanings[term];
  one(".library h3").textContent = term;
  one(".library .word-type").textContent = kind;
  one(".library .definition").textContent = meaning;
  const line = one(".library blockquote p");
  const [before, after] = line.textContent.split(term);
  const mark = document.createElement("mark");
  mark.textContent = term;
  line.replaceChildren(before, mark, after);
};
const answers = all(".study-answers button");
for (const [index, option] of answers.entries()) option.onclick = () => {
  for (const button of answers) delete button.dataset.answer;
  const right = index === 1;
  option.dataset.answer = right ? "right" : "wrong";
  one(".study [role=status]").textContent = right
    ? "答对了！这个背包出奇地轻。light 在这里是形容词。"
    : "再试试。这里在描述背包的重量。";
  if (right) for (const button of answers) button.disabled = true;
  one(".study .again").hidden = !right;
};
one(".study .again").onclick = event => {
  for (const button of answers) { delete button.dataset.answer; button.disabled = false; }
  one(".study [role=status]").textContent = "这里的 light 是什么意思？";
  event.currentTarget.hidden = true;
};
for (const button of all(".guide-choices button")) button.onclick = () => {
  for (const sibling of all(".guide-choices button")) sibling.setAttribute("aria-pressed", sibling === button);
  one(".guide [role=status]").textContent = button.dataset.detail;
};
