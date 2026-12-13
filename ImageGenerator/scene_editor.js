// The worker owns rule evaluation. Only store explicit edits in the selected layer.
function drawSceneEditor(root, model, layer, inherited, update) {
  const catalog = model.catalog || {}, scene = model.scene || {};
  const actions = catalog.actions || {}, lower = inherited || {};
  const has = (obj, name) => Object.hasOwn(obj || {}, name);
  const wasOpen = root.querySelector("[data-other-tags]")?.open;
  root.replaceChildren();
  root.classList.add("scene-editor");
  root.style.overflowWrap = "anywhere";

  function element(parent, tag, text, css) {
    const el = document.createElement(tag);
    if (css) el.className = css;
    if (text != null) el.textContent = text;
    parent.append(el);
    return el;
  }
  function button(parent, label, title, click, css) {
    const el = element(parent, "button", label, css);
    el.type = "button";
    el.title = title;
    el.onclick = click;
    return el;
  }
  function change(section, name, value) {
    if (section === "options" && layer.optionAction !== action) delete layer.options;
    const target = section ? (layer[section] ||= {}) : layer;
    if (value === undefined) delete target[name];
    else Object.defineProperty(target, name, {value, enumerable: true, configurable: true, writable: true});
    if (section && !Object.keys(target).length) delete layer[section];
    if (!section && name === "actionId") delete layer.options;
    if (section === "options" && layer.options) layer.optionAction = action;
    if (!layer.options) delete layer.optionAction;
    update();
  }
  function reset(parent, label, section, name) {
    if (has(section ? layer[section] : layer, name))
      button(parent, "Reset", "Inherit " + label, () => change(section, name));
    else element(parent, "span");
  }

  element(root, "h3", "Scene");
  const grid = element(root, "div", null, "grid");
  grid.style.gridTemplateColumns = "minmax(0, auto) minmax(0, 1fr) auto";
  function choice(label, section, name, options, current) {
    element(grid, "span", label);
    const box = element(grid, "select");
    box.setAttribute("aria-label", label);
    for (const [value, text] of options) box.add(new Option(text, value));
    if (!options.some(([value]) => value === current))
      box.add(new Option(current + " · unavailable", current));
    box.value = current;
    box.onchange = () => change(section, name, box.value);
    reset(grid, label, section, name);
  }
  const action = layer.actionId ?? model.actionId ?? lower.actionId ?? "";
  choice("Action", "", "actionId", [["", "Free text"], ...Object.keys(actions).map(id => [id, id])], action);
  if (!action) {
    element(grid, "span", "Scene rules");
    const enabled = element(grid, "input");
    enabled.type = "checkbox";
    enabled.style.justifySelf = "start";
    enabled.setAttribute("aria-label","Apply scene rules to free text");
    enabled.checked = model.sceneRules;
    enabled.onchange = () => change("", "sceneRules", enabled.checked);
    reset(grid,"Scene rules","","sceneRules");
  }
  const role = layer.role ?? model.role ?? lower.role ?? "solo";
  choice("Role", "", "role", [["solo", "Solo"], ["performer", "Performer"], ["receiver", "Receiver"]],
    role);
  function partner(label, name) {
    element(grid, "span", label);
    const box = element(grid, "select");
    box.setAttribute("aria-label", label);
    characterOptions(box, layer[name] ?? model[name] ?? lower[name] ?? "", true);
    box.options[0].textContent = "Use default";
    box.onchange = () => change("", name, box.value || undefined);
    reset(grid, label, "", name);
  }
  if (role !== "solo") {
    partner("Partner", "partner");
    element(grid, "span", "Third actor");
    const group = element(grid, "input");
    group.type = "checkbox";
    group.style.justifySelf = "start";
    group.setAttribute("aria-label", "Third actor");
    group.checked = layer.group ?? model.group ?? lower.group ?? false;
    group.onchange = () => change("", "group", group.checked);
    reset(grid, "Third actor", "", "group");
    if (group.checked) partner("Extra partner", "extraPartner");
  }
  for (const [group, options] of Object.entries(actions[action] || {})) {
    const resolved = scene.options?.[group];
    const automatic = resolved && resolved !== "auto" ? "Auto · " + resolved : "Auto";
    choice(group, "options", group, [["auto", automatic], ...options.map(id => [id, id])],
      model.options?.[group] ?? "auto");
  }

  const flags = layer.flags || {}, base = lower.flags || {};
  if (!action && !model.sceneRules)
    element(root, "p", "Free text keeps the original composition. Enable Scene rules to derive composition and pair tags from the registered characters.", "note");
  const current = new Set(scene.tags || []), derived = new Set(catalog.derived || scene.derived || []);
  const visible = new Set([...current, ...Object.keys(base), ...Object.keys(flags)]);
  const heading = element(root, "div", null, "cathead");
  element(heading, "b", "Scene tags");
  if (Object.keys(flags).length) {
    button(heading, "Reset tags", "Remove this layer’s scene tag overrides", () => {
      delete layer.flags;
      update();
    });
  }
  element(root, "div", "Click a tag to toggle it. Use ↺ to restore its rule or inherited value.", "note");
  function chips(parent, tags) {
    const row = element(parent, "div", null, "chips");
    for (const tag of tags) {
      const local = has(flags, tag), inheritedFlag = has(base, tag);
      const on = local ? flags[tag] : inheritedFlag ? base[tag] : current.has(tag);
      const reason = local ? "Overridden here" : inheritedFlag ? "Inherited override" :
        derived.has(tag) ? "Derived by scene rules" : "Automatic";
      const group = element(row, "span");
      group.style.cssText = "display:inline-flex;max-width:100%;align-items:center";
      const chip = button(group, tag, reason + " · " + (on ? "on" : "off"),
        () => change("flags", tag, !on), "chip" + (on ? " cloth" : " off") + (local || inheritedFlag ? " forced" : ""));
      chip.style.whiteSpace = "normal";
      chip.setAttribute("aria-pressed", String(on));
      if (local) {
        const undo = button(group, "↺", "Reset " + tag, () => change("flags", tag));
        undo.style.cssText = "border:0;padding:0 4px;color:var(--accent)";
        undo.setAttribute("aria-label", undo.title);
      }
    }
  }
  chips(root, [...visible].filter(tag => !derived.has(tag)));
  const derivedTags = [...visible].filter(tag => derived.has(tag));
  if (derivedTags.length) {
    element(root, "b", "Derived tags");
    chips(root, derivedTags);
  }
  if (scene.rules?.length) element(root, "div", "Applied rules · " + scene.rules.join(", "), "note");
  for (const diagnostic of scene.diagnostics || []) element(root, "div", diagnostic, "note");
  if (model.package) {
    const details = element(root, "details");
    element(details, "summary", "Inspect action data");
    const text = element(details, "pre");
    text.style.cssText = "white-space:pre-wrap;max-height:18rem;overflow:auto;user-select:text";
    details.ontoggle = () => { if (details.open) text.textContent = JSON.stringify(model.package, null, 2); };
  }
  const more = (catalog.tags || []).filter(tag => !visible.has(tag));
  if (more.length) {
    const details = element(root, "details");
    details.dataset.otherTags = "";
    details.open = !!wasOpen;
    element(details, "summary", "Other scene tags (" + more.length + ")");
    chips(details, more);
  }
  const add = element(root, "div", null, "row");
  add.style.margin = "6px 0";
  const custom = element(add, "input");
  custom.type = "text";
  custom.placeholder = "Add a scene tag";
  custom.setAttribute("aria-label", custom.placeholder);
  custom.style.cssText = "flex:1;min-width:0";
  function addTag() {
    const tag = custom.value.trim();
    if (tag) change("flags", tag, true);
  }
  custom.onkeydown = e => {
    if (e.key === "Enter" && !e.isComposing) { e.preventDefault(); addTag(); }
  };
  button(add, "Add", "Enable this scene tag", addTag);

  element(root, "h3", "Scene prompts");
  element(root, "div", "Editing a field replaces its generated text. Reset to follow the rules again.", "note");
  function textField(label, section, name, value, resolved) {
    const head = element(root, "div", null, "cathead");
    element(head, "b", label);
    if (has(section ? layer[section] : layer, name)) element(head, "span", "Override", "note");
    else if (has(section ? lower[section] : lower, name)) element(head, "span", "Inherited override", "note");
    reset(head, label, section, name);
    const input = element(root, "textarea");
    input.setAttribute("aria-label", label);
    input.spellcheck = false;
    input.value = value;
    input.rows = Math.min(6, Math.max(1, Math.ceil(value.length / 46)));
    input.style.cssText = "display:block;width:100%;resize:vertical;margin-bottom:5px";
    input.onchange = () => {
      // A generated action already contains the inspector suffix. A manual
      // replacement takes ownership of the entire displayed action.
      if (name === "action" && model.package && !has(layer.fields, name) && !has(lower.fields, name)
          && (layer.appendAction ?? lower.appendAction)) layer.appendAction = "";
      change(section, name, input.value);
    };
    if (resolved != null && resolved !== value) {
      const preview = element(root, "div", "Resolved · " + (resolved || "(empty)"), "note");
      preview.style.cssText = "white-space:pre-wrap;margin-bottom:6px";
    }
  }
  for (const [name, label] of Object.entries({composition:"Composition", action:"Action prompt",
                                             scene:"Scene", location:"Location", negative:"Negative"})) {
    const value = layer.fields?.[name] ?? model.authored?.[name] ?? lower.fields?.[name] ?? model.fields?.[name] ?? "";
    textField(label, "fields", name, value, model.fields?.[name]);
    if (name === "action")
      textField("Append to action", "", "appendAction", layer.appendAction ?? lower.appendAction ?? "");
  }
}
