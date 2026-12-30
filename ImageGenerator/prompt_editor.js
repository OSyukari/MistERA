// The same worker prepares the editor preview, inspection and render requests.
let actionCatalog = null, builderSerial = 0, builderKey = "", actorIndex = 0;
const builderSlot = $("builderSlot"), builderScope = $("builderScope");
function promptChoices(e, index) {
  const template = settings.templates[e.type], slot = template.slots[index];
  const result = {...template.promptDefaults};
  if (slot.action != null) result.actionId = slot.action;
  for (const key of ["role", "group"]) if (slot[key] != null) result[key] = slot[key];
  for (const layer of [slot.prompt, e.promptDefaults, e.slotPrompts?.[index]]) {
    if (!layer) continue;
    const emotion = layer.actors?.[0]?.emotion ?? result.actors?.[0]?.emotion;
    Object.assign(result,layer);
    if (emotion != null) result.actors = {0:{emotion}};
  }
  return result;
}
function showBuilderTab(id) {
  for (const [tab, panel] of [["actorTab","builderActor"], ["sceneTab","builderScene"], ["defaultsTab","builderDefaults"]]) {
    $(tab).classList.toggle("on", tab === id);
    $(tab).setAttribute("aria-pressed", tab === id);
    $(panel).hidden = tab !== id;
  }
}
for (const id of ["actorTab","sceneTab","defaultsTab"]) $(id).onclick = () => showBuilderTab(id);
showBuilderTab("actorTab");
builderSlot.onchange = () => loadBuilder(Number(builderSlot.value));
builderScope.onchange = () => loadBuilder();

function drawGlobalOptions(registry) {
  const root = $("builderDefaults");
  root.innerHTML = '<p class="note">Preferences for every folder. An explicit action option takes priority over these defaults.</p><div class="grid"></div>';
  const grid = root.lastElementChild;
  for (const [group, choices] of Object.entries(registry.options)) {
    const label = document.createElement("span"), box = document.createElement("select");
    label.textContent = group;
    box.setAttribute("aria-label", "Global " + group);
    box.add(new Option("Auto", ""));
    for (const choice of choices) box.add(new Option(choice, choice));
    box.value = settings.actionDefaults?.[group] || "";
    box.onchange = () => {
      const actionDefaults = {...settings.actionDefaults};
      if (box.value) actionDefaults[group] = box.value; else delete actionDefaults[group];
      saveSettings({actionDefaults});
    };
    grid.append(label, box, document.createElement("span"));
  }
}

function compactEdits(obj) {
  for (const [key, value] of Object.entries(obj)) {
    if (typeof value === "object" && value && !Array.isArray(value)) {
      compactEdits(value);
      if (!Object.keys(value).length) delete obj[key];
    }
  }
}

async function loadBuilder(selected) {
  const serial = ++builderSerial, it = current, tid = currentTab(), template = definition(it, tid), e = entry(tid);
  const identity = JSON.stringify([it.name,tid]);
  if (builderKey !== identity) {
    builderKey = identity;
    builderSlot.replaceChildren();
    builderScope.value = "slot";
    actorIndex = 0;
  }
  const previous = builderSlot.value;
  builderSlot.replaceChildren();
  templateOrder(template).forEach(i => {
    const s = template.slots[i];
    if (!s.retired) builderSlot.add(new Option(slotTitle(s) + (e.slotPrompts?.[i] ? " •" : ""), i));
  });
  $("builder").hidden = !builderSlot.options.length;
  if ($("builder").hidden) return;
  builderSlot.value = selected ?? previous;
  if (builderSlot.selectedIndex < 0) builderSlot.selectedIndex = 0;
  const index = Number(builderSlot.value), local = builderScope.value === "slot";
  const layer = copyOf(local ? e.slotPrompts?.[index] : e.promptDefaults);
  const lower = local ? e.promptDefaults || {} : {};
  const seed = visiblePreview(it,tid,index)?.seed ?? pickedEntry(it,tid,index)?.seed ?? e.seed;
  const folder = folderOf(it);
  // Template editing previews this slot without the more specific overrides.
  if (!local) {
    folder.config = copyOf(it.config);
    delete folder.config.templates[tid].slotPrompts;
  }
  function active() {
    return serial === builderSerial && current === it && configured(it) && tid === currentTab() && entry(tid) === e;
  }
  function update() {
    if (!active() || running) return;
    compactEdits(layer);
    if (local) {
      if (Object.keys(layer).length) (e.slotPrompts ||= {})[index] = layer;
      else if (e.slotPrompts) delete e.slotPrompts[index];
    } else if (Object.keys(layer).length) e.promptDefaults = layer;
    else delete e.promptDefaults;
    templateChanged();
    loadBuilder(index);
    drawSlots();
  }
  $("builderReset").onclick = () => {
    if (!Object.keys(layer).length || !confirm(local ? "Reset prompt overrides for this slot?" : "Reset the prompt builder defaults for this template? Slot overrides will stay.")) return;
    for (const k of Object.keys(layer)) delete layer[k];
    update();
  };
  const body = $("builderBody"), message = $("builderMessage");
  body.inert = true;
  body.setAttribute("aria-busy","true");
  message.textContent = "Resolving prompts…";
  try {
    const [registry, model] = await Promise.all([
      actionCatalog ||= work("promptCatalog"),
      work("promptEditor", {folder, template:tid, slot:index, seed})
    ]);
    if (!active()) return;
    model.catalog = registry;
    message.textContent = model.error || ("Seed " + model.seed + (local ?
      " · Edits affect this slot only." : " · Preview without slot overrides. Edits affect this template in this folder."));
    message.className = model.error ? "wferr" : "note";
    drawGlobalOptions(registry);
    drawSceneEditor($("builderScene"), model, layer, lower, update);
    drawActorEditor(model, layer, lower, update);
    body.inert = false;
  } catch (error) {
    if (active()) {
      actionCatalog = null;
      message.className = "wferr";
      message.textContent = error.message;
    }
  } finally {
    if (active()) body.setAttribute("aria-busy","false");
  }
}

function drawActorEditor(model, layer, inherited, update) {
  const root = $("builderActor");
  const flagsOpen = root.querySelector("details")?.open;
  root.replaceChildren();
  if (!model.actors.length) {
    root.textContent = model.error ? "Check the Scene settings or reset the overrides." : "No actor in this slot. Edit its prompts under Scene.";
    return;
  }
  if (!model.actors[actorIndex]) actorIndex = 0;
  const index = actorIndex, actor = model.actors[index], info = catalog[actor.id];
  const base = inherited.actors?.[index] || {}, local = layer.actors?.[index] || {};
  function edit(section, name, value) {
    const target = section ? (local[section] ||= Object.create(null)) : local;
    if (value === undefined) delete target[name];
    else Object.defineProperty(target, name, {value, enumerable:true, writable:true, configurable:true});
    (layer.actors ||= {})[index] = local;
    update();
  }
  function add(parent, tag, text, cls) {
    const el = document.createElement(tag);
    if (text != null) el.textContent = text;
    if (cls) el.className = cls;
    parent.append(el);
    return el;
  }
  const tabs = add(root, "div", "", "tabs");
  model.actors.forEach((a,i) => {
    const label = a.id ? characterName(a.id) + " · " + a.role : "Preset " + (i+1);
    add(tabs, "button", label, i === index ? "on" : "").onclick = () => {
      actorIndex = i;
      drawActorEditor(model, layer, inherited, update);
    };
  });
  const grid = add(root, "div", "", "grid");
  function field(name, label, value, choices, labels = {}) {
    add(grid, "span", label);
    const control = add(grid, choices ? "select" : "textarea");
    control.setAttribute("aria-label", label);
    if (choices) for (const item of choices) control.add(new Option(labels[item] || item, item));
    else control.rows = name === "prompt" ? 4 : 1;
    control.value = value;
    control.onchange = () => {
      if (name === "binding" && !control.value && (local.role ?? base.role) === "binding") local.role = "auto";
      edit("", name, control.value);
    };
    if (Object.hasOwn(local,name)) add(grid,"button","Reset").onclick = () => edit("",name);
    else add(grid,"span");
  }
  if (info) {
    field("emotion", "Emotion", actor.emotion, info.emotions);
    field("state", "State", actor.state, ["clothed","naked","support"]);
    if (model.aliases) {
      const binding = local.binding ?? base.binding ?? "";
      field("binding", "Binding", binding, ["", ...model.aliases], {"":"Automatic"});
      const roles = ["auto","performer","receiver","solo"];
      if (binding) roles.push("binding");
      field("role","Actor role",local.role ?? base.role ?? "auto",roles,
        {auto:"Scene default",performer:"Performer",receiver:"Receiver",solo:"Both",binding:"Binding only"});
    }
  } else field("prompt", "Preset", actor.prompt);
  field("extra", "Extra tags", local.extra ?? base.extra ?? "");
  add(root,"div","Blue tags are active in the detailed prompt. Click to force on or off. Underlines mark overrides. ↺ restores the inherited value.","note");
  const activeTags = new Set(actor.tags.map(key));
  function chips(parent, names, section, enabled, reason) {
    const row = add(parent, "div", "", "chips");
    for (const name of new Set(names)) {
      const type = section === "tags" && model.stateTags?.includes(name) ? "flags" : section;
      const own = Object.hasOwn(local[type] || {}, name), inherited = Object.hasOwn(base[type] || {}, name);
      const on = enabled(name);
      const wrap = add(row, "span");
      const btn = add(wrap, "button", name, "chip" + (on ? "" : " off") + (own || inherited ? " forced" : ""));
      btn.title = [on ? "Active" : "Inactive", own ? "Overridden here" : inherited ? "Inherited override" : "Automatic", reason].filter(Boolean).join(" · ");
      btn.setAttribute("aria-pressed", String(on));
      btn.onclick = () => edit(type, name, !on);
      if (own) {
        const reset = add(wrap,"button","↺","undo");
        reset.setAttribute("aria-label","Reset " + name);
        reset.onclick = () => edit(type,name);
      }
    }
  }
  if (info) {
    const flags = add(root,"details");
    flags.open = !!flagsOpen;
    add(flags,"summary","Actor conditions and body groups");
    add(flags,"p","These conditions control optional prompts. They are not literal prompt text.","note");
    chips(flags, [...actor.flags, ...actor.guards, ...Object.keys(local.flags || {}), ...Object.keys(base.flags || {})],
      "flags", tag => actor.flags.includes(tag), "Actor condition");
    add(flags,"h3","Requested body groups");
    chips(flags, [...model.catalog.groups,...actor.groups], "groups", group => actor.groups.includes(group), "Body group for this actor");
    const row = add(flags,"div","","row"), input = add(row,"input");
    input.type = "text"; input.placeholder = "Custom condition";
    add(row,"button","Add").onclick = () => { if (input.value.trim()) edit("flags",input.value.trim(),true); };
  }
  const shown = new Set();
  for (const category of info?.categories || []) {
    const notes = [];
    if (category.state !== "both") notes.push(category.state + " only");
    if (category.group) notes.push("requires " + category.group);
    if (category.when) notes.push(category.when);
    const head = add(root,"div","","cathead");
    add(head,"b",category.label);
    add(head,"span",notes.join(" · "),"note");
    category.tags.forEach(tag => shown.add(key(tag)));
    chips(root, category.tags,"tags",tag => activeTags.has(key(tag)),notes.join(" · "));
  }
  const extras = [...actor.tags,...Object.keys(local.tags || {}),...Object.keys(base.tags || {})].filter(t => !shown.has(key(t)));
  if (extras.length) {
    add(root,"h3",info ? "Other tags" : "Preset tags");
    chips(root,extras,"tags",tag => activeTags.has(key(tag)));
  }
  add(root,"h3","Detailed prompt");
  add(root,"div",actor.details || "(empty)","note");
  add(root,"h3","Simple prompt");
  add(root,"div",actor.simple || "(empty)","note");
}
