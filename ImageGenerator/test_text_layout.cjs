// Run with Node and pass an isolated Edge profile directory in the test workspace.
const fs = require("node:fs");
const path = require("node:path");
const http = require("node:http");
const {execFile} = require("node:child_process");
const assert = require("node:assert/strict");
const read = name => fs.readFileSync(path.join(__dirname,name),"utf8");
const scripts = ["scene_editor","prompt_editor","template_fields","template_editor"].map(s => read(s+".js")).join("\n");
const profile = process.argv[2];
assert(profile && path.isAbsolute(profile), "Pass a new absolute test profile path.");
assert(!fs.existsSync(profile), "Use a fresh profile.");
function testLayout() {
  const check = (condition, message) => { if (!condition) throw Error(message); };
  try {
    settings = {templates:{},workflows:{},stages:{}};
    work = async () => ({});
    $("templatesView").hidden = false;
    $("teNew").click();
    const root = $("teFields");
    const click = name => [...root.querySelectorAll("button")].find(b => b.textContent === name).click();
    click("+ Portrait");
    click("+ Landscape");
    const t = templateEdit.definition, [portrait,landscape] = Object.keys(t.layouts);
    function setLayout(label,id) {
      const picker = $([...root.querySelectorAll("label")].find(el => el.textContent === label).htmlFor);
      picker.value = id;
      picker.dispatchEvent(new Event("change"));
    }
    setLayout("Default layout",portrait);
    check(t.defaultLayout === portrait && root.querySelector(".layoutRow button:last-child").disabled,"default protection");
    const name = root.querySelector(".layoutRow input");
    name.value = "Tall";
    name.dispatchEvent(new Event("input"));
    check(t.layouts[portrait].name === "Tall" && t.defaultLayout === portrait,"rename keeps reference");
    click("⇄");
    check(t.layouts[portrait].width === 1216 && t.layouts[portrait].height === 832,"swap");
    click("⇄");
    $("teAdd").click();
    setLayout("Image layout",landscape);
    check(t.slots[1].layout === landscape,"override");
    $("teDefaults").click();
    check([...root.querySelectorAll(".layoutRow button:last-child")].every(b => b.disabled),"slot protection");
    $("teList").querySelector('[data-index="1"]').click();
    setLayout("Image layout","workflow");
    check(t.slots[1].layout === "workflow","workflow original");
    setLayout("Image layout","");
    check(!("layout" in t.slots[1]),"inherit");
    const input = root.querySelector("textarea");
    const advanced = [...root.querySelectorAll("details")].find(d => d.firstChild.textContent.includes("Advanced scene"));
    advanced.open = true;
    advanced.dispatchEvent(new Event("toggle"));
    $("teBulk").open = true;
    $("modeEditor").show();
    const param = document.createElement("textarea");
    $("modeEditor").append(param);
    const advancedInput = root.querySelector(".scene-editor textarea");
    function exercise(box, name) {
      const set = value => {
        box.value = value;
        box.dispatchEvent(new Event("input",{bubbles:true}));
        check(box.value === value, name + " content changed");
        check(box.scrollHeight <= box.clientHeight + 1, name + " overflow");
        return box.getBoundingClientRect().height;
      };
      const line = parseFloat(getComputedStyle(box).lineHeight);
      const one = set("x");
      check(one >= line && getComputedStyle(box).resize === "none",name + " not sized");
      for (const n of [1,3,10]) {
        const h = set("x" + "\n".repeat(n));
        check(Math.abs(h-one-n*line)<2, name + " trailing lines " + [n,h,one,line]);
      }
      const text = "wrapped prompt ".repeat(30);
      const wrapped = set(text);
      check(wrapped > one, name + " wrapping");
      check(Math.abs(set(text+"\n\n")-wrapped-2*line)<2, name + " wrapped trailing lines");
      box.style.width = "95px";
      check(box.offsetHeight > wrapped && box.scrollHeight <= box.clientHeight+1,name + " reflow");
      box.style.width = "";
      check(Math.abs(set("")-one)<2,name + " shrink");
      box.parentElement.hidden = true;
      box.value = "loaded\n\n";
      box.parentElement.hidden = false;
      check(Math.abs(box.offsetHeight-one-2*line)<2,name + " reopen");
    }
    exercise(input,"template");
    exercise(advancedInput,"advanced scene");
    exercise($("teValue"),"bulk");
    exercise(param,"workflow");
    for (const id of ["teRaw","templatesJson"])
      check(getComputedStyle($(id)).fieldSizing !== "content",id + " should scroll");
    document.body.textContent = "PASS text layout";
  } catch (err) { document.body.textContent = "FAIL " + err.stack; }
}
const page = read("app.html").replace("/* prompt editors */",()=>scripts)
  .replace('send({ cmd: "ready" });',()=> "(" + testLayout + ")();")
  .replace("<script>",'<script>window.chrome.webview={postMessage(){},addEventListener(){}};');
const server = http.createServer((req,res) => {
  res.writeHead(200,{"Content-Type":"text/html; charset=utf-8"});
  res.end(page);
});
server.listen(0,"127.0.0.1",() => {
  execFile(path.join(process.env["ProgramFiles(x86)"],"Microsoft/Edge/Application/msedge.exe"),
    ["--headless","--no-first-run","--disable-background-networking","--disable-sync","--disable-gpu",
      "--user-data-dir="+profile,"--window-size=1400,900","--dump-dom","http://127.0.0.1:"+server.address().port],
    {timeout:30000,windowsHide:true,maxBuffer:4*1024*1024},(err,out,stderr) => {
      server.close();
      if (err) throw err;
      const result = out.match(/<body[^>]*>([^<]*)/i)?.[1]?.trim();
      assert.equal(result,"PASS text layout",result || stderr.slice(-500) || "Page did not run");
      console.log(result);
    });
});
