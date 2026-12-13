// Run with node BoardChecks.mjs while the local board is listening.
// Execute the actual UI handlers against the server with a minimal DOM stand-in.
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { runInNewContext } from "node:vm";

const base = "http://127.0.0.1:" + (process.argv[2] ?? "5187");
const requests = [];
const request = (path, options) => {
  requests.push(path);
  return fetch(base + path, options);
};
const html = await (await request("/")).text();
assert.match(html, /Show Combo Lines/);
assert.equal((await request("/style.css")).status, 200);
assert.equal((await request("/api/load?id=missing")).status, 400);
const changed = await request("/api/search?id=ghost&revision=stale");
assert.equal(changed.status, 400);
assert.match((await changed.json()).error, /Reload/);

class Element {
  children = [];
  dataset = {};
  classList = { add() {} };
  length = 0;
  constructor(text, value) { this.textContent = text; this.value = value; }
  append(...nodes) { this.children.push(...nodes); }
  replaceChildren(...nodes) { this.children = nodes; }
  get childElementCount() { return this.children.length; }
  get firstElementChild() { return this.children[0]; }
  setAttribute(key, value) { this[key] = value; }
  add(option) { if (!this.length++) this.value = option.value; this.append(option); }
  querySelector(selector) {
    return selector === "span" ? new Element() : this.children.find(c => c["aria-current"] === "true");
  }
  showModal() { this.open = true; }
  focus() {}
}
function descendants(node) {
  return [node, ...node.children.flatMap(c => typeof c === "object" ? descendants(c) : [])];
}
const controls = id => descendants(ui.panel).find(c => c.id === id);
const withClass = name => descendants(ui.panel).filter(c => c.className === name);
const includesText = (node, text) => descendants(node).some(c => c.textContent?.includes(text)
  || c.children.some(child => typeof child === "string" && child.includes(text)));
const ui = Object.fromEntries([...html.matchAll(/id="([^"]+)"/g)].map(m => [m[1], new Element()]));
const dialog = new Element();
const tabBar = new Element();
const document = {
  getElementById: id => ui[id] ?? controls(id), createElement: () => new Element(), createElementNS: () => new Element(),
  querySelector: selector => selector === "dialog" ? dialog : selector === ".tabs" ? tabBar : undefined
};
const source = await readFile(new URL("Board/app.js", import.meta.url), "utf8");
let expireToken = false;
const fetchUI = (path, options) => request(expireToken ? path.replace(/token=[^&]+/, "token=expired") : path, options);
let tick;
const context = { document, Option: Element, URLSearchParams, matchMedia: () => ({ matches: false }), fetch: fetchUI,
  window:{}, setTimeout:fn => tick = fn, clearTimeout:() => tick = null };
await runInNewContext(source, context);
await runInNewContext(await (await request("/play.js")).text(), context);
assert.equal(ui.preset.value, "ghost");
assert.equal(ui.player.children[1].children.length, 4);
ui.player.children[1].children[0].onclick();
assert.ok(dialog.open);
await ui.search.onclick();
assert.ok(ui.error.hidden, ui.error.textContent);
const lines = withClass("item");
assert.ok(lines.length > 1);
const number = item => Number(item.children[0].textContent) - 1;
const first = number(lines[0]);
const pass = lines.find(c => includesText(c, "Pass"));
const draw = descendants(lines[0]).find(c => c.textContent?.startsWith("Draw at step "));
const drawStep = Number(draw.textContent.match(/\d+/)[0]);
assert.ok(drawStep > 0 && drawStep <= 7);
const total = Number(descendants(lines[0]).find(c => c.textContent?.includes(" actions")).textContent.match(/\d+/)[0]) + 1;
assert.equal(ui.compare.disabled, false);
const beforeComparison = requests.length;
ui.compare.onclick();
const firstVerdict = withClass("verdict")[0].textContent;
assert.ok(firstVerdict.startsWith("Line " + String(first + 1).padStart(2, "0") + " wins"));
assert.ok(includesText(ui.panel, "Step " + drawStep));
assert.ok(includesText(ui.panel, "Spent"));
for (const label of ["Damage", "Opponent LP left", "Exposed at end", "Cards recycled"])
  assert.ok(includesText(ui.panel, label));
assert.ok(controls("policy").length > 1);
controls("policy").value = "1";
controls("policy").onchange();
assert.equal(controls("policy").value, "1");
const alternate = Number(controls("side1").value);
assert.ok(withClass("verdict")[0].textContent.startsWith("Line " + String(alternate + 1).padStart(2, "0") + " wins"));
controls("side1").value = String(number(pass));
controls("side1").onchange();
assert.ok(includesText(ui.panel, "Pass"));
controls("policy").value = "0";
controls("policy").onchange();
ui.lines.onclick();
assert.equal(requests.length, beforeComparison);
const current = withClass("item");
const prior = current.find(c => includesText(c, "17 actions") && includesText(c, "✓ Target reached"));
assert.ok(prior);
assert.equal(number(prior), alternate);
prior.onclick();
assert.equal(ui.step.textContent, "Step 18 / 18");
ui.lines.onclick();
withClass("item")[0].onclick();
assert.equal(ui.step.textContent, "Step " + total + " / " + total);
assert.equal(ui.action.textContent, "End Phase");
assert.ok(includesText(ui.panel, "Main Phase 1") && includesText(ui.panel, "End Phase"));
assert.ok(!includesText(ui.phases, "BP"));
const field = () => ["bottom", "leftExtra", "rightExtra"].flatMap(id => descendants(ui[id]));
const fusion = field().find(c => c.title?.includes("Desirae") && c.dataset.stance === "Defense");
assert.ok(fusion && includesText(fusion, "DEF") && fusion.title.includes("ATK"));
fusion.onclick();
assert.ok(includesText(ui.contents, "Defense position"));
assert.ok(field().some(c => c.dataset.stance === "Attack" && includesText(c, "ATK")));
ui.reset.onclick();
assert.equal(ui.step.textContent, "Step 0 / " + total);
ui.next.onclick();
assert.match(ui.action.textContent, /Snitch/);
assert.ok(ui.decision.hidden);
ui.previous.onclick();
assert.equal(ui.step.textContent, "Step 0 / " + total);
ui.report.onclick();
assert.ok(ui.panel.children.some(c => c.textContent?.includes("Verified in line")));
ui.compare.onclick();
descendants(ui.panel).find(c => c.textContent === "Step " + drawStep && c.onclick).onclick();
assert.equal(ui.step.textContent, "Step " + drawStep + " / " + total);
assert.ok(!ui.decision.hidden && includesText(ui.player, "Unknown"));
const projectedHand = ui.player.children[1].children.length;
expireToken = true;
await ui.replan.onclick();
assert.ok(!ui.error.hidden && includesText(ui.error, "expired"));
assert.ok(!ui.decision.hidden && includesText(ui.player, "Unknown"));
assert.equal(ui.step.textContent, "Step " + drawStep + " / " + total);
expireToken = false;
await ui.replan.onclick();
assert.ok(ui.error.hidden, ui.error.textContent);
assert.ok(requests.at(-1).endsWith("&line=" + first + "&step=" + drawStep));
assert.ok(!ui.restore.hidden && ui.search.hidden && ui.decision.hidden);
assert.equal(ui.player.children[1].children.length, projectedHand);
assert.ok(!includesText(ui.player, "Unknown"));
assert.ok(includesText(ui.panel, "Drew "));
await ui.restore.onclick();
assert.ok(ui.restore.hidden && !ui.search.hidden);
assert.equal(ui.player.children[1].children.length, 4);
ui.preset.value = "empty";
await ui.preset.onchange();
assert.ok(ui.reset.disabled && ui.next.disabled && ui.report.disabled);
await ui.search.onclick();
assert.equal(ui.panel.children.filter(c => c.className === "item").length, 1);
assert.ok(ui.compare.disabled);
const back = await (await request("/api/search?id=back-row")).json();
assert.equal(back.lines[0].replan[0], 1);
assert.ok(back.lines[0].steps[1].state.cards.some(c =>
  c.player === 1 && c.zone === "Graveyard" && c.hidden && c.name === "Unknown"));
const cleared = await (await request("/api/replan?token=" + back.token + "&line=0&step=1")).json();
assert.ok(cleared.scenario.state.cards.some(c => c.player === 1 && c.zone === "Graveyard" && !c.hidden));
assert.ok(cleared.scenario.state.cards.some(c => c.player === 1 && c.zone === "Hand" && c.hidden));
assert.ok(cleared.result.lines.some(c => c.met));
async function choose(id) {
  ui.preset.value = id;
  await ui.preset.onchange();
  assert.ok(ui.error.hidden, ui.error.textContent);
  assert.ok(ui.turn.hidden);
}
await choose("wall");
const wall = descendants(ui.top).find(c => c.dataset.protected === "true");
assert.ok(wall && wall.dataset.stance === "Defense" && includesText(wall, "4000 DEF"));
wall.onclick();
assert.ok(includesText(ui.contents, "Cannot be destroyed by battle"));
await choose("lethal");
await ui.search.onclick();
assert.ok(ui.error.hidden, ui.error.textContent);
const win = withClass("item").find(c => includesText(c, "Verified lethal"));
assert.ok(win);
win.onclick();
assert.ok(!ui.turn.hidden && includesText(ui.outcome, "Verified lethal"));
ui.phases.children.find(c => c.textContent === "BP").onclick();
assert.ok(includesText(ui.phase, "BP") && includesText(ui.panel, "Battle Phase"));
await choose("interrupted");
await ui.search.onclick();
assert.ok(ui.error.hidden, ui.error.textContent);
assert.ok(includesText(ui.panel, "Control") && !includesText(ui.panel, "Verified lethal"));
const stopped = await (await request("/api/search?id=interrupted")).json();
const attempt = stopped.lines.findIndex(l => l.replan.length && l.steps[l.replan[0]].state.phase === "BP");
assert.ok(attempt >= 0);
const restart = await (await request("/api/replan?token=" + stopped.token + "&line=" + attempt +
  "&step=" + stopped.lines[attempt].replan[0])).json();
assert.ok(restart.scenario.description.includes("negated"));
assert.ok(restart.result.lines.length && restart.result.lines.every(l => !l.lethal && l.damage === 0 &&
  l.steps.every(s => s.move?.kind !== "Attack" && s.state.phase !== "MP1")));
await choose("battle-draw");
await ui.search.onclick();
assert.ok(ui.error.hidden, ui.error.textContent);
const battleDecision = () => withClass("item").find(c => includesText(c, "Replanning available · BP"));
const routeCount = withClass("item").length;
for (let i = 0; i < routeCount; i++) {
  withClass("item")[i].onclick();
  if (battleDecision() && includesText(ui.phases, "MP2")) break;
  ui.lines.onclick();
}
assert.ok(battleDecision(), "Expected a battle outcome followed by Main Phase 2");
ui.phases.children.find(c => c.textContent === "MP2").onclick();
assert.ok(includesText(ui.phase, "MP2") && includesText(ui.panel, "Main Phase 2"));
battleDecision().onclick();
assert.ok(!ui.decision.hidden && includesText(ui.phase, "BP"));
await ui.replan.onclick();
assert.ok(ui.error.hidden, ui.error.textContent);
assert.ok(!ui.restore.hidden && withClass("item").length);
console.log("Passed preset, inspection, replay, positioning, full turn, comparison, replanning and stale-input checks.");
const spec = {name:"Test mirror",seed:137,turn:1,active:0,phase:"MP1",players:[
  {life:6400,cards:[{id:36326160,zone:"Hand"},{id:73810864,zone:"Deck"},{id:9205574,zone:"ExtraDeck"}]},
  {life:8000,cards:[{id:14558128,zone:"Hand"}]}]};
context.window.MirrorEditor = {open:apply => apply(spec)};
await ui.edit.onclick();
assert.equal(ui.preset.value,"custom");
assert.equal(ui.sandbox.hidden,false);
assert.ok(!descendants(ui.opponent).some(c => c.src));
assert.ok(descendants(ui.player).some(c => c.src === "/art/36326160.jpg"));
await ui.search.onclick();
assert.ok(ui.error.hidden,ui.error.textContent);
assert.ok(withClass("item").length);
ui.mode.value = "manual";
await ui.play.onclick();
assert.ok(tick,ui.error.textContent);
ui.pause.onclick();
assert.equal(tick,null);
ui.next.onclick();
const ash = withClass("reaction").find(c => c.textContent.includes("Ash Blossom"));
assert.ok(ash);
await ash.onclick();
for (let i=0; tick && i<8; i++) await tick();
assert.ok(ui.error.hidden,ui.error.textContent);
assert.ok(includesText(ui.phase,"End"));
ui.reset.onclick();
assert.ok(includesText(ui.phase,"MP1"));
ui.stop.onclick();
assert.equal(tabBar.hidden,false);
assert.equal(ui.edit.disabled,false);
await choose("empty");
assert.equal(ui.sandbox.hidden,true);
console.log("Passed custom board, hidden art, manual interruption, pause, replay and restore checks.");
