"use strict";

(() => {
  const edit = byId("edit"), play = byId("play"), pause = byId("pause"), stop = byId("stop");
  const mode = byId("mode");
  let custom, original, timer;

  function error(e) {
    byId("error").textContent = e.message;
    byId("error").hidden = false;
  }

  async function applySetup(spec) {
    const loaded = await get("mirror", spec);
    if (!custom) {
      custom = new Option("", "custom");
      preset.add(custom);
    }
    custom.textContent = "Custom · " + spec.name;
    preset.value = "custom";
    mirror = spec;
    byId("match").textContent = "Bot · Player " + (spec.active + 1) + " · " + spec.name;
    original = loaded;
    reset();
  }

  edit.onclick = async () => {
    try {
      await window.MirrorEditor.open(applySetup);
    } catch (e) { error(e); }
  };

  function reset() {
    clearTimeout(timer);
    playback = result = line = null;
    step = 0;
    scenario = original;
    replanned = false;
    byId("sandbox").hidden = search.hidden = false;
    byId("restore").hidden = pause.hidden = stop.hidden = byId("error").hidden = true;
    preset.disabled = edit.disabled = mode.disabled = play.disabled = search.disabled = false;
    byId("duel").disabled = byId("quickDuel").disabled = false;
    document.querySelector(".tabs").hidden = false;
    play.textContent = "Play combo";
    renderBoard();
    renderPanel("lines");
  }

  function show() {
    const b = playback;
    const current = line.steps[step];
    const last = step === line.steps.length - 1;
    const ready = last && !b.busy;
    const waiting = ready && b.data?.choices.length;
    const ended = ready && !b.data?.token;
    b.status = b.busy ? b.status : waiting ? "Opponent decision" : ended ? "Playback ended" :
      b.paused ? "Paused" : "Playing";
    renderBoard();
    byId("next").disabled = last && (!ready || !!waiting || ended);
    pause.disabled = !!waiting || ended;
    pause.textContent = b.paused ? "Resume" : "Pause";
    panel.replaceChildren(element("div", mode.value + " opponent", "eyebrow"),
      element("h2", b.status), element("p", current.label, "now"));
    if (current.detail) panel.append(element("p", current.detail, "report"));
    if (waiting) {
      panel.append(element("div", "Respond to", "group eyebrow"), element("p", b.data.pending));
      const choose = (text, index) => {
        const button = element("button", text, "reaction");
        button.onclick = () => {
          b.paused = false;
          return request(b, index);
        };
        panel.append(button);
      };
      choose("Pass", -1);
      b.data.choices.forEach(choose);
    }
    for (const note of b.notes) panel.append(element("p", note, "report"));
    panel.append(element("div", "Action history", "group eyebrow"));
    for (let i = step; i >= 0; i--) {
      const s = line.steps[i];
      item(i, s.label, s.detail, step === i, () => b.seek(i));
    }
    panel.scrollTop = 0;
    clearTimeout(timer);
    if (!b.busy && !waiting && !ended && !b.paused)
      timer = setTimeout(() => advance(b), 1100);
  }

  function advance(b) {
    if (b !== playback) return;
    if (step + 1 < line.steps.length) {
      step++;
      show();
    } else if (b.data?.token && !b.data.choices.length) return request(b, -1);
  }

  async function request(b, choice) {
    if (b.busy || b !== playback) return;
    b.busy = true;
    b.status = b.data ? "Resolving…" : "Planning…";
    show();
    try {
      const data = b.data
        ? await get("mirror/advance?" + new URLSearchParams({token:b.data.token, choice}), {})
        : await get("mirror/play?mode=" + mode.value, mirror);
      if (b !== playback) return;
      b.data = data;
      line.steps.push(...data.steps);
      data.notes.forEach(n => b.notes.add(n));
    } catch (e) {
      if (b !== playback) return;
      error(e);
      b.data = null;
    }
    b.busy = false;
    show();
  }

  play.onclick = () => {
    reset();
    preset.disabled = edit.disabled = mode.disabled = search.disabled = true;
    byId("duel").disabled = byId("quickDuel").disabled = true;
    document.querySelector(".tabs").hidden = true;
    stop.hidden = pause.hidden = false;
    play.textContent = "Restart";
    line = {steps:[{label:"Starting position", state:scenario.state}], replan:[], draws:[]};
    playback = {notes:new Set(), paused:false, busy:false, seek(index) {
      this.paused = true;
      if (index === line.steps.length) return advance(this);
      step = index;
      show();
    }};
    return request(playback, -1);
  };
  pause.onclick = () => {
    playback.paused = !playback.paused;
    show();
  };
  stop.onclick = reset;
})();
