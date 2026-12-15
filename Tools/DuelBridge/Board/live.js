"use strict";

// The server owns legality, chain priority and every timeline checkpoint.
// A browser save stores the server's replay document, never DOM snapshots.
globalThis.Live = (() => {
  const bar = byId("livebar"), duel = byId("duel"), error = byId("error");
  const storageKey = "duel-lab.match.v1.";
  const modes = ["idle", "bot", "player"];
  const timingModes = ["Auto", "All", "Off"];
  const timing = ["Auto", "Auto"];
  const places = {ExtraDeck:"Extra deck", Graveyard:"Graveyard", Deck:"Deck", Banished:"Banished",
    Monster:"Monster zone", BackRow:"Spell / trap", Attached:"Material", Hand:"Hand"};
  const labels = ["Player 1", "Player 2"];
  const logPane = byId("logPane"), calcPane = byId("calcPane");
  const calculate = byId("calculate"), calcLines = byId("calcLines");
  let snapshot, calculating = false, calcError = "";

  // A timeline index alone cannot distinguish two branches. Ignore mode
  // changes, diagnostic traces and the redo suffix when comparing positions.
  function positionKey(save) {
    return JSON.stringify([save.setup,!!save.opening,save.commands.slice(0,save.index).map(({trace,...move}) => move)]);
  }
  function calculationStatus() {
    if (!game) return;
    const old = snapshot && snapshot.key !== positionKey(game.save);
    const source = byId("calcSource");
    source.dataset.stale = String(!!old);
    source.textContent = snapshot ? (old ? "Stale · " : "") + snapshot.label : "";
    calculate.disabled = calculating || !game.canCalculate;
    calculate.textContent = calculating ? "Searching…" : snapshot ? "Recalculate" : "Calculate";
    byId("calcStatus").textContent = calcError || (calculating ? "Searching a copy of the position…" :
      !game.canCalculate ? game.finished ? "Duel ended." : "Available at a Main or Battle Phase decision after pending responses resolve." :
      snapshot ? "" : "Manually project the turn player’s lines. The bot continues independently.");
  }
  function lineDetails(line,index) {
    const item = element("details",null,"calc-line");
    const summary = element("summary");
    summary.append(element("span", "Line " + (index+1) + " · " + line.actions + " actions" +
      (line.lethal ? " · Lethal" : ""), "eyebrow"), element("strong",line.title),
      element("small",line.damage + " damage · " + line.demonstrated.length + " proven responses · " +
        line.hand.length + " in hand"));
    item.append(summary,element("p",line.combat,"meta"),
      element("p","LP · Turn player " + line.life[0] + " · Opponent " + line.life[1]),
      element("p",line.cleared + " opposing cards cleared · " + line.recycled + " recycled"));
    if (line.hand.length) item.append(element("p","Hand · " + line.hand.join(", ")));
    for (const effect of line.demonstrated) item.append(element("p","Response · " + effect));
    const steps = element("ol");
    let phase;
    for (const step of line.steps) {
      const row = element("li");
      if (phase !== step.phase) row.append(element("div",step.phase,"eyebrow"));
      phase = step.phase;
      row.append(element("strong",step.label));
      if (step.detail) row.append(element("small",step.detail));
      steps.append(row);
    }
    item.append(steps);
    return item;
  }
  calculate.onclick = async () => {
    if (calculating || !game?.canCalculate) return;
    const start = game;
    const {turn,phase,active} = start.state;
    const label = "Turn " + turn + " · P" + (active+1) + " · " + phase + " · Step " + start.index;
    calculating = true;
    calcError = "";
    calculationStatus();
    try {
      // Separate from command(): no timers, controller changes, live token or history writes.
      const {lines} = await get("live/calculate", {save:start.save});
      const results = lines.map(lineDetails);
      if (!results.length) results.push(element("p","No verified lines within the search limits."));
      calcLines.replaceChildren(...results);
      calcLines.scrollTop = 0;
      snapshot = {key:positionKey(start.save),label};
    } catch (e) {
      calcError = e.message;
    } finally {
      calculating = false;
      calculationStatus();
    }
  };

  function paneToggle(title,pane) {
    const toggle = button(title, () => {
      pane.hidden = !pane.hidden;
      toggle.setAttribute("aria-pressed",String(!pane.hidden));
    },"panel-toggle");
    toggle.id = "toggle-" + pane.id;
    toggle.setAttribute("aria-controls",pane.id);
    toggle.setAttribute("aria-pressed","true");
    return toggle;
  }
  const preview = element("section", null, "live-preview");
  preview.hidden = true;
  preview.setAttribute("aria-hidden", "true");
  document.body.append(preview);
  const timeline = element("div", null, "live-timeline");
  const table = document.querySelector(".table");
  const dock = element("section", null, "duel-dock");
  const popup = element("section", null, "duel-picker");
  const bubbles = element("div", null, "duel-bubbles");
  const openingDialog = element("dialog", null, "new-duel");
  openingDialog.setAttribute("aria-label","New duel");
  dock.setAttribute("aria-live","polite");
  popup.setAttribute("role","dialog");
  popup.setAttribute("aria-labelledby","duel-question");
  bubbles.setAttribute("role","group");
  bubbles.setAttribute("aria-label","Card actions");
  table.append(dock, timeline);
  document.body.append(popup,bubbles,openingDialog);
  dock.hidden = popup.hidden = bubbles.hidden = true;
  let game, catalog, paused, busy, timer, dragging, selection, saveName, picker, status, saved;
  const destinations = [];
  const playerTurn = () => game.actor >= 0 && game.modes[game.actor] === "player";
  const legal = () => !game.finished && playerTurn() ? game.moves : [];
  const cards = () => game.state.cards;
  const canAdvance = () => !game.finished && !playerTurn();

  // Only a pass explicitly identified by the server can be automated.
  function timingPass() {
    if (!game || paused || game.finished || !playerTurn()) return -1;
    const mode = timing[game.actor], pass = game.timingPass;
    if (mode === "All" || (mode === "Auto" && game.timingAuto !== false)) return -1;
    return Number.isInteger(pass) && pass >= 0 && game.moves[pass]?.kind === "pass" ? pass : -1;
  }

  function timingButton(p) {
    const position = game;
    const toggle = button("", () => {
      if (busy || game !== position || openingDialog.open) return;
      const prior = timingPass();
      timing[p] = timingModes[(timingModes.indexOf(timing[p]) + 1) % timingModes.length];
      update();
      if (prior !== timingPass()) {
        decision();
        controls();
        schedule();
      }
    }, "live-timing");
    function update() {
      toggle.textContent = timing[p];
      toggle.dataset.timing = timing[p];
      toggle.setAttribute("aria-label", labels[p] + " response timing · " + timing[p]);
    }
    toggle.title = "Response timing · Auto asks at key moments. All asks every time. Off passes optional responses.";
    update();
    return toggle;
  }

  function button(text, click, css) {
    const node = element("button", text, css);
    node.onclick = click;
    return node;
  }
  function fail(e) {
    const passing = timingPass() >= 0;
    paused = true;
    if (passing) decision();
    error.textContent = e.message;
    error.hidden = false;
  }
  function savedGames() {
    picker.replaceChildren(new Option("Load duel…", ""));
    try {
      for (const key of Object.keys(localStorage).filter(k => k.startsWith(storageKey)).sort()) {
        const name = key.slice(storageKey.length);
        picker.add(new Option(name, name));
      }
    } catch { picker.disabled = true; }
  }
  function save() {
    if (busy) return;
    pause(true);
    const name = saveName.value.trim();
    if (!name) return saveName.focus();
    try {
      if (localStorage.getItem(storageKey + name) && !confirm("Replace saved duel “" + name + "”?")) return;
      const value = JSON.stringify(game.save);
      localStorage.setItem(storageKey + name, value);
      saved = value;
      savedGames();
      status.textContent = "Saved in this browser";
    } catch (e) { fail(e); }
  }
  function load() {
    const name = picker.value;
    picker.value = "";
    if (busy || !name) return;
    pause(true);
    try {
      const save = JSON.parse(localStorage.getItem(storageKey + name));
      if (!save) throw Error("Saved duel no longer available.");
      if (!confirm("Load “" + name + "”? Unsaved moves will be lost.")) return;
      return command("load", {save}, name);
    } catch (e) { fail(e); }
  }

  function clearTimer() {
    clearTimeout(timer);
    timer = null;
  }
  function pause(value) {
    const prior = timingPass();
    paused = value;
    if (prior !== timingPass()) decision();
    controls();
    schedule();
  }
  function schedule() {
    clearTimer();
    if (openingDialog.open || busy || paused || game.finished) return;
    const position = game, action = timingPass();
    if (action < 0 && !canAdvance()) return;
    const pending = setTimeout(() => {
      if (timer !== pending || game !== position || openingDialog.open || busy || paused ||
          action !== timingPass()) return;
      return command("step", {action});
    }, action < 0 ? 800 : 0);
    timer = pending;
  }
  function controls() {
    bar.dataset.busy = busy;
    const toggle = byId("live-pause");
    toggle.textContent = paused ? "Resume" : "Pause";
    toggle.disabled = game.finished || (paused && busy);
    for (const id of ["player","opponent"])
      for (const node of byId(id).querySelectorAll(".live-timing")) node.disabled = busy || game.finished;
    byId("live-single").disabled = busy || !canAdvance();
    picker.disabled = busy || picker.length <= 1;
    status.textContent = game.finished ? "Duel ended" : busy ? "Resolving…" :
      paused ? "Paused" : timingPass() >= 0 ? "Passing…" : playerTurn() ? "Your move" : game.actor < 0 ? "Resolving" :
      labels[game.actor] + " · " + game.modes[game.actor];
    if (game.archive?.error) status.textContent += " · Archive error";
  }
  async function command(path, body, name, debugPile) {
    if (busy) return;
    busy = true;
    clearTimer();
    error.hidden = true;
    preview.hidden = true;
    if (game) controls();
    else for (const id of ["duel","quickDuel","preset","edit","search","play"]) byId(id).disabled = true;
    try {
      const next = await get("live/" + path, {...(game && path !== "load" ? {token:game.token} : {}), ...body});
      if (path === "debug") {
        // Private identities exist only inside this explicitly requested debug
        // panel. Do not mutate the face-down tiles on the playing surface.
        const reveal = c => {
          const info = next.pile?.find(p => p.slot === c.slot);
          return info ? {...c, ...info, hidden:false} : c;
        };
        selection = debugPile ? {...debugPile, pile:next.pile.map(p => reveal(cards().find(c => c.slot === p.slot)))} :
          {debug:next, card:reveal(cards().find(c => c.slot === body.slot))};
        showPanel(true);
        return;
      }
      if (path === "start") paused = false;
      else if (game && next.state.turn !== game.state.turn && next.modes.every(m => m === "idle")) paused = true;
      game = next;
      dismiss();
      if (path === "start") {
        saved = null;
        logPane.hidden = false;
        calcPane.hidden = false;
        toolbar();
        cardCatalog();
      }
      if (path === "load") saved = JSON.stringify(game.save);
      if (name !== undefined) saveName.value = name;
      selection = null;
      render();
    } catch (e) { fail(e); }
    finally {
      busy = false;
      if (game) {
        controls();
        schedule();
      } else for (const id of ["duel","quickDuel","preset","edit","search","play"]) byId(id).disabled = false;
    }
  }
  function seek(index) {
    if (busy) return;
    pause(true);
    return command("seek", {index});
  }
  function execute(move, debug) {
    if (!game || busy || timingPass() >= 0) return;
    const list = debug ? selection.debug.moves : legal();
    const action = list.indexOf(move);
    if (action < 0) return;
    return command("step", debug ? {action, slot:selection.card.slot} : {action});
  }
  function canLeave() {
    return !game || game.log.length <= 1 || saved === JSON.stringify(game.save) ||
      confirm("Exit this duel? Unsaved moves will be lost.");
  }
  async function close(edit = false) {
    if (busy) return;
    if (!canLeave()) return;
    clearTimer();
    preview.hidden = bar.hidden = true;
    logPane.hidden = false;
    calcPane.hidden = true;
    dismiss();
    dock.hidden = true;
    document.body.classList.remove("playing-duel");
    document.querySelector("aside").setAttribute("aria-label", "Analysis");
    game = selection = dragging = null;
    destinations.length = 0;
    timeline.replaceChildren();
    seats.splice(0, 2, "Player", "Opponent");
    byId("quickDuel").disabled = duel.disabled = false;
    await run("load");
    if (edit) return byId("edit").onclick();
  }
  function toolbar() {
    const make = (id, text, click) => {
      const b = button(text, click);
      b.id = id;
      return b;
    };
    status = element("span", null, "eyebrow");
    status.setAttribute("role", "status");
    saveName = element("input");
    saveName.type = "text";
    saveName.placeholder = "Duel name";
    saveName.setAttribute("aria-label", saveName.placeholder);
    picker = element("select");
    picker.setAttribute("aria-label", "Load saved duel");
    picker.onchange = load;
    savedGames();
    bar.replaceChildren(status, make("live-pause", "Pause", () => pause(!paused)),
      make("live-single", "Step", () => {
        pause(true);
        return command("step", {action:-1});
      }), paneToggle("Duel log",logPane), paneToggle("Calculate Steps",calcPane),
      saveName, button("Save duel", save), picker, button("New duel", newDuel), button("Mirror setup", () => close(true)),
      button("Exit duel", () => close()));
  }

  function newDuel() {
    if (busy || openingDialog.open) return;
    clearTimer();
    preview.hidden = true;
    const fields = element("div",null,"opening-fields");
    function field(title,node) {
      const label = element("label",title);
      node.setAttribute("aria-label",title);
      label.append(node);
      fields.append(label);
      return node;
    }
    function select(title,options) {
      const node = field(title,element("select"));
      for (const [value,text] of options) node.add(new Option(text,value));
      return node;
    }
    const hands = select("Opening hands",[["shuffle","Shuffle and draw 5"],["preset","Use preset hands"]]);
    const first = select("Starting player",[["random","Random"],["p1",labels[0]],["p2",labels[1]]]);
    const seats = labels.map((label,p) => {
      const control = select(label,[["player","Player"],["bot","Bot"],["idle","Idle"]]);
      control.value = p ? "bot" : "player";
      return control;
    });
    const source = select("Shuffle seed",[["random","Random"],["custom","Custom"]]);
    const seed = field("Custom seed",element("input"));
    seed.type = "number";
    seed.min = 1;
    seed.max = 4294967295;
    seed.value = game?.save.setup.seed ?? 137;
    seed.disabled = true;
    source.onchange = () => { seed.disabled = source.value !== "custom"; };
    const issue = element("p",null,"opening-error");
    issue.setAttribute("role","alert");
    const cancel = () => {
      openingDialog.close();
      if (game) schedule();
    };
    let starting = false;
    async function start(restart) {
      if (starting) return;
      const custom = !restart && !seed.disabled;
      const value = Number(seed.value);
      if (custom && !(Number.isInteger(value) && value >= seed.min && value <= seed.max)) {
        issue.textContent = "Enter a whole number from 1 to 4294967295.";
        return;
      }
      if (!canLeave()) return;
      starting = true;
      try {
        const setup = restart ? game.save.setup : await window.MirrorEditor.defaults();
        const opening = restart ? {...game.save.opening} :
          {shuffle:hands.value === "shuffle",first:first.value,seed:custom ? value : null};
        if (restart === "shuffle") Object.assign(opening,{shuffle:true,seed:null});
        const modes = restart ? game.modes : seats.map(s => s.value);
        openingDialog.close();
        return command("start",{setup,modes,opening},setup.name);
      } catch (e) {
        issue.textContent = e.message;
        starting = false;
      }
    }
    openingDialog.oncancel = e => { e.preventDefault(); if (!starting) cancel(); };
    openingDialog.replaceChildren(element("div","Evil Twin mirror","eyebrow"),element("h2","New duel"),
      fields,element("p","Both players start with five cards. The first player skips the opening draw."),issue);
    const actions = element("div",null,"opening-actions");
    if (!game) actions.append(button("Calculator", () => {
      if (!starting) { cancel(); byId("openingMode").click(); }
    }));
    actions.append(button("Cancel",() => { if (!starting) cancel(); }),button("Start duel",() => start(),"opening-start"));
    openingDialog.append(actions);
    if (game?.save.opening) {
      const shortcuts = element("div",null,"opening-restart");
      shortcuts.append(element("div","Replay · Seed " + game.save.setup.seed,"eyebrow"),
        button("Restart same seed",() => start("same")),button("Reshuffle",() => start("shuffle")));
      openingDialog.append(shortcuts);
    }
    openingDialog.showModal();
  }
  byId("quickDuel").onclick = newDuel;
  duel.onclick = async () => {
    if (busy || game) return;
    return command("start", {setup:mirror, modes:["player","bot"]}, mirror.name);
  };

  function render() {
    bar.hidden = false;
    document.body.classList.add("playing-duel");
    document.querySelector("aside").setAttribute("aria-label", "Duel actions and log");
    seats.splice(0, 2, ...labels);
    destinations.length = 0;
    dragging = null;
    const s = game.state;
    for (const p of [0,1]) {
      renderSide(s, p);
      const seat = byId(p ? "opponent" : "player");
      const mode = game.modes[p];
      const switcher = button(mode, () => command("mode", {
        player:p, mode:modes[(modes.indexOf(mode)+1) % modes.length]
      }), "live-mode");
      switcher.setAttribute("aria-label", labels[p] + " control · " + mode);
      switcher.title = "Cycle Idle → Bot → Player";
      seat.firstElementChild.append(switcher);
      if (mode === "player") seat.firstElementChild.append(timingButton(p));
      seat.dataset.priority = String(game.actor === p && !game.finished);
      const hand = seat.querySelector(".hand");
      zone(hand, p, "Hand", -1);
      zone(seat.firstElementChild, p, "Direct", -1);
    }
    for (const [id, pos] of [["leftExtra",5],["rightExtra",6]]) {
      const c = s.cards.find(c => c.zone === "Monster" && c.position === pos);
      const node = tile(c, s.cards, "emblem");
      zone(node, -1, "Monster", pos);
      byId(id).replaceChildren(node);
    }
    byId("phase").replaceChildren("Turn " + s.turn, element("br"), labels[s.active], element("br"), s.phase);
    const undo = button("Undo", () => seek(game.index-1));
    const redo = button("Redo", () => seek(game.index+1));
    undo.disabled = game.index === 0;
    redo.disabled = game.index === game.log.length - 1;
    const range = element("input");
    range.type = "range";
    range.min = 0;
    range.max = game.log.length - 1;
    range.value = game.index;
    range.setAttribute("aria-label", "Duel timeline");
    range.onchange = () => seek(Number(range.value));
    range.onpointerdown = () => pause(true);
    timeline.replaceChildren(undo, range, element("span", game.index + " / " + range.max), redo);
    if (game.save.opening)
      timeline.append(element("small", "Seed " + game.save.setup.seed + " · " + labels[game.save.setup.active] + " starts"));
    else if (game.save.setup.active === 1)
      timeline.append(element("small", "Seats rotated · Setup P2 starts as Player 1"));
    showPanel();
    decision();
    calculationStatus();
  }

  const copy = slot => cards().find(c => c.slot === slot);
  let boardPick, stanceAnchor, confirming;
  function resetHighlights() {
    boardPick = stanceAnchor = null;
    delete table.dataset.selecting;
    for (const {node} of destinations) {
      delete node.dataset.candidate;
      delete node.dataset.chosen;
      delete node.dataset.placing;
      if (node.dataset.empty) node.tabIndex = -1;
    }
  }
  function dismiss() {
    confirming = false;
    bubbles.hidden = popup.hidden = preview.hidden = true;
    bubbles.replaceChildren();
    popup.replaceChildren();
    resetHighlights();
  }
  function cancelPick() {
    dismiss();
    if (!game) return;
    if (legal().some(m => m.kind === "position" || m.kind === "choice")) {
      ask(game.prompt,[button("Resume selection",decision,"duel-yes")]);
    } else decision();
  }
  document.addEventListener("pointerdown", e => {
    if (openingDialog.open) return;
    if (!stanceAnchor && !bubbles.contains(e.target)) bubbles.hidden = true;
    if (!popup.hidden && !popup.contains(e.target) && !bubbles.contains(e.target)) dismiss();
  });
  document.addEventListener("contextmenu", e => {
    if (openingDialog.open) return;
    if (!boardPick && !confirming) return;
    e.preventDefault();
    e.stopPropagation();
    cancelPick();
  },true);
  document.addEventListener("keydown", e => {
    if (openingDialog.open) return;
    if (e.key === "Escape") {
      if (boardPick || confirming) cancelPick();
      else if (!bubbles.hidden) bubbles.hidden = true;
      else dismiss();
    }
  });
  window.addEventListener("resize", () => {
    if (stanceAnchor) anchorBubbles(stanceAnchor);
    else bubbles.hidden = true;
  });
  document.addEventListener("scroll", e => {
    if (stanceAnchor) anchorBubbles(stanceAnchor);
    else if (e.target !== bubbles) bubbles.hidden = true;
  }, true);

  function mark(node, options) {
    node.dataset.legal = String(options.length > 0);
    node.dataset.activate = String(options.some(m => m.kind === "activate" && !m.inherent));
    node.dataset.summon = String(options.some(m => m.inherent || ["normal","summon"].includes(m.kind)));
    node.dataset.pick = String(options.some(m => ["choice","discard","position"].includes(m.kind)));
  }

  function showPopup(title) {
    dismiss();
    const heading = element("h2", title);
    heading.id = "duel-question";
    const header = element("div", null, "live-section");
    header.append(heading, button("Close", dismiss));
    const list = element("div", null, "pick-list");
    popup.replaceChildren(header,list);
    popup.hidden = false;
    return list;
  }

  function picture(node, c) {
    if (!c) return;
    if (c.hidden || !c.id) node.append(icon("emblem"));
    else {
      node.append(artwork(c));
      hover(node,c,cards());
    }
  }

  // Keep the exact move object, including the physical copy and its cost.
  // A public deck tile stays anonymous even when that copy is searchable.
  function costCard(m) {
    const card = copy(m.cost);
    return m.costId ? {...card, hidden:false, id:m.costId, name:m.costName} : card;
  }

  function pickCards(m) {
    if (m.kind === "choice" && m.selected >= 0) {
      const card = copy(m.selected);
      return [m.choiceId ? {...card, hidden:false, id:m.choiceId, name:m.choiceName} : card];
    }
    if (m.kind === "choice") return (m.group ?? []).map(copy);
    if (m.kind === "attack" && m.target >= 0) return [copy(m.target)];
    const slots = [...(m.group ?? [])];
    if (m.kind === "activate") slots.push(m.cost,m.target,m.second);
    const related = [...new Set(slots.filter(i => i >= 0 && i !== m.source))];
    return related.length ? related.map(slot => slot === m.cost ? costCard(m) : copy(slot)) : [copy(m.source)];
  }

  function pickList(title, moves, choose = execute, key) {
    const list = showPopup(title);
    for (const m of moves) {
      const b = button(null, () => choose(m), "pick-option");
      b.dataset.kind = m.kind;
      const art = element("span", null, "pick-art");
      const items = key === "cost" && m.cost >= 0 ? [costCard(m)] :
        key === "group" ? (m.group ?? []).map(copy) :
        key && key !== "selected" && m[key] >= 0 ? [copy(m[key])] : pickCards(m);
      for (const c of items) {
        const thumb = element("span", null, "pick-thumb");
        picture(thumb,c);
        art.append(thumb);
        if (c && !c.hidden) for (const t of destinations)
          if (t.node.dataset.slot === String(c.slot)) t.node.dataset.candidate = "true";
      }
      if (items.length) b.append(art);
      const search = m.kind === "choice" && m.choiceId && copy(m.selected)?.zone === "Deck";
      const description = key && items.length ? items.map(cardName).join(" + ") : m.label;
      b.append(element("strong", search ? m.choiceName : description));
      if (search) b.append(element("small", "Deck → " + (places[m.zone] || "Select")));
      b.setAttribute("aria-label", search ? m.choiceName : description);
      list.append(b);
    }
  }

  function groupMoves(moves, key) {
    const groups = new Map();
    for (const m of moves) {
      const id = key(m);
      if (!groups.has(id)) groups.set(id,[]);
      groups.get(id).push(m);
    }
    return [...groups.values()];
  }

  function intend(moves, drop) {
    if (!moves.some(m => m.kind === "activate")) return chooseMove(moves,drop);
    if (moves.every(m => m.kind === "activate" && m.ability === moves[0].ability && m.source === moves[0].source))
      return confirmAction(moves,drop);
    return actionList(moves,drop);
  }

  function actionList(moves,drop) {
    const groups = groupMoves(moves,m => JSON.stringify([m.source,m.kind,m.ability]));
    const list = showPopup("Choose an action");
    for (const group of groups) {
      const m = group[0], c = copy(m.source);
      const b = button(null,() => intend(group,drop),"pick-option");
      const art = element("span",null,"pick-art");
      const thumb = element("span",null,"pick-thumb");
      picture(thumb,c);
      art.append(thumb);
      const label = {normal:"Normal summon",summon:"Special summon",stance:"Change position",
        activate:m.inherent ? "Special summon" : "Activate · " + m.ability,attack:"Attack",set:"Set"};
      b.append(art,element("strong",cardName(c)),element("small",label[m.kind] ?? m.label));
      list.append(b);
    }
  }

  const field = slot => destinations.find(t => t.pos >= 0 && t.node.dataset.slot === String(slot));
  const pendingPlacement = m => m.position >= 0 && (m.zone === "Monster" || m.zone === "BackRow");

  function highlight(choices,title,subject,buttons = [],chosen = []) {
    dismiss();
    boardPick = choices;
    table.dataset.selecting = "true";
    for (const target of choices.keys()) {
      target.node.dataset.candidate = "true";
      target.node.tabIndex = 0;
    }
    for (const slot of chosen) {
      const t = field(slot);
      if (t) t.node.dataset.chosen = "true";
    }
    ask(title,[...buttons,button("Cancel",cancelPick)],subject);
  }

  function place(moves,drop) {
    const first = moves[0], card = copy(first.source);
    const choices = new Map();
    for (const group of groupMoves(moves,m => m.position)) {
      const t = destinations.find(t => t.pos === group[0].position && t.name === first.zone &&
        (t.player < 0 || t.player === card.player));
      if (t) choices.set(t,() => orient(t,group));
    }
    if (!choices.size) return fail(Error("No matching field zone. Reload the duel to retry."));
    if (choices.has(drop)) return choices.get(drop)();
    highlight(choices,first.zone === "Monster" ? "Choose a highlighted monster zone" :
      "Choose a highlighted spell or trap zone",card);
    if (first.kind === "position" && choices.size === 1 && moves.length > 1)
      return choices.values().next().value();
  }

  function orient(t,group) {
    if (group.length === 1) return execute(group[0]);
    const c = copy(group[0].source);
    const again = () => orient(t,group);
    highlight(new Map([[t,again]]),"Choose battle position",c,[button("Show positions",again)]);
    stanceAnchor = t.node;
    t.node.dataset.placing = "true";
    for (const m of group) {
      const b = button(m.stance, () => execute(m), "stance-choice");
      b.dataset.stance = m.stance;
      const face = element("span",null,"stance-art");
      face.append(artwork(c));
      b.append(face);
      bubbles.append(b);
    }
    anchorBubbles(t.node);
  }

  // Each click narrows the server's original offers. Never build a new
  // combination of materials, targets or costs on the client.
  function chooseMove(moves,drop) {
    const m = moves[0];
    const stages = [];
    if (m.kind === "choice" && moves.some(x => x.selected >= 0 && x.selected != null))
      stages.push(["Select a card", "selected"]);
    if (moves.some(x => x.group?.length))
      stages.push([m.kind === "choice" && m.selected < 0 ? "Choose targets" : "Choose materials","group"]);
    if (m.kind === "activate" && moves.some(x => x.cost >= 0 && x.cost !== x.source))
      stages.push(["Choose cost","cost"]);
    if (["activate","attack"].includes(m.kind)) {
      if (moves.some(x => x.target >= 0)) stages.push(["Choose target","target"]);
      if (moves.some(x => x.second >= 0)) stages.push(["Choose second target","second"]);
    }

    function advance(pool,index,chosen) {
      const first = pool[0];
      if (index === stages.length) {
        if (pendingPlacement(first)) return place(pool,drop);
        if (pool.length === 1 && (first.kind !== "choice" || stages.length)) return execute(first);
        return pickList(game.prompt,pool);
      }
      const [title,key] = stages[index];
      const group = key === "group";
      const slots = move => group ? (move.group ?? []).filter(i => !chosen.includes(i)) :
        move[key] != null && move[key] >= 0 ? [move[key]] : [];
      const next = matches => advance(matches,index+1,[]);
      const picks = new Map();
      const other = [];
      const complete = [];
      for (const move of pool) {
        const available = slots(move);
        if (group && !available.length && chosen.length) complete.push(move);
        else if (!available.some(field)) other.push(move);
        for (const slot of available) {
          const t = field(slot);
          if (!t || picks.has(t)) continue;
          picks.set(t,() => {
            const matches = pool.filter(candidate => slots(candidate).includes(slot));
            if (!group || matches.every(x => slots(x).length === 1)) return next(matches);
            return advance(matches,index,[...chosen,slot]);
          });
        }
      }
      if (key === "target" && picks.has(drop)) return picks.get(drop)();
      if (!picks.size && !other.length) return next(complete);
      const offBoard = () => {
        const groups = groupMoves(other,x => JSON.stringify(x[key]));
        if (groups.length === 1 && first.kind !== "choice") return next(other);
        return pickList(title,groups.map(g => g[0]),choice => next(groups.find(g => g[0] === choice)),key);
      };
      if (!picks.size && !complete.length) return offBoard();
      const buttons = [];
      if (complete.length) buttons.push(button("Confirm",() => next(complete),"duel-yes"));
      if (other.length) buttons.push(button("More options",offBoard));
      highlight(picks,title + (chosen.length ? " · " + chosen.length + " selected" : ""),
        copy(first.source),buttons,chosen);
    }
    return advance(moves,0,[]);
  }

  function confirmAction(group,drop) {
    dismiss();
    confirming = true;
    const m = group[0];
    const title = m.kind === "phase" ? "Proceed to " + m.label + "?" :
      (m.inherent ? "Special summon " : "Activate ") + cardName(copy(m.source)) + "?";
    ask(title, [button("Yes", () => chooseMove(group,drop), "duel-yes"), button("Cancel", decision)],
      copy(m.source), group);
  }

  function ask(title, buttons = [], subject, group = []) {
    dock.hidden = false;
    const caption = element("div", null, "duel-caption");
    caption.append(element("div", (game.actor < 0 ? "Duel" : labels[game.actor]) + " · " + game.state.phase, "eyebrow"),
      element("strong",title));
    const move = group[0];
    if (move?.kind === "activate" && group.every(m =>
      m.cost === move.cost && m.target === move.target && m.second === move.second)) {
      const describe = card => {
        return cardName(card) + " · " + places[card.zone] + (card.position >= 0 ? " " + (card.position+1) : "");
      };
      const facts = [];
      if (move.cost >= 0) facts.push("Pay with " + describe(costCard(move)));
      for (const slot of [move.target,move.second]) if (slot >= 0) facts.push("Target " + describe(copy(slot)));
      if (facts.length) caption.append(element("small",facts.join(" · ")));
    }
    const controls = element("div",null,"duel-options");
    controls.append(...buttons);
    dock.replaceChildren();
    if (subject?.id) {
      const thumb = element("div",null,"duel-subject");
      picture(thumb,subject);
      dock.append(thumb);
    }
    dock.append(caption,controls);
  }

  function decision() {
    dismiss();
    if (timingPass() >= 0) {
      if (dragging) endDrag();
      return ask("Passing optional response…");
    }
    const moves = legal();
    const pass = moves.find(m => m.kind === "pass");
    const phases = moves.filter(m => m.kind === "phase");
    const actions = moves.filter(m => !["phase","pass"].includes(m.kind));
    if (!moves.length) {
      const link = /^Resolve CL\d+/.exec(game.prompt)?.[0];
      return ask(game.prompt, game.actor < 0 && !game.finished
        ? [button(link ?? "Continue", () => command("step", {action:-1}),"duel-yes")] : []);
    }
    if (phases.length) {
      const buttons = phases.map(m => button(m.label, () => confirmAction([m])));
      if (actions.length) buttons.unshift(button("All moves", () => actionList(actions)));
      return ask(actions.length ? "Choose an action" : "Advance phase",buttons);
    }
    if (actions.every(m => m.kind === "position")) {
      return place(actions);
    }
    if (actions.every(m => m.kind === "activate")) {
      const groups = groupMoves(actions,m => m.source + "/" + m.ability);
      const one = groups.length === 1;
      const c = copy(actions[0].source);
      const title = one ? (game.prompt.startsWith("Respond") ? game.prompt + " · " : "") +
        "Activate " + cardName(c) + " · " + actions[0].ability + "?" : game.prompt;
      const buttons = groups.map(group => button(one ? "Yes" : cardName(copy(group[0].source)) + " · " + group[0].ability,
        () => one ? chooseMove(group) : confirmAction(group),"duel-yes"));
      if (pass) buttons.push(button("Pass", () => execute(pass)));
      return ask(title,buttons,one ? c : null,one ? actions : []);
    }
    const search = actions.some(m => m.choiceId && copy(m.selected)?.zone === "Deck");
    const open = () => search ? pickList("Select a card from your Deck",actions) : chooseMove(actions);
    ask(game.prompt,[button("Select card",open,"duel-yes")]);
    open();
  }

  function showActions(node, c, options) {
    if (busy || timingPass() >= 0) return;
    preview.hidden = true;
    bubbles.replaceChildren();
    const names = {normal:"Summon",summon:"Special summon",activate:"Activate",attack:"Attack",set:"Set",
      choice:"Select",discard:"Discard",position:"Position",stance:"Change position"};
    const groups = groupMoves(options, m => m.kind + "/" + (m.ability ?? ""));
    for (const group of groups) {
      const m = group[0];
      let title = m.inherent ? "Special summon" : names[m.kind];
      if (m.ability && groups.filter(g => g[0].kind === "activate").length > 1) title += " · " + m.ability;
      const b = button(title, () => {
        bubbles.hidden = true;
        if (m.kind === "activate") return confirmAction(group);
        if (m.kind === "position" || m.kind === "choice") return decision();
        return chooseMove(group);
      }, "duel-bubble");
      b.dataset.kind = m.kind;
      bubbles.append(b);
    }
    if (!options.length) bubbles.append(element("span","No legal moves"));
    const children = cards().filter(child => child.parent === c.slot);
    if (children.length) bubbles.append(button("Attached cards", () => select({pile:children,title:"Attached cards"})));
    anchorBubbles(node);
  }

  function anchorBubbles(node) {
    bubbles.hidden = false;
    const rect = node.getBoundingClientRect();
    const box = bubbles.getBoundingClientRect();
    const x = Math.max(8, Math.min(innerWidth-box.width-8,rect.left+(rect.width-box.width)/2));
    const y = rect.top > box.height+12 ? rect.top-box.height-8 : rect.bottom+8;
    bubbles.style.left = x+"px";
    bubbles.style.top = Math.min(y,innerHeight-box.height-8)+"px";
  }

  function option(move, debug = false) {
    const node = button(move.label, () => execute(move, debug), "live-option");
    node.dataset.kind = move.kind;
    return node;
  }
  function browse(list, debug = false) {
    const group = element("div", null, "live-options");
    if (!list.length) group.append(element("p", debug ? "No debug moves here." :
      playerTurn() ? "No legal moves for this card now." : "Set the acting seat to Player to take control."));
    for (const move of list) group.append(option(move, debug));
    return group;
  }
  function select(next) {
    selection = next;
    preview.hidden = true;
    bubbles.hidden = true;
    showPanel(true);
  }
  function debugCard(c) {
    if (busy) return;
    pause(true);
    return command("debug", {slot:c.slot});
  }
  function showSelection(node) {
    const {card:c, debug, pile:list, title, choices} = selection;
    const top = element("div", null, "live-section");
    top.append(element("strong", debug ? "Debug · " + debug.name : title ?? cardName(c)),
      button("Close", () => select(null)));
    node.append(top);
    if (list) {
      const grid = element("div", null, "live-grid");
      for (const copy of list) {
        const b = tile(copy, cards());
        if (selection.inspectPrivate) b.onclick = () => debugCard(copy);
        if (selection.inspectPrivate && copy.zone === "Deck") b.append(element("small", "Draw " + (list.indexOf(copy)+1)));
        grid.append(b);
      }
      if (!list.length) grid.append(element("p", "Empty"));
      node.append(grid);
      return;
    }
    if (c) {
      const detailsRow = element("div", null, "live-detail");
      if (c.id && !c.hidden) {
        const image = artwork(c);
        hover(image, c, cards());
        detailsRow.append(image);
      }
      const info = element("div");
      info.append(element("p", details(c, cards())));
      if (!debug) info.append(button("Debug", () => debugCard(c)));
      else info.append(element("small", "Debug bypasses move legality. Drag this card or choose below. Changes enter the log."));
      const children = cards().filter(child => child.parent === c.slot);
      if (children.length) info.append(button("Attached cards", () => select({pile:children, title:"Attached cards"})));
      detailsRow.append(info);
      if (debug) drag(detailsRow, c, debug.moves, true);
      node.append(detailsRow);
      if (c.id && !c.hidden) {
        const description = element("details");
        description.append(element("summary", "Card text"));
        node.append(description);
        cardCatalog().then(db => description.append(element("p", db?.get(c.id)?.text || "Card text unavailable.")));
      }
    }
    if (debug) node.append(browse(choices ?? debug.moves, true));
    else node.append(browse(choices ?? legal().filter(m => m.source === c.slot)));
  }
  function showPanel(scroll = false) {
    if (selection && logPane.hidden) byId("toggle-logPane").onclick();
    const current = element("section", null, "live-current");
    if (selection) showSelection(current);
    const heading = element("div", null, "live-section");
    heading.append(element("div", "Duel log", "eyebrow"),
      element("small", game.index + 1 + " / " + game.log.length));
    if (game.archive) heading.append(DuelLog.archive(game.archive));
    const log = DuelLog.render(game, seek);
    panel.replaceChildren(...(selection ? [current] : []), heading, log);
    DuelLog.align(log);
    if (scroll && matchMedia("(max-width:980px)").matches)
      panel.scrollIntoView({block:"nearest"});
  }

  function cardCatalog() {
    return catalog ??= get("catalog").then(data => new Map(data.cards.map(c => [c.id,c]))).catch(() => null);
  }
  // Keep the enlarged card opposite the pointer, away from drop targets.
  function hover(node, c, all) {
    if (!c.id || c.hidden) return;
    let detail;
    const hide = () => { if (preview.firstElementChild === detail) preview.hidden = true; };
    const show = async () => {
      if (dragging || boardPick) return;
      const image = detail = artwork(c);
      preview.replaceChildren(detail, element("h2", c.name));
      if (all) preview.append(element("p", details(c, all), "meta"));
      preview.dataset.left = String(node.getBoundingClientRect().left > innerWidth / 2);
      preview.hidden = false;
      if (!all) {
        preview.append(element("small", "ID " + c.id), element("p", c.text));
        return;
      }
      const info = (await cardCatalog())?.get(c.id);
      if (info && preview.firstElementChild === image) {
        const stats = [info.type];
        if (info.type.includes("Monster")) {
          stats.push(info.attack + " ATK", info.link ? "LINK " + info.link : info.defense + " DEF");
        }
        preview.append(element("small", stats.join(" · ")),
          element("p", info.text || info.effects.map(e => e.name).join(" · ")));
      }
    };
    node.onmouseenter = show;
    node.onmouseleave = hide;
    node.onfocus = () => { if (node.matches(":focus-visible")) show(); };
    node.onblur = hide;
  }

  function card(node, c, all) {
    hover(node, c, all);
    if (!game) return;
    node.dataset.slot = String(c.slot);
    node.setAttribute("aria-label", node.title);
    node.title = "";
    const options = c.hidden && c.zone === "Deck" ? [] : legal().filter(m => m.source === c.slot);
    node.onclick = () => showActions(node,c,options);
    node.oncontextmenu = event => {
      event.preventDefault();
      return debugCard(c);
    };
    mark(node,options);
    if (options.length) drag(node, c, options, false);
  }
  function drag(node, c, options, debug) {
    node.draggable = true;
    for (const img of node.querySelectorAll("img")) img.draggable = false;
    node.ondragstart = event => {
      if (busy || timingPass() >= 0) return event.preventDefault();
      dismiss();
      dragging = {card:c,debug};
      event.dataTransfer.setData("text/plain", String(c.slot));
      event.dataTransfer.effectAllowed = "move";
      for (const target of destinations) {
        target.moves = options.filter(m => fits(target, m, c));
        if (target.moves.length) target.node.classList.add("live-drop");
      }
    };
    node.ondragend = endDrag;
  }
  function endDrag() {
    dragging = null;
    for (const target of destinations) {
      target.node.classList.remove("live-drop");
      target.moves = [];
    }
  }
  function pile(node, player, name, list) {
    if (!game) return;
    const title = labels[player] + " · " + places[name];
    const ids = new Set(list.map(c => c.slot));
    const options = legal().filter(m => ids.has(m.source));
    node.onclick = () => {
      if (name === "Deck" && options.some(m => m.choiceId)) return decision();
      select({title,pile:list});
    };
    node.oncontextmenu = event => {
      event.preventDefault();
      pause(true);
      const next = {title:"Debug · " + title, pile:list, inspectPrivate:true};
      if (list.length) return command("debug", {slot:list[0].slot}, undefined, next);
      select(next);
    };
    mark(node,options);
    zone(node, player, name, -1);
  }
  function fits(t, m, c) {
    if (m.kind === "attack" && m.target < 0) return t.name === "Direct" && t.player !== c.player;
    if (m.target >= 0 && t.node.dataset.slot === String(m.target) && m.kind !== "choice") return true;
    return t.name === m.zone && (t.player < 0 || t.player === c.player) &&
      (m.position === t.pos || m.position < 0 && t.pos < 0);
  }
  function zone(node, player, name, pos) {
    if (!game) return;
    const target = {node,player,name,pos,moves:[]};
    destinations.push(target);
    if (pos >= 0) {
      const original = node.onclick;
      node.onclick = () => {
        if (busy) return;
        if (boardPick) return boardPick.get(target)?.();
        return original?.();
      };
      if (node.dataset.slot == null) {
        node.dataset.empty = "true";
        node.setAttribute("role","button");
        node.setAttribute("aria-label",(player < 0 ? "Extra Monster Zone" : labels[player]+" · "+places[name])+" "+(pos+1));
        node.tabIndex = -1;
        node.onkeydown = e => {
          if (e.key === "Enter" || e.key === " ") { e.preventDefault(); node.onclick(); }
        };
      }
    }
    node.ondragover = event => {
      if (dragging && target.moves.length) {
        event.preventDefault();
        event.dataTransfer.dropEffect = "move";
      }
    };
    node.ondrop = event => {
      if (!dragging || !target.moves.length) return;
      event.preventDefault();
      event.stopPropagation();
      const choices = target.moves;
      const {card:c,debug} = dragging;
      endDrag();
      if (!debug) return intend(choices,target);
      if (choices.length === 1) return execute(choices[0], true);
      select({card:c, choices, debug:debug ? selection.debug : null, title:"Choose a move"});
    };
  }
  return {card, pile, zone, hover, hidePreview:() => preview.hidden = true};
})();

// Wait until the preset loader has finished touching the shared board.
globalThis.boardReady.then(() => {
  if (globalThis.location?.hash !== "#calculator") byId("quickDuel").onclick();
});

