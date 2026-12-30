// node ImageGenerator/test_template_editor.cjs [optional templates directory]
// Exercise the embedded scripts against in-memory controls and a fake WebView host.
const fs = require("node:fs"), path = require("node:path"), assert = require("node:assert/strict");
const read = file => fs.readFileSync(path.join(__dirname,file),"utf8");
const scripts = ["scene_editor","prompt_editor","template_fields","template_editor"].map(name => read(name + ".js")).join("\n");
const html = read("app.html").replace("/* prompt editors */", () => scripts);
const app = html.split("<script>")[1].split("</script>")[0];
class Element {
  constructor() {
    this.value = "";
    this.style = {};
    this.options = [];
    this.children = [];
    this.classList = {toggle(){},add(){},remove(){}};
  }
  append(...children) {
    for (const child of children) {
      child.previousElementSibling = this.children.at(-1);
      this.children.push(child);
    }
  }
  replaceChildren(...nodes) { this.children = []; this.append(...nodes); }
  add(option) { this.options.push(option); }
  set innerHTML(html) { this.options = [...html.matchAll(/<option\b/g)].map(() => new Option()); }
  addEventListener() {}
  removeAttribute() {}
  setAttribute() {}
  querySelectorAll() { return []; }
  querySelector() { return null; }
  scrollIntoView() {}
}
const controls = new Map([...html.matchAll(/\bid="([\w-]+)"/g)].map(m => [m[1],new Element()]));
const $ = id => { assert(controls.has(id),id); return controls.get(id); };
const document = Object.assign(new Element(), {getElementById:$,createElement:() => new Element()});
class Option { constructor(text,value) { Object.assign(this,{text,value}); } }
const window = {chrome:{webview:{postMessage(){},addEventListener(){}}},addEventListener(){}};
const harness = {};
const fixture = app.replace('send({ cmd: "ready" });',String.raw`
  settings = {templates:{},workflows:{},stages:{}};
  work = async () => ({});
  call = async msg => {
    if (harness.conflict) throw Error("changed on disk");
    settings.templates[msg.templateId] = structuredClone(msg.definition);
  };
  Object.assign(harness,{settings,templateIssues,templateOrder,promptChoices,actorNeeded,
    draft:()=>templateEdit, fields:window.templateFields});
`);
new Function("window","document","Option","harness","confirm","localStorage",fixture)(window,document,Option,harness,()=>true,{});
const {settings,templateIssues,templateOrder,draft} = harness;
const dir = process.argv[2] || path.join(__dirname,"templates");
let count = 0;
for (const file of fs.readdirSync(dir).filter(f => f.endsWith(".json"))) {
  const t = JSON.parse(fs.readFileSync(path.join(dir,file),"utf8").replace(/^\uFEFF/,""));
  const snapshot = structuredClone(t);
  for (const slot of [null,...t.slots]) {
    harness.fields(new Element(),{template:t,slot,settings,choices:{},change(){assert.fail("mutated on draw");}});
    count++;
  }
  assert.deepEqual(t,snapshot);
  assert.deepEqual(templateIssues({displayName:file,...t},null,{}).errors,[],file);
}
async function run() {
  $("tePreset").value = "Portrait";
  $("teNew").onclick();
  await new Promise(resolve => setImmediate(resolve));
  $("teAdd").onclick();
  $("teUp").onclick();
  assert.deepEqual(templateOrder(draft().definition),[1,0]);
  assert.equal(draft().definition.slots[0].name,"happy");
  $("teRetire").onclick();
  assert.equal(draft().definition.slots[1].retired,true);
  $("teUndo").onclick();
  assert(!draft().definition.slots[1].retired);
  $("teRedo").onclick();
  $("teRestore").onclick();
  $("teOperation").value = "generate";
  $("teValue").value = Array.from({length:50},(_,i) => "test"+i).join("\n");
  $("teApply").onclick();
  $("teAll").onclick();
  $("teOperation").value = "targetImageCount";
  $("teValue").value = "5";
  $("teApply").onclick();
  assert.equal(draft().definition.slots.length,52);
  assert(draft().definition.slots.every(s => s.targetImageCount === 5));
  const t1 = draft().definition;
  t1.layouts = {wide:{name:"Wide",width:1216,height:832}};
  $("teOperation").value = "layout";
  $("teOperation").onchange();
  $("teLayout").value = "wide";
  $("teApply").onclick();
  assert(t1.slots.every(s => s.layout === "wide"));
  assert.equal(templateIssues(t1,null,{}).errors.length,0);
  assert(templateIssues({...t1,layouts:{}},null,{}).errors.length >= 52);
  assert(templateIssues({...t1,layouts:{wide:{name:"Wide",width:0,height:832}}},null,{}).errors.length);
  const id = draft().id;
  harness.conflict = true;
  await $("teSave").onclick();
  assert.match($("teStatus").textContent,/changed on disk/);
  assert(draft().changed);
  harness.conflict = false;
  await $("teSave").onclick();
  assert(!draft().changed);
  assert.deepEqual(settings.templates[id],draft().definition);
  $("teDuplicate").onclick();
  $("teAdd").onclick();
  assert.notEqual(draft().id,id);
  assert.equal(settings.templates[id].slots.length,52);
  const t = settings.templates[id];
  t.promptDefaults = {role:"receiver"};
  t.slots[0].prompt = {role:"solo"};
  assert.equal(harness.actorNeeded(t.slots[0],{type:id},t,"person"),"");
  assert.equal(harness.actorNeeded(t.slots[1],{type:id},t,"person"),"choose a partner");
  assert(templateIssues(t,null,{}).bad.has(1));
  assert(templateIssues({displayName:"Invalid",slots:[{name:"CON",category:"test",promptGroups:[[]]}]},null,{}).errors.length >= 2);
  console.log("Passed template editor checks, including",count,"form renders.");
}
run().catch(error => {console.error(error); process.exitCode = 1; });
