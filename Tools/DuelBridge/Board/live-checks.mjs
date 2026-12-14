// node Tools/DuelBridge/Board/live-checks.mjs [port] against the local server.
// Use --timing for deterministic timing checks with no server or archive writes.
// Uses the real browser handlers and replaces only DOM, storage and timers.
import assert from "node:assert/strict";
import {runInNewContext} from "node:vm";
import {readFile} from "node:fs/promises";

const base = "http://127.0.0.1:" + (process.argv[2] || "5187");
const timingOnly = process.argv[2] === "--timing";
const steps = [];
let view;
async function timingRequest(url,options) {
  if (!url.startsWith("/api/"))
    return new Response(await readFile(new URL(url === "/" ? "index.html" : url.slice(1),import.meta.url)));
  if (url === "/api/catalog") return Response.json({cards:[]});
  if (url === "/api/presets") return Response.json([{id:"timing",name:"Timing"}]);
  const state = {turn:2,active:0,phase:"MP1",life:[8000,8000],
    cards:[{slot:0,id:14558128,name:"Ash Blossom",zone:"Hand",player:0}]};
  if (url === "/api/load?id=timing") return Response.json({state,targets:[]});
  if (url === "/api/live/step") steps.push(JSON.parse(options.body));
  else assert.ok(["/api/live/start","/api/live/seek","/api/live/load"].includes(url),url);
  return Response.json({state,index:1,log:[{label:"Start"},{label:"Activation"}],save:{setup:{},commands:[],index:1},
    modes:["player","player"],actor:0,token:"first",timingAuto:false,timingPass:1,prompt:"Respond to CL1",
    moves:[{kind:"activate",source:0,cost:-1,target:-1,second:-1,ability:"negate"},{kind:"pass"}],...view});
}
let calculations = 0;
const request = (url,options) => {
  if (timingOnly) return timingRequest(url,options);
  if (url === "/api/live/calculate") calculations++;
  return fetch(base + url,options);
};
const html = await (await request("/")).text();
assert.match(await (await request("/live.css")).text(),/playing-duel/);

class Element {
  style = {};
  children = [];
  dataset = {};
  classes = new Set();
  classList = {add:s => this.classes.add(s), remove:s => this.classes.delete(s)};
  constructor(text,value) { this.textContent = text; this.value = value; }
  append(...nodes) { this.children.push(...nodes); }
  replaceChildren(...nodes) { this.children = nodes; }
  add(option) { if (!this.length) this.value = option.value; this.append(option); }
  get childElementCount() { return this.children.length; }
  get firstElementChild() { return this.children[0]; }
  get length() { return this.children.length; }
  setAttribute(key,value) { this[key] = value; }
  querySelectorAll(selector) {
    return all(this).filter(n => selector.startsWith(".") ? n.className === selector.slice(1) : n.tag === selector);
  }
  querySelector(selector) { return this.querySelectorAll(selector)[0] ?? new Element(); }
  getBoundingClientRect() { return {left:50,top:150,bottom:210,width:100,height:60}; }
  contains(node) { return all(this).includes(node); }
  showModal() { this.open = true; }
  close() { this.open = false; }
}
const all = el => [el,...el.children.filter(c => typeof c === "object").flatMap(all)];
const ui = Object.fromEntries([...html.matchAll(/id="([^"]+)"/g)].map(m => [m[1],new Element()]));
const listeners = {};
const doc = {
  addEventListener:(event,fn) => listeners[event]=fn,
  body:new Element(),
  getElementById:id => ui[id] ?? all(doc.body).find(el => el.id === id),
  createElement:tag => Object.assign(new Element(), {tag}),
  createElementNS:() => new Element(),
  querySelector:key => ui[key]
};
for (const name of [".table",".tabs","aside"]) ui[name] = new Element();
doc.body.append(...Object.values(ui));
const localStorage = {
  getItem(k) { return this[k] ?? null; },
  setItem(k,v) { this[k] = v; }
};
let tick, delay;
const context = {document:doc, Option:Element, matchMedia:() => ({matches:false}), URLSearchParams,
  innerWidth:1600, innerHeight:900, window:{addEventListener(){}}, fetch:request, localStorage, confirm:()=>true, structuredClone,
  setTimeout:(fn,ms) => { delay = ms; return tick = fn; }, clearTimeout:()=>tick = null };
for (const file of ["editor","app","play","log","live"]) {
  const response = await request("/" + file + ".js");
  assert.equal(response.status,200);
  await runInNewContext(await response.text(),context);
}
const text = node => all(node).map(n => n.textContent).join(" ");
const has = (node,what) => assert.ok(text(node).includes(what),what + " absent in " + text(node));
async function click(label,node = doc.body) {
  const item = all(node).find(n => n.onclick && n.textContent === label);
  assert.ok(item && !item.disabled,"Expected " + label + " in " + text(node));
  await item.onclick();
  assert.ok(ui.error.hidden,ui.error.textContent);
}
assert.ok(ui.error.hidden,ui.error.textContent);
const opening = doc.body.querySelector(".new-duel");
const field = name => all(opening).find(el => el["aria-label"] === name);
if (timingOnly) {
  const dock = doc.body.querySelector(".duel-dock");
  await click("Start duel",opening);
  assert.equal(delay,0);
  view = {token:"auto"};
  await tick();
  assert.deepEqual(steps.pop(),{token:"first",action:1});
  const first = tick;
  await click("Auto",ui.player);
  has(dock,"Pass");
  assert.equal(tick,null);
  await click("All",ui.player);
  assert.ok(tick);
  await first();
  assert.equal(steps.length,0,"Cancelled Auto callback ran after switching Off");
  const stale = tick;
  await click("Pause",ui.livebar);
  assert.equal(tick,null);
  has(dock,"Pass");
  await stale();
  assert.equal(steps.length,0);
  await click("Resume",ui.livebar);
  view = {actor:1,timingAuto:true,token:"second"};
  await tick();
  assert.deepEqual(steps,[{token:"auto",action:1}]);
  assert.equal(tick,null,"Auto must prompt at important windows");
  has(dock,"Pass");
  assert.equal(ui.player.querySelector(".live-timing").textContent,"Off");
  assert.equal(ui.opponent.querySelector(".live-timing").textContent,"Auto");
  await click("Auto",ui.opponent);
  await click("All",ui.opponent);
  const old = tick;
  await click("Undo");
  assert.equal(tick,null);
  await old();
  assert.equal(steps.length,1);
  await click("Resume",ui.livebar);
  const pending = tick;
  await click("New duel",ui.livebar);
  assert.equal(tick,null);
  await pending();
  assert.equal(steps.length,1);
  await click("Cancel",opening);
  assert.ok(tick);
  await click("Save duel",ui.livebar);
  const picker = ui.livebar.querySelector("select");
  picker.value = ui.livebar.querySelector("input").value;
  await picker.onchange();
  assert.equal(tick,null);
  has(dock,"Pass");
  await click("Resume",ui.livebar);
  view = {timingPass:-1,token:"third"};
  await tick();
  assert.deepEqual(steps[1],{token:"second",action:1});
  assert.equal(tick,null,"Off must stop at an unskippable decision");
  await click("Off",ui.player);
  assert.equal(ui.player.querySelector(".live-timing").textContent,"Auto");
  assert.equal(tick,null);
  assert.ok(ui.error.hidden,ui.error.textContent);
  console.log("Passed response timing, pause, stale callbacks, seek, load and per-seat settings.");
  process.exit(0);
}
const first = field("Starting player");
assert.ok(opening.open && !doc.body.classes.has("playing-duel"));
assert.equal(first.value,"random");
assert.equal(field("Opening hands").value,"shuffle");
assert.equal(field("Shuffle seed").value,"random");
assert.ok(field("Custom seed").disabled);
assert.equal(field("Player 1").value,"player");
assert.equal(field("Player 2").value,"bot");
field("Shuffle seed").value = "custom";
field("Shuffle seed").onchange();
field("Custom seed").value = "0";
await click("Start duel",opening);
assert.ok(opening.open);
has(opening,"whole number");
field("Custom seed").value = "23456";
field("Player 1").value = "idle";
field("Player 2").value = "player";
first.value = "p2";
await click("Start duel",opening);
assert.ok(!opening.open);
assert.ok(ui.phase.children.includes("Player 2"));
assert.equal(ui.player.querySelector(".live-mode").textContent,"idle");
assert.equal(ui.opponent.querySelector(".live-mode").textContent,"player");
assert.equal(ui.player.querySelectorAll(".live-timing").length,0);
assert.equal(ui.opponent.querySelector(".live-timing").textContent,"Auto");
assert.equal(ui.player.querySelectorAll(".card").length,5);
assert.equal(ui.opponent.querySelectorAll(".card").length,5);
async function saveOpening(name) {
  ui.livebar.querySelector("input").value = name;
  await click("Save duel",ui.livebar);
  return JSON.parse(localStorage.getItem("duel-lab.match.v1." + name));
}
const dealt = await saveOpening("Shuffle");
assert.equal(dealt.setup.active,1);
assert.equal(dealt.setup.seed,23456);
assert.deepEqual(dealt.opening,{seed:23456,first:"p2",shuffle:true});
await click("New duel",ui.livebar);
await click("Cancel",opening);
assert.ok(!opening.open);
assert.ok(ui.phase.children.includes("Player 2"));
await click("New duel",ui.livebar);
await click("Restart same seed",opening);
assert.deepEqual((await saveOpening("Restart")).setup,dealt.setup);
await click("New duel",ui.livebar);
await click("Reshuffle",opening);
const fresh = await saveOpening("Reshuffle");
assert.equal(fresh.setup.active,1);
assert.ok(fresh.setup.seed > 0 && fresh.setup.seed !== dealt.setup.seed);
assert.deepEqual(fresh.modes,dealt.modes);
await click("New duel",ui.livebar);
field("Opening hands").value = "preset";
field("Starting player").value = "p1";
field("Shuffle seed").value = "custom";
field("Shuffle seed").onchange();
field("Custom seed").value = "137";
await click("Start duel",opening);
assert.equal(ui.livebar.hidden,false);
assert.ok(doc.body.classes.has("playing-duel"));
assert.equal(ui.player.querySelector(".live-mode").textContent,"player");
assert.equal(ui.opponent.querySelector(".live-mode").textContent,"bot");
assert.equal(ui.player.querySelector(".live-timing").textContent,"Auto");
assert.equal(ui.opponent.querySelectorAll(".live-timing").length,0);
assert.match(ui.panel.querySelector(".log-archive").textContent,/^Match \S+/);
assert.ok(!all(ui.opponent).some(n=>n.src),"Private bot hand revealed");
const dock = doc.body.querySelector(".duel-dock");
const bubbles = doc.body.querySelector(".duel-bubbles");
const popup = doc.body.querySelector(".duel-picker");
assert.equal(dock.hidden,false);
assert.equal(calculations,0);
assert.equal(ui.calcPane.hidden,false);
const startLog = ui.panel.querySelector(".live-log");
await ui.calculate.onclick();
assert.equal(calculations,1);
assert.equal(ui.panel.querySelector(".live-log"),startLog);
assert.ok(ui.calcLines.querySelectorAll(".calc-line").length,text(ui.calcStatus));
assert.equal(ui.calcLines.querySelectorAll("button").length,0);
const retained = ui.calcLines.firstElementChild;
retained.open = true;
await click("Calculate Steps",ui.livebar);
assert.equal(ui.calcPane.hidden,true);
await click("Calculate Steps",ui.livebar);
await click("Duel log",ui.livebar);
assert.equal(ui.logPane.hidden,true);
assert.equal(ui.calcPane.hidden,false);
await click("Duel log",ui.livebar);
await click("End Phase",dock);
has(dock,"Proceed to End Phase?");
await click("Cancel",dock);
assert.ok(!text(ui.panel).includes("End Phase"));
await click("Pause",ui.livebar);
await click("bot",ui.opponent);
await click("player",ui.opponent);
await click("idle",ui.opponent);
assert.equal(ui.opponent.querySelector(".live-mode").textContent,"bot");

const event = {preventDefault(){},stopPropagation(){},dataTransfer:{setData(){}}};
ui.bottom.children[13].onclick();
assert.ok(!all(ui.panel).some(n => n.src),"Left-click leaked deck contents");
assert.ok(!text(ui.panel).includes("Draw 1"),"Draw order shown on a private deck");
await ui.bottom.children[13].oncontextmenu(event);
assert.ok(all(ui.panel).some(n=>n.src),"Right-click should reveal the debug pile");
has(ui.panel,"Draw 1");
// Wait for the selected copy's debug panel before inspecting another card.
await ui.panel.querySelector(".card").onclick();
has(ui.panel,"Debug");
await ui.opponent.querySelector(".card").oncontextmenu(event);
has(ui.panel,"Debug");
ui.panel.querySelector(".live-detail").ondragstart(event);
assert.ok(ui.top.children[7].classes.has("live-drop"));
await ui.top.children[7].ondrop(event);
has(ui.panel,"Debug ·");
assert.equal(ui.calcSource.dataset.stale,"true");
assert.equal(ui.calcLines.firstElementChild,retained);
assert.equal(retained.open,true);
await click("Undo");
assert.equal(ui.calcSource.dataset.stale,"false");
assert.equal(ui.opponent.querySelectorAll(".card").length,5);
const ki = ui.player.querySelector(".card");
await ki.onmouseenter();
const hover = doc.body.querySelector(".live-preview");
assert.equal(hover.hidden,false);
has(hover,"Ki-sikil");
assert.match(hover.firstElementChild.src,/36326160/);
assert.ok(hover.children.at(-1).textContent.length > 50);
ki.onmouseleave();
assert.equal(hover.hidden,true);
ki.onclick();
assert.equal(ki.dataset.summon,"true");
assert.equal(bubbles.hidden,false);
has(bubbles,"Summon");
listeners.pointerdown({target:doc.body});
assert.equal(bubbles.hidden,true);
ki.onclick();
await click("Summon",bubbles);
const marked = row => row.children.filter(n => n.dataset.candidate === "true");
assert.equal(popup.hidden,true);
assert.equal(marked(ui.bottom).length,5);
assert.equal(marked(ui.top).length,0);
assert.equal(ui.leftExtra.firstElementChild.dataset.candidate,undefined);
listeners.keydown({key:"Escape"});
assert.equal(marked(ui.bottom).length,0);
ki.onclick();
await click("Summon",bubbles);
listeners.contextmenu({...event,stopPropagation(){}});
assert.equal(marked(ui.bottom).length,0);
ki.ondragstart(event);
const target = ui.bottom.children[2];
assert.ok(target.classes.has("live-drop"));
assert.ok(!ui.top.children.some(c=>c.classes.has("live-drop")));
await target.ondrop(event);
assert.ok(ui.error.hidden,ui.error.textContent);
has(ui.bottom.children[2],"Ki-sikil");
assert.ok(all(doc.body.querySelector(".live-timeline")).find(n => n.textContent === "Redo").disabled,
  "Redo discarded by branching");
ui.bottom.children[2].onclick();
assert.equal(ui.bottom.children[2].dataset.activate,"true");
has(bubbles,"Activate");
await click("Activate",bubbles);
has(dock,"Activate Live☆Twin Ki-sikil?");
await click("Yes",dock);
has(ui.panel,"Chain start");
assert.ok(ui.calculate.disabled);
assert.equal(ui.calcSource.dataset.stale,"true");
assert.equal(tick,null);
// A paused player can advance the link entirely from the bottom prompt.
has(dock,"Respond to CL1");
has(dock,"Pay with Ash Blossom");
await click("Pass",dock);
assert.equal(tick,null);
await click("Resolve CL1",dock);
has(dock,"CL1 · Choose for Live☆Twin Ki-sikil");
assert.equal(popup.hidden,false);
has(popup,"Select a card from your Deck");
const partners = popup.querySelectorAll(".pick-option");
assert.equal(partners.length,4);
assert.ok(partners.every(n => text(n).includes("Lil-la") && n.querySelector("img").src));
assert.ok(!text(popup).includes("Draw ") && !text(popup).includes("Deck #"));
assert.ok(!all(ui.panel).some(n => n.src));
await click("Close",popup);
assert.equal(popup.hidden,true);
await click("Select card",dock);
assert.equal(popup.querySelectorAll(".pick-option").length,4);
ui.livebar.querySelector("input").value = "Search";
await click("Save duel");
await popup.querySelector(".pick-option").onclick();
has(dock,"Choose a highlighted monster zone");
assert.equal(marked(ui.bottom).length,4);
assert.equal(marked(ui.top).length,0);
assert.equal(ui.bottom.children[2].dataset.candidate,undefined);
await ui.bottom.children[5].onclick();
has(dock,"Choose battle position");
assert.equal(bubbles.querySelectorAll(".stance-choice").length,2);
await click("Defense",bubbles);
has(ui.bottom.children[5],"Lil-la");
assert.equal(ui.bottom.children[5].dataset.stance,"Defense");
assert.ok(text(ui.panel).includes("Chain end"));
const savedPicker = ui.livebar.querySelector("select");
savedPicker.value = "Search";
await savedPicker.onchange();
assert.equal(popup.querySelectorAll(".pick-option").length,4);
assert.equal(tick,null);
await click("Undo");
await click("Undo");
ui.livebar.querySelector("input").value = "Mid-chain";
await click("Save duel");
assert.ok(localStorage.getItem("duel-lab.match.v1.Mid-chain"));
await click("Undo");
await click("Redo");
has(ui.panel,"Chain start");
await click("Undo");
const picker = ui.livebar.querySelector("select");
picker.value = "Mid-chain";
await picker.onchange();
assert.ok(ui.error.hidden,ui.error.textContent);
has(ui.panel,"Chain start");
assert.equal(tick,null);
for (let i=0;i<10 && !text(ui.panel).includes("Chain end");i++) {
  if (!doc.getElementById("live-single").disabled) await click("Step");
  else {
    const move = all(dock).find(n => n.textContent === "Pass") ?? popup.querySelectorAll(".pick-option")[0];
    assert.ok(move,text(dock));
    await move.onclick();
    assert.ok(ui.error.hidden,ui.error.textContent);
  }
}
has(ui.panel,"Chain end");
const events = ui.panel.querySelectorAll(".live-event");
assert.equal(events[0]["aria-current"],"true");
assert.equal(events.at(-1).children[0].textContent,"00");
await events.at(-1).onclick();
assert.equal(ui.player.querySelectorAll(".card").length,5);
await click("player",ui.player);
await click("Resume");
assert.ok(tick);
await tick();
assert.ok(ui.error.hidden,ui.error.textContent);
await click("Pause",ui.livebar);
await click("Undo");
await click("idle",ui.player);
await click("Resume");
assert.ok(tick);
await tick();
assert.ok(ui.error.hidden,ui.error.textContent);
const decision = ui.panel.querySelector(".bot-decision");
has(decision,"Bot · ");
assert.equal(decision.childElementCount,1,"Private details default to closed");
decision.open = true;
decision.ontoggle();
has(decision,"Rule · ");
has(decision,"legal action");
await click("Pause",ui.livebar);
await click("Undo");
await click("Redo");
assert.ok(ui.panel.querySelector(".bot-decision").open);
ui.livebar.querySelector("input").value = "Bot replay";
await click("Save duel");
const botReplay = ui.livebar.querySelector("select");
botReplay.value = "Bot replay";
await botReplay.onchange();
assert.ok(ui.error.hidden,ui.error.textContent);
has(ui.panel,decision.firstElementChild.textContent);
assert.equal(ui.panel.querySelector(".bot-decision").childElementCount,1);
await click("Exit duel");
assert.ok(ui.livebar.hidden && !doc.body.classes.has("playing-duel"));
await ui.quickDuel.onclick();
assert.ok(opening.open);
// Keep this phase-transition fixture free of random opposing fast effects.
field("Opening hands").value = "preset";
field("Starting player").value = "p1";
await click("Start duel",opening);
assert.ok(doc.body.classes.has("playing-duel"));
await click("Pause",ui.livebar);
await click("End Phase",dock);
await click("Yes",dock);
has(dock,"End Phase");
await click("Continue",dock);
assert.equal(ui.phase.children.at(-1),"End");
has(ui.panel,"Turn 1 · P1 · End");
// Tiny named fixtures keep the selectable zones and targets unambiguous.
async function fixture(cards,opponent) {
  const setup = {name:"Placement test",seed:137,turn:2,phase:"MP1",active:0,
    players:[{life:8000,cards},{life:8000,cards:opponent}]};
  localStorage.setItem("duel-lab.match.v1.Zones",JSON.stringify({
    version:1,setup,modes:["player","idle"],index:0,commands:[]
  }));
  const dropdown = ui.livebar.querySelector("select");
  dropdown.value = "Zones";
  await dropdown.onchange();
  assert.ok(ui.error.hidden,ui.error.textContent);
}
const deal = {id:6636319,zone:"Monster",position:0,proper:true,special:true,stance:"Attack"};
const costs = [73810864,81078880,36609519];
await fixture([deal,...costs.map((id,i) => ({id,zone:i === 2 ? "ExtraDeck" : "Deck"})),
  {id:14558128,zone:"Deck"}],[{id:82699999,zone:"Deck"}]);
ui.bottom.children[1].onclick();
await click("Activate",bubbles);
await click("Yes",dock);
has(popup,"Choose cost");
const offered = popup.querySelectorAll(".pick-option");
assert.equal(offered.length,3);
assert.ok(offered.every(n => text(n).includes("Lil-la")),text(popup));
for (const id of costs) {
  const option = offered.find(n => n.querySelector("img").src?.includes(String(id)));
  assert.ok(option,"Missing eligible cost art " + id);
  const thumb = option.querySelector(".pick-thumb");
  await thumb.onmouseenter();
  has(hover,"Lil-la");
  assert.ok(hover.children.at(-1).textContent.length > 20);
  thumb.onmouseleave();
}
await offered.find(n => n.querySelector("img").src.includes("81078880")).onclick();
has(ui.panel,"Lil-la Treat");
const trap = {id:10045474,zone:"Hand"};
const blocker = {id:36326160,zone:"Monster",position:1,stance:"Attack"};
await fixture([trap],[blocker]);
ui.player.querySelector(".card").onclick();
await click("Set",bubbles);
assert.equal(marked(ui.bottom).length,5);
assert.equal(marked(ui.top).length,0);
await ui.bottom.children[11].onclick();
has(ui.bottom.children[11],"Set");
await click("Undo");
ui.player.querySelector(".card").onclick();
await click("Activate",bubbles);
await click("Yes",dock);
assert.equal(marked(ui.top).length,1);
await marked(ui.top)[0].onclick();
assert.equal(marked(ui.bottom).length,5);
await ui.bottom.children[8].onclick();
has(ui.bottom.children[8],"Impermanence");
has(ui.panel,"Chain start");
await fixture([blocker,{id:73810864,zone:"Monster",position:4,stance:"Defense"},
  {id:9205574,zone:"ExtraDeck"}],[{id:14558128,zone:"Deck"}]);
ui.bottom.children[7].onclick();
ui.panel.querySelector(".card").onclick();
await click("Special summon",bubbles);
assert.equal(marked(ui.bottom).length,2);
await ui.bottom.children[5].onclick();
assert.equal(marked(ui.bottom).length,1);
await ui.bottom.children[2].onclick();
assert.equal(marked(ui.bottom).length,0);
assert.equal(ui.leftExtra.firstElementChild.dataset.candidate,"true");
assert.equal(ui.rightExtra.firstElementChild.dataset.candidate,"true");
await ui.rightExtra.firstElementChild.onclick();
has(ui.rightExtra,"Ki-sikil");
assert.equal(ui.rightExtra.firstElementChild.dataset.stance,"Attack");
await fixture([{id:9205574,zone:"Monster",position:0,proper:true,special:true,stance:"Attack"},
  {id:36609519,zone:"Graveyard",proper:true},
  ...[1,2,3].map(position => ({id:14558128,zone:"Monster",position,stance:"Defense"}))],
  [{id:14558128,zone:"Deck"}]);
ui.bottom.children[1].onclick();
await click("Activate",bubbles);
await click("Yes",dock);
await click("Resolve CL1",dock);
if (!popup.hidden) await popup.querySelector(".pick-option").onclick();
assert.equal(marked(ui.bottom).length,1);
listeners.keydown({key:"Escape"});
await click("Resume selection",dock);
assert.equal(marked(ui.bottom).length,1);
await ui.bottom.children[5].onclick();
has(ui.bottom.children[5],"Lil-la");
assert.equal(calculations,1,"Live actions and controls must never recalculate");
await click("Exit duel");

// Reading a bot's evaluation must not seek the history or disclose other decisions.
const log = context.DuelLog;
const failure = log.archive({id:"demo",error:"Disk full"});
has(failure,"Disk full");
assert.equal(failure.role,"alert");
const bot = {strategy:"Extend",reason:"Test private resource",rule:"plan",replan:"Draw",
  evaluation:{lines:[{rank:1,title:"Private line",comparison:"More responses"}]}};
const history = {index:1,archive:{id:"test"},save:{commands:[{signature:"first"}]},
  log:[{label:"Start"},{label:"Summon",bot}]};
let sought;
const rendered = log.render(history, index => sought = index);
ui.panel.replaceChildren(rendered);
const info = rendered.querySelector(".bot-decision");
has(info,"Extend");
assert.ok(!text(info).includes("private resource"));
info.open = true;
info.ontoggle();
for (const detail of ["Test private resource","Replan · Draw","Private line","More responses"]) has(info,detail);
assert.equal(sought,undefined);
rendered.querySelector(".live-event").onclick();
assert.equal(sought,1);
history.save.commands[0].signature = "branch";
assert.ok(!log.render(history).querySelector(".bot-decision").open);
info.open = false;
info.ontoggle();
assert.ok(!text(info).includes("private resource"));
console.log("Passed control modes, privacy, debug, hover, drag, bubbles, phase confirmation, chain log, eligible search art, save/load, timeline and branching.");
