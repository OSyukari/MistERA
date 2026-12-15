"use strict";

// C# owns search and ranking. Sorting only changes how the same routes are displayed.
(() => {
  const lab = byId("openingLab"), deck = byId("openingDeck"), goal = byId("openingGoal");
  const hand = byId("openingHand"), pool = byId("openingPool"), filter = byId("filterCards");
  const draw = byId("drawHand"), size = byId("drawSize"), clear = byId("clearHand");
  const solve = byId("solveOpening"), status = byId("openingStatus"), routes = byId("openingRoutes");
  const progress = byId("openingProgress");
  const any = byId("addAnyCard");
  const preset = byId("openingPreset"), searchTurn = byId("openingTurn");
  const phased = byId("phasedSearch"), phasedOption = byId("phasedOption");
  // The existing wire key keeps in-flight searches reconnectable.
  const presets = {disruption:"Max Disruption", efficiency:"Disruption + Card Advantage",
    damage:"Max Damage", standard:"Standard"};
  const defaultTurn = mode => mode === "efficiency" || mode === "damage" ? 2 : 1;
  function visiblePresets() {
    preset.replaceChildren(...Object.entries(presets).filter(([key]) => key !== "efficiency")
      .map(([key, label]) => new Option(label, key)));
  }
  function phaseControl(busy) {
    phasedOption.hidden = preset.value !== "damage" && preset.value !== "disruption";
    phased.disabled = busy || phasedOption.hidden;
    if (phasedOption.hidden) phased.checked = false;
  }
  visiblePresets();
  phased.checked = false;
  searchTurn.value = String(defaultTurn(preset.value));
  let catalog, current, selected = [], request, loading = false;

  function card(id) {
    if (id === 0) return {name:"Any card"};
    if (!id) return {name:"Unknown card"};
    return {id, name:"Card " + id, ...catalog.cards[id]};
  }
  function face(id, onClick, label) {
    const info = card(id);
    const node = element(onClick ? "button" : "span", null, "opening-card");
    node.setAttribute("aria-label", label + info.name);
    if (onClick) node.onclick = onClick;
    else node.tabIndex = 0;
    node.append(element("span", info.name));
    if (!id) return node;
    node.append(artwork(info));
    Live.hover(node, info);
    return node;
  }
  function counts(ids) {
    const result = new Map();
    for (const id of ids) result.set(id, (result.get(id) || 0) + 1);
    return result;
  }
  function showPool() {
    pool.replaceChildren();
    const used = counts(selected);
    const query = filter.value.trim().toLowerCase();
    for (const [id, total] of counts(current.main)) {
      if (!card(id).name.toLowerCase().includes(query) && !String(id).includes(query)) continue;
      const left = total - (used.get(id) || 0);
      const node = face(id, () => {
        if (!request && left) changeHand([...selected, id]);
      }, "Add ");
      node.append(element("b", left + "/" + total));
      node.disabled = !left || !!request || selected.length >= current.main.length;
      pool.append(node);
    }
    if (!pool.childElementCount) pool.append(element("span", "No matching cards."));
  }
  function reset() {
    Live.hidePreview();
    solve.textContent = "Calculate";
    routes.replaceChildren();
    status.textContent = (searchTurn.value === "1" ? "Turn 1 has no Battle Phase." :
      "Turn 2 starts against an empty opposing board.") +
      " The opening assumes no opponent responses. Unknown draws count as Any card.";
  }
  function changeHand(ids) {
    selected = ids;
    reset();
    hand.replaceChildren();
    byId("openingCount").textContent = ids.length;
    byId("mainCount").textContent = "Main deck · " + (current.main.length - ids.filter(Boolean).length) + " left";
    any.disabled = ids.length >= current.main.length;
    byId("anyExplanation").hidden = !ids.includes(0);
    clear.disabled = !ids.length;
    ids.forEach((id, i) => {
      const node = face(id, () => changeHand(selected.filter((_, index) => index !== i)), "Remove ");
      node.append(element("b", "×"));
      hand.append(node);
    });
    if (!ids.length) hand.append(element("span", "Click cards below or draw a random hand."));
    showPool();
  }
  draw.onclick = () => {
    if (!size.reportValidity()) return;
    const available = [...current.main], ids = [];
    while (ids.length < Number(size.value)) {
      ids.push(...available.splice(Math.floor(Math.random() * available.length), 1));
    }
    changeHand(ids);
  };
  clear.onclick = () => changeHand([]);
  any.onclick = () => changeHand([...selected, 0]);
  filter.oninput = showPool;
  phased.onchange = searchTurn.onchange = goal.onchange = reset;
  preset.onchange = () => {
    searchTurn.value = String(defaultTurn(preset.value));
    phaseControl(false);
    reset();
  };
  deck.onchange = () => {
    current = catalog.decks[deck.value];
    goal.replaceChildren(new Option("No goal", "-1"));
    current.goals.forEach((name, i) => goal.add(new Option(name, i)));
    goal.disabled = !current.goals.length;
    size.max = current.main.length;
    size.value = Math.min(current.main.length, current.handSize ?? 5);
    filter.value = "";
    const extra = byId("openingExtra");
    extra.hidden = !current.extra.length;
    extra.querySelector("summary").textContent = "Extra deck · " + current.extra.length;
    byId("extraPool").replaceChildren(...current.extra.map(id => face(id, null, "")));
    changeHand([]);
  };

  function destination({column, free, backRow, opponent}) {
    let zone = backRow ? "Spell / trap" : "Monster";
    if (free) zone = "Any legal zone";
    else if (column >= 5) zone = backRow ? "Field zone" : "Extra monster " + (column - 4);
    else if (column >= 0) zone += " " + (column + 1);
    return (opponent ? "Opponent · " : "Your field · ") + zone;
  }
  function stepRow(step) {
    const row = element("li");
    const label = {"Calc confirm":"Confirm", "Calc hand":"Add to hand", "Calc select":"Select",
      "Calc discardAny":"Discard Any card"}[step.action];
    const action = (label || step.action) + (step.effect ? " · Effect " + step.effect : "");
    row.append(element("strong", action + (step.card ? " · " + card(step.card).name : "")));
    function group(label, ids) {
      if (ids.length) row.append(element("small", label + " · " + ids.map(id => card(id).name).join(", ")));
    }
    group(step.action === "Activate" ? "Payment" : "Material", step.payment);
    group("Target", step.targets);
    for (const arrival of step.arrivals) {
      row.append(element("small", destination(arrival) +
        (arrival.card && arrival.card !== step.card ? " · " + card(arrival.card).name : "")));
    }
    return row;
  }
  // The opening starts in Main Phase 1. During the scripted turn, show only
  // phase transitions actually returned by the replay, including empty phases.
  function phaseSteps(steps, opponent) {
    const timeline = element("div");
    let list, index = 1;
    function begin(name) {
      timeline.append(element("h4", name, "phase-heading"));
      list = null;
    }
    if (!opponent) begin("Main Phase 1");
    for (const step of steps) {
      if (opponent && step.action === "Damage" && !step.damage && !step.results?.length) continue;
      if (opponent && step.action === "Phase") {
        begin(step.effect);
        for (const message of step.results ?? []) timeline.append(element("p", message));
        continue;
      }
      if (!opponent && (step.action === "Battle" || step.action === "Main 2")) {
        begin(step.action === "Battle" ? "Battle Phase" : "Main Phase 2");
        continue;
      }
      if (!list) {
        list = element("ol");
        list.start = index;
        timeline.append(list);
      }
      list.append(opponent ? opponentStep(step, true) : stepRow(step));
      index++;
    }
    return timeline;
  }
  function stepsFor(item, summary, byPhase = false) {
    const result = element("details", null, "calc-line");
    result.append(summary);
    result.ontoggle = () => {
      if (!result.open || result.childElementCount > 1) return;
      if (byPhase) result.append(phaseSteps(item.steps, false));
      else {
        const steps = element("ol");
        steps.append(...item.steps.map(stepRow));
        result.append(steps);
      }
    };
    return result;
  }
  function legacyRoute(item, i) {
    const summary = element("summary");
    const layout = item.layout ? " · Layout " + item.layout : "";
    summary.append(element("span", "Route " + (i + 1) + layout + " · " + item.actions + " actions", "eyebrow"),
      element("strong", item.monsters + " monsters · " + item.hand + " in hand · " +
        item.grave + " in grave · " + item.disruptions + " disruptions"),
      element("small", item.damage + " damage · " + item.summons + " summons · " + item.power + " total ATK"));
    const field = element("div", null, "opening-field");
    for (const id of item.field) field.append(face(id, null, ""));
    if (!item.field.length) field.append(element("span", "Empty field"));
    summary.append(field, element("small", item.field.map(id => card(id).name).join(" · ")));
    return stepsFor(item, summary);
  }

  const policies = [
    {key:"currentRank", label:"Original NPC", reason:"currentReason"},
    {key:"newRank", label:"New AI", reason:"newReason"}
  ];
  function zoneRow(label, ids) {
    const row = element("div", null, "route-zone");
    row.append(element("span", label), element("b", ids.length));
    const cards = element("div", null, "zone-cards");
    for (const id of ids) cards.append(face(id, null, label + " · "));
    if (!ids.length) cards.append(element("span", "—"));
    row.append(cards);
    return row;
  }
  function breakdown(item, variation, mode) {
    const result = element("details", null, "route-score");
    const s = item.score;
    const next = item.newScore ?? s;
    const compare = key => s[key] === next[key] ? s[key] : s[key] + " → " + next[key];
    result.append(element("summary", variation ? "Score breakdown" : "Score breakdown and ranking reasons"));
    if (!variation) for (const policy of policies) {
      const reason = element("p");
      reason.append(element("strong", policy.label + " · Rank " + item[policy.key]),
        element("span", item[policy.reason]));
      result.append(reason);
    }
    const metrics = element("dl");
    const outcome = key => key === 1 ? "Win" : key === -1 ? "Loss" : "Ongoing";
    const values = [
      ["Outcome", s.outcome === next.outcome ? outcome(s.outcome) : outcome(s.outcome) + " → " + outcome(next.outcome)],
      ["NPC damage score", s.damage], ["Threats removed", s.threats],
      ["Disruption units", compare("disruptionUnits")], ["Sources", compare("sources")],
      ["Control", compare("control")], ["Repeat negations", compare("repeatNegations")], ["Removal", compare("removal")],
      ["First draw", s.firstDraw ? "Action " + s.firstDraw : "None"], ["Actions", item.actions],
      ["Protected control", compare("protectedControl")]
    ];
    if (mode !== "efficiency") values.push(
      ["Resource value", compare("resourceValue")], ["Extra Deck spent", compare("extraSpent")],
      ["Flexibility", compare("flexibility")], ["Net cards", compare("netCards")],
      ["Follow-up", s.followUp == null ? null : s.followUp ? "Yes" : "No"]);
    for (const [name, value] of values) {
      if (value == null) continue;
      const metric = element("div");
      metric.append(element("dt", name), element("dd", value));
      metrics.append(metric);
    }
    result.append(metrics, element("p", "Arrows show Original NPC → New AI. 300 disruption units equal one full use. Control includes repeat negations."));
    return result;
  }
  function turnCard(id) {
    const source = card(id);
    const name = element("span", source.name, "turn-card");
    name.tabIndex = 0;
    Live.hover(name, source);
    return name;
  }
  function opponentStep(step, scripted = false) {
    const row = element("li");
    const action = element("div", null, "turn-action");
    const actor = step.opponent ? scripted ? "Scripted opponent" : "Opponent" : "You";
    action.append(element("strong", actor + " · " + step.action));
    if (step.card) action.append(turnCard(step.card));
    if (step.effect) action.append(element("span", step.effect));
    row.append(action);
    function group(label, ids) {
      if (!ids?.length) return;
      const line = element("div", null, "turn-selection");
      line.append(element("span", label), ...ids.map(turnCard));
      row.append(line);
    }
    group("Cost", step.payments);
    group("Target", step.targets);
    for (const result of step.results ?? []) row.append(element("div", result));
    if (step.damage) row.append(element("b", step.damage + " damage"));
    return row;
  }
  function opponentTurn(turn) {
    const result = element("details", null, "opponent-turn");
    if (turn.phased && turn.completed && !turn.steps.length) {
      result.append(element("summary", "Duel ended on your turn"),
        element("p", "The opponent had no turn to simulate."));
      return result;
    }
    const summary = element("summary", "Opponent turn · " + turn.damage + " damage · " +
      Number(turn.disruption.toPrecision(4)) + " disruption" + (turn.lethal ? " · Lethal" : ""));
    const replay = turn.phased && !turn.completed ? "Recorded steps verified" : "Replay verified";
    summary.append(element("span", turn.replayed ? replay : "Replay unverified",
      turn.replayed ? "turn-verified" : "turn-warning"));
    if (turn.partial) summary.append(element("span", "Partial search", "turn-warning"));
    if (turn.phased) {
      const status = !turn.completed ? "Incomplete replay" : turn.lethal || !turn.survived ?
        "Duel ended" : "Opponent End Phase reached";
      summary.append(element("span", status, turn.completed ? "turn-verified" : "turn-warning"));
      summary.append(element("span", turn.damageTaken + " damage taken · " + turn.prevented +
        (turn.prevented === 1 ? " attack stopped" : " attacks stopped") +
        (turn.completed ? turn.survived ? " · Survived" : " · Defeated" : ""), "turn-defense"));
    }
    const steps = element(turn.phased ? "div" : "ol");
    result.ontoggle = () => {
      if (!result.open || steps.childElementCount) return;
      if (turn.phased) steps.append(phaseSteps(turn.steps, true));
      else steps.append(...turn.steps.map(step => opponentStep(step)));
    };
    const scenario = turn.phased ? "The opponent follows a fixed script. Each response shows its costs and targets. " :
      "The simulated opponent offers summon effects and passes optional responses. ";
    result.append(summary, element("p", scenario +
      "The New AI score uses this replay. Actual NPC decisions may differ." +
      (turn.partial ? " The search stopped before testing all responses." : "")),
      turn.steps.length ? steps : element("p", "No opponent-turn steps recorded."));
    return result;
  }
  function contributions(entries) {
    const panel = element("section", null, "route-contributions");
    panel.append(element("strong", "Disruption sources · best response path"));
    if (!entries.length) panel.append(element("span", "No disruption observed."));
    for (const entry of entries) {
      const row = element("div");
      row.append(turnCard(entry.card), element("span", entry.role), element("b", Number(entry.value.toPrecision(4))));
      panel.append(row);
    }
    return panel;
  }
  const signedNet = net => net < 0 ? "−" + Math.abs(net) : net > 0 ? "+" + net : "0";
  function advantageSummary({cardAdvantage, disruptionPeak}) {
    const {opening, hand, field, net, draws} = cardAdvantage;
    const summary = element("div", null, "route-advantage");
    summary.append(element("strong", "Card advantage after replay"),
      element("span", hand + " in hand + " + field + " on field − " + opening + " opening = " + signedNet(net)),
      element("small", draws + " opponent-turn draw" + (draws === 1 ? "" : "s") + " during replay" +
        (disruptionPeak == null ? "" : " · Disruption peak " + Number(disruptionPeak.toPrecision(4)))));
    return summary;
  }
  function variations(items, mode, byPhase) {
    const group = element("details", null, "route-variations");
    group.append(element("summary", items.length + (items.length === 1 ? " variation" : " variations")));
    group.ontoggle = () => {
      if (group.open && group.childElementCount === 1)
        group.append(...items.map((item, i) => rankedRoute(item, i, mode, byPhase, true)));
    };
    return group;
  }
  function rankedRoute(item, i, mode, byPhase, variation = false) {
    const grouped = mode !== "standard";
    const result = element("article", null, "ranked-route");
    const header = element("div", null, "rank-grid");
    const layout = item.layout ? " · Layout " + item.layout : "";
    header.append(element("h3", (variation ? "Variation " : "Route ") + (i + 1) + layout));
    for (const policy of policies) {
      const rank = element("b", variation ? policy.label : "#" + item[policy.key]);
      const preview = policy.key === "newRank";
      const score = preview ? item.newScore ?? item.score : item.score;
      let label = Number(score.disruptionValue.toFixed(3)) + " disruption";
      if (preview && mode === "damage") label = item.damage + " damage";
      if (preview && mode === "efficiency" && item.cardAdvantage) {
        const net = item.cardAdvantage.net;
        label += " · " + signedNet(net) + (Math.abs(net) === 1 ? " card" : " cards");
      }
      rank.append(element("small", label));
      if (!variation) {
        rank.setAttribute("aria-label", policy.label + " rank " + item[policy.key] + ", " + label);
        rank.title = item[policy.reason];
      }
      header.append(rank);
    }
    const summary = element("div", null, "route-stats");
    const turn = grouped && item.opponentTurn;
    summary.append(element("span", item.hand + " in hand · " + item.summons + " summons · " +
        item.damage + (turn ? " current-turn damage" : " damage") + " · " + item.power + " total ATK"));
    if (item.score.incomplete) summary.append(element("span", "Partial evaluation", "partial-score"));
    if (mode === "damage" && item.opponentLife != null)
      summary.append(element("span", item.opponentLife + " opponent LP remaining"));
    result.append(header, summary);
    if (mode === "efficiency" && item.cardAdvantage) result.append(advantageSummary(item));
    const phasedRoute = byPhase || turn?.phased;
    const actions = (phasedRoute ? "Your turn" : "Combo steps") + " · " + item.actions + " actions";
    const combo = stepsFor(item, element("summary", actions), phasedRoute);
    if (phasedRoute) result.append(combo);
    if (turn) result.append(opponentTurn(turn));
    if (grouped && item.contributions) result.append(contributions(item.contributions));
    const {monsters, spells, grave, banished} = item.zones;
    result.append(zoneRow("Monsters", monsters), zoneRow("Spells / traps", spells),
      zoneRow("Graveyard", grave), zoneRow("Banished", banished), breakdown(item, variation, mode));
    if (!phasedRoute) result.append(combo);
    if (grouped && !variation && item.variations?.length) result.append(variations(item.variations, mode, byPhase));
    return result;
  }
  function deckCoverage(data, mode, turn) {
    const panel = element("section", null, "deck-coverage");
    const title = element("div");
    title.append(element("strong", "Deck exploration · " + current.name + " · " + presets[mode] + " · Turn " + turn),
      element("span", data.resumed ? "Resumed" : "Fresh search"));
    const known = data.explored + data.pending;
    const format = n => n.toLocaleString("en-US", {maximumFractionDigits:3});
    const signed = n => (n > 0 ? "+" : n < 0 ? "−" : "") + format(Math.abs(n));
    const amount = (n, noun, sign = false) => (sign ? signed(n) : format(n)) + " " + noun +
      (Math.abs(n) === 1 ? "" : "s");
    const change = Number((data.percent - data.previousPercent).toFixed(3));
    const headline = element("div");
    if (known) {
      headline.append(element("b", format(data.percent) + "% of known states"),
        element("span", amount(change, "percentage point", true)));
    } else headline.append(element("b", "No states discovered"));
    panel.append(title, headline, element("p", format(data.explored) + " of " + format(known) +
      " explored · " + format(data.pending) + " pending · " + amount(data.boards, "verified board") + " retained"),
      element("p", "This search · " + amount(data.newExplored, "state", true) + " · " +
        amount(data.newBoards, "board", true)));
    if (data.saved === false) panel.append(element("p", "Progress could not be saved. Counts include this session.", "partial-coverage"));
    else if (data.limited) panel.append(element("p", "Search limit reached. Coverage is partial.", "partial-coverage"));
    panel.append(element("small", "Coverage counts discovered action paths for this deck, preset and turn, up to 23 actions. " +
      "It can drop as the search finds new states."));
    return panel;
  }
  function showRoutes(items, exploration, mode, turn, byPhase) {
    const grouped = mode !== "standard";
    const coverage = exploration ? [deckCoverage(exploration, mode, turn)] : [];
    if (!items.length || !items[0].score) {
      routes.replaceChildren(...coverage, ...items.map(legacyRoute));
      return;
    }
    const note = element("details", null, "rank-info");
    const priority = mode === "damage" ? "New AI compares outcome, damage this turn, then verified disruption." :
      mode === "efficiency" ? "Immediate wins rank first, followed by conditional wins on the simulated opponent turn, " +
        "then ongoing duels. For each outcome, New AI finds the highest verified disruption before the display limit " +
        "is applied. It ranks routes within 1.0 of that peak by net gain, then by disruption. " +
        "It ranks the remaining routes by disruption." :
      "New AI compares outcome, then effective disruption.";
    note.append(element("summary", "How the rankings differ"),
      element("p", "Original NPC compares outcome, damage, threats removed, then effective disruption. " +
        "The Unity opponent now uses phased search. It checks for an immediate win before maximizing disruption. " +
        priority + " " + (mode === "damage" || mode === "disruption" ?
          "Winning this turn comes before simulated opponent-turn lethal. " : "") +
        "For repeatable negates like Caesar’s, New AI counts 1 for the first use, then ½, ¼, ⅛ and so on, " +
        "as long as the cost can be paid. Each independent source starts at 1. " +
        "Route numbers keep the original calculator order."));
    const header = element("div", null, "rank-grid rank-sort");
    const list = element("div", null, "ranked-list");
    const original = grouped ? element("button", "Result order") : element("span", "Sort by rank");
    if (grouped) {
      original.onclick = () => sortBy("original");
      if (mode === "damage") coverage.push(element("p", "The opponent starts with 8000 LP and an empty field. " +
        "Battle and effect damage count this turn. Opponent-turn damage is shown separately.", "group-explanation"));
      if (mode === "efficiency") coverage.push(element("p", "Net gain counts your hand and field after replay " +
        "minus your starting hand. A card drawn and then discarded adds zero.", "group-explanation"));
      const grouping = mode === "damage" ? "Groups match on layout, outcome, damage on each turn and disruption." :
        mode === "efficiency" ? "Groups match on observed interactions and card advantage." :
        "Routes with the same observed interactions are grouped.";
      coverage.push(element("p", grouping + " Expand variations to compare boards and steps.", "group-explanation"));
    }
    header.append(original);
    const entries = items.map((item, i) => ({item, i, node:rankedRoute(item, i, mode, byPhase)}));
    let key, direction;
    function sortBy(next) {
      direction = key === next ? -direction : 1;
      key = next;
      if (grouped) original.setAttribute("aria-pressed", String(key === "original"));
      buttons.forEach((button, i) => {
        const policy = policies[i], active = policy.key === key;
        button.textContent = policy.label + (active ? direction === 1 ? " ↑" : " ↓" : " ↕");
        button.setAttribute("aria-pressed", String(active));
        button.setAttribute("aria-label", "Sort by " + policy.label + " rank" +
          (active ? direction === 1 ? ", ascending" : ", descending" : ""));
      });
      entries.sort((a, b) => key === "original" ? a.i - b.i : direction * (a.item[key] - b.item[key]));
      list.replaceChildren(...entries.map(entry => entry.node));
      routes.scrollTop = 0;
    }
    const buttons = policies.map(policy => {
      const button = element("button");
      button.onclick = () => sortBy(policy.key);
      header.append(button);
      return button;
    });
    routes.replaceChildren(...coverage, note, header, list);
    sortBy(grouped ? "original" : "newRank");
  }

  function lock(busy) {
    if (!busy && preset.value === "efficiency") visiblePresets();
    phaseControl(busy);
    for (const node of [deck, preset, searchTurn, size, draw, ...hand.children]) node.disabled = busy;
    clear.disabled = busy || !selected.length;
    any.disabled = busy || selected.length >= current.main.length;
    goal.disabled = busy || !current.goals.length;
    solve.disabled = false;
    solve.textContent = busy ? "Cancel" : "Recalculate";
    progress.hidden = !busy;
    showPool();
  }
  function showProgress(data, other = false) {
    progress.value = data.progress;
    const seconds = Math.floor((data.elapsedMs || 0) / 1000);
    status.textContent = (other ? "Another search is running" : "Calculating") +
      " · " + data.progress + "% · " + seconds + " s";
  }
  function showResult(data) {
    const mode = data.preset ?? "standard";
    const turn = data.turn ?? defaultTurn(mode);
    showRoutes(data.routes, data.exploration, mode, turn, data.phased);
    const prefix = selected.includes(0) ? "Hypothetical · " : "";
    const variants = mode !== "standard" ? data.routes.reduce((n, item) => n + (item.variations?.length || 0), 0) : 0;
    status.textContent = prefix + (data.routes.length ? data.routes.length + (data.routes.length === 1 ?
      " verified route" : " verified routes") : "No verified routes within the search limits") +
      (variants ? " + " + variants + (variants === 1 ? " variation" : " variations") : "") +
      " · " + presets[mode] + " · Turn " + turn + (data.phased ? " · Phased search" : "") +
      " · " + data.elapsedMs + " ms";
  }
  function follow(job, restore) {
    const mode = job.preset ?? "standard", turn = job.turn ?? defaultTurn(mode);
    if (restore) {
      deck.value = String(job.deck);
      deck.onchange();
      goal.value = String(job.goal);
      if (mode === "efficiency") preset.add(new Option(presets[mode], mode));
      preset.value = mode;
      searchTurn.value = String(turn);
      phased.checked = !!job.phased;
      changeHand(job.hand);
    }
    const other = Number(deck.value) !== job.deck || Number(goal.value) !== job.goal ||
      selected.join() !== job.hand.join() || preset.value !== mode || Number(searchTurn.value) !== turn ||
      phased.checked !== !!job.phased;
    request = job.id;
    lock(true);
    if (other) solve.textContent = "Cancel other search";
    showProgress(job, other);
    async function check() {
      if (request !== job.id) return;
      try {
        const data = await get("calculator/progress?id=" + job.id);
        if (data.id === job.id) {
          if (!solve.disabled) showProgress(data, other);
          setTimeout(check, 400);
          return;
        }
        if (!other && data.routes) showResult(data);
        else status.textContent = "Previous search finished. You can calculate this hand now.";
      } catch (e) {
        status.textContent = e.message;
      }
      request = null;
      lock(false);
    }
    setTimeout(check, 400);
  }
  async function calculate() {
    if (request) {
      const pending = request;
      solve.disabled = true;
      status.textContent = "Cancelling…";
      try { await get("calculator/cancel", {id:pending}); }
      catch (e) {
        if (request === pending) {
          status.textContent = e.message;
          solve.disabled = false;
        }
      }
      return;
    }
    const id = request = crypto.randomUUID();
    reset();
    lock(true);
    progress.value = 0;
    status.textContent = "Calculating · 0%";
    let timer;
    async function poll() {
      try {
        const data = await get("calculator/progress?id=" + id);
        if (request === id && !solve.disabled) {
          showProgress(data);
        }
      } catch { /* The calculation request reports failures. */ }
      if (request === id) timer = setTimeout(poll, 400);
    }
    timer = setTimeout(poll, 400);
    try {
      const data = await get("calculator", {deck:Number(deck.value), goal:Number(goal.value),
        hand:selected, id, preset:preset.value, turn:Number(searchTurn.value), phased:phased.checked});
      if (data.id) follow(data, false);
      else showResult(data);
    } catch (e) {
      status.textContent = e.message;
    } finally {
      clearTimeout(timer);
      if (request === id) {
        request = null;
        lock(false);
      }
    }
  }
  async function load() {
    if (loading || current) return;
    loading = true;
    try {
      catalog = await get("calculator");
      any.hidden = !catalog.anyCard;
      const active = await get("calculator/progress");
      if (!catalog.decks.length) throw Error("No decks available.");
      deck.replaceChildren();
      catalog.decks.forEach(({name}, i) => deck.add(new Option(name, i)));
      deck.onchange();
      solve.onclick = calculate;
      for (const node of [deck, preset, searchTurn, size, filter, draw, solve]) node.disabled = false;
      phaseControl(false);
      if (active.id) follow(active, true);
    } catch (e) {
      current = null;
      status.textContent = e.message;
      solve.textContent = "Retry";
      solve.disabled = false;
      solve.onclick = load;
    } finally {
      loading = false;
    }
  }
  function mode() {
    const open = location.hash === "#calculator" && !document.body.classList.contains("playing-duel");
    Live.hidePreview();
    lab.hidden = !open;
    byId("openingMode").setAttribute("aria-pressed", String(open));
    byId("boardMode").setAttribute("aria-pressed", String(!open));
    if (open) {
      document.querySelector(".new-duel[open]")?.close();
      return load();
    }
  }
  byId("openingMode").onclick = () => location.hash = "calculator";
  byId("boardMode").onclick = () => location.hash = "board";
  window.addEventListener("hashchange", mode);
  return mode();
})();
