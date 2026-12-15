// node Tools/DuelBridge/Board/live-checks.mjs [port] against the local server.
// Use --timing or --calculator for deterministic checks with no server or archive writes.
// Uses the real browser handlers and replaces only DOM, storage and timers.
import assert from "node:assert/strict";
import {runInNewContext} from "node:vm";
import {readFile} from "node:fs/promises";

const base = "http://127.0.0.1:" + (process.argv[2] || "5187");
const timingOnly = process.argv[2] === "--timing";
const calculatorOnly = process.argv[2] === "--calculator";
const openings = [];
let cancelOpening;
let otherJob;
let rankedRoutes;
let exploration;
let responsePreset;
async function calculatorRequest(url,options) {
  if (url === "/api/calculator" && !options.body) return Response.json({
    anyCard:true,
    decks:[{name:"Twin",main:[1,1,2],extra:[3],goals:["Link"],handSize:3},
      {name:"Other",main:[2],extra:[],goals:[]}],
    cards:{1:{name:"Alpha",text:"Card text"},2:{name:"Beta"},3:{name:"Link"}}
  });
  if (url.startsWith("/api/calculator/progress")) return Response.json(otherJob || {progress:30});
  if (url === "/api/calculator/cancel") {
    if (otherJob?.id) {
      assert.equal(JSON.parse(options.body).id,otherJob.id);
      otherJob = {error:"Calculation cancelled."};
      return Response.json({});
    }
    assert.equal(JSON.parse(options.body).id,openings.at(-1).id);
    cancelOpening(Response.json({error:"Cancelled"},{status:400}));
    return Response.json({});
  }
  if (url === "/api/calculator") {
    openings.push(JSON.parse(options.body));
    if (otherJob) return Response.json(otherJob);
    if (rankedRoutes) return Response.json({elapsedMs:22,routes:rankedRoutes,exploration,
      preset:responsePreset ?? openings.at(-1).preset,turn:openings.at(-1).turn,phased:openings.at(-1).phased});
    if (openings.length === 2) return new Promise(resolve => cancelOpening = resolve);
    return Response.json({elapsedMs:13,routes:[{hand:1,damage:0,power:2000,monsters:1,grave:1,actions:1,
      summons:1,disruptions:1,field:[3,null],steps:[{action:"Summon",card:3,effect:0,payment:[1],targets:[null],
        arrivals:[{card:3,column:5}]}]}]});
  }
  return timingRequest(url,options);
}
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
  if (calculatorOnly) return calculatorRequest(url,options);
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
  classList = {add:s => this.classes.add(s), remove:s => this.classes.delete(s), contains:s => this.classes.has(s)};
  constructor(text,value) { this.textContent = text; this.value = value; }
  append(...nodes) { this.children.push(...nodes); }
  replaceChildren(...nodes) { this.children = nodes; if (nodes[0]?.value != null) this.value = nodes[0].value; }
  reportValidity() { return true; }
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
  setTimeout:(fn,ms) => { delay = ms; return tick = fn; }, clearTimeout:id=>{ if (tick === id) tick = null; } };
if (calculatorOnly) Object.assign(context,{location:{hash:"#calculator"},crypto:globalThis.crypto});
for (const file of ["editor","app","play","log","live",...(calculatorOnly ? ["calculator"] : [])]) {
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
if (calculatorOnly) {
  assert.ok(!opening.open && !ui.openingLab.hidden);
  const {openingPool:pool, openingHand:hand, solveOpening:solve, openingRoutes:routes} = ui;
  const preset = ui.openingPreset, searchTurn = ui.openingTurn;
  const phased = ui.phasedSearch;
  assert.equal(phased.checked,false);
  assert.ok(!phased.disabled && !ui.phasedOption.hidden);
  assert.equal(preset.value,"disruption");
  assert.equal(searchTurn.value,"1");
  assert.deepEqual(preset.children.map(option => option.textContent),
    ["Max Disruption","Max Damage","Standard"]);
  assert.equal(pool.length,2);
  await pool.children[0].onmouseenter();
  has(doc.body.querySelector(".live-preview"),"Card text");
  pool.children[0].onclick();
  pool.children[0].onclick();
  assert.ok(pool.children[0].disabled);
  hand.children[0].onclick();
  assert.ok(!pool.children[0].disabled);
  ui.filterCards.value = "beta";
  ui.filterCards.oninput();
  assert.equal(pool.length,1);
  pool.children[0].onclick();
  ui.openingGoal.value = "0";
  ui.openingGoal.onchange();
  await solve.onclick();
  assert.deepEqual(openings[0],{id:openings[0].id,deck:0,goal:0,hand:[1,2],preset:"disruption",turn:1,phased:false});
  has(ui.openingStatus,"13 ms");
  const route = routes.children[0];
  route.open = true;
  route.ontoggle();
  has(route,"Material · Alpha");
  has(route,"Target · Unknown card");
  has(route,"Extra monster 1");
  preset.value = "standard";
  preset.onchange();
  assert.ok(ui.phasedOption.hidden && phased.disabled && !phased.checked);
  assert.equal(routes.length,0);
  const pending = solve.onclick();
  assert.equal(openings[1].goal,0);
  assert.equal(openings[1].preset,"standard");
  assert.ok(ui.openingDeck.disabled && hand.children[0].disabled && preset.disabled && searchTurn.disabled);
  await tick();
  assert.equal(ui.openingProgress.value,30);
  await solve.onclick();
  await pending;
  assert.notEqual(openings[1].id,openings[0].id);
  assert.deepEqual(openings[1].hand,openings[0].hand);
  has(ui.openingStatus,"Cancelled");
  assert.ok(!ui.openingDeck.disabled && !solve.disabled && !preset.disabled && !searchTurn.disabled);
  ui.drawHand.onclick();
  assert.equal(hand.length,3);
  ui.clearHand.onclick();
  assert.equal(ui.openingCount.textContent,0);
  ui.openingDeck.value = "1";
  ui.openingDeck.onchange();
  assert.ok(ui.openingGoal.disabled && ui.openingExtra.hidden);
  assert.equal(routes.length,0);
  await solve.onclick();
  assert.deepEqual(openings[2],{id:openings[2].id,deck:1,goal:-1,hand:[],preset:"standard",turn:1,phased:false});
  otherJob = {id:"another",deck:0,hand:[1],goal:-1,progress:22,elapsedMs:3200};
  await solve.onclick();
  has(ui.openingStatus,"22% · 3 s");
  assert.equal(solve.textContent,"Cancel other search");
  otherJob.progress = 56;
  await tick();
  assert.equal(ui.openingProgress.value,56);
  otherJob = null;
  await tick();
  assert.ok(!ui.openingDeck.disabled);
  assert.equal(ui.openingDeck.value,"1");
  ui.addAnyCard.onclick();
  has(hand,"Any card");
  assert.ok(ui.addAnyCard.disabled && pool.children[0].disabled);
  await solve.onclick();
  assert.deepEqual(openings.at(-1).hand,[0]);
  has(ui.openingStatus,"Hypothetical");
  hand.children[0].onclick();
  assert.ok(!ui.addAnyCard.disabled && !pool.children[0].disabled);
  function ranked(currentRank, newRank, damage, units) {
    return {currentRank,newRank,damage,actions:1,hand:1,power:100,summons:1,
      currentReason:"Ahead on damage",newReason:"Behind on effective disruption",
      score:{outcome:0,damage,threats:0,disruptionUnits:units,disruptionValue:units/300,sources:1,
        control:2,repeatNegations:1,removal:0,resourceValue:4,extraSpent:1,firstDraw:0,incomplete:true,
        protectedControl:1,flexibility:0,netCards:1,followUp:true},
      zones:{monsters:[3],spells:[null],grave:[1,1],banished:[]},
      steps:[{action:"Activate",card:1,effect:2,payment:[0],targets:[],arrivals:[]}]};
  }
  rankedRoutes = [ranked(1,2,100,450),ranked(2,1,0,600)];
  rankedRoutes[1].newScore = {...rankedRoutes[1].score,disruptionUnits:750,disruptionValue:2.5};
  exploration = {explored:60,pending:40,boards:7,newExplored:20,newBoards:2,percent:60,
    previousPercent:80,limited:true,resumed:true};
  await solve.onclick();
  const coverage = routes.querySelector(".deck-coverage");
  has(coverage,"Other");
  has(coverage,"Standard");
  has(coverage,"60% of known states");
  has(coverage,"−20 percentage points");
  has(coverage,"60 of 100 explored");
  has(coverage,"40 pending");
  has(coverage,"7 verified boards retained");
  has(coverage,"+20 states");
  has(coverage,"+2 boards");
  has(coverage,"Resumed");
  has(coverage,"Search limit reached");
  has(coverage,"can drop");
  const list = routes.querySelector(".ranked-list");
  const [npc,ai] = routes.querySelectorAll("button");
  assert.equal(ai["aria-pressed"],"true");
  const best = list.children[0];
  has(best,"Route 2");
  has(best,"#2 2 disruption");
  has(best,"#1 2.5 disruption");
  has(best,"Partial evaluation");
  const zones = best.querySelectorAll(".route-zone");
  assert.equal(zones.length,4);
  assert.deepEqual(zones.map(row => text(row).trim().replace(/\s+/g," ")),
    ["Monsters 1 Link","Spells / traps 1 Unknown card","Graveyard 2 Alpha Alpha","Banished 0 —"]);
  await zones[2].querySelector(".opening-card").onmouseenter();
  has(doc.body.querySelector(".live-preview"),"Card text");
  const score = best.querySelector(".route-score");
  has(score,"Original NPC · Rank 2 Ahead on damage");
  has(score,"New AI · Rank 1 Behind on effective disruption");
  has(score,"Disruption units 600 → 750");
  has(score,"Follow-up Yes");
  has(score,"Control includes repeat negations");
  const combo = best.querySelector(".calc-line");
  combo.open = true;
  combo.ontoggle();
  has(combo,"Payment · Any card");
  const count = openings.length;
  npc.onclick();
  assert.equal(npc["aria-pressed"],"true");
  has(list.children[0],"Route 1");
  has(list.children[0],"#1 1.5 disruption");
  assert.equal(list.children[1],best);
  npc.onclick();
  assert.equal(list.children[0],best);
  assert.ok(combo.open);
  ai.onclick();
  ai.onclick();
  assert.equal(list.children[1],best);
  assert.equal(openings.length,count);
  assert.equal(routes.querySelector(".deck-coverage"),coverage);
  rankedRoutes = [ranked(1,1,0,450),ranked(2,2,0,300)];
  exploration = null;
  await solve.onclick();
  assert.equal(routes.querySelectorAll(".deck-coverage").length,0);
  has(routes.querySelector(".ranked-list").children[0],"Route 1");
  assert.equal(routes.querySelectorAll("button")[1]["aria-pressed"],"true");
  rankedRoutes = [];
  exploration = {explored:1,pending:7,boards:0,newExplored:1,newBoards:0,percent:12.5,
    previousPercent:0,limited:false,resumed:false};
  await solve.onclick();
  has(ui.openingStatus,"No verified routes");
  has(routes,"Fresh search");
  has(routes,"+12.5 percentage points");
  has(routes,"+1 state");
  assert.ok(!text(routes).includes("Search limit reached"));
  ui.openingDeck.value = "0";
  ui.openingDeck.onchange();
  assert.equal(routes.length,0);
  preset.value = "disruption";
  preset.onchange();
  ui.openingGoal.value = "0";
  pool.children[0].onclick();
  const variant = ranked(null,null,0,150);
  delete variant.currentReason;
  delete variant.newReason;
  variant.newScore = {...variant.score,disruptionUnits:225,disruptionValue:0.75};
  variant.contributions = [{card:2,role:"Removal",value:0.75}];
  variant.opponentTurn = {damage:0,disruption:0.75,lethal:false,partial:false,replayed:false,steps:[]};
  variant.zones.banished = [2];
  variant.steps[0].card = 2;
  rankedRoutes = [ranked(1,2,100,450),ranked(2,1,0,600)];
  rankedRoutes[0].contributions = [{card:1,role:"Negation",value:1},{card:1,role:"Repeat",value:0.5}];
  rankedRoutes[0].newScore = {...rankedRoutes[0].score,outcome:1};
  rankedRoutes[0].opponentTurn = {damage:800,disruption:1.5,lethal:true,partial:true,replayed:true,steps:[
    {opponent:true,action:"Summon",card:3,effect:"",targets:[],payments:[],damage:0,results:[]},
    {opponent:false,action:"Activate",card:1,effect:"Counter",payments:[2,2],targets:[3],
      damage:800,results:["Negated summon","Removed Link"]},
    {opponent:false,action:"Resolve",card:0,effect:"",targets:[],payments:[],damage:0,results:[]}
  ]};
  rankedRoutes[0].variations = [variant];
  rankedRoutes[1].contributions = [];
  rankedRoutes[1].variations = [];
  await solve.onclick();
  assert.equal(openings.at(-1).goal,0);
  has(routes.querySelector(".deck-coverage"),"Max Disruption");
  has(routes,"observed interactions");
  const rankedList = routes.querySelector(".ranked-list");
  const first = rankedList.children[0];
  has(first,"Route 1");
  has(first,"Alpha Negation 1");
  has(first,"Alpha Repeat 0.5");
  has(first,"100 current-turn damage");
  has(first,"Ongoing → Win");
  const turn = first.querySelector(".opponent-turn");
  has(turn,"Opponent turn · 800 damage · 1.5 disruption · Lethal");
  has(turn,"Replay verified");
  assert.equal(turn.querySelectorAll(".phase-heading").length,0);
  has(turn,"Partial search");
  has(turn,"simulated opponent");
  has(turn,"NPC decisions may differ");
  assert.equal(turn.querySelectorAll("li").length,0);
  turn.open = true;
  turn.ontoggle();
  const responses = turn.querySelectorAll("li");
  assert.equal(responses.length,3);
  has(responses[0],"Opponent · Summon Link");
  has(responses[1],"You · Activate Alpha Counter");
  has(responses[1],"Cost Beta Beta");
  has(responses[1],"Target Link");
  has(responses[1],"800 damage");
  has(responses[1],"Negated summon Removed Link");
  await responses[1].querySelector(".turn-card").onmouseenter();
  has(doc.body.querySelector(".live-preview"),"Card text");
  has(responses[2],"You · Resolve");
  assert.doesNotMatch(text(responses[2]),/Any card|Unknown card/);
  assert.equal(rankedList.children[1].querySelectorAll(".opponent-turn").length,0);
  const variants = first.querySelector(".route-variations");
  has(variants,"1 variation");
  variants.open = true;
  variants.ontoggle();
  has(variants,"Beta Removal 0.75");
  const variationTurn = variants.querySelector(".opponent-turn");
  has(variationTurn,"Opponent turn · 0 damage · 0.75 disruption");
  has(variationTurn,"Replay unverified");
  assert.doesNotMatch(text(variationTurn),/Replay verified|Partial search|Lethal/);
  has(variants,"Disruption units 150 → 225");
  has(variants,"Banished 1");
  assert.doesNotMatch(text(variants),/undefined|null|Rank |ranking reasons/);
  const variantSteps = variants.querySelector(".calc-line");
  variantSteps.open = true;
  variantSteps.ontoggle();
  has(variantSteps,"Effect 2 · Beta");
  const [originalOrder,,sortAI] = routes.querySelectorAll("button");
  sortAI.onclick();
  assert.equal(rankedList.children[1],first);
  originalOrder.onclick();
  assert.equal(rankedList.children[0],first);
  assert.ok(variants.open && variantSteps.open && turn.open);
  turn.ontoggle();
  assert.equal(turn.querySelectorAll("li").length,3);
  otherJob = {id:"preset",deck:0,goal:0,hand:[1],preset:"standard",progress:22,elapsedMs:1300};
  await solve.onclick();
  assert.equal(solve.textContent,"Cancel other search");
  otherJob = {routes:rankedRoutes,preset:"standard",elapsedMs:23};
  await tick();
  assert.equal(routes.length,0);
  otherJob = null;
  responsePreset = "standard";
  await solve.onclick();
  has(routes.querySelector(".deck-coverage"),"Standard");
  has(routes.querySelector(".ranked-list").children[0],"Route 2");
  assert.equal(routes.querySelectorAll(".route-variations").length,0);
  assert.equal(routes.querySelectorAll(".opponent-turn").length,0);
  otherJob = {id:"restored",deck:0,goal:0,hand:[1],preset:"standard",progress:33,elapsedMs:2000};
  await runInNewContext(await (await request("/calculator.js")).text(),context);
  assert.equal(preset.value,"standard");
  assert.equal(ui.openingGoal.value,"0");
  assert.ok(preset.disabled);
  otherJob = {routes:[],preset:"standard",elapsedMs:3000};
  await tick();
  assert.ok(!preset.disabled);
  assert.equal(searchTurn.value,"1");
  otherJob = responsePreset = null;
  otherJob = {id:"legacy",deck:0,goal:0,hand:[1],preset:"efficiency",progress:33,elapsedMs:2000};
  await runInNewContext(await (await request("/calculator.js")).text(),context);
  assert.equal(preset.value,"efficiency");
  assert.ok(preset.disabled && ui.phasedOption.hidden);
  assert.equal(searchTurn.value,"2");
  rankedRoutes[0].cardAdvantage = {opening:1,hand:3,field:2,net:4,draws:1};
  rankedRoutes[0].disruptionPeak = 2.5;
  rankedRoutes[1].cardAdvantage = {opening:1,hand:0,field:1,net:0,draws:0};
  rankedRoutes[1].disruptionPeak = 3.25;
  variant.cardAdvantage = {opening:1,hand:0,field:0,net:-1,draws:2};
  variant.disruptionPeak = null;
  otherJob = {preset:"efficiency",turn:2,routes:rankedRoutes,exploration,elapsedMs:3000};
  await tick();
  otherJob = null;
  assert.equal(preset.value,"disruption");
  assert.equal(preset.children.some(o => o.value === "efficiency"),false);
  has(ui.openingStatus,"Disruption + Card Advantage · Turn 2");
  has(routes.querySelector(".deck-coverage"),"Turn 2");
  has(routes,"Immediate wins");
  has(routes,"conditional wins");
  has(routes,"ongoing duels");
  has(routes,"before the display limit");
  has(routes,"within 1.0");
  has(routes,"net gain, then by disruption");
  has(routes,"remaining routes by disruption");
  const [advantage,neutral] = routes.querySelector(".ranked-list").children;
  has(advantage,"1.5 disruption · +4 cards");
  has(advantage,"3 in hand + 2 on field − 1 opening = +4");
  has(advantage,"1 opponent-turn draw during replay");
  has(advantage,"Disruption peak 2.5");
  has(advantage,"Opponent turn · 800 damage");
  has(neutral,"2 disruption · 0 cards");
  has(neutral,"Disruption peak 3.25");
  assert.doesNotMatch(text(routes),/efficiency|recoverable|recycled|Net cards/i);
  const options = advantage.querySelector(".route-variations");
  options.open = true;
  options.ontoggle();
  has(options,"0.75 disruption · −1 card");
  has(options,"2 opponent-turn draws during replay");
  assert.doesNotMatch(text(options),/Disruption peak|null|undefined/);
  searchTurn.value = "1";
  searchTurn.onchange();
  assert.equal(routes.length,0);
  await solve.onclick();
  assert.equal(openings.at(-1).turn,1);
  preset.value = "damage";
  preset.onchange();
  assert.ok(!phased.checked && !phased.disabled && !ui.phasedOption.hidden);
  assert.equal(searchTurn.value,"2");
  rankedRoutes[0].damage = 7200;
  await solve.onclick();
  has(ui.openingStatus,"Max Damage · Turn 2");
  has(routes,"8000 LP");
  const damaging = routes.querySelector(".ranked-list").children[0];
  has(damaging,"#2 7200 damage");
  has(damaging,"Opponent turn · 800 damage");
  assert.doesNotMatch(text(damaging),/8000 damage|Card advantage|Disruption peak/);
  const damageVariants = damaging.querySelector(".route-variations");
  damageVariants.open = true;
  damageVariants.ontoggle();
  has(damageVariants,"New AI 0 damage");
  phased.checked = true;
  phased.onchange();
  assert.equal(routes.length,0);
  const phase = effect => ({action:"Phase",opponent:true,card:0,effect,payments:[],targets:[],results:[],damage:0});
  const action = (action,card) => ({action,card,effect:0,payment:[],targets:[],arrivals:[]});
  rankedRoutes[0].steps = [action("Summon",1),action("Battle",0),action("Attack",1),
    action("Main 2",0),action("Set",2)];
  rankedRoutes[0].opponentTurn = {phased:true,completed:true,damageTaken:700,prevented:1,survived:true,
    damage:100,disruption:1.5,partial:true,replayed:true,lethal:false,steps:[
      phase("Main Phase 1"),phase("Battle Phase"),
      {...phase("Direct attack"),action:"Attack",card:3,results:["700 damage taken"]},
      {...phase("Counter"),opponent:false,action:"Activate",card:1,payments:[2],targets:[3],results:["Attack stopped"]},
      phase("Main Phase 2"),{...phase("End Phase"),results:null}]};
  variant.opponentTurn = {...rankedRoutes[0].opponentTurn,completed:false,steps:[phase("Main Phase 1")]};
  await solve.onclick();
  assert.deepEqual(openings.at(-1),{id:openings.at(-1).id,deck:0,goal:0,hand:[1],preset:"damage",turn:2,phased:true});
  has(ui.openingStatus,"Phased search");
  const experiment = routes.querySelector(".ranked-list").children[0];
  const yours = experiment.querySelector(".calc-line");
  yours.open = true;
  yours.ontoggle();
  assert.deepEqual(yours.querySelectorAll(".phase-heading").map(text),["Main Phase 1","Battle Phase","Main Phase 2"]);
  has(yours,"Attack · Alpha");
  has(yours,"Set · Beta");
  const script = experiment.querySelector(".opponent-turn");
  has(script,"700 damage taken");
  has(script,"1 attack stopped");
  has(script,"Survived");
  has(script,"Opponent End Phase reached");
  has(script,"Partial search");
  has(script,"Replay verified");
  script.open = true;
  script.ontoggle();
  assert.deepEqual(script.querySelectorAll(".phase-heading").map(text),
    ["Main Phase 1","Battle Phase","Main Phase 2","End Phase"]);
  has(script,"Scripted opponent · Attack Link");
  has(script,"Cost Beta");
  has(script,"Attack stopped");
  const phasedVariants = experiment.querySelector(".route-variations");
  phasedVariants.open = true;
  phasedVariants.ontoggle();
  has(phasedVariants,"Incomplete replay");
  has(phasedVariants,"Recorded steps verified");
  assert.doesNotMatch(text(phasedVariants),/End Phase reached|Survived/);
  otherJob = {id:"other-mode",deck:0,goal:0,hand:[1],preset:"damage",turn:2,phased:false,progress:20};
  await solve.onclick();
  assert.equal(solve.textContent,"Cancel other search");
  otherJob = {routes:[],preset:"damage",turn:2,phased:false,elapsedMs:2300};
  await tick();
  assert.equal(routes.length,0);
  assert.ok(phased.checked);
  phased.checked = false;
  phased.onchange();
  otherJob = {id:"other-turn",deck:0,goal:0,hand:[1],preset:"damage",turn:1,progress:22,elapsedMs:1300};
  await solve.onclick();
  assert.equal(solve.textContent,"Cancel other search");
  otherJob = {routes:rankedRoutes,preset:"damage",turn:1,elapsedMs:2300};
  await tick();
  assert.equal(routes.length,0);
  assert.equal(searchTurn.value,"2");
  otherJob = {id:"restore-phased",deck:0,goal:0,hand:[1],preset:"disruption",turn:1,phased:true,progress:33};
  await runInNewContext(await (await request("/calculator.js")).text(),context);
  assert.ok(phased.checked && phased.disabled);
  await solve.onclick();
  await tick();
  has(ui.openingStatus,"Calculation cancelled.");
  assert.ok(phased.checked && !phased.disabled);
  otherJob = null;
  await solve.onclick();
  assert.equal(openings.at(-1).phased,true);
  assert.equal(openings.at(-1).preset,"disruption");
  preset.value = "standard";
  preset.onchange();
  assert.ok(ui.phasedOption.hidden && phased.disabled && !phased.checked);
  otherJob = {id:"reconnected",deck:0,goal:0,hand:[1],preset:"efficiency",turn:1,progress:33,elapsedMs:2000};
  await runInNewContext(await (await request("/calculator.js")).text(),context);
  assert.equal(searchTurn.value,"1");
  assert.equal(preset.value,"efficiency");
  assert.equal(preset.children.find(option => option.value === preset.value).textContent,"Disruption + Card Advantage");
  assert.ok(searchTurn.disabled);
  await solve.onclick();
  await tick();
  has(ui.openingStatus,"Calculation cancelled.");
  assert.ok(!searchTurn.disabled && !solve.disabled);
  preset.value = "disruption";
  preset.onchange();
  assert.equal(searchTurn.value,"1");
  console.log("Passed hands, presets, turns, phased search, legacy reconnect, cancel, ranks, damage, variations and steps.");
  process.exit(0);
}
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
