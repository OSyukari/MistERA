function layoutLabel(template, id) {
  if (!id || id === "workflow") return "Workflow original resolution";
  const item = template.layouts?.[id];
  return item ? (item.name || "Unnamed") + " · " + item.width + " × " + item.height : "Missing layout";
}
function layoutOptions(template, inherit) {
  const options = inherit ? [["", "Inherit · " + layoutLabel(template,template.defaultLayout)]] : [];
  options.push(["workflow",layoutLabel(template,"workflow")]);
  for (const id of Object.keys(template.layouts || {})) options.push([id,layoutLabel(template,id)]);
  return options;
}

// Shared definitions are edited on a draft. Rendering alone must never add defaults
// to an imported definition, even when catalogs or character data are unavailable.
(() => {
  let copiedGroup, copiedChoice;
  window.templateFields = function (root, context) {
    const {template, slot, settings, change, choices} = context;
    const registry = context.registry || {}, routes = context.routes || {}, characters = context.characters || {};
    const target = slot || template, roles = ["solo", "receiver", "performer"];
    const categories = [...new Set(["unclassified", ...Object.keys(routes)])];
    const layerKey = slot ? "prompt" : "promptDefaults";
    const defaults = template.promptDefaults || {};
    const clone = structuredClone;
    let listId = 0;
    root.replaceChildren();

    function add(parent, tag, text, css) {
      const item = document.createElement(tag);
      if (css) item.className = css;
      if (text != null) item.textContent = text;
      parent.append(item);
      return item;
    }
    const row = parent => add(parent, "div", null, "row");
    const grid = parent => add(parent, "div", null, "grid");
    const note = (parent, text) => add(parent, "div", text, "note");
    function panel(parent, title, key, initial = false) {
      const section = add(parent, "details", null, "panel");
      add(section, "summary", title);
      section.open = context.openSections?.[key] ?? initial;
      section.ontoggle = () => {
        if (section.isConnected) (context.openSections ||= {})[key] = section.open;
      };
      return section;
    }
    function redraw() {
      change();
      // Local redraw keeps expanded sections when the number of controls changes.
      const top = root.scrollTop;
      window.templateFields(root, context);
      root.scrollTop = top;
    }
    function button(parent, label, callback) {
      const b = add(parent, "button", label);
      b.type = "button";
      b.onclick = callback;
      return b;
    }
    function control(parent, label, tag) {
      const caption = add(parent, "label", label);
      const input = add(parent, tag);
      input.id = "te-control-" + (++listId);
      caption.htmlFor = input.id;
      input.style.minWidth = "0";
      return input;
    }
    function text(parent, label, obj, key, placeholder = "", values, multiline = false) {
      const input = control(parent, label, multiline ? "textarea" : "input");
      if (!multiline) input.type = "text";
      else input.rows = 2;
      input.value = obj[key] ?? "";
      input.placeholder = placeholder;
      if (values?.length) {
        const list = add(root, "datalist");
        list.id = input.id + "-values";
        input.setAttribute("list", list.id);
        for (const value of values) list.append(new Option("", value));
      }
      input.oninput = () => {
        if (input.value || Array.isArray(obj)) obj[key] = input.value;
        else delete obj[key];
        change();
      };
      return input;
    }
    function select(parent, label, obj, key, values, blank, rebuild = false) {
      const box = control(parent, label, "select");
      box.add(new Option(blank, ""));
      for (const value of values) {
        const [id, name] = Array.isArray(value) ? value : [value, value];
        box.add(new Option(name, id));
      }
      const current = obj[key] ?? "";
      box.value = current;
      if (box.selectedIndex < 0) box.add(new Option(current + " · unavailable", current, true, true));
      box.onchange = () => {
        if (box.value) obj[key] = box.value;
        else delete obj[key];
        rebuild ? redraw() : change();
      };
      return box;
    }
    function check(parent, label, key) {
      const input = control(parent, label, "input");
      input.type = "checkbox";
      input.style.justifySelf = "start";
      input.checked = !!target[key];
      input.onchange = () => { target[key] = input.checked; change(); };
    }
    function actorList(parent, obj, key) {
      const inherited = slot && key === "actorPrompts" && !obj[key] && template.actorPrompts;
      const actors = obj[key] || inherited || [];
      const fields = grid(parent);
      if (inherited) note(parent, "Inherited preset actors. Edit a prompt to override the list.");
      actors.forEach((value, i) => {
        const input = text(fields, "Actor " + (i + 1), actors, i, "", null, true);
        input.oninput = () => {
          (obj[key] ||= [...actors])[i] = input.value;
          change();
        };
        button(input.previousElementSibling, "−", () => {
          (obj[key] ||= [...actors]).splice(i, 1);
          redraw();
        }).title = "Remove actor " + (i + 1);
      });
      const tools = row(parent);
      button(tools, "Add preset actor", () => { (obj[key] ||= [...actors]).push(""); redraw(); });
      if (slot && key === "actorPrompts" && obj[key])
        button(tools, "Use template actors", () => { delete obj[key]; redraw(); });
    }

    const general = grid(root);
    if (!slot) {
      text(general, "Display name", template, "displayName");
      check(general, "Assign manually", "manual");
      check(general, "Hide from folder picker", "hidden");
      check(general, "Optional folder actor", "actorOptional");
    } else {
      const category = template.routes?.[slot.role || "solo"];
      text(general, "Display name", slot, "displayName", slot.name || "Use output name");
      const output = text(general, "Output name", slot, "name", "Filename stem", routes[slot.category || category]);
      const field = text(general, "Category", slot, "category", "Inherit · " + (category || "no route"), categories);
      field.oninput = () => {
        if (field.value) slot.category = field.value;
        else delete slot.category;
        const list = output.list || add(root, "datalist");
        list.id = output.id + "-values";
        output.setAttribute("list", list.id);
        list.replaceChildren(...(routes[slot.category || category] || []).map(name => new Option("", name)));
        change();
      };
      const suggestion = slot.classifierSuggestion;
      if (suggestion) {
        const hint = note(root, "Classifier · " + [suggestion.category, suggestion.name, suggestion.status]
          .filter(Boolean).join(" / ") + "  " + (suggestion.reasons || []).join(" · "));
        if (suggestion.category && suggestion.name) button(hint, "Apply suggestion", () => {
          slot.category = suggestion.category;
          slot.name = suggestion.name;
          redraw();
        });
      }
    }
    const count = control(general, "Target images", "input");
    count.type = "number";
    count.min = 0;
    count.max = Number.MAX_SAFE_INTEGER;
    count.placeholder = slot ? "Inherit · " + (template.targetImageCount ?? 1) : "1";
    count.value = target.targetImageCount ?? "";
    count.oninput = () => {
      if (count.value === "") delete target.targetImageCount;
      else target.targetImageCount = count.valueAsNumber;
      change();
    };
    const layouts = slot ? general : panel(root,"Image layouts","layouts",true);
    const picker = control(slot ? general : grid(layouts),slot ? "Image layout" : "Default layout","select");
    function fillPicker() {
      const current = slot ? slot.layout ?? "" : template.defaultLayout || "workflow";
      const options = layoutOptions(template,!!slot);
      if (!options.some(([id]) => id === current)) options.push([current,"Missing layout"]);
      picker.replaceChildren(...options.map(([id,label]) => new Option(label,id)));
      picker.value = current;
    }
    fillPicker();
    picker.onchange = () => {
      if (slot) {
        if (picker.value) slot.layout = picker.value;
        else delete slot.layout;
      } else if (picker.value === "workflow") delete template.defaultLayout;
      else template.defaultLayout = picker.value;
      redraw();
    };
    if (!slot) {
      note(layouts,"Base width × height in pixels. Workflow upscaling still applies.");
      for (const [id, preset] of Object.entries(template.layouts || {})) {
        const line = add(layouts,"div",null,"layoutRow");
        function field(key, label) {
          const box = add(line,"input");
          box.type = key === "name" ? "text" : "number";
          box.setAttribute("aria-label",label);
          if (key !== "name") { box.min = 1; box.step = 1; }
          box.value = preset[key] ?? "";
          box.oninput = () => {
            preset[key] = key === "name" ? box.value : box.value === "" ? null : box.valueAsNumber;
            fillPicker();
            change();
          };
        }
        field("name","Layout name");
        field("width","Base width");
        add(line,"span","×");
        field("height","Base height");
        button(line,"⇄",() => {
          [preset.width,preset.height] = [preset.height,preset.width];
          redraw();
        }).title = "Swap width and height";
        const remove = button(line,"Remove",() => {
          delete template.layouts[id];
          redraw();
        });
        const used = template.slots.flatMap((s,i) => s.layout === id ? [i+1] : []);
        remove.disabled = template.defaultLayout === id || used.length > 0;
        if (remove.disabled) remove.title = "Reassign before removing. " +
          (template.defaultLayout === id ? "Template default. " : "") + (used.length ? "Slots " + used.join(", ") : "");
      }
      const tools = row(layouts);
      for (const [label,w,h] of [["Portrait",832,1216],["Landscape",1216,832],["Square",1024,1024],["Custom",1024,1024]]) {
        button(tools,"+ " + label,() => {
          const presets = template.layouts ||= {};
          const name = duplicateName(label,new Set(Object.values(presets).map(p => p.name)));
          presets[crypto.randomUUID()] = {name,width:w,height:h};
          redraw();
        });
      }
    }
    const actors = panel(root, "Actors and appearance", "actors", true);
    const appearance = grid(actors);
    if (!slot) {
      const partners = Object.entries(characters).map(([id, c]) => [id, c.name + " · " + id])
        .sort((a,b) => a[1].localeCompare(b[1]));
      select(appearance, "Partner", template, "defaultPartner", partners, "None");
      select(appearance, "Extra partner", template, "defaultExtraPartner", partners, "None");
    } else {
      select(appearance, "Role", slot, "role", roles, "Inherit · " + (defaults.role || "solo"), true);
      check(appearance, "Third actor", "group");
    }
    const emotions = [...new Set(["none", ...Object.values(characters).flatMap(c => c.emotions || [])])].sort();
    for (const [prefix, emotion, state] of [["", "emotion", "state"], ["Partner ", "partnerEmotion", "partnerState"]]) {
      text(appearance, prefix + "Emotion", target, emotion, slot ? "Inherit · " + (template[emotion] || "none") : "none", emotions);
      select(appearance, prefix + "Clothing", target, state, ["clothed", "naked", "support"],
        slot ? "Inherit · " + (template[state] || "clothed") : "Clothed (default)");
    }
    actorList(panel(actors, "Preset actor prompts", "presets"), target, "actorPrompts");

    const prompts = panel(root, slot ? "Slot prompts" : "Shared prompts", "prompts", true);
    const fields = grid(prompts);
    if (slot) {
      const actions = registry.actions || {};
      const inherited = defaults.actionId;
      const action = Object.keys(actions).length || inherited
        ? select(fields, "Action", slot, "action", Object.keys(actions), inherited ? "Inherit · " + inherited : "Free text")
        : text(fields, "Action", slot, "action", "Action ID or leave blank");
      if (inherited) action.add(new Option("Free text", "__free__", false, slot.action === ""));
      action.onchange = () => {
        if (action.value === "__free__") slot.action = "";
        else if (action.value) slot.action = action.value;
        else delete slot.action;
        delete slot.options;
        redraw();
      };
      for (const [id, values] of Object.entries(actions[slot.action] || {})) {
        const options = slot.options || {};
        const option = select(fields, id, options, id, ["auto", ...values], "Global preference");
        option.onchange = () => {
          if (option.value) (slot.options ||= {})[id] = option.value;
          else if (slot.options) delete slot.options[id];
          change();
        };
      }
      text(fields, "Action text", slot, "actionText", "", null, true);
    }
    text(fields, "Scene", target, "scene", slot ? "Added to shared scene" : "Shared positive text", null, true);
    text(fields, "Location", target, "location", slot && template.location ? "Inherit · " + template.location : "", null, true);
    text(fields, "Negative", target, "negative", slot ? "Added to shared negative" : "Shared negative text", null, true);

    if (!slot) {
      const outputs = grid(panel(root, "Output routes and workflows", "outputs", true));
      for (const role of roles) {
        const input = text(outputs, role, template.routes || {}, role, "No route", categories);
        input.oninput = () => {
          if (input.value) (template.routes ||= {})[role] = input.value;
          else if (template.routes) delete template.routes[role];
          change();
        };
      }
      for (const stage of ["pose", "quick", "full"]) {
        const box = select(outputs, stage, template.workflows || {}, stage, Object.keys(settings.workflows || {}),
          "Global · " + (settings.stages?.[stage] || "none"));
        box.onchange = () => {
          if (box.value) (template.workflows ||= {})[stage] = box.value;
          else if (template.workflows) delete template.workflows[stage];
          change();
        };
      }
    } else {
      const groups = slot.promptGroups || [];
      const total = groups.reduce((n, group) => n * BigInt(group.length), 1n);
      const variants = panel(root, "Prompt groups · " + groups.length + " · " + total.toLocaleString() + " combinations", "variants", !!groups.length);
      note(variants, "One choice per group. Pin choices for preview only. Clearing a pin returns to seeded selection.");
      function updateGroups() {
        slot.promptGroups = groups;
        for (const key of Object.keys(choices)) delete choices[key];
        redraw();
      }
      groups.forEach((group, i) => {
        const pinned = choices[i] >= 0 ? " · pinned " + (choices[i] + 1) : "";
        const section = panel(variants, "Group " + (i+1) + " · " + group.length + " choices" + pinned, "g" + i);
        const tools = row(section);
        button(tools, "Duplicate group", () => { groups.push(clone(group)); updateGroups(); });
        button(tools, "Copy group", () => { copiedGroup = clone(group); redraw(); });
        button(tools, "Remove group", () => { groups.splice(i, 1); updateGroups(); });
        group.forEach((choice, j) => {
          const snippet = String(choice.scene || choice.action || choice.expression || choice.appearance || choice.actors?.[0] || "");
          const part = panel(section, "Choice " + (j+1) + (snippet ? " · " + snippet.slice(0, 54) : ""), "g" + i + "c" + j, group.length === 1);
          const bar = row(part);
          const pin = add(add(bar, "label", "Pin for preview"), "input");
          pin.type = "checkbox";
          pin.checked = choices[i] === j;
          pin.onchange = () => {
            context.invalidate();
            if (pin.checked) choices[i] = j;
            else delete choices[i];
            window.templateFields(root, context);
          };
          button(bar, "Duplicate", () => { group.push(clone(choice)); updateGroups(); });
          button(bar, "Copy", () => { copiedChoice = clone(choice); redraw(); });
          button(bar, "Remove", () => { group.splice(j, 1); updateGroups(); });
          const options = grid(part);
          for (const key of ["scene", "action", "expression", "appearance"])
            text(options, key, choice, key, "", null, true);
          actorList(part, choice, "actors");
        });
        const bar = row(section);
        button(bar, "Add choice", () => { group.push({}); updateGroups(); });
        if (copiedChoice) button(bar, "Paste choice", () => { group.push(clone(copiedChoice)); updateGroups(); });
      });
      const tools = row(variants);
      button(tools, "Add group", () => { groups.push([{}]); updateGroups(); });
      if (copiedGroup) button(tools, "Paste group", () => { groups.push(clone(copiedGroup)); updateGroups(); });
    }

    // Promoted actor settings take precedence over the ordinary emotion and state
    // inputs. Keep them visible and independently removable from the draft.
    const layer = target[layerKey] || {};
    const actorOverrides = panel(actors, "Actor overrides · " + Object.keys(layer.actors || {}).length, "overrides");
    note(actorOverrides, "Actor 1 is the folder actor or first preset. Overrides replace the appearance settings above.");
    for (const [index, actor] of Object.entries(layer.actors || {})) {
      const heading = row(actorOverrides);
      add(heading, "b", "Actor " + (Number(index) + 1));
      button(heading, "Reset actor", () => { delete layer.actors[index]; redraw(); });
      const controls = grid(actorOverrides);
      text(controls, "Emotion", actor, "emotion", "Automatic", emotions);
      select(controls, "Clothing", actor, "state", ["clothed", "naked", "support"], "Automatic");
      select(controls, "Role", actor, "role", ["auto", ...roles, "binding"], "Inherit");
      text(controls, "Binding", actor, "binding", "Automatic", ["doer", "receiver", "actDoer", "actReceiver"]);
      text(controls, "Preset prompt", actor, "prompt", "Use preset", null, true);
      text(controls, "Extra tags", actor, "extra", "", null, true);
      for (const [section, label] of [["tags","Prompt tags"],["flags","Conditions"],["groups","Body groups"]]) {
        const toggles = panel(actorOverrides, label + " · " + Object.keys(actor[section] || {}).length, section + index);
        const fields = grid(toggles);
        for (const [tag, on] of Object.entries(actor[section] || {})) {
          const box = control(fields, tag, "select");
          for (const mode of ["On", "Off", "Reset"]) box.add(new Option(mode, mode));
          box.value = on ? "On" : "Off";
          box.onchange = () => {
            if (box.value === "Reset") delete actor[section][tag];
            else actor[section][tag] = box.value === "On";
            redraw();
          };
        }
        const input = text(fields, "Add", {}, "tag", label, section === "groups" ? registry.groups : null);
        input.oninput = null;
        for (const mode of ["On", "Off"]) button(toggles, mode, () => {
          const tag = input.value.trim();
          if (!tag) return;
          Object.defineProperty(actor[section] ||= {}, tag, {value:mode === "On", enumerable:true, configurable:true, writable:true});
          redraw();
        });
      }
    }
    button(actorOverrides, "Add actor override", () => {
      let index = 0;
      while (layer.actors?.[index]) index++;
      (layer.actors ||= {})[index] = {};
      target[layerKey] = layer;
      redraw();
    });

    // Reuse the folder prompt builder's structured layer, keeping authored slot
    // fields and output routes separate from explicit replacements.
    if (typeof drawSceneEditor === "function") {
      const overridden = Object.keys(layer).filter(k => k !== "actors");
      const advanced = panel(root, "Advanced scene overrides · " + overridden.length, "advanced");
      if (overridden.length) note(prompts, "Advanced overrides applied · " + overridden.join(", "));
      note(advanced, "These settings replace generated fields. Folder edits still take precedence.");
      const base = slot ? {...defaults} : {};
      if (slot) {
        if (slot.action != null) base.actionId = slot.action;
        for (const name of ["role", "group", "options"]) if (slot[name] != null) base[name] = slot[name];
      }
      // Defer building the scene tag catalog until requested. Use current values
      // when opening after the user has edited the main form.
      const host = add(advanced, "div");
      function renderOverrides() {
        if (!advanced.open || host.firstChild) return;
        if (slot?.options) base.options = slot.options;
        const model = {...base, ...layer, catalog: registry};
        drawSceneEditor(host, model, layer, base, () => {
          target[layerKey] = layer;
          redraw();
        });
      }
      advanced.addEventListener("toggle", renderOverrides);
      renderOverrides();
    }
  };
})();
