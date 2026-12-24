"use strict";

(() => {
  const controls = document.querySelector("#controls");
  const diagram = controls.querySelector(".diagram");
  const helper = controls.querySelector(".how-to-highlight");
  const groups = ["move", "confirm", "back", "run", "speed", "reset"];
  const rows = controls.querySelectorAll(".device-bindings dl > div");
  let selected = null;

  function keyboard() {
    const keys = {
      "←": 1, "↑": 1, "→": 1, "↓": 1, C: 2, Enter: 2,
      X: 3, Esc: 3, Shift: 4, Z: 4, A: 5, F7: 6,
    };
    let output = '<svg viewBox="0 0 504 193" class="key-layout"><rect class="deck" x="1" y="1" width="502" height="191" rx="14"/>';

    function line(y, labels) {
      let x = 10;
      for (const key of labels) {
        const [letter, width] = Array.isArray(key) ? key : [key, 1];
        const w = 27.1 * width;
        const name = groups[keys[letter] - 1] || "";
        if (letter) {
          output += `<g class="cap" data-bind="${name}">
              <rect x="${x}" y="${y}" width="${w - 3}" height="24" rx="4"/>
              <text x="${x + (w - 3) / 2}" y="${y + 12.7}">${letter}</text>
            </g>`;
        }
        x += w;
      }
    }

    line(10, ['Esc', ['', 1], 'F1', 'F2', 'F3', 'F4', ['', .49], 'F5', 'F6', 'F7', 'F8', ['', .49], 'F9', 'F10', 'F11', 'F12', ['', .5], ['PrtSc', 1.45]]);
    line(44, ['~', '1', '2', '3', '4', '5', '6', '7', '8', '9', '0', '-', '=', ['⌫', 2], 'Ins', 'Hm', 'Pg↑']);
    line(73, [['Tab', 1.5], 'Q', 'W', 'E', 'R', 'T', 'Y', 'U', 'I', 'O', 'P', '[', ']', ['|', 1.5], 'Del', 'End', 'Pg↓']);
    line(102, [['Caps', 1.75], 'A', 'S', 'D', 'F', 'G', 'H', 'J', 'K', 'L', ';', "'", ['Enter', 2.25]]);
    line(131, [['Shift', 2.25], 'Z', 'X', 'C', 'V', 'B', 'N', 'M', ',', '.', '/', ['Shift', 2.75], ['', 1], '↑']);
    line(160, [['Ctrl', 1.25], ['◇', 1.25], ['Alt', 1.25], [' ', 6.25], ['Alt', 1.25], ['Fn', 1.25], ['Ctrl', 2.5], '←', '↓', '→']);
    return output + "</svg>";
  }

  function gamepad(playStation) {
    const symbols = [
      '<path d="M-5-5 5 5M5-5-5 5"/>',
      '<circle r="6"/>',
      '<rect x="-5.5" y="-5.5" width="11" height="11" rx=".45"/>',
      '<path d="M0-6.5 6.5 5H-6.5Z"/>',
    ];
    const letters = ["A", "B", "X", "Y"];

    function button(x, y, index) {
      const label = playStation
        ? `<g transform="translate(${x} ${y})" class="pad-symbol">${symbols[index - 1]}</g>`
        : `<text x="${x}" y="${y + 1}">${letters[index - 1]}</text>`;
      return `<g data-bind="${groups[index]}"><circle cx="${x}" cy="${y}" r="13"/>${label}</g>`;
    }

    function dpad(x, y) {
      return `<g data-bind="move" transform="translate(${x} ${y})">
        <path d="M-8 -26H8V-8H26V8H8V26H-8V8H-26V-8H-8Z"/>
        <path class="insignia" d="M-4 -15l4 -4 4 4m-8 30 4 4 4-4M-15 -4l-4 4 4 4m30-8 4 4-4 4"/>
      </g>`;
    }

    function stick(x, y, id) {
      return `<g data-bind="${id}" transform="translate(${x} ${y})"><circle r="23"/><circle class="ring" r="15"/></g>`;
    }

    return `<svg viewBox="0 0 410 200" class="pad-layout">
      <g data-bind="reset"><rect x="83" y="6" width="65" height="33" rx="10"/><text x="116" y="19">${playStation ? 'L2' : 'LT'}</text>
      </g><g data-bind="reset"><rect x="262" y="6" width="65" height="33" rx="10"/><text x="294" y="19">${playStation ? 'R2' : 'RT'}</text></g>
      <path class="deck" d="M110 31Q74 28 62 61L34 151C24 191 61 206 84 185L118 154Q126 146 139 150L271 150Q284 146 292 154L326 185C349 206 386 191 376 151L348 61Q336 28 300 31Z"/>
      <path class="trim" d="M179 83H230M187 90H222M194 97H215"/>
      <rect class="trim" x="155" y="49" width="42" height="17" rx="8"/>
      <g data-bind="reset"><rect x="209" y="47" width="55" height="22" rx="10"/><text x="236.5" y="59">${playStation ? 'Options' : 'Start'}</text></g>
      ${playStation ? dpad(103, 79) + stick(158, 116, "move") : stick(103, 79, "move") + dpad(158, 116)}
      ${stick(251, 116, '')}
      ${button(305, 106, 1)}${button(333, 78, 2)}${button(277, 78, 3)}${button(305, 50, 4)}
    </svg>`;
  }

  function highlight(action) {
    if (action) diagram.dataset.selected = action;
    else diagram.removeAttribute("data-selected");

    for (const key of diagram.querySelectorAll("[data-bind]")) {
      key.classList.toggle("highlight", key.dataset.bind === action);
    }
    for (const row of rows) {
      row.classList.toggle("highlight", row.dataset.action === action);
      row.querySelector("button").setAttribute("aria-pressed", String(row.dataset.action === selected));
    }
  }

  function drawControls() {
    const device = controls.querySelector('input[name="control-device"]:checked').id;
    const isKeyboard = device === "device-keyboard";
    diagram.innerHTML = isKeyboard ? keyboard() : gamepad(device === "device-playstation");
    helper.textContent = isKeyboard
      ? "Select a key or action to highlight its match."
      : "Select a button or action to highlight its match.";
    selected = null;
    highlight(null);
  }

  function toggle(action) {
    selected = action === selected ? null : action;
    highlight(selected);
  }

  function bindAction(row, index) {
    const action = groups[index];
    const label = row.querySelector("dt");
    const keys = row.querySelector("dd");
    const trigger = document.createElement("button");
    trigger.type = "button";
    trigger.textContent = label.textContent;
    keys.id = row.closest("section").id + "-" + action;
    trigger.setAttribute("aria-describedby", keys.id);
    trigger.title = "Highlight " + label.textContent.toLowerCase();
    label.replaceChildren(trigger);
    row.dataset.action = action;

    row.addEventListener("pointerenter", event => {
      if (event.pointerType === "mouse") highlight(action);
    });
    row.addEventListener("pointerleave", () => highlight(selected));
    trigger.addEventListener("focus", () => {
      if (trigger.matches(":focus-visible")) highlight(action);
    });
    trigger.addEventListener("blur", () => highlight(selected));
    trigger.addEventListener("click", () => toggle(action));
  }

  function actionFor(event) {
    return event.target.closest("[data-bind]")?.dataset.bind || null;
  }

  for (const list of controls.querySelectorAll(".device-bindings dl")) {
    Array.from(list.children).forEach(bindAction);
  }
  diagram.addEventListener("pointerover", event => {
    if (event.pointerType === "mouse") highlight(actionFor(event) || selected);
  });
  diagram.addEventListener("pointerleave", () => highlight(selected));
  diagram.addEventListener("click", event => toggle(actionFor(event)));
  controls.addEventListener("keydown", event => {
    if (event.key === "Escape") {
      selected = null;
      highlight(null);
    }
  });
  controls.addEventListener("change", drawControls);
  drawControls();
})();
