"use strict";

const byId = id => document.getElementById(id);
const preset = byId("preset"), search = byId("search"), panel = byId("panel");
const seats = ["Player", "Opponent"];
let scenario, result, line, step, tab;
let policy, pair, replanned = false;
let mirror, playback;
const tabs = ["lines", "compare", "replay", "report"];
const phaseNames = { MP1: "Main Phase 1", BP: "Battle Phase", MP2: "Main Phase 2", End: "End Phase" };

function element(tag, text, css) {
  const node = document.createElement(tag);
  if (text != null) node.textContent = text;
  if (css) node.className = css;
  return node;
}

function icon(name) {
  const ns = "http://www.w3.org/2000/svg";
  const svg = document.createElementNS(ns, "svg");
  const use = document.createElementNS(ns, "use");
  svg.setAttribute("aria-hidden", "true");
  use.setAttribute("href", "#" + name);
  svg.append(use);
  return svg;
}

function cardName(c) {
  return c.hidden ? (c.down ? "Face down" : "Unknown") : c.name;
}

function details(c, cards) {
  const parts = [cardName(c)];
  if (!c.hidden) {
    parts.push("Copy #" + c.slot);
    if (c.stance) parts.push(c.stance + " position");
    if (c.attack != null) parts.push(c.attack + " ATK");
    if (c.defense != null) parts.push(c.defense + " DEF");
    if (c.protectedBattle) parts.push("Cannot be destroyed by battle");
    if (c.reason) parts.push(c.reason);
  }
  if (c.down && !c.hidden) parts.push("Set");
  if (c.pending) parts.push("Pending return");
  const parent = cards.find(p => p.slot === c.parent);
  if (parent) parts.push("Attached to " + cardName(parent));
  for (const child of cards.filter(p => p.parent === c.slot)) {
    parts.push((child.zone === "BackRow" ? "Equipped with " : "Material · ") + cardName(child));
  }
  return parts.join(" · ");
}

function artwork(c) {
  const image = element("img", null, "art");
  image.alt = "";
  image.onerror = () => image.hidden = true;
  image.src = c.art || "/art/" + c.id + ".jpg";
  return image;
}

function inspect(title, cards, all) {
  byId("inspectTitle").textContent = title;
  const contents = byId("contents");
  contents.replaceChildren();
  if (!cards.length) contents.append(element("p", "Empty"));
  const unknown = cards.filter(c => c.hidden).length;
  if (unknown) contents.append(element("p", unknown + " hidden"));
  for (const c of cards.filter(c => !c.hidden)) {
    const info = element("p", details(c, all), "report");
    if (c.id) info.append(artwork(c));
    contents.append(info);
  }
  document.querySelector("dialog").showModal();
}

function tile(c, cards, placeholder) {
  if (!c) {
    const space = element("div", null, "space");
    space.append(icon(placeholder));
    return space;
  }
  const button = element("button", null, "card");
  button.dataset.zone = c.zone;
  button.title = details(c, cards);
  button.onclick = () => inspect(seats[c.player] + " · " + c.zone, [c], cards);
  if (c.hidden || c.down) button.classList.add("facedown");
  if (c.hidden) button.append(icon("emblem"));
  else if (c.id && !c.down) button.append(artwork(c));
  button.append(element("span", cardName(c)));
  const status = [];
  if (c.position >= 5 && c.zone === "Monster") status.push(seats[c.player]);
  if (c.down && !c.hidden) status.push("Set");
  if (c.zone === "Monster" && !c.hidden) {
    if (c.stance) button.dataset.stance = c.stance;
    if (c.protectedBattle) button.dataset.protected = "true";
    const defense = c.stance === "Defense";
    const stat = defense ? c.defense : c.attack;
    if (stat != null) status.unshift(stat + (defense ? " DEF" : " ATK"));
    button.setAttribute("aria-label", button.title);
  }
  if (c.parent != null && c.parent >= 0) status.push("Equip");
  const count = cards.filter(a => a.parent === c.slot).length;
  if (count) status.push("+" + count);
  if (status.length) button.append(element("small", status.join(" · "), "stats"));
  globalThis.Live?.card(button, c, cards);
  return button;
}

function renderSide(state, player) {
  const mine = state.cards.filter(c => c.player === player);
  const zone = name => mine.filter(c => c.zone === name);
  const seat = byId(player ? "opponent" : "player");
  const identity = element("div", seats[player], "identity");
  const life = element("div", null, "lp");
  life.append(element("small", "LP"), state.life[player]);
  identity.append(life);
  const hand = element("div", null, "hand");
  for (const card of zone("Hand")) hand.append(tile(card, state.cards));
  if (!hand.childElementCount) hand.append(element("span", "Empty hand", "meta"));
  seat.replaceChildren(identity, hand);

  function pile(name, label, symbol) {
    const cards = zone(name);
    const pending = cards.some(c => c.pending);
    const button = element("button", null, "pile");
    button.append(icon(symbol), element("b", cards.length), label + (pending ? " ↩" : ""));
    button.title = pending ? "Includes a pending return" : label;
    button.onclick = () => inspect(seats[player] + " · " + label, cards, state.cards);
    globalThis.Live?.pile(button, player, name, cards);
    return button;
  }
  function row(name) {
    const cards = zone(name), slots = Array(5).fill(null);
    for (const card of cards) {
      const pos = card.position;
      if (name === "Monster" && pos >= 5) continue;
      slots[pos >= 0 && pos < 5 && !slots[pos] ? pos : slots.indexOf(null)] = card;
    }
    return slots.map((c, i) => {
      const node = tile(c, state.cards, name === "Monster" ? "monster" : "spell");
      globalThis.Live?.zone(node, player, name, i);
      return node;
    });
  }
  const deck = pile("Deck", "Deck", "stack"), extra = pile("ExtraDeck", "Extra", "emblem");
  const gy = pile("Graveyard", "Grave", "grave"), ban = pile("Banished", "Banished", "banish");
  const monsters = row("Monster"), back = row("BackRow");
  if (player) byId("top").replaceChildren(deck, ...back, extra, gy, ...monsters, ban);
  else byId("bottom").replaceChildren(ban, ...monsters, gy, extra, ...back, deck);
}

function strategy(c) {
  if (c.lethal) return "Verified lethal";
  return c.steps.at(-1).state.life[1] === 0 ? "Unverified outcome" : "Control";
}

function strategyTag(c) {
  return element("strong", strategy(c), c.lethal ? "strategy lethal" : "strategy");
}

function renderTurn(state) {
  byId("turn").hidden = !line;
  if (!line) return;
  const phases = byId("phases");
  phases.replaceChildren();
  line.steps.forEach(({state: frame}, i) => {
    if (i && line.steps[i - 1].state.phase === frame.phase) return;
    const phase = element("button", frame.phase);
    phase.title = "Jump to " + (phaseNames[frame.phase] ?? frame.phase);
    phase.setAttribute("aria-label", phase.title);
    if (frame.phase === state.phase) phase.setAttribute("aria-current", "step");
    phase.onclick = () => go(i);
    phases.append(phase);
  });
  if (playback) {
    byId("outcome").textContent = playback.status;
    return;
  }
  byId("outcome").replaceChildren(strategyTag(line), " · " + line.damage + " projected damage");
  byId("outcome").title = line.combat ?? "";
}

function renderBoard() {
  const current = line?.steps[step];
  const state = current?.state ?? scenario.state;
  renderSide(state, 0);
  renderSide(state, 1);
  for (const [id, position] of [["leftExtra", 5], ["rightExtra", 6]]) {
    const c = state.cards.find(c => c.zone === "Monster" && c.position === position);
    byId(id).replaceChildren(tile(c, state.cards, "emblem"));
  }
  byId("phase").replaceChildren("Turn " + state.turn, element("br"), seats[state.active], element("br"), state.phase);
  renderTurn(state);
  const last = line ? line.steps.length - 1 : 0;
  byId("step").textContent = "Step " + step + " / " + last;
  byId("action").textContent = current?.label ?? "Preset position";
  byId("previous").disabled = step === 0;
  byId("next").disabled = step === last;
  byId("reset").disabled = step === 0;
  byId("decision").hidden = !line?.replan.includes(step);
  byId("consequence").textContent = line?.draws.includes(step)
    ? "Reveal the simulated draw and search from this step. This replaces the current lines."
    : state.phase === "BP"
    ? "Resolve this battle and search from the resulting position. This replaces the current lines."
    : "Search again after this removal. This replaces the current lines.";
}

function item(index, title, detail, selected, click) {
  const button = element("button", null, "item");
  const content = element("span", title);
  if (detail) content.append(element("small", detail));
  button.append(element("b", String(index).padStart(2, "0")), content);
  button.setAttribute("aria-current", String(selected));
  button.onclick = click;
  panel.append(button);
  return content;
}

function positionInfo() {
  panel.append(element("div", "Loaded position", "eyebrow row"), element("h2", scenario.name),
    element("p", scenario.description), element("div", scenario.deck + " · Seed " + scenario.seed, "meta"));
  if (scenario.targets.length) {
    const group = element("div", null, "group");
    group.append(element("div", "Search targets", "eyebrow"));
    for (const target of scenario.targets) {
      const row = element("div", null, "target");
      row.append(icon("spell"), target);
      group.append(row);
    }
    panel.append(group);
  }
}

function lineName(index) {
  return "Line " + String(index + 1).padStart(2, "0");
}

function preview(index, at) {
  line = result.lines[index];
  if (!pair.includes(index)) pair[0] = index;
  go(at ?? line.steps.length - 1);
  if (matchMedia("(max-width:980px)").matches) document.querySelector(".table").scrollIntoView();
}

// References to lines in the report and in replan requests stay stable across rankings.
function policyPicker() {
  const group = element("div", null, "priority");
  const select = element("select");
  select.id = "policy";
  const label = element("label", "Priority");
  label.htmlFor = select.id;
  result.policies.forEach((entry, i) => select.add(new Option(entry.name, i)));
  select.value = String(result.policies.indexOf(policy));
  select.onchange = () => {
    policy = result.policies[Number(select.value)];
    renderPanel(tab);
    byId("policy").focus();
  };
  group.append(label, select);
  panel.append(group);
}

function comparison() {
  panel.append(element("h2", "Compare lines"));
  policyPicker();
  const selectors = element("div", null, "selectors");
  pair.forEach((index, side) => {
    const select = element("select");
    select.id = "side" + side;
    select.setAttribute("aria-label", side ? "Second line" : "First line");
    for (const i of policy.rank) select.add(new Option(lineName(i) + " · " + result.lines[i].title, i));
    select.value = String(index);
    select.onchange = () => {
      const next = Number(select.value);
      if (pair[1 - side] === next) pair[1 - side] = index;
      pair[side] = next;
      renderPanel("compare");
      byId(select.id).focus();
    };
    selectors.append(select);
  });
  const verdict = element("p", policy.reasons[pair[0]][pair[1]], "verdict");
  verdict.setAttribute("aria-live", "polite");
  panel.append(selectors, verdict);

  const table = element("table", null, "comparison");
  function row(label, values, header = false) {
    const tr = element("tr");
    const title = element("th", label);
    title.scope = "row";
    tr.append(title);
    for (const index of pair) {
      const cell = element(header ? "th" : "td");
      if (header) cell.scope = "col";
      const items = values(result.lines[index], index);
      if (!items.length) cell.append("—");
      for (const value of items) cell.append(typeof value === "string" ? element("span", value) : value);
      tr.append(cell);
    }
    table.append(tr);
  }
  function jump(index, title, at) {
    const button = element("button", title);
    button.setAttribute("aria-label", lineName(index) + " · " + (at ? title : "Preview endboard"));
    button.onclick = () => preview(index, at);
    return button;
  }
  row("Preview", (_, i) => [jump(i, lineName(i))], true);
  row("Plan", c => [strategyTag(c)]);
  row("Damage", c => [String(c.damage)]);
  row("Opponent LP left", c => [String(c.steps.at(-1).state.life[1])]);
  row("Combat", c => c.combat ? [c.combat] : []);
  row("Exposed at end", c => [String(c.exposed)]);
  row("Cards recycled", c => [String(c.recycled)]);
  row("Actions", c => [String(c.actions)]);
  row("Draws", (c, i) => c.draws.map(n => jump(i, "Step " + n, n)));
  row("Opposing cards removed", (c, i) => c.removals.map(text => {
    const event = /^Step (\d+) · /.exec(text);
    return event ? jump(i, text, Number(event[1])) : text;
  }));
  row("In hand", c => [String(c.hand.length)]);
  row("Proven responses", c => [String(c.responses)]);
  row("Fast cards in hand", c => [String(c.fastCards)]);
  if (scenario.targets.length) row("Targets met", c => [c.satisfied.filter(Boolean).length + " / " + c.satisfied.length]);
  row("Hand", c => c.hand);
  row("Endboard", c => [c.title]);
  row("Evidence", c => c.demonstrated);
  row("Spent", c => c.spent);
  panel.append(table);
}

function renderPanel(page) {
  tab = page;
  for (const id of tabs) byId(id).setAttribute("aria-pressed", String(id === tab));
  byId("report").disabled = !result;
  byId("compare").disabled = !result || result.lines.length < 2;
  byId("replay").disabled = !line;
  panel.replaceChildren();
  panel.scrollTop = 0;
  if (!scenario) return;
  if (!result) {
    positionInfo();
    panel.append(element("p", search.disabled ? "Searching and verifying routes…" :
      "Choose Show Combo Lines to explore this position. Select any card or pile to inspect it.", "group"));
  } else if (tab === "lines") {
    panel.append(element("div", scenario.name, "eyebrow row"), element("h2", "Combo lines · " + result.lines.length));
    if (replanned) panel.append(element("p", scenario.description, "verdict"));
    if (result.lines.length > 1) policyPicker();
    panel.append(element("p", result.lines.length ? "Select a line to preview its final board. Reset returns to the starting position." :
      "No lines verified. See Report for the search limits and findings."));
    for (const i of policy.rank) {
      const candidate = result.lines[i];
      const content = item(i + 1, candidate.title, candidate.summary, candidate === line, () => preview(i));
      if (scenario.state.turn > 1) {
        const plan = strategyTag(candidate);
        plan.append(" · " + candidate.damage + " damage · " + candidate.steps.at(-1).state.life[1] + " enemy LP left");
        plan.title = candidate.combat ?? "";
        content.append(plan);
      }
      if (candidate.draws.length) content.append(element("small", "Draw at step " + candidate.draws.join(", ")));
      if (scenario.targets.length && candidate.met) content.append(element("em", "✓ Target reached"));
      else if (candidate.satisfied?.length) {
        content.append(element("small", candidate.satisfied.filter(Boolean).length + " / " + candidate.satisfied.length + " targets"));
      }
    }
  } else if (tab === "compare") {
    comparison();
  } else if (tab === "replay") {
    panel.append(element("div", lineName(result.lines.indexOf(line)), "eyebrow row"),
      element("h2", line.title), element("p", line.summary));
    if (line.combat) panel.append(element("p", line.combat, "report"));
    line.steps.forEach((s, i) => {
      const prev = line.steps[i - 1]?.state;
      const phase = s.state.phase;
      if (phase !== prev?.phase)
        panel.append(element("div", phaseNames[phase] ?? phase, "phase-label eyebrow"));
      const descriptions = [s.detail];
      for (const c of s.state.cards) {
        if (!prev || c.zone !== "Monster" || c.hidden || !c.stance || c.player !== 0) continue;
        const prior = prev.cards.find(p => p.slot === c.slot && p.zone === "Monster");
        if (prior?.stance === c.stance) continue;
        if (c.reason && s.detail?.includes(c.reason)) continue;
        descriptions.push([c.name, c.stance, c.reason].filter(Boolean).join(" · "));
      }
      const entry = item(i, s.label, descriptions.filter(Boolean).join("\n"), i === step, () => go(i));
      if (line.replan.includes(i)) entry.append(element("em", "Replanning available · " + phase));
    });
    const selected = panel.querySelector('[aria-current="true"]');
    if (selected) panel.scrollTop = selected.offsetTop - panel.firstElementChild.offsetTop - panel.clientHeight / 3;
  } else {
    positionInfo();
    panel.append(element("div", "Search report", "group eyebrow"), element("p", result.version, "meta"));
    for (const note of result.diagnostics) panel.append(element("p", note, "report"));
  }
}

function go(index) {
  if (playback) return playback.seek(index);
  step = index;
  renderBoard();
  renderPanel(line ? "replay" : "lines");
}

for (const id of tabs) byId(id).onclick = () => renderPanel(id);
byId("previous").onclick = () => go(step - 1);
byId("next").onclick = () => go(step + 1);
byId("reset").onclick = () => go(0);

async function get(path, body) {
  const options = body == null ? {} : {method:"POST", headers:{"Content-Type":"application/json"}, body:JSON.stringify(body)};
  const response = await fetch("/api/" + path, { cache: "no-store", ...options });
  const data = await response.json();
  if (!response.ok || data.error) throw new Error(data.error || response.statusText);
  return data;
}

async function run(mode) {
  const resolve = mode === "resolve";
  const loading = mode === "load";
  byId("quickDuel").disabled = byId("duel").disabled = byId("edit").disabled = byId("play").disabled = true;
  preset.disabled = search.disabled = byId("restore").disabled = byId("replan").disabled = true;
  byId("error").hidden = true;
  search.querySelector("span").textContent = loading ? "Loading…" : "Searching…";
  try {
    if (resolve) {
      byId("replan").textContent = "Replanning…";
      const query = new URLSearchParams({token: result.token, line: result.lines.indexOf(line), step});
      const response = await get("replan?" + query);
      scenario = response.scenario;
      result = response.result;
    } else {
      result = null;
      replanned = false;
    }
    line = null;
    step = 0;
    if (loading) {
      scenario = null;
      for (const id of ["player", "opponent", "top", "bottom", "leftExtra", "rightExtra"]) byId(id).replaceChildren();
      byId("phase").textContent = "Loading…";
      byId("turn").hidden = true;
      for (const id of ["previous", "next", "reset"]) byId(id).disabled = true;
      byId("decision").hidden = true;
      byId("action").textContent = "";
      byId("step").textContent = "Step 0 / 0";
      renderPanel("lines");
      if (!preset.length) {
        for (const p of await get("presets")) preset.add(new Option(p.name, p.id));
        if (!preset.length) throw new Error("No presets available.");
      }
      scenario = preset.value === "custom" ? await get("mirror", mirror) : await get("load?id=" + encodeURIComponent(preset.value));
    } else if (!resolve) {
      renderBoard();
      renderPanel("lines");
      result = preset.value === "custom" ? await get("mirror/search", mirror)
        : await get("search?id=" + encodeURIComponent(preset.value) + "&revision=" + scenario.revision);
    }
    replanned = resolve;
    if (result) {
      policy = result.policies.find(p => resolve && p.name === policy.name) ?? result.policies[0];
      const first = policy.rank[0];
      const rival = result.policies.find(p => p.rank[0] !== first)?.rank[0] ?? policy.rank[1];
      pair = [first, rival];
    }
    renderBoard();
  } catch (error) {
    byId("error").textContent = error.message;
    byId("error").hidden = false;
    if (!scenario) byId("phase").textContent = "Unavailable";
  } finally {
    byId("quickDuel").disabled = byId("duel").disabled = byId("edit").disabled = byId("play").disabled = false;
    byId("sandbox").hidden = !scenario || preset.value !== "custom" || replanned;
    byId("replan").textContent = "Resolve & replan";
    preset.disabled = search.disabled = byId("restore").disabled = byId("replan").disabled = false;
    byId("restore").hidden = !replanned;
    search.hidden = replanned;
    search.querySelector("span").textContent = scenario ? "Show Combo Lines" : "Retry Load";
    renderPanel(resolve && line ? tab : "lines");
    if (!line && result && matchMedia("(max-width:980px)").matches) document.querySelector("aside").scrollIntoView();
  }
}

preset.onchange = byId("restore").onclick = () => run("load");
byId("replan").onclick = () => run("resolve");
search.onclick = () => run(scenario ? "search" : "load");
globalThis.boardReady = run("load");
