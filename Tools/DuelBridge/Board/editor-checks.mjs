// node Board/editor-checks.mjs [port] against the running local Duel Lab.
import assert from "node:assert/strict";
import { runInNewContext } from "node:vm";
const base = "http://127.0.0.1:" + (process.argv[2] || "5187");
const request = (path,options) => fetch(base + path,options);
const source = await request("/editor.js");
assert.equal(source.status,200);
assert.match(await (await request("/editor.css")).text(),/#mirror-editor/);

let picker;
class Element {
  children = [];
  classList = { add:name => this.className += " " + name, remove() {} };
  constructor(text,value) { this.textContent = text; this.value = value; }
  append(...items) {
    for (const item of items) {
      this.children.push(item);
      if (typeof item === "object") item.parent = this;
    }
  }
  add(option) { this.append(option); }
  replaceChildren(...items) { this.children = []; this.append(...items); }
  replaceWith(node) { node.parent = this.parent; this.parent.children[this.parent.children.indexOf(this)] = node; }
  get firstElementChild() { return this.children[0]; }
  get childElementCount() { return this.children.length; }
  setAttribute(k,v) { this[k] = v; }
  querySelector(cls) { return all(this).find(el => el.className === cls.slice(1)); }
  close() { this.open = false; }
  showModal() { this.open = true; }
  select() {}
  click() { picker = this; }
}
const all = node => [node,...node.children.filter(c => typeof c === "object").flatMap(all)];
const document = { body:new Element(),createElement:tag => Object.assign(new Element(),{tag}) };
const localStorage = {
  getItem(k) { return this[k] ?? null; },
  setItem(k,v) { this[k] = v; }
};
const window = {};
runInNewContext(await source.text(),{
  window,document,localStorage,structuredClone,fetch:request,Option:Element,confirm:() => true, matchMedia:() => ({ matches:false })
});
let applied;
const open = () => window.MirrorEditor.open(async spec => { applied = spec; });
await open();
const dialog = document.body.firstElementChild;
const find = text => {
  const node = all(dialog).find(el => el.tag && (el.textContent === text || el["aria-label"] === text));
  assert.ok(node,"Expected " + text);
  return node;
};
const change = (input,value) => {
  input.value = String(value);
  return (input.oninput ?? input.onchange)();
};
const field = (text,value) => change(find(text).firstElementChild,value);
const tile = text => all(dialog).find(n => n.className === "ed-tile" && n.title === text);
const save = async () => {
  await find("Save").onclick();
  const status = dialog.querySelector(".ed-status").textContent;
  assert.match(status,/^Saved in this browser/);
  return JSON.parse(localStorage["duel-lab.mirror.v1." + find("Position name").value]);
};
const initial = await save();
assert.deepEqual(initial.players.map(p => p.cards.filter(c => c.zone === "Hand").length),[5,5]);
field("Turn",2);
field("Phase","BP");
field("Player 2 LP",2200);
field("Move to","Monster");
const used = all(dialog.querySelector(".ed-detail")).find(c => c.type === "checkbox" && c.parent.children.some(s => typeof s === "string" && s.includes("all copies")));
assert.ok(used);
used.checked = true;
used.onchange();
tile("Live☆Twin Lil-la").onclick();
field("Move to","Draw");
tile("Secret Password").onclick();
field("Move to","Draw");
field("Draw number",1);
find("Player 2").onclick();
tile("Infinite Impermanence").ondragstart({dataTransfer:{setData(){}}});
find("Spell / trap · 0").ondrop({preventDefault(){}});
find("Duplicate").onclick();
const copy = await save();
assert.equal(copy.phase,"BP");
assert.equal(copy.players[1].life,2200);
assert.equal(copy.players[0].cards.find(c => c.zone === "Monster").used[0],"partner");
assert.equal(copy.players[0].cards.find(c => c.top === 1).id,61976639);
assert.equal(copy.players[0].cards.find(c => c.top === 2).id,73810864);
assert.equal(copy.players[1].cards.find(c => c.zone === "BackRow").set,true);
await find("Load on board").onclick();
assert.equal(dialog.open,false);
assert.deepEqual(applied,copy);
await open();
assert.equal(find("Position name").value,copy.name);
field("Turn",1);
await find("Save").onclick();
assert.doesNotMatch(dialog.querySelector(".ed-status").textContent,/^Saved/);
await change(find("Load saved position"),initial.name);
await find("Load on board").onclick();
assert.deepEqual(applied,initial);
await open();
async function upload(control,contents) {
  find(control).onclick();
  picker.files = [new Blob([contents])];
  await picker.onchange();
}
await upload("Load YDK","#main\n12345678\n");
assert.match(dialog.querySelector(".ed-status").textContent,/Unknown card/);
await upload("Load YDK","#main\n36326160\n#extra\n9205574\n!side\n12345678");
find("＋ Cards").onclick();
tile("Secret Password").onclick();
field("Move to","Hand");
find("Duplicate").onclick();
const custom = await save();
assert.deepEqual(custom.players[0].cards.map(c => c.zone),["Deck","ExtraDeck","Hand"]);
assert.deepEqual(custom.players[1], initial.players[1]);
await upload("Import JSON",JSON.stringify(copy));
await find("Load on board").onclick();
assert.deepEqual(applied,copy);
console.log("Mirror editor controls, server validation and persistence passed.");
