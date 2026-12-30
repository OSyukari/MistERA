// The draft owns its JSON. Array positions are permanent image and override keys.
function templateOrder(t) {
  const indices = t.slots.map((_, i) => i);
  return [...new Set([...(Array.isArray(t.displayOrder) ? t.displayOrder : []), ...indices])]
    .filter(i => Number.isInteger(i) && i >= 0 && i < indices.length);
}
function templateIssues(t, registry, workflows, routes) {
  const errors = [], warnings = [], bad = new Set(), outputs = new Map();
  const validName = s => typeof s === "string" && s && s.trim() === s &&
    !/[<>:"/\\|?*\x00-\x1f]|\.$|^(con|nul|prn|aux|com[1-9]|lpt[1-9])(\.|$)/i.test(s);
  const validCount = n => n === undefined || (Number.isSafeInteger(n) && n >= 0);
  if (!t.displayName?.trim()) errors.push("Enter a template name.");
  const names = new Set();
  for (const [id,preset] of Object.entries(t.layouts || {})) {
    const name = preset.name?.trim().toLowerCase();
    if (!id || id === "workflow") errors.push("Invalid layout ID.");
    if (!name || names.has(name)) errors.push("Each image layout needs a unique name.");
    names.add(name);
    if (![preset.width,preset.height].every(n => Number.isSafeInteger(n) && n > 0))
      errors.push((preset.name || "Layout") + " · Width and height must be positive integers.");
  }
  const missingLayout = id => id !== undefined && id !== "workflow" &&
    (typeof id !== "string" || !Object.hasOwn(t.layouts || {},id));
  if (missingLayout(t.defaultLayout)) errors.push("Select an existing default layout.");
  if (!validCount(t.targetImageCount)) errors.push("Invalid default target.");
  if (!t.slots.length) errors.push("Add a slot.");
  for (const [stage, name] of Object.entries(t.workflows || {}))
    if (name && !Object.hasOwn(workflows, name)) warnings.push(stage + " workflow unavailable: " + name);
  t.slots.forEach((s, i) => {
    if (missingLayout(s.layout)) { bad.add(i); errors.push("#" + (i+1) + " · Missing image layout"); }
    if (s.retired) return;
    const label = "#" + (i+1) + " " + (s.name || "(unnamed)") + " · ";
    function fail(text) { bad.add(i); errors.push(label + text); }
    const category = s.category || t.routes?.[s.role || "solo"];
    if (!validName(s.name)) fail("Invalid output name");
    if (!validName(category)) fail("Missing or invalid category");
    else if (routes && Object.keys(routes).length && category !== "unclassified" &&
        !Object.hasOwn(routes,category.replace(/_perform$/,"")) && !Object.hasOwn(routes,category))
      warnings.push(label + "Unknown classifier category " + category);
    if (!validCount(s.targetImageCount)) fail("Invalid image target");
    const action = s.prompt?.actionId ?? s.action ?? t.promptDefaults?.actionId;
    const role = s.prompt?.role ?? s.role ?? t.promptDefaults?.role ?? "solo";
    if (role !== "solo" && !action && !(s.prompt?.sceneRules ?? t.promptDefaults?.sceneRules) &&
        !(s.prompt?.fields?.action ?? t.promptDefaults?.fields?.action ?? s.actionText) &&
        !(s.prompt?.appendAction ?? t.promptDefaults?.appendAction)) fail("Choose an action or enter action text");
    if (action && registry?.actions && !Object.hasOwn(registry.actions, action)) fail("Unknown action " + action);
    if (s.promptGroups?.some(g => !g.length)) fail("Empty prompt group");
    const key = (category + "/" + s.name).toLowerCase();
    if (outputs.has(key)) warnings.push(label + "Shares output with #" + outputs.get(key));
    else outputs.set(key, i+1);
  });
  return {errors, warnings, bad};
}
function drawTemplateDefinitions() {
  if (!settings) return;
  const query = $("teSearch").value.toLowerCase();
  $("templateDefinitionList").innerHTML = Object.entries(settings.templates).map(([id,t]) => {
    const name = templateName(id,t);
    if ((t.hidden && !$("teHidden").checked) || !name.toLowerCase().includes(query)) return "";
    return '<div class="teItem' + (templateEdit?.id === id ? " teActive" : "") + '"><button data-id="' + esc(id) + '">' +
      esc(name) + '<small>' + (t.slots || []).filter(s => !s.retired).length + ' slots' + (t.hidden ? " · hidden" : "") + '</small></button></div>';
  }).join("") || '<p class="note">No matching templates</p>';
  setTemplateEditorControls();
}
function reloadDraftOptions() {
  if (!templateEdit) return;
  const e = templateEdit, box = $("teFolder"), previous = box.value;
  box.replaceChildren(...items.filter(configured).map(it => new Option(it.name, it.name)));
  if (items.some(it => configured(it) && it.name === (previous || current?.name))) box.value = previous || current.name;
  for (const id of ["tePartner","teExtra"]) {
    characterOptions($(id), $(id).value, true);
    $(id).options[0].textContent = "Template default";
  }
  const request = ++e.request;
  $("teFields").inert = true;
  Promise.allSettled([work("classifierRoutes"), work("promptCatalog")]).then(([routes, registry]) => {
    if (templateEdit !== e || e.request !== request) return;
    e.routes = routes.value || {};
    e.registry = registry.value;
    $("teFields").inert = false;
    if (!e.registry) $("teStatus").textContent = "Action catalog unavailable. " + registry.reason.message;
    e.draw();
  });
}
{
  const ui = id => $("te" + id);
  let clipboard = [], copiedLayouts = {}, previewSerial = 0;
  const status = text => { ui("Status").textContent = text; };
  const discard = () => !templateEdit?.changed || confirm("Discard unsaved template changes?");
  const newId = () => "template-" + crypto.randomUUID();
  function unique(name) {
    return duplicateName(name, new Set(Object.entries(settings.templates).map(([id,t]) => templateName(id,t))));
  }
  function checkShape(t) {
    if (t?.layouts !== undefined && (!t.layouts || typeof t.layouts !== "object" || Array.isArray(t.layouts) ||
        Object.values(t.layouts).some(p => !p || typeof p !== "object" || Array.isArray(p) || typeof p.name !== "string")))
      throw Error("Expected named image layout objects.");
    if (!t || !Array.isArray(t.slots) || t.slots.some(s => !s || typeof s !== "object" || Array.isArray(s) ||
        (s.promptGroups != null && (!Array.isArray(s.promptGroups) || s.promptGroups.some(g => !Array.isArray(g) || g.some(c => !c || typeof c !== "object"))))))
      throw Error("Expected one template with a slots array and valid prompt groups.");
    if (t.displayName !== undefined && typeof t.displayName !== "string") throw Error("Expected a display name.");
    function checkActors(values) {
      if (values !== undefined && (!Array.isArray(values) || values.some(v => typeof v !== "string")))
        throw Error("Actor prompts must be an array of text values.");
    }
    for (const obj of [t,...t.slots]) {
      checkActors(obj.actorPrompts);
      for (const actor of Object.values((obj === t ? obj.promptDefaults : obj.prompt)?.actors || {}))
        if (!actor || typeof actor !== "object" || Array.isArray(actor)) throw Error("Invalid actor override.");
      for (const group of obj.promptGroups || []) for (const choice of group) {
        if (Array.isArray(choice)) throw Error("Expected a prompt choice object.");
        checkActors(choice.actors);
      }
    }
  }
  function invalidate() {
    previewSerial++;
    ui("Result").textContent = "";
    ui("Image").hidden = true;
    ui("Image").removeAttribute("src");
  }
  function open(id, definition, sourceType = id, index = -1) {
    checkShape(definition);
    invalidate();
    const t = copyOf(definition);
    t.displayName ??= id;
    const original = settings.templates[id] || null;
    const e = templateEdit = {id, sourceType, original, definition:t, index, selected:new Set(), choices:{},
      undo:[], redo:[], request:0, draw, snapshot:JSON.stringify(t), saved:original ? JSON.stringify(t) : null};
    ui("Draft").hidden = ui("Slots").hidden = false;
    ui("Intro").hidden = true;
    ui("Retired").checked = false;
    ui("Filter").value = "";
    ui("Seed").value = newSeed();
    ui("Extra").value = ui("Partner").value = "";
    status("");
    drawTemplateDefinitions();
    refreshTemplateMedia();
    reloadDraftOptions();
    draw();
    return e;
  }
  function update() {
    const e = templateEdit;
    const bulk = ui("Layout"), previous = bulk.value;
    const options = layoutOptions(e.definition,true);
    bulk.replaceChildren(...options.map(([id,label]) => new Option(label,id)));
    bulk.value = options.some(([id]) => id === previous) ? previous : "";
    const changed = e.snapshot !== e.saved;
    if (changed !== e.changed) send({cmd:"templateDirty", dirty:changed});
    e.changed = changed;
    ui("Title").textContent = (changed ? "● " : "") + (e.definition.displayName || "Untitled") +
      (e.index < 0 ? " · Template settings" : " · Slot " + (e.index+1));
    ui("Undo").disabled = !e.undo.length;
    ui("Redo").disabled = !e.redo.length;
    list();
  }
  function change() {
    const e = templateEdit, snapshot = JSON.stringify(e.definition);
    if (snapshot === e.snapshot) return;
    e.undo.push(e.snapshot);
    if (e.undo.length > 60) e.undo.shift();
    e.redo.length = 0;
    e.snapshot = snapshot;
    ui("Report").textContent = "";
    status("");
    invalidate();
    update();
  }
  function restore(from, to) {
    const e = templateEdit;
    if (!e[from].length) return;
    e[to].push(e.snapshot);
    e.definition = JSON.parse(e.snapshot = e[from].pop());
    e.selected.clear();
    ui("Report").textContent = "";
    select(e.definition.slots[e.index] ? e.index : -1);
  }
  function draw() {
    const e = templateEdit, slot = e.definition.slots[e.index];
    update();
    ui("Preview").hidden = !slot || !!slot.retired;
    $("editorSlotTargets").innerHTML = '<div data-sdstudio-slot="' + e.index + '"><div class="editor-slot-media" data-slot-media></div></div>';
    drawTemplateMedia();
    ui("Fields").replaceChildren();
    window.templateFields(ui("Fields"), {template:e.definition, slot:slot || null, settings, characters:catalog,
      registry:e.registry, routes:e.routes || {}, choices:e.choices, change, invalidate});
  }
  function select(index) {
    templateEdit.index = index;
    templateEdit.choices = {};
    invalidate();
    draw();
  }
  function visible() {
    const t = templateEdit.definition, query = ui("Filter").value.toLowerCase();
    return templateOrder(t).filter(i => {
      const s = t.slots[i];
      return (!s.retired || ui("Retired").checked) && [s.name,s.displayName,s.action,s.scene,s.category,s.role].join(" ").toLowerCase().includes(query);
    });
  }
  function list() {
    const e = templateEdit, t = e.definition, source = templateMediaSources.get($("editorMediaSource").value);
    const {bad} = templateIssues(t,e.registry,settings.workflows,e.routes);
    const images = new Map();
    for (const entry of source?.folder.entries || []) if (entry.template === source.template && entry.path) images.set(entry.slot, entry);
    ui("List").innerHTML = visible().map(i => {
      const s = t.slots[i], image = images.get(i);
      return '<div class="teItem' + (i === e.index ? ' teActive' : '') + '"><input type="checkbox" aria-label="Select slot ' +
        (i+1) + '" value="' + i + '"' + (e.selected.has(i) ? ' checked' : '') + '>' +
        (image ? '<img loading="lazy" alt="" src="' + esc(imageUrl(image.path,image.mtime)) + '">' : '') +
        '<button data-index="' + i + '">' + (bad.has(i) ? "⚠ " : "") + esc(slotTitle(s) || "Unnamed") +
        '<small>#' + (i+1) + (s.retired ? " · retired" : " · " + esc(s.category || s.role || "solo") + " · ×" + esc(defaultImageTarget(s,t))) + '</small>' +
        (s.layout || t.defaultLayout ? '<small>' + esc(layoutLabel(t,s.layout ?? t.defaultLayout)) + '</small>' : '') + '</button></div>';
    }).join("");
    ui("Count").textContent = "Bulk edit · " + e.selected.size + " checked";
    ui("Paste").disabled = !clipboard.length;
    ui("Defaults").classList.toggle("teActive", e.index < 0);
  }
  function targets() {
    const e = templateEdit;
    return e.selected.size ? templateOrder(e.definition).filter(i => e.selected.has(i)) : e.index < 0 ? [] : [e.index];
  }
  function append(slots) {
    if (!slots.length) return status("Choose a source slot first.");
    const e = templateEdit, start = e.definition.slots.length;
    e.definition.slots.push(...copyOf(slots));
    e.selected.clear();
    ui("Filter").value = "";
    change();
    select(start);
    ui("List").querySelector(".teActive")?.scrollIntoView({block:"nearest"});
  }
  function move(step) {
    const e = templateEdit, order = visible();
    const pos = order.indexOf(e.index);
    if (pos < 0 || order[pos+step] == null) return;
    const all = templateOrder(e.definition), a = all.indexOf(e.index), b = all.indexOf(order[pos+step]);
    [all[a],all[b]] = [all[b],all[a]];
    e.definition.displayOrder = all;
    change();
  }
  ui("Search").oninput = ui("Hidden").onchange = drawTemplateDefinitions;
  $("templateDefinitionList").onclick = event => {
    const id = event.target.closest("button")?.dataset.id;
    if (id && discard()) {
      try { open(id,settings.templates[id]); }
      catch (error) { status(error.message); }
    }
  };
  ui("New").onclick = () => {
    if (!discard()) return;
    const preset = ui("Preset").value, slot = {name:"new_slot"}, t = {manual:true,displayName:unique(preset),slots:[slot],routes:{solo:"unclassified"}};
    if (preset === "Portrait") { t.routes.solo = "portrait"; Object.assign(slot,{name:"happy",emotion:"happy",scene:"solo, portrait, looking at viewer"}); }
    if (preset === "Paired scene" || preset === "Multi-actor scene") {
      t.routes = {receiver:"human",performer:"human_perform"};
      slot.role = "receiver";
      if (preset === "Multi-actor scene") slot.group = true;
    }
    if (preset === "Preset prompt") { t.actorOptional = true; slot.actorPrompts = [""]; }
    open(newId(),t);
  };
  ui("Close").onclick = () => {
    if (!discard()) return;
    invalidate();
    templateEdit = null;
    send({cmd:"templateDirty",dirty:false});
    ui("Draft").hidden = ui("Slots").hidden = true;
    ui("Intro").hidden = false;
    status("");
    drawTemplateDefinitions();
  };
  ui("Defaults").onclick = () => select(-1);
  ui("Undo").onclick = () => restore("undo","redo");
  ui("Redo").onclick = () => restore("redo","undo");
  ui("Filter").oninput = ui("Retired").onchange = list;
  ui("All").onclick = () => { templateEdit.selected = new Set(visible()); list(); };
  ui("None").onclick = () => { templateEdit.selected.clear(); list(); };
  ui("List").onclick = event => {
    const box = event.target, index = box.closest("button")?.dataset.index;
    if (index != null) select(Number(index));
    else if (box.type === "checkbox") {
      templateEdit.selected[box.checked ? "add" : "delete"](Number(box.value));
      list();
    }
  };
  ui("Add").onclick = () => append([{name:"new_slot",category:"unclassified"}]);
  ui("Clone").onclick = () => append(targets().map(i => templateEdit.definition.slots[i]));
  ui("Copy").onclick = () => {
    clipboard = copyOf(targets().map(i => templateEdit.definition.slots[i]));
    copiedLayouts = copyOf(templateEdit.definition.layouts);
    list();
    status(clipboard.length + " slots copied.");
  };
  ui("Paste").onclick = () => {
    const t = templateEdit.definition, slots = copyOf(clipboard);
    for (const slot of slots) {
      const id = slot.layout;
      if (!id || id === "workflow" || !Object.hasOwn(copiedLayouts,id) || Object.hasOwn(t.layouts || {},id)) continue;
      const layouts = t.layouts ||= {}, preset = copiedLayouts[id];
      const match = Object.keys(layouts).find(k => ["name","width","height"].every(f => layouts[k][f] === preset[f]));
      if (match) slot.layout = match;
      else Object.defineProperty(layouts,id,{enumerable:true,writable:true,configurable:true,
        value:{...preset,name:duplicateName(preset.name,new Set(Object.values(layouts).map(p => p.name)))}});
    }
    append(slots);
  };
  ui("Up").onclick = () => move(-1);
  ui("Down").onclick = () => move(1);
  for (const name of ["Retire","Restore"]) ui(name).onclick = () => {
    const e = templateEdit, indices = targets();
    if (!indices.length || !confirm(name + " " + indices.length + " slots? Existing images stay in place.")) return;
    for (const i of indices) {
      if (name === "Retire") e.definition.slots[i].retired = true;
      else delete e.definition.slots[i].retired;
    }
    e.selected.clear();
    change();
    draw();
  };

  const operations = {
    "Set target":"targetImageCount", "Set image layout":"layout", "Set category":"category", "Set emotion":"emotion", "Set role":"role",
    "Append scene":"append", "Prepend scene":"prepend", "Set negative":"negative",
    "Find and replace prompt text":"find", "Copy active slot settings":"copy", "Create slots from lines":"generate"
  };
  const op = ui("Operation"), input = ui("Value");
  for (const [name,key] of Object.entries(operations)) op.add(new Option(name,key));
  op.onchange = () => {
    ui("Replace").hidden = op.value !== "find";
    ui("Layout").hidden = op.value !== "layout";
    input.hidden = op.value === "copy" || op.value === "layout";
    input.placeholder = op.value === "generate" ? "One name and emotion per line" : op.value === "role" ? "solo, receiver or performer" : op.value === "find" ? "Find literal text" : "Value";
  };
  function replaceText(slot, find, replacement) {
    function replace(obj, keys) {
      for (const k of keys) if (typeof obj?.[k] === "string") obj[k] = obj[k].replaceAll(find, () => replacement);
    }
    replace(slot,["scene","negative","location","actionText"]);
    replace(slot.prompt?.fields,["scene","negative","location","action","composition"]);
    replace(slot.prompt,["appendAction"]);
    if (slot.actorPrompts) replace(slot.actorPrompts,Object.keys(slot.actorPrompts));
    for (const group of slot.promptGroups || []) for (const c of group) {
      replace(c,["scene","action","expression","appearance"]);
      if (c.actors) replace(c.actors,Object.keys(c.actors));
    }
  }
  ui("Apply").onclick = () => {
    const e = templateEdit, slots = e.definition.slots, base = slots[e.index], ids = targets(), value = input.value.trim(), key = op.value;
    if (!ids.length || (["generate","copy"].includes(key) && !base)) return status("Select a slot first.");
    if (!value && key !== "copy" && key !== "layout") return status("Enter a value.");
    if (key === "generate") {
      const names = value.split(/\r?\n/).map(s => s.trim()).filter(Boolean);
      if (confirm("Create " + names.length + " slots from the active slot?\n" + names.slice(0,12).join(", ")))
        append(names.map(name => ({...base, name, displayName:name, emotion:name, retired:false})));
      return;
    }
    if (key === "role" && !["solo","receiver","performer"].includes(value)) return status("Choose solo, receiver or performer.");
    if (key === "targetImageCount" && (!Number.isSafeInteger(+value) || +value < 0)) return status("Enter a nonnegative integer.");
    const next = copyOf(slots);
    for (const i of ids) {
      const s = next[i];
      if (key === "layout") {
        if (ui("Layout").value) s.layout = ui("Layout").value;
        else delete s.layout;
      } else if (key === "find") replaceText(s,input.value,ui("Replace").value);
      else if (key === "copy") {
        for (const field of ["layout","scene","location","actionText","negative","role","action","options","emotion","partnerEmotion","state","partnerState","group","prompt","promptGroups","actorPrompts","targetImageCount"])
          if (Object.hasOwn(base,field)) s[field] = structuredClone(base[field]); else delete s[field];
      } else if (key === "append" || key === "prepend") s.scene = (key === "append" ? [s.scene,value] : [value,s.scene]).filter(Boolean).join(", ");
      else s[key] = key === "targetImageCount" ? +value : value;
    }
    const changed = ids.filter(i => JSON.stringify(slots[i]) !== JSON.stringify(next[i]));
    if (!changed.length) return status("No matching changes.");
    const sample = changed.slice(0,5).map(i => {
      const keys = new Set([...Object.keys(next[i]), ...Object.keys(slots[i])]);
      return "#" + (i+1) + " " + slots[i].name + "\n" + [...keys].filter(k => JSON.stringify(next[i][k]) !== JSON.stringify(slots[i][k]))
        .map(k => k + " → " + (k === "layout" ? (next[i].layout ? layoutLabel(e.definition,next[i].layout) : "Inherit") :
          String(JSON.stringify(next[i][k])).slice(0,80))).join("\n");
    });
    if (!confirm("Change " + changed.length + " slots? Sample:\n" + sample.join("\n"))) return;
    e.definition.slots = next;
    change();
    select(e.index);
  };
  ui("Json").onclick = () => {
    ui("Raw").value = JSON.stringify(templateEdit.definition,null,2);
    ui("Error").textContent = "";
    ui("Dialog").showModal();
  };
  ui("Cancel").onclick = () => ui("Dialog").close();
  ui("Accept").onclick = () => {
    try {
      const t = JSON.parse(ui("Raw").value), e = templateEdit;
      checkShape(t);
      if (t.slots.length < e.definition.slots.length) throw Error("Retire slots instead of removing them.");
      if (!confirm("Apply JSON? Keep existing slots in their original array positions to preserve image links.")) return;
      e.definition = t;
      change();
      select(e.index);
      ui("Dialog").close();
    } catch (error) { ui("Error").textContent = error.message; }
  };
  function validate(t) {
    const {errors,warnings} = templateIssues(t,templateEdit.registry,settings.workflows,templateEdit.routes);
    if (!templateEdit.registry) warnings.push("Action catalog unavailable. Action IDs were not checked.");
    const report = [...errors, ...warnings.map(s => "Warning · " + s)];
    ui("Report").textContent = report.join("\n") || "Validation passed.";
    ui("Report").scrollIntoView({block:"nearest"});
    return !errors.length;
  }
  ui("Validate").onclick = () => validate(templateEdit.definition);
  async function locked(fn) {
    if (templateSaving || running) return;
    templateSaving = true;
    setTemplateEditorControls();
    try { await fn(); }
    catch (error) { status(error.message); ui("Status").scrollIntoView({block:"nearest"}); }
    finally { templateSaving = false; setTemplateEditorControls(); }
  }
  ui("Import").onclick = () => locked(async () => {
    const file = await call({cmd:"importTemplate"});
    if (file && discard()) open(newId(),{...file.definition,manual:true,displayName:unique(file.definition.displayName || file.name)});
  });
  ui("Export").onclick = () => locked(async () => {
    const t = templateEdit.definition;
    if (validate(t) && await call({cmd:"exportTemplate",definition:t,name:t.displayName})) status("Exported a copy.");
  });
  function duplicate(t) {
    return {...t,displayName:unique(t.displayName || "Copy"),manual:true,hidden:false};
  }
  ui("Duplicate").onclick = () => {
    const e = templateEdit;
    if (!e.changed || confirm("Continue editing these changes as a new template? The original stays unchanged."))
      open(newId(),duplicate(e.definition),e.sourceType,e.index);
  };
  async function save(as) {
    if (ui("Fields").inert) return status("Wait for the action and category lists to finish loading.");
    const e = templateEdit, t = as ? duplicate(e.definition) : copyOf(e.definition);
    if (as) {
      const name = prompt("New template name",t.displayName);
      if (name === null) return;
      t.displayName = name.trim();
    }
    if (!validate(t)) return;
    const id = as ? newId() : e.id;
    if (!as && e.original && templateMediaSources.size) {
      const names = [...new Set([...templateMediaSources.values()].map(s => s.folder.name))];
      if (!confirm("Update this shared definition for " + names.length + " scanned folders?\n" + names.slice(0,12).join("\n"))) return;
    }
    if (t.displayName === id && !e.original?.displayName) delete t.displayName;
    await call({cmd:"saveTemplate",templateId:id,definition:t,original:as ? null : e.original});
    open(id,t,id,e.index);
    status("Saved " + templateName(id,t) + ".");
  }
  ui("Save").onclick = () => locked(() => save(false));
  ui("As").onclick = () => locked(() => save(true));
  $("editorMediaSource").onchange = () => { drawTemplateMedia(); list(); };
  function mergePrompt(base, layer) {
    const result = {...base};
    for (const [key,value] of Object.entries(layer || {})) {
      if (key === "__proto__") continue;
      result[key] = value && typeof value === "object" && !Array.isArray(value) ? mergePrompt(result[key],value) : value;
    }
    return result;
  }
  ui("Promote").onclick = () => {
    const e = templateEdit, source = templateMediaSources.get($("editorMediaSource").value);
    const entry = source?.folder.config.templates[source.template], slot = e.definition.slots[e.index];
    const layer = mergePrompt(entry?.promptDefaults,entry?.slotPrompts?.[e.index]);
    if (!Object.keys(layer).length) return status("This folder has no prompt overrides for this slot.");
    if (confirm("Copy these folder overrides to the shared slot? The folder keeps its overrides.\n" + JSON.stringify(layer,null,2))) {
      slot.prompt = mergePrompt(slot.prompt,layer);
      change();
      draw();
    }
  };
  for (const id of ["Seed","Folder","Partner","Extra","Stage"]) ui(id).oninput = invalidate;
  async function preview(generate) {
    const e = templateEdit, slot = e.definition.slots[e.index], folder = item(ui("Folder").value), seed = ui("Seed").valueAsNumber;
    if (!folder || !configured(folder)) return status("Choose a configured character folder for preview.");
    if (!Number.isSafeInteger(seed) || seed < 0) return status("Enter a nonnegative integer seed.");
    invalidate();
    const token = previewSerial;
    ui("Result").textContent = generate ? "Generating test image…" : "Resolving prompts…";
    try {
      const result = await work(generate ? "draftGenerate" : "draftPreview", {
        folder:folderOf(folder),definition:e.definition,slot:e.index,stage:ui("Stage").value,seed,
        partner:ui("Partner").value,extraPartner:ui("Extra").value,
        choices:(slot.promptGroups || []).map((_,i) => e.choices[i] ?? -1)
      });
      if (token !== previewSerial) return;
      ui("Result").innerHTML = esc([...(result.warnings || []),result.category + "/" + result.name,
        result.choices?.length ? "Choices · " + result.choices.map(i => i+1).join(", ") : ""].join("\n")) + panelHtml(result);
      if (result.image) { ui("Image").src = result.image; ui("Image").hidden = false; }
    } catch (error) { if (token === previewSerial) ui("Result").textContent = error.message; }
  }
  ui("Roll").onclick = () => { ui("Seed").value = newSeed(); preview(false); };
  ui("Resolve").onclick = () => preview(false);
  ui("Test").onclick = () => locked(() => preview(true));
}
