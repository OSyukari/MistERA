"use strict";

globalThis.DuelLog = (() => {
  function decision(bot, command, previous) {
    // Keep disclosure separate from the seek button. The reason can contain
    // private cards, so only the strategy appears before the reader opts in.
    const item = element("details", null, "bot-decision");
    item.dataset.signature = command?.signature ?? "";
    const summary = element("summary", "Bot · " + bot.strategy);
    summary.append(element("small", "Private details"));
    item.append(summary);
    item.ontoggle = () => {
      if (!item.open) return item.replaceChildren(summary);
      if (item.childElementCount > 1) return;
      item.append(element("p", bot.reason), element("small", "Rule · " + bot.rule));
      const trace = command?.trace;
      if (trace) {
        item.append(element("p", trace.options + (trace.options === 1 ? " legal action" : " legal actions") +
          " · " + trace.elapsedMs.toFixed(2) + " ms"));
        if (trace.reset) item.append(element("p", "Plan reset · " + trace.reset));
      }
      if (bot.replan) item.append(element("p", "Replan · " + bot.replan));
      if (bot.evaluation != null) {
        if (Array.isArray(bot.evaluation.lines)) {
          for (const line of bot.evaluation.lines) {
            const title = element("strong", "#" + line.rank + " · " + line.title);
            item.append(title, element("p", line.comparison));
          }
        }
        item.append(element("small", "Evaluation data"),
          element("pre", JSON.stringify(bot.evaluation, null, 2)));
      }
    };
    if (command?.signature && previous?.open && previous.dataset.signature === command.signature) {
      item.open = true;
      item.ontoggle();
    }
    return item;
  }

  function archive(info) {
    const label = element("small", "Match " + (info.id || "unavailable"), "log-archive");
    if (info.error) {
      label.setAttribute("role", "alert");
      label.append(element("strong", "Archive error · " + info.error));
    }
    return label;
  }

  function render(game, seek) {
    const log = element("section", null, "live-log");
    log.setAttribute("aria-label", "Duel history, newest first. Select an event to rewind or advance.");
    log.tabIndex = 0;
    const last = game.log.length - 1;
    log.dataset.cursor = String(last - game.index);

    // Keep the reader's place when another action arrives while reading older events.
    const previous = panel.querySelector(".live-log");
    // The API changes the command token on every request. Archive identity
    // remains stable through steps, controller changes and timeline seeks.
    log.dataset.session = game.archive?.id ?? "";
    const same = previous?.dataset.session === log.dataset.session;
    if (same && previous?.scrollTop > 0 && previous.dataset.cursor === "0" && game.index === last &&
        previous.childElementCount === last && previous.dataset.latest === game.log[last - 1]?.label)
      log.dataset.distance = String(previous.scrollHeight - previous.scrollTop);
    log.dataset.latest = game.log[last]?.label ?? "";

    // Reverse the display only. Saved commands, seeks and redo use original indices.
    for (let index = last; index >= 0; index--) {
      const entry = game.log[index];
      const row = element("button", null, "live-event");
      row.type = "button";
      row.onclick = () => seek(index);
      row.setAttribute("aria-current", String(index === game.index));
      row.dataset.future = String(index > game.index);
      row.append(element("b", String(index).padStart(2, "0")), element("span", entry.label));
      for (const detail of entry.details ?? []) row.append(element("small", detail));
      if (entry.bot) {
        const wrapper = element("article", null, "bot-event");
        const old = same ? previous?.children[previous.childElementCount - 1 - index] : null;
        wrapper.append(row, decision(entry.bot, game.save?.commands[index - 1], old?.children[1]));
        log.append(wrapper);
      } else log.append(row);
    }
    return log;
  }

  function align(log) {
    const current = log.children[Number(log.dataset.cursor)];
    if (log.dataset.distance !== undefined) log.scrollTop = log.scrollHeight - Number(log.dataset.distance);
    else log.scrollTop = current?.offsetTop ?? 0;
  }

  return {render, align, archive};
})();
