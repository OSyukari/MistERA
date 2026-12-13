// The editable position is separate from server previews and replay checkpoints.
window.MirrorEditor = (() => {
  "use strict";
  const zones = {
    Hand:"Hand", Draw:"Next draw", Monster:"Monsters", BackRow:"Spell / trap",
    Graveyard:"Graveyard", Banished:"Banished", Attached:"Materials",
    Deck:"Main deck", ExtraDeck:"Extra deck"
  };
  const key = "duel-lab.mirror.v1.";
  const labels = ["Player 1", "Player 2"];
  const home = info => info.extra ? "ExtraDeck" : "Deck";
  const location = card => card.top ? "Draw" : card.zone;
  const monster = info => /monster/i.test(info.type);
  const link = info => /link/i.test(info.type);
  const xyz = info => /xyz/i.test(info.type);
  let catalog, decks, spec, side, selected, view, query, dialog, apply;
  const player = () => spec.players[side];
  const data = card => catalog.get(card.id);
  const inZone = zone => player().cards.filter(c => location(c) === zone);
  const draws = () => inZone("Draw").sort((a,b) => a.top - b.top);
  const renumber = cards => cards.forEach((c,i) => c.top = i+1);

  function makePlayer(ids, hand = []) {
    const cards = ids.map(id => ({ id, zone:home(catalog.get(id)) }));
    for (const id of hand) {
      const card = cards.find(c => c.id === id && c.zone === "Deck");
      if (card) card.zone = "Hand";
    }
    return { life:8000, normalUsed:false, summons:0, fiendOnly:false, cards };
  }

  function mirror() {
    const ids = [...catalog.values()].flatMap(c => Array(c.copies).fill(c.id));
    return {
      name:"Evil Twin mirror", turn:1, active:0, phase:"MP1", seed:137,
      players:[
        makePlayer(ids, [36326160,54257392,14558128,10045474,80801743]),
        makePlayer(ids, [73810864,37582948,61976639,60764609,98567237])
      ]
    };
  }

  function parseDeck(text) {
    let section;
    const ids = [], errors = new Set();
    for (let line of text.split(/\r?\n/)) {
      line = line.trim();
      if (line === "#main" || line === "#extra") section = line;
      else if (line === "!side") break;
      else if (line && !line.startsWith("#")) {
        const card = catalog.get(Number(line));
        if (!/^\d+$/.test(line) || !card) errors.add("Unknown card " + line);
        else if (section !== (card.extra ? "#extra" : "#main")) errors.add("Wrong section for " + card.name);
        else ids.push(card.id);
      }
    }
    if (errors.size) throw Error([...errors].slice(0,5).join(" · "));
    return ids;
  }

  function checkDeck(ids) {
    const counts = new Map();
    let main = 0;
    for (const id of ids) {
      const info = catalog.get(id);
      if (!info) throw Error("Unsupported card " + id);
      if (!info.extra) main++;
      counts.set(id, (counts.get(id) || 0)+1);
      if (counts.get(id) > 3) throw Error("Three copies maximum for " + info.name);
    }
    if (!main || main > 60 || ids.length-main > 15) throw Error("Use 1–60 main cards and 0–15 extra cards.");
  }

  function slots(card, zone) {
    const choices = [0,1,2,3,4];
    const others = inZone(zone).filter(c => c !== card);
    if (zone === "Monster" && data(card).extra && !others.some(c => c.position >= 5))
      choices.push(5,6);
    const enemy = spec.players[1-side].cards.filter(c => c.zone === zone && c.position >= 5);
    return choices.filter(p => !others.concat(enemy).some(c => c.position === p));
  }

  function hosts(card, zone) {
    return inZone("Monster").filter(c => {
      if (c === card) return false;
      if (zone !== "Attached") return true;
      const info = data(c);
      if (!xyz(info) || !monster(data(card)) || (info.materials && !info.materials.includes(card.id))) return false;
      const index = player().cards.indexOf(c);
      const attached = inZone("Attached").filter(other => other !== card && other.host === index);
      return !info.maxMaterials || attached.length < info.maxMaterials;
    });
  }

  function needsHost(card, zone) {
    return zone === "Attached" || (zone === "BackRow" && monster(data(card)));
  }

  function canMove(card, zone) {
    const info = data(card);
    if (location(card) === zone) return false;
    if (zone === "Deck" || zone === "Draw" || zone === "Hand") return !info.extra;
    if (zone === "ExtraDeck") return info.extra;
    if (zone === "Monster" && !monster(info)) return false;
    if (zone === "BackRow" && monster(info) && !info.equip) return false;
    if (needsHost(card,zone) && !hosts(card,zone).length) return false;
    return !["Monster","BackRow"].includes(zone) || slots(card,zone).length > 0;
  }

  function move(card, zone) {
    if (!canMove(card,zone)) return;
    const cards = player().cards, index = cards.indexOf(card), info = data(card);
    if (cards.some(c => c.host === index)) return tell("Move the attached cards or equipment first.");
    const next = { id:card.id, zone:zone === "Draw" ? "Deck" : zone };
    if (card.used) next.used = card.used;
    if (zone === "Draw") next.top = draws().length+1;
    if (info.extra && !["Attached","ExtraDeck"].includes(zone)) next.proper = !!card.proper;
    if (zone === "Monster" || zone === "BackRow") next.position = slots(card,zone)[0];
    if (zone === "Monster") {
      next.stance = link(info) ? "Attack" : "Defense";
      next.special = true;
      if (info.extra) next.proper = true;
    }
    if (zone === "BackRow") next.set = !monster(info);
    if (needsHost(card,zone)) next.host = cards.indexOf(hosts(card,zone)[0]);
    cards[index] = next;
    renumber(draws());
    selected = next;
    refresh();
    tell(info.name + " → " + zones[zone]);
  }

  function remove(card) {
    const cards = player().cards, index = cards.indexOf(card);
    if (cards.some(c => c.host === index)) return tell("Move the attached cards or equipment first.");
    cards.splice(index,1);
    for (const other of cards) if (other.host > index) other.host--;
    renumber(draws());
    selected = null;
    refresh();
  }

  function el(tag, cls, text) {
    const node = document.createElement(tag);
    if (cls) node.className = cls;
    if (text !== undefined) node.textContent = text;
    return node;
  }
  function row(...children) {
    const node = el("div","ed-row");
    node.append(...children);
    return node;
  }
  function button(text, action, cls) {
    const node = el("button",cls,text);
    node.type = "button";
    node.onclick = action;
    return node;
  }
  function label(text, input) {
    const node = el("label","ed-field",text);
    node.append(input);
    return node;
  }
  function input(type, value, change) {
    const node = el("input");
    node.type = type;
    node.value = value;
    node.oninput = () => change(node.value);
    return node;
  }
  function numeric(text, obj, prop, min = 0, max = 100000, fallback) {
    const node = input("number", obj[prop] ?? "", value => {
      if (value === "" && fallback !== undefined) delete obj[prop];
      else obj[prop] = value === "" ? null : Number(value);
    });
    node.min = min;
    node.max = max;
    node.required = fallback === undefined;
    node.placeholder = fallback ?? "";
    return label(text,node);
  }
  function toggle(text, checked, change) {
    const node = el("input");
    node.type = "checkbox";
    node.checked = checked;
    node.onchange = () => change(node.checked);
    const wrap = el("label","ed-toggle");
    wrap.append(node,text);
    return wrap;
  }
  function select(choices, value, change) {
    const node = el("select");
    for (const [id,text] of choices) node.add(new Option(text,id));
    node.value = value;
    node.onchange = () => change(node.value);
    return node;
  }
  function art(info) {
    const image = el("img");
    image.alt = "";
    image.loading = "lazy";
    image.onerror = () => image.hidden = true;
    image.src = "/art/" + info.id + ".jpg";
    return image;
  }

  const slotName = i => i < 5 ? "Column " + (i+1) : i === 5 ? "Extra left" : "Extra right";

  function inspector() {
    const panel = el("div","ed-detail"), card = selected;
    if (!card) {
      panel.append(el("h3",null,"Card details"), el("p",null,
        "Select a copy to edit its position and mark used effects. Drag copies to a destination or use Move to."));
      return panel;
    }
    const info = data(card), zone = location(card), cards = player().cards;
    const title = el("div","ed-title");
    title.append(el("small",null, zones[zone] + " · " + info.id),el("h3",null,info.name),
      el("span",null,info.type + (monster(info) ? " · " + info.attack + " / " +
        (link(info) ? "L" + info.link : info.defense) : "")));
    panel.append(row(art(info),title));
    const moves = Object.keys(zones).filter(z => canMove(card,z)).map(z => [z,zones[z]]);
    panel.append(label("Move to", select([["","Choose destination…"], ...moves],"",z => move(card,z))));
    if (zone === "Draw") {
      const order = draws();
      panel.append(label("Draw number",select(order.map(c => [c.top,c.top]),card.top,n => {
        order.splice(card.top-1,1);
        order.splice(Number(n)-1,0,card);
        renumber(order);
        refresh();
      })));
    }
    if (zone === "Monster" || zone === "BackRow") {
      panel.append(label("Slot from Player 1’s side",select(
        slots(card,zone).map(i => [i,slotName(i)]),card.position,n => {
          card.position = Number(n);
          refresh();
        })));
    }
    if (needsHost(card,zone)) {
      const choices = hosts(card,zone).map(c => [cards.indexOf(c),data(c).name + " · " + slotName(c.position)]);
      panel.append(label("Attached to",select(choices,card.host,n => card.host = Number(n))));
    }
    if (zone === "BackRow" && info.continuous) {
      panel.append(toggle("Face-down",card.set,set => {
        card.set = set;
        if (!set) delete card.fresh;
        refresh();
      }));
    }
    if (zone === "Banished" && monster(info)) {
      panel.append(toggle("Return at End Phase",card.returning,on => {
        card.returning = on;
        if (on) {
          card.stance = "Attack";
          if (info.extra) card.proper = card.special = true;
        } else {
          delete card.stance;
          delete card.special;
        }
        refresh();
      }));
    }
    if (zone === "Monster" || card.returning) {
      if (!link(info) && (!card.fresh || card.special)) panel.append(label("Battle position",
        select([["Attack","Attack"],["Defense","Defense"]],card.stance ?? "Attack",s => {
          card.stance = s;
          if (s !== "Attack") delete card.attacked;
          refresh();
        })));
      if (!info.extra) panel.append(toggle("Special summoned",card.special,on => {
        card.special = on;
        if (!on && card.fresh) card.stance = "Attack";
        if (card.fresh) return historyChanged();
        refresh();
      }));
    }
    if (zone === "Monster") {
      const stats = row(numeric("ATK",card,"atk",0,100000,info.attack));
      if (!link(info)) stats.append(numeric("DEF",card,"def",0,100000,info.defense));
      panel.append(stats);
      if (side === spec.active && spec.phase !== "MP1" && card.stance === "Attack")
        panel.append(toggle("Already attacked",card.attacked,on => card.attacked = on));
    }
    if (card.set || zone === "Monster") panel.append(toggle(card.set ? "Set this turn" : "Summoned this turn",card.fresh,on => {
      card.fresh = on;
      if (on && zone === "Monster" && side !== spec.active) card.special = true;
      if (on && !card.special && zone === "Monster") card.stance = "Attack";
      if (on && zone === "Monster") return historyChanged();
      refresh();
    }));
    if (info.extra && !["Monster","Attached","ExtraDeck"].includes(zone) && !card.returning)
      panel.append(toggle("Properly summoned",card.proper,on => card.proper = on));
    if (info.effects.length) {
      panel.append(el("div","eyebrow","Effects used this turn"));
      for (const effect of info.effects) {
        const shared = effect.limit === "NameTurn";
        const sources = shared ? cards.filter(c => c.id === card.id) : [card];
        const linked = info.effects.filter(e => e.limit === effect.limit &&
          (e.group ?? e.id) === (effect.group ?? effect.id)).map(e => e.id);
        const automatic = sources.some(c => c.fresh && (effect.id === "procedure" && c.position >= 5 ||
          effect.id === "special" && c.special));
        const checked = automatic || sources.some(c => c.used?.some(id => linked.includes(id)));
        const checkbox = toggle((effect.name || effect.id) + (shared ? " · all copies" : ""),checked,on => {
          for (const source of sources) {
            if (source.used) source.used = source.used.filter(id => !linked.includes(id));
          }
          if (on) (card.used ??= []).push(effect.id);
          refresh();
        });
        checkbox.firstElementChild.disabled = automatic;
        panel.append(checkbox);
      }
    }
    panel.append(button("Remove copy from list",() => remove(card),"ed-remove"));
    return panel;
  }

  function tile(card, library = false) {
    const info = data(card);
    const node = button("",() => {
      if (library) {
        try { checkDeck([...player().cards.map(c => c.id),info.id]); }
        catch (err) { tell(err.message); return; }
        selected = { id:info.id, zone:home(info) };
        player().cards.push(selected);
        tell("Added " + info.name);
      } else selected = card;
      refresh();
      if (matchMedia("(max-width:760px)").matches) dialog.querySelector(".ed-detail").scrollIntoView();
    },"ed-tile");
    node.title = info.name;
    node.append(art(info),el("span",null,info.name));
    if (library) {
      node.append(el("b",null,"＋ " + player().cards.filter(c => c.id === card.id).length + " / 3"));
    } else {
      node.draggable = true;
      node.setAttribute("aria-pressed",card === selected);
      node.ondragstart = ev => {
        ev.dataTransfer.setData("text/plain",String(player().cards.indexOf(card)));
        ev.dataTransfer.effectAllowed = "move";
        dragging = card;
      };
      node.ondragend = () => dragging = null;
      const status = [
        card.top && "#" + card.top,
        card.position !== undefined && (card.position < 5 ? "C" + (card.position+1) : slotName(card.position)),
        card.set ? "Set" : card.stance?.slice(0,3),
        card.used?.length && "Used", card.returning && "Returns"
      ].filter(Boolean).join(" · ");
      if (status) node.append(el("b",null,status));
    }
    return node;
  }

  let dragging;
  function gallery() {
    const grid = dialog.querySelector(".ed-grid");
    const oldScroll = grid.scrollTop;
    grid.replaceChildren();
    function addGroup(title,cards,library = false) {
      const filtered = cards.filter(c => (data(c).name + " " + c.id).toLowerCase().includes(query.trim().toLowerCase()));
      if (!filtered.length) return;
      grid.append(el("div","eyebrow",title + " · " + filtered.length));
      for (const c of filtered) grid.append(tile(c,library));
    }
    if (view === "Catalog") {
      for (const extra of [false,true]) addGroup(extra ? "Extra · click to add" : "Main · click to add",
        [...catalog.values()].filter(info => info.extra === extra),true);
    } else {
      for (const [zone,title] of Object.entries(zones)) {
        if (view !== "All" && view !== zone) continue;
        const cards = zone === "Draw" ? draws() : inZone(zone);
        if (["Monster","BackRow"].includes(zone)) cards.sort((a,b) => a.position-b.position);
        addGroup(title,cards);
      }
    }
    if (!grid.childElementCount) grid.append(el("p",null,"No cards here."));
    grid.scrollTop = oldScroll;
  }

  function historyChanged() {
    const p = player();
    const fresh = p.cards.filter(c => c.zone === "Monster" && c.fresh);
    if (side === spec.active && fresh.some(c => !c.special)) p.normalUsed = true;
    p.summons = Math.max(p.summons, fresh.filter(c => c.special).length + Number(p.normalUsed));
    render();
  }

  function refresh() {
    const bar = dialog.querySelector(".ed-zones");
    bar.replaceChildren();
    for (const [zone,title] of Object.entries({All:"All",...zones,Catalog:"＋ Cards"})) {
      const count = zone === "All" ? player().cards.length : inZone(zone).length;
      const node = button(zone === "Catalog" ? title : title + " · " + count,() => {
        view = zone;
        dialog.querySelector(".ed-grid").scrollTop = 0;
        refresh();
      });
      node.setAttribute("aria-pressed",view === zone);
      if (zones[zone]) {
        node.ondragover = ev => {
          if (dragging && canMove(dragging,zone)) {
            ev.preventDefault();
            node.classList.add("ed-drop");
          }
        };
        node.ondragleave = () => node.classList.remove("ed-drop");
        node.ondrop = ev => {
          ev.preventDefault();
          node.classList.remove("ed-drop");
          if (dragging) move(dragging,zone);
          dragging = null;
        };
      }
      bar.append(node);
    }
    gallery();
    dialog.querySelector(".ed-detail").replaceWith(inspector());
  }

  function tell(message) {
    dialog.querySelector(".ed-status").textContent = message;
  }

  // File operations and validation are serialized so a slow response cannot replace newer edits.
  let busy = false;
  async function run(action) {
    if (busy) return;
    busy = dialog.inert = true;
    tell("Checking position…");
    try { await action(); }
    catch (err) { tell(err.message); }
    finally { busy = dialog.inert = false; }
  }

  async function validate(position) {
    const result = await fetch("/api/mirror",{
      method:"POST", headers:{ "Content-Type":"application/json" }, body:JSON.stringify(position)
    });
    const payload = await result.json();
    if (!result.ok) throw Error(payload.error || "Invalid position");
    return position;
  }

  function names() {
    try {
      return Object.keys(localStorage).filter(k => k.startsWith(key)).map(k => k.slice(key.length)).sort();
    } catch { return []; }
  }
  function save() {
    return run(async () => {
      spec.name = spec.name.trim();
      if (!spec.name) throw Error("Enter a position name.");
      await validate(spec);
      if (localStorage.getItem(key + spec.name) && !confirm("Replace the saved position “" + spec.name + "”?")) {
        tell("Save canceled.");
        return;
      }
      localStorage.setItem(key + spec.name, JSON.stringify(spec));
      render();
      tell("Saved in this browser · " + spec.name);
    });
  }
  function reset(position,seat = position.active) {
    spec = position;
    side = seat;
    query = "";
    view = "All";
    selected = inZone("Hand")[0] || player().cards[0];
    render();
  }
  function fileButton(title,extension,action) {
    const picker = el("input");
    picker.type = "file";
    picker.accept = extension;
    picker.onchange = () => {
      const file = picker.files[0];
      if (file) return run(async () => {
        if (file.size > 1024*1024) throw Error("File exceeds 1 MiB.");
        await action(await file.text());
      });
    };
    return button(title,() => picker.click());
  }
  function storage() {
    const name = input("text",spec.name,v => spec.name = v);
    name.setAttribute("aria-label","Position name");
    const library = select([["","Saved positions…"], ...names().map(n => [n,n])],"",n => {
      library.value = "";
      if (n) return run(async () => reset(await validate(JSON.parse(localStorage.getItem(key+n)))));
    });
    library.setAttribute("aria-label","Load saved position");
    return row(name,button("Save",save),button("Duplicate",() => {
      spec.name = spec.name.trim() + " copy";
      name.value = spec.name;
      name.select();
      tell("Name and save the new copy.");
    }),library,button("New mirror",() => {
      if (confirm("Start a new Evil Twin mirror? Unsaved edits will be lost.")) reset(mirror());
    }),fileButton("Import JSON",".json",async text => reset(await validate(JSON.parse(text)))),
    button("Export JSON",() => run(async () => {
      await validate(spec);
      const link = el("a");
      link.href = URL.createObjectURL(new Blob([JSON.stringify(spec,null,2)],{type:"application/json"}));
      link.download = spec.name + ".json";
      link.click();
      setTimeout(() => URL.revokeObjectURL(link.href),1000);
      tell("Exported " + spec.name);
    })));
  }

  function conditions() {
    const active = select(labels.map((s,i) => [i,s]),spec.active,v => {
      spec.players[spec.active].normalUsed = false;
      for (const c of spec.players[spec.active].cards) {
        delete c.attacked;
        if (c.zone === "Monster" && !c.special) delete c.fresh;
      }
      spec.active = Number(v);
      reset(spec);
    });
    const phase = select(["MP1","BP","MP2"].map(p => [p,p]),spec.phase,p => {
      spec.phase = p;
      if (p === "MP1") for (const c of spec.players[spec.active].cards) delete c.attacked;
      refresh();
    });
    const settings = row(numeric("Turn",spec,"turn",1),label("Phase",phase),label("Bot plays",active),
      numeric("Shuffle seed",spec,"seed",1,4294967295),
      ...spec.players.map((p,i) => numeric(labels[i] + " LP",p,"life",1)));
    settings.classList.add("ed-settings");
    return settings;
  }

  function replaceDeck(ids) {
    checkDeck(ids);
    if (!confirm("Replace all cards and reset turn history for " + labels[side] + "?")) {
      tell("Deck unchanged.");
      return;
    }
    spec.players[side] = {...makePlayer(ids), life:player().life};
    reset(spec,side);
    tell("Deck loaded. Move cards to Hand and Next draw.");
  }

  function seat() {
    const p = player();
    const controls = row();
    for (const [i,text] of labels.entries()) {
      const tab = button(text + (i === spec.active ? " · Bot" : ""),() => reset(spec,i));
      tab.setAttribute("aria-pressed",i === side);
      controls.append(tab);
    }
    controls.append(numeric("Summons",p,"summons"),toggle("Fiends only",p.fiendOnly,on => p.fiendOnly = on));
    if (side === spec.active) controls.append(toggle("Normal summon used",p.normalUsed,on => {
      p.normalUsed = on;
      historyChanged();
    }));
    const preset = select([["","Replace deck…"],...decks.map((d,i) => [i,d.name])],"",n => {
      preset.value = "";
      if (n) run(() => replaceDeck(decks[Number(n)].ids));
    });
    preset.setAttribute("aria-label","Replace deck");
    controls.append(preset,fileButton("Load YDK",".ydk",text => replaceDeck(parseDeck(text))));
    return controls;
  }

  function render() {
    const filter = input("search",query,text => { query = text; gallery(); });
    filter.placeholder = "Find by name or ID";
    filter.setAttribute("aria-label",filter.placeholder);
    const top = row(el("h2",null,"Mirror setup"),filter,button("Close",() => dialog.close()));
    const area = el("div","ed-area"), shelf = el("div","ed-shelf");
    shelf.append(el("div","ed-zones"), el("div","ed-grid"));
    area.append(shelf,el("div","ed-detail"));
    const status = el("div","ed-status","Drag a card to a zone, or select a copy and use Move to. Next draw queues cards in order.");
    status.setAttribute("role","status");
    const footer = row(status,button("Load on board",() => run(async () => {
      await apply(structuredClone(spec));
      dialog.close();
    }),"ed-go"));
    footer.classList.add("ed-footer");
    dialog.replaceChildren(top,storage(),conditions(),seat(),area,footer);
    refresh();
  }

  async function defaults() {
    if (!catalog) {
      const response = await fetch("/api/catalog");
      if (!response.ok) throw Error("Unable to load the Evil Twin catalog.");
      const payload = await response.json();
      catalog = new Map(payload.cards.map(c => [c.id,c]));
      decks = payload.decks;
    }
    return mirror();
  }

  async function open(onApply) {
    if (!dialog) {
      dialog = el("dialog");
      dialog.id = "mirror-editor";
      dialog.setAttribute("aria-label","Mirror setup");
      dialog.oncancel = e => { if (busy) e.preventDefault(); };
      document.body.append(dialog);
    }
    apply = onApply;
    if (!spec) reset(await defaults());
    else render();
    dialog.showModal();
  }
  return {open, defaults};
})();
