
"use strict";

async function copySnippet(code) {
  if (navigator.clipboard) {
    try {
      await navigator.clipboard.writeText(code.textContent);
      return true;
    } catch {
      // Local pages may need selection as a fallback.
    }
  }
  const selection = window.getSelection();
  const range = document.createRange();
  range.selectNodeContents(code);
  selection.removeAllRanges();
  selection.addRange(range);
  return false;
}

for (const code of document.querySelectorAll("pre > code")) {
  code.parentElement.tabIndex = 0;
  const tools = document.createElement("div");
  tools.className = "code-tools";
  const label = document.createElement("span");
  label.textContent = "伪代码";
  const button = document.createElement("button");
  button.type = "button";
  button.textContent = "复制代码";
  button.addEventListener("click", async () => {
    button.textContent = await copySnippet(code) ? "已复制" : "已选中，按 Ctrl+C";
  });
  tools.append(label, button);
  code.parentElement.before(tools);
}

const figure = document.querySelector(".phases")?.parentElement;
if (figure) {
  const lab = document.createElement("div");
  lab.className = "lab";
  lab.innerHTML = '<label for="scenario">试一试同一招的不同结局</label>' +
    '<select id="scenario"><option value="normal">正常命中</option>' +
    '<option value="interrupt">第 4 步开始时被眩晕</option>' +
    '<option value="cancel">第 6 步移动取消</option></select>' +
    '<label for="step">拖动相对 tick</label>' +
    '<input type="range" id="step" min="0" max="10" value="0">' +
    '<output for="step scenario" aria-live="polite"></output>';
  figure.after(lab);
  const [scenario, step, output] = lab.querySelectorAll("select, input, output");

  function update() {
    const age = Number(step.value);
    const interrupted = scenario.value === "interrupt" && age >= 4;
    const canceled = scenario.value === "cancel" && age >= 6;
    const hit = age >= 4 && !interrupted;
    let phase = "前摇";
    if (interrupted) phase = "已打断";
    else if (canceled) phase = "已取消";
    else if (age === 10) phase = "正常结束";
    else if (age > 4) phase = "后摇";
    else if (age === 4) phase = "出手";
    output.textContent = "第 " + age + " 步 · " + phase +
      "。目标生命 " + (hit ? 70 : 100) +
      "，施法者法力 " + (hit ? 20 : 30) +
      "。冷却" + (hit ? "已开始" : "尚未开始") + "。";
  }

  scenario.addEventListener("change", update);
  step.addEventListener("input", update);
  update();
}
