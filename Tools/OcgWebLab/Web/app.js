(() => {
  const $ = (id) => document.getElementById(id);
  let lang = 'zh-cn';
  let decks = [];
  let currentSessionId = '';
  let currentState = null;
  let sse = null;
  let editDeck = null;
  let testHand = [];
  let selectedGoalIdx = -1;
  let multiPick = new Set();

  function toast(msg, ms = 2600) {
    const el = $('toast');
    el.textContent = msg;
    el.hidden = false;
    clearTimeout(el._t);
    el._t = setTimeout(() => { el.hidden = true; }, ms);
  }

  async function api(url, opts = {}) {
    const sep = url.includes('?') ? '&' : '?';
    const full = `${url}${sep}lang=${encodeURIComponent(lang)}`;
    const res = await fetch(full, {
      headers: opts.body ? { 'Content-Type': 'application/json' } : undefined,
      ...opts,
      body: opts.body ? JSON.stringify(opts.body) : undefined
    });
    const data = await res.json();
    if (!res.ok) throw new Error(data.error || `HTTP ${res.status}`);
    return data;
  }

  // ---- Navigation ----
  document.querySelectorAll('.tab').forEach(btn => {
    btn.onclick = () => {
      document.querySelectorAll('.tab, .tab-panel').forEach(x => x.classList.remove('active'));
      btn.classList.add('active');
      $(`tab-${btn.dataset.tab}`).classList.add('active');
    };
  });
  document.querySelectorAll('.stab').forEach(btn => {
    btn.onclick = () => {
      document.querySelectorAll('.stab, .stab-panel').forEach(x => x.classList.remove('active'));
      btn.classList.add('active');
      $(`stab-${btn.dataset.stab}`).classList.add('active');
    };
  });
  $('langSelect').onchange = async () => {
    lang = $('langSelect').value;
    if (currentSessionId) await loadDuelState();
    if (editDeck) await loadDeckForEdit(editDeck.key);
    await searchPool();
  };

  // ---- Card Tile Rendering (OCG art if present, else clean blank card frame with text) ----
  function cardTypeClass(type, typeLabel) {
    const t = (typeLabel || '').toLowerCase();
    if (t.includes('spell')) return 'type-spell';
    if (t.includes('trap')) return 'type-trap';
    if (t.includes('link')) return 'type-link';
    if (t.includes('xyz')) return 'type-xyz';
    if (t.includes('synchro')) return 'type-synchro';
    if (t.includes('fusion')) return 'type-fusion';
    if (t.includes('ritual')) return 'type-ritual';
    if (t.includes('token')) return 'type-token';
    if (t.includes('normal')) return 'type-normal';
    return 'type-effect';
  }

  function renderCardTile(c, onClick) {
    const div = document.createElement('div');
    if (!c || c.hidden) {
      div.className = 'card-tile facedown';
      div.textContent = 'SET';
      return div;
    }
    const isDef = c.faceUp && !c.attacking && (c.location === 4);
    div.className = `card-tile ${cardTypeClass(c.type, c.typeLabel)}${isDef ? ' defense' : ''}`;

    const img = document.createElement('img');
    img.className = 'art-bg';
    img.src = `/art/${c.code}.jpg`;
    img.onerror = () => img.remove();
    div.appendChild(img);

    if (c.isEra) {
      const era = document.createElement('span');
      era.className = 'era-tag';
      era.textContent = 'ERA';
      div.appendChild(era);
    }
    if (c.overlay && c.overlay.length > 0) {
      const ov = document.createElement('span');
      ov.className = 'ovl-tag';
      ov.textContent = `XYZ:${c.overlay.length}`;
      div.appendChild(ov);
    }

    const name = document.createElement('div');
    name.className = 'cname';
    name.textContent = c.name || `#${c.code}`;
    div.appendChild(name);

    const stats = document.createElement('div');
    stats.className = 'cstats';
    const isMonster = (c.type & 1) !== 0;
    stats.innerHTML = isMonster ? `<span>${c.atk}</span><span>${(c.type & 0x4000000) ? 'L' + c.level : c.def}</span>` : `<span>${(c.typeLabel || '').split(' ')[0]}</span>`;
    div.appendChild(stats);

    div.onmouseenter = () => inspectCard(c.code, c);
    div.onclick = () => { inspectCard(c.code, c); if (onClick) onClick(c); };
    return div;
  }

  async function inspectCard(code, liveCard = null) {
    try {
      const m = await api(`/api/card/${code}`);
      $('inspectorCode').textContent = `#${m.id}`;
      const prev = $('inspectorPreview');
      prev.innerHTML = '';
      prev.appendChild(renderCardTile({
        code: m.id, name: m.name, type: m.type, typeLabel: m.typeLabel,
        atk: liveCard ? liveCard.atk : m.atk, def: liveCard ? liveCard.def : m.def,
        level: m.level, faceUp: true, attacking: true, isEra: m.isEra, overlay: liveCard?.overlay
      }));
      const extra = liveCard ? `\nLive ATK/DEF: ${liveCard.atk} / ${liveCard.def} · Pos: ${liveCard.faceUp ? (liveCard.attacking ? 'ATK' : 'DEF') : 'Face-Down'}${liveCard.overlay?.length ? `\nMaterials: ${liveCard.overlay.map(o => o.name).join(', ')}` : ''}` : '';
      $('cardInspector').textContent =
        `${m.name}\n${m.typeLabel} · ${m.attribute} · ${m.race}${m.level ? ` · Lv/Rk/Lk ${m.level}` : ''}\nATK ${m.atk} / DEF ${m.def}${m.tags?.length ? `\nTags: ${m.tags.join(', ')}` : ''}${extra}\n\n${m.desc || '(No description)'}`;
    } catch { }
  }

  // ---- Sessions & SSE Live Spectating ----
  async function loadDecks() {
    const data = await api('/api/decks');
    decks = data.decks || [];
    const fill = (selId) => {
      const sel = $(selId);
      const prev = sel.value;
      sel.innerHTML = decks.map(d => `<option value="${d.key}">[${d.category}] ${d.name} (${d.mainCount}/${d.extraCount}${d.goalCount ? ` · ${d.goalCount}G` : ''})</option>`).join('');
      if (prev && decks.some(d => d.key === prev)) sel.value = prev;
    };
    fill('setupDeck0'); fill('setupDeck1'); fill('editDeckSelect'); fill('goalDeckSelect');
    if (decks.length > 0 && !editDeck) await loadDeckForEdit(decks[0].key);
  }

  async function refreshSessions(autoAttach = false) {
    const data = await api('/api/duels');
    const sel = $('sessionSelect');
    const list = data.duels || [];
    sel.innerHTML = `<option value="">(None)</option>` + list.map(d =>
      `<option value="${d.id}">${d.id}: ${d.deck0} (${d.mode0}) vs ${d.deck1} (${d.mode1}) T${d.turn}${d.paused ? ' [PAUSED]' : ''}${d.finished ? ' [DONE]' : ''}</option>`
    ).join('');
    if (currentSessionId && list.some(d => d.id === currentSessionId)) {
      sel.value = currentSessionId;
    } else if (autoAttach && list.length > 0) {
      const live = list.find(d => !d.finished) || list[list.length - 1];
      attachSession(live.id);
    }
    return list;
  }

  function attachSession(id) {
    currentSessionId = id;
    $('sessionSelect').value = id;
    if (sse) { sse.close(); sse = null; }
    if (!id) { $('duelToolbar').hidden = true; return; }
    $('duelToolbar').hidden = false;
    loadDuelState();
    sse = new EventSource(`/api/duel/${encodeURIComponent(id)}/events`);
    sse.onmessage = () => loadDuelState();
  }

  async function loadDuelState() {
    if (!currentSessionId) return;
    try {
      currentState = await api(`/api/duel/${encodeURIComponent(currentSessionId)}/state`);
      renderDuel(currentState);
    } catch (e) { toast(e.message); }
  }

  function renderDuel(s) {
    $('duelToolbar').hidden = false;
    const score = s.wins ? ` · G${s.matchNumber || 1} (${s.wins[0]}-${s.wins[1]}${s.wins[2] ? '-' + s.wins[2] : ''})` : '';
    $('duelTurnBadge').textContent = `Turn ${s.turn} · ${s.phaseName} (Seat ${s.turnSeat + 1})${score}`;
    $('duelStatusBadge').textContent = s.finished ? `Finished (Winner: ${s.winner === 2 ? 'Draw' : 'Seat ' + (s.winner + 1)})`
      : s.paused ? 'PAUSED (Instant)' : s.botTurn ? 'AI Acting' : `Waiting: Seat ${s.promptSeat + 1} (${s.players[s.promptSeat]?.mode})`;
    $('pauseBtn').textContent = s.paused ? '▶ Resume' : '⏸ Pause';
    $('pauseBtn').className = s.paused ? 'btn primary' : 'btn warn';
    $('stepDelaySelect').value = String(s.stepDelayMs ?? 200);

    // Map playable prompt options by (seat, location, sequence) for direct board highlights
    const playableMap = new Map();
    if (s.prompt && !s.finished && !s.players[s.prompt.seat]?.isBot && s.prompt.options) {
      s.prompt.options.forEach(opt => {
        if (!opt.location) return;
        const k = `${s.prompt.seat}:${opt.location}:${opt.sequence}`;
        if (!playableMap.has(k)) playableMap.set(k, []);
        playableMap.get(k).push(opt);
      });
    }

    function decoratePlayable(tile, seat, loc, seq) {
      const opts = playableMap.get(`${seat}:${loc}:${seq}`);
      if (!opts || opts.length === 0) return;
      const kind = opts[0].actionKind;
      tile.classList.add(kind === 'Attack' ? 'playable-attack' : (kind === 'Summon' || kind === 'SpSummon') ? 'playable-summon' : 'playable');
      const prevClick = tile.onclick;
      tile.onclick = () => {
        if (prevClick) prevClick();
        if (opts.length === 1) sendAct({ optionIndex: opts[0].index });
        else {
          // Highlight matching options in the prompt bar
          $('promptBox').scrollIntoView({ behavior: 'smooth', block: 'nearest' });
        }
      };
    }

    function makeSlot(cls, label) {
      const d = document.createElement('div');
      d.className = `slot ${cls}`;
      if (label) d.innerHTML = `<span class="slot-lbl">${label}</span>`;
      return d;
    }

    function makePileSlot(seat, pileKey, label, count, topCard) {
      const slot = makeSlot('pile-slot', label);
      if (topCard) slot.appendChild(renderCardTile(topCard, () => openPile(seat, pileKey)));
      else if (pileKey === 'deck' || pileKey === 'extra') {
        if (count > 0) {
          const back = document.createElement('div');
          back.className = 'card-tile facedown';
          back.textContent = label;
          slot.appendChild(back);
        }
      }
      const badge = document.createElement('span');
      badge.className = 'pile-badge';
      badge.textContent = String(count);
      slot.appendChild(badge);
      slot.onclick = () => openPile(seat, pileKey);
      return slot;
    }

    for (let seat = 0; seat < 2; seat++) {
      const p = s.players[seat];
      const isTurn = s.turnSeat === seat && !s.finished;
      $(`seatBar${seat}`).classList.toggle('active-turn', isTurn);
      $(`turnDot${seat}`).hidden = !isTurn;
      $(`seat${seat}Name`).textContent = `Seat ${seat + 1}: ${p.deckName}`;
      $(`seat${seat}Counts`).textContent = `Hand ${p.handCount} · Deck ${p.deckCount} · EX ${p.extraCount}`;
      $(`seat${seat}Lp`).textContent = `LP ${p.lp}`;
      const pct = Math.max(0, Math.min(100, (p.lp / 8000) * 100));
      const fill = $(`seat${seat}LpFill`);
      fill.style.width = `${pct}%`;
      fill.classList.toggle('low', p.lp <= 2000);
      $(`hotswap${seat}`).value = p.mode;

      const handEl = $(`hand${seat}`);
      handEl.innerHTML = '';
      p.hand.forEach((c, idx) => {
        const tile = renderCardTile(c);
        decoratePlayable(tile, seat, 2, idx); // OcgLocation.Hand = 2
        handEl.appendChild(tile);
      });
    }

    const p0 = s.players[0], p1 = s.players[1];

    // Row 1 (Opp Back): Opp Deck | Opp S/T 5..1 (cols 4..0) | Opp Extra
    const rowOppBack = $('rowOppBack');
    rowOppBack.innerHTML = '';
    rowOppBack.appendChild(makePileSlot(1, 'deck', 'DECK', p1.deckCount, null));
    for (let col = 4; col >= 0; col--) {
      const slot = makeSlot('st-slot', `S/T ${col + 1}`);
      if (p1.szone[col]) {
        const tile = renderCardTile(p1.szone[col]);
        tile.classList.add('opp-card');
        decoratePlayable(tile, 1, 8, col);
        slot.appendChild(tile);
      }
      rowOppBack.appendChild(slot);
    }
    rowOppBack.appendChild(makePileSlot(1, 'extra', 'EXTRA', p1.extraCount, p1.extra[p1.extra.length - 1]));

    // Row 2 (Opp Front): Opp GY | Opp M 5..1 (cols 4..0) | Opp Field
    const rowOppFront = $('rowOppFront');
    rowOppFront.innerHTML = '';
    rowOppFront.appendChild(makePileSlot(1, 'grave', 'GY', p1.graveCount, p1.grave[p1.grave.length - 1]));
    for (let col = 4; col >= 0; col--) {
      const slot = makeSlot('monster-slot', `M${col + 1}`);
      if (p1.mzone[col]) {
        const tile = renderCardTile(p1.mzone[col]);
        tile.classList.add('opp-card');
        decoratePlayable(tile, 1, 4, col);
        slot.appendChild(tile);
      }
      rowOppFront.appendChild(slot);
    }
    const oppField = makeSlot('field-slot', 'FIELD');
    if (p1.szone[5]) {
      const tile = renderCardTile(p1.szone[5]);
      tile.classList.add('opp-card');
      decoratePlayable(tile, 1, 8, 5);
      oppField.appendChild(tile);
    }
    rowOppFront.appendChild(oppField);

    // Row 3 (Shared): Opp Banish | (blank) | EMZ Left | Phase/Chain | EMZ Right | (blank) | Player Banish
    const rowShared = $('rowShared');
    rowShared.innerHTML = '';
    rowShared.appendChild(makePileSlot(1, 'removed', 'BANISH', p1.removedCount, p1.removed[p1.removed.length - 1]));
    rowShared.appendChild(makeSlot('blank-slot', ''));
    const emzLeft = makeSlot('emz-slot', 'EMZ');
    if (p0.mzone[5]) { const t = renderCardTile(p0.mzone[5]); decoratePlayable(t, 0, 4, 5); emzLeft.appendChild(t); }
    else if (p1.mzone[6]) { const t = renderCardTile(p1.mzone[6]); t.classList.add('opp-card'); decoratePlayable(t, 1, 4, 6); emzLeft.appendChild(t); }
    rowShared.appendChild(emzLeft);

    const center = makeSlot('center-slot', '');
    center.innerHTML = `<div class="center-phase">T${s.turn} · ${s.phaseName}</div>`
      + (s.chain.length > 0
        ? `<div class="center-chain">Chain ${s.chain.length}: ${s.chain[s.chain.length - 1].name}</div>`
        : `<div class="muted" style="font-size:10px">Reply #${s.replyCount}</div>`);
    rowShared.appendChild(center);

    const emzRight = makeSlot('emz-slot', 'EMZ');
    if (p0.mzone[6]) { const t = renderCardTile(p0.mzone[6]); decoratePlayable(t, 0, 4, 6); emzRight.appendChild(t); }
    else if (p1.mzone[5]) { const t = renderCardTile(p1.mzone[5]); t.classList.add('opp-card'); decoratePlayable(t, 1, 4, 5); emzRight.appendChild(t); }
    rowShared.appendChild(emzRight);
    rowShared.appendChild(makeSlot('blank-slot', ''));
    rowShared.appendChild(makePileSlot(0, 'removed', 'BANISH', p0.removedCount, p0.removed[p0.removed.length - 1]));

    // Row 4 (Player Front): Player Field | Player M 1..5 (cols 0..4) | Player GY
    const rowPlayerFront = $('rowPlayerFront');
    rowPlayerFront.innerHTML = '';
    const pField = makeSlot('field-slot', 'FIELD');
    if (p0.szone[5]) { const t = renderCardTile(p0.szone[5]); decoratePlayable(t, 0, 8, 5); pField.appendChild(t); }
    rowPlayerFront.appendChild(pField);
    for (let col = 0; col < 5; col++) {
      const slot = makeSlot('monster-slot', `M${col + 1}`);
      if (p0.mzone[col]) {
        const tile = renderCardTile(p0.mzone[col]);
        decoratePlayable(tile, 0, 4, col);
        slot.appendChild(tile);
      }
      rowPlayerFront.appendChild(slot);
    }
    rowPlayerFront.appendChild(makePileSlot(0, 'grave', 'GY', p0.graveCount, p0.grave[p0.grave.length - 1]));

    // Row 5 (Player Back): Player Extra | Player S/T 1..5 (cols 0..4) | Player Deck
    const rowPlayerBack = $('rowPlayerBack');
    rowPlayerBack.innerHTML = '';
    rowPlayerBack.appendChild(makePileSlot(0, 'extra', 'EXTRA', p0.extraCount, p0.extra[p0.extra.length - 1]));
    for (let col = 0; col < 5; col++) {
      const slot = makeSlot('st-slot', `S/T ${col + 1}`);
      if (p0.szone[col]) {
        const tile = renderCardTile(p0.szone[col]);
        decoratePlayable(tile, 0, 8, col);
        slot.appendChild(tile);
      }
      rowPlayerBack.appendChild(slot);
    }
    rowPlayerBack.appendChild(makePileSlot(0, 'deck', 'DECK', p0.deckCount, null));

    renderPrompt(s);
    renderLog(s);
  }

  function renderPrompt(s) {
    const title = $('promptTitle'), meta = $('promptMeta'), box = $('promptActions');
    box.innerHTML = '';
    multiPick.clear();
    if (s.finished) {
      title.textContent = `Duel Finished — ${s.winner === 2 ? 'Draw' : 'Seat ' + (s.winner + 1) + ' Wins'}`;
      meta.textContent = s.error || '';
      return;
    }
    if (!s.prompt) {
      title.textContent = 'No active prompt';
      meta.textContent = '';
      return;
    }
    const p = s.prompt;
    const isBot = s.players[p.seat]?.isBot;
    title.textContent = `Seat ${p.seat + 1} (${s.players[p.seat].mode}) · ${p.kind}${p.cardName ? ' — ' + p.cardName : ''}`;
    meta.textContent = p.descriptionText || (isBot ? 'Controlled by AI (use Pause/Step or Hotswap to take over)' : '');

    if (isBot) return;

    // Flat options (Idle, Battle, Chain, YesNo, Option, Position, Single-Card Select, Place, Announce)
    if (p.options && p.options.length > 0) {
      p.options.forEach(opt => {
        const b = document.createElement('button');
        b.className = 'btn' + (opt.actionKind === 'Pass' || opt.actionKind === 'EndPhase' ? ' warn' : '');
        b.textContent = `[${opt.index}] ${opt.label}`;
        b.onmouseenter = () => { if (opt.cardCode) inspectCard(opt.cardCode); };
        b.onclick = () => sendAct({ optionIndex: opt.index });
        box.appendChild(b);
      });
      return;
    }

    // Multi-card pickers (SelectCard, SelectTribute, SelectUnselect, SelectSum, SortCard)
    if (p.cards && p.cards.length > 0) {
      p.cards.forEach(c => {
        const b = document.createElement('button');
        b.className = 'btn';
        b.textContent = `[${c.index}] ${c.name} (${c.locationName})`;
        b.onmouseenter = () => inspectCard(c.code);
        b.onclick = () => {
          if (p.kind === 'SelectUnselect') { sendAct({ indices: [c.index] }); return; }
          if (multiPick.has(c.index)) { multiPick.delete(c.index); b.classList.remove('selected'); }
          else { multiPick.add(c.index); b.classList.add('selected'); }
        };
        box.appendChild(b);
      });
      if (p.kind !== 'SelectUnselect') {
        const confirm = document.createElement('button');
        confirm.className = 'btn primary';
        confirm.textContent = `Confirm (${p.min}..${p.max})`;
        confirm.onclick = () => sendAct({ indices: Array.from(multiPick) });
        box.appendChild(confirm);
      }
      if (p.finishable) {
        const fin = document.createElement('button');
        fin.className = 'btn primary'; fin.textContent = 'Finish';
        fin.onclick = () => sendAct({ finish: true });
        box.appendChild(fin);
      }
      if (p.cancelable) {
        const can = document.createElement('button');
        can.className = 'btn warn'; can.textContent = 'Cancel';
        can.onclick = () => sendAct({ cancel: true });
        box.appendChild(can);
      }
    }
  }

  async function sendAct(payload) {
    try {
      currentState = await api(`/api/duel/${encodeURIComponent(currentSessionId)}/act`, { method: 'POST', body: payload });
      renderDuel(currentState);
    } catch (e) { toast(e.message); }
  }

  function renderLog(s) {
    const el = $('duelLog');
    const items = [];
    (s.notes || []).forEach(n => {
      items.push(`<div class="log-entry agent-note"><strong>[${n.actor.toUpperCase()} S${n.seat + 1}]</strong> ${n.action}${n.comment ? `<br><span class="muted">${n.comment}</span>` : ''}</div>`);
    });
    (s.log || []).slice().reverse().forEach(e => {
      const seat = e.seat >= 0 ? `S${e.seat + 1} ` : '';
      items.push(`<div class="log-entry"><span class="muted">T${e.turn}</span> ${seat}<strong>${e.kindName}</strong> ${e.cardName || ''} ${e.descText || e.text || (e.value ? `(${e.value})` : '')}</div>`);
    });
    el.innerHTML = items.join('');
  }

  function openPile(seat, pileKey) {
    if (!currentState) return;
    const p = currentState.players[seat];
    if (pileKey === 'deck') {
      toast(`Seat ${seat + 1} Main Deck: ${p.deckCount} cards`);
      return;
    }
    const cards = p[pileKey] || [];
    $('pileDialogTitle').textContent = `Seat ${seat + 1} · ${pileKey.toUpperCase()} (${cards.length})`;
    const body = $('pileDialogBody');
    body.innerHTML = '';
    cards.forEach(c => body.appendChild(renderCardTile(c)));
    $('pileDialog').showModal();
  }
  $('pileDialogClose').onclick = () => $('pileDialog').close();

  // ---- Duel Setup, Immediate Pause, Hotswap, Step, Rewind, In-Match Calc ----
  $('startDuelBtn').onclick = async () => {
    try {
      const body = {
        deck0: $('setupDeck0').value,
        deck1: $('setupDeck1').value,
        mode0: $('setupMode0').value,
        mode1: $('setupMode1').value,
        firstSeat: Number($('setupFirst').value),
        paused: $('setupPaused').checked,
        dark: $('setupDark').checked,
        stepDelayMs: Number($('stepDelaySelect').value)
      };
      if ($('setupSeed').value) body.seed = Number($('setupSeed').value);
      const state = await api('/api/duel', { method: 'POST', body });
      currentState = state;
      await refreshSessions();
      attachSession(state.id);
      toast(`Started match ${state.id}`);
    } catch (e) { toast(e.message); }
  };

  $('pauseBtn').onclick = async () => {
    if (!currentState) return;
    currentState = await api(`/api/duel/${encodeURIComponent(currentSessionId)}/pause`, {
      method: 'POST', body: { paused: !currentState.paused, stepDelayMs: Number($('stepDelaySelect').value) }
    });
    renderDuel(currentState);
  };
  $('stepDelaySelect').onchange = async () => {
    if (!currentState) return;
    currentState = await api(`/api/duel/${encodeURIComponent(currentSessionId)}/pause`, {
      method: 'POST', body: { paused: currentState.paused, stepDelayMs: Number($('stepDelaySelect').value) }
    });
  };
  $('stepBtn').onclick = async () => {
    if (!currentSessionId) return;
    currentState = await api(`/api/duel/${encodeURIComponent(currentSessionId)}/step`, { method: 'POST', body: {} });
    renderDuel(currentState);
  };
  $('rewindBtn').onclick = async () => {
    if (!currentState || currentState.replyCount <= 0) return;
    currentState = await api(`/api/duel/${encodeURIComponent(currentSessionId)}/rewind`, {
      method: 'POST', body: { replyCount: currentState.replyCount - 1 }
    });
    renderDuel(currentState);
  };
  $('rematchBtn').onclick = async () => {
    if (!currentSessionId) return;
    currentState = await api(`/api/duel/${encodeURIComponent(currentSessionId)}/rematch`, {
      method: 'POST', body: {}
    });
    renderDuel(currentState);
    toast(`Rematch started (Game #${currentState.matchNumber})`);
  };
  [0, 1].forEach(seat => {
    $(`hotswap${seat}`).onchange = async () => {
      if (!currentSessionId) return;
      currentState = await api(`/api/duel/${encodeURIComponent(currentSessionId)}/seat`, {
        method: 'POST', body: { seat, mode: $(`hotswap${seat}`).value }
      });
      renderDuel(currentState);
      toast(`Seat ${seat + 1} → ${currentState.players[seat].mode}`);
    };
  });

  $('autoplayBtn').onclick = async () => {
    if (!currentSessionId) return;
    toast('Calculating & autoplaying route to endboard...', 4000);
    try {
      currentState = await api(`/api/duel/${encodeURIComponent(currentSessionId)}/autoplay`, {
        method: 'POST', body: { nodeBudget: 1800, timeLimitMs: 3500, useDisruptionProbe: true }
      });
      renderDuel(currentState);
      const ap = currentState.autoplay;
      toast(`Autoplay: ${ap.executed}/${ap.totalSteps} steps (${ap.stopReason})`, 4000);
    } catch (e) { toast(e.message, 4000); }
  };

  $('inMatchCalcBtn').onclick = async () => {
    if (!currentSessionId) return;
    document.querySelector('.stab[data-stab="calc"]').click();
    $('inMatchCalcOut').innerHTML = 'Calculating bot lines from current board...';
    try {
      const res = await api(`/api/duel/${encodeURIComponent(currentSessionId)}/bot-compare`, {
        method: 'POST', body: { nodeBudget: 2000, timeLimitMs: 3500 }
      });
      renderCalcResult($('inMatchCalcOut'), res);
    } catch (e) { $('inMatchCalcOut').textContent = e.message; }
  };

  function renderCalcResult(container, r) {
    if (r.error) { container.textContent = r.error; return; }
    let html = `<div class="muted">Turn ${r.turn} ${r.phaseName} · ${r.nodes} nodes in ${r.milliseconds}ms${r.truncated ? ' (bounded)' : ''}</div>`;
    if (r.rootCandidates?.length) {
      html += `<div class="route-card"><div class="route-head"><span>Bot Ranked Root Options</span></div>`;
      r.rootCandidates.slice(0, 8).forEach(c => {
        html += `<div style="font-size:12px;margin:2px 0">${c.chosenByBot ? '★ ' : ''}#${c.rank} <strong>[${c.optionIndex}] ${c.label}</strong> → <span class="muted">${c.bestLineScore}</span></div>`;
      });
      html += `</div>`;
    }
    (r.routes || []).forEach(rt => {
      const b = rt.breakdown || {};
      const goalBadge = rt.goal ? ` · Goal "${rt.goal.name}": ${rt.goal.matched}/${rt.goal.total}${rt.goal.complete ? ' ✅' : ''}` : '';
      const disBadge = rt.disruption ? ` · 🛡 ${rt.disruption.effective} (${rt.disruption.sources} src)` : '';
      const disEvents = rt.disruption?.events?.length
        ? `<div style="font-size:11px;color:#8de3b8"><strong>Verified Disruptions:</strong> ${rt.disruption.events.map(e => `${e.cardName}${e.negated ? ' [NEG]' : ''}${e.removed ? ' [REM]' : ''}`).join(', ')}</div>`
        : '';
      const monsters = (rt.endBoard?.ownMonsters || []).map(m => `${m.name}(${m.atk})`).join(', ') || 'None';
      const st = (rt.endBoard?.ownBackRow || []).map(m => m.name).join(', ') || 'None';
      html += `<div class="route-card">
        <div class="route-head"><span>Route #${rt.rank} · Score ${rt.score}${disBadge}${goalBadge}</span><span>${rt.steps.length} steps</span></div>
        <div class="score-grid">
          <span>Field:${b.ownField}</span><span>Opp:${b.oppField}</span><span>Hand:${b.ownHand}</span><span>Disrupt:+${b.disruptionBonus ?? 0}</span><span>Goal:+${b.goalBonus}</span><span>Hint:+${b.hintBonus}</span>
        </div>
        ${disEvents}
        <div style="font-size:11px"><strong>Monsters:</strong> ${monsters}<br><strong>S/T:</strong> ${st}</div>
        <details><summary style="cursor:pointer;font-size:11px;margin-top:4px">Ordered Steps</summary>
          <ol class="step-list">${rt.steps.map(s => `<li>${s.label}</li>`).join('')}</ol>
        </details>
      </div>`;
    });
    container.innerHTML = html;
  }

  // ---- Deck Editor & Opening Calculator ----
  async function loadDeckForEdit(key) {
    editDeck = await api(`/api/deck?key=${encodeURIComponent(key)}`);
    $('editDeckSelect').value = editDeck.key;
    $('goalDeckSelect').value = editDeck.key;
    $('editDeckName').value = editDeck.name;
    $('editDeckRuleset').value = editDeck.ruleset || 'MasterRule';
    testHand = [];
    selectedGoalIdx = editDeck.goals.length > 0 ? 0 : -1;
    renderDeckEditor();
    renderGoalsEditor();
  }
  $('editDeckSelect').onchange = () => loadDeckForEdit($('editDeckSelect').value);
  $('goalDeckSelect').onchange = () => loadDeckForEdit($('goalDeckSelect').value);

  async function searchPool() {
    const q = $('poolSearch').value;
    const type = $('poolType').value;
    const era = $('poolEra').value;
    const data = await api(`/api/cards?q=${encodeURIComponent(q)}&type=${type}&era=${era}&limit=80`);
    const el = $('poolResults');
    el.innerHTML = '';
    (data.cards || []).forEach(c => {
      const row = document.createElement('div');
      row.className = 'card-row';
      row.innerHTML = `<span>${c.isEra ? '<span class="badge">ERA</span> ' : ''}${c.name} <span class="muted">#${c.id} · ${c.typeLabel}</span></span>
        <button class="btn small">+ Add</button>`;
      row.onmouseenter = () => inspectCard(c.id);
      row.querySelector('button').onclick = (e) => {
        e.stopPropagation();
        addCardToDeck(c);
      };
      el.appendChild(row);
    });
  }
  $('poolSearch').oninput = searchPool;
  $('poolType').onchange = searchPool;
  $('poolEra').onchange = searchPool;

  function addCardToDeck(c) {
    if (!editDeck) return;
    const list = c.isExtra ? editDeck.extra : editDeck.main;
    const ex = list.find(x => x.id === c.id);
    if (ex) { if (ex.copies < 3) ex.copies++; }
    else list.push({ id: c.id, copies: 1, name: c.name, typeLabel: c.typeLabel, isExtra: c.isExtra, isEra: c.isEra });
    renderDeckEditor();
  }

  function renderDeckEditor() {
    if (!editDeck) return;
    const renderList = (elId, list, clickableForHand) => {
      const el = $(elId);
      el.innerHTML = '';
      list.forEach((c, idx) => {
        const row = document.createElement('div');
        row.className = 'card-row';
        row.innerHTML = `<span>${c.name || '#' + c.id} <span class="muted">×${c.copies}</span></span>
          <span><button class="btn small minus">-</button> <button class="btn small plus">+</button></span>`;
        row.onclick = () => { if (clickableForHand && testHand.length < 7) { testHand.push(c); renderTestHand(); } };
        row.querySelector('.minus').onclick = (e) => { e.stopPropagation(); if (--c.copies <= 0) list.splice(idx, 1); renderDeckEditor(); };
        row.querySelector('.plus').onclick = (e) => { e.stopPropagation(); if (c.copies < 3) c.copies++; renderDeckEditor(); };
        el.appendChild(row);
      });
    };
    renderList('deckMainList', editDeck.main, true);
    renderList('deckExtraList', editDeck.extra, false);
    renderList('deckSideList', editDeck.side, false);
    $('mainCountLbl').textContent = editDeck.main.reduce((a, b) => a + b.copies, 0);
    $('extraCountLbl').textContent = editDeck.extra.reduce((a, b) => a + b.copies, 0);
    $('sideCountLbl').textContent = editDeck.side.reduce((a, b) => a + b.copies, 0);
    renderTestHand();
  }

  function renderTestHand() {
    const el = $('testHandChips');
    el.innerHTML = '';
    testHand.forEach((c, i) => {
      const sp = document.createElement('span');
      sp.className = 'chip';
      sp.textContent = `${c.name || '#' + c.id} ×`;
      sp.onclick = () => { testHand.splice(i, 1); renderTestHand(); };
      el.appendChild(sp);
    });
  }

  $('drawHandBtn').onclick = () => {
    if (!editDeck) return;
    const pool = [];
    editDeck.main.forEach(c => { for (let i = 0; i < c.copies; i++) pool.push(c); });
    for (let i = pool.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [pool[i], pool[j]] = [pool[j], pool[i]]; }
    testHand = pool.slice(0, 5);
    renderTestHand();
  };
  $('clearHandBtn').onclick = () => { testHand = []; renderTestHand(); };

  async function saveDeck(overwritePreset) {
    if (!editDeck) return;
    editDeck.name = $('editDeckName').value || editDeck.name;
    editDeck.ruleset = $('editDeckRuleset').value;
    try {
      const saved = await api('/api/deck/save', { method: 'POST', body: { ...editDeck, overwritePreset } });
      editDeck = saved;
      await loadDecks();
      toast(overwritePreset ? `Saved preset ${saved.key}` : `Saved custom deck ${saved.key}`);
    } catch (e) { toast(e.message); }
  }
  $('saveDeckCustomBtn').onclick = () => saveDeck(false);
  $('saveDeckPresetBtn').onclick = () => saveDeck(true);
  $('saveGoalsCustomBtn').onclick = () => saveDeck(false);
  $('saveGoalsPresetBtn').onclick = () => saveDeck(true);

  $('importYdkBtn').onclick = async () => {
    const ydk = prompt('Paste YDK deck text:');
    if (!ydk) return;
    try {
      editDeck = await api('/api/deck/import-ydk', { method: 'POST', body: { ydk, name: 'ImportedYdk' } });
      $('editDeckName').value = editDeck.name;
      renderDeckEditor();
      toast('Imported YDK (click Save to persist)');
    } catch (e) { toast(e.message); }
  };
  $('exportYdkBtn').onclick = async () => {
    if (!editDeck?.key) return;
    const data = await api(`/api/deck/export-ydk?key=${encodeURIComponent(editDeck.key)}`);
    prompt('YDK export:', data.ydk);
  };

  $('calcOpeningBtn').onclick = async () => {
    if (!editDeck) return;
    $('openingCalcOut').textContent = 'Calculating opening combos on ocgcore...';
    try {
      const res = await api('/api/calculator/opening', {
        method: 'POST',
        body: {
          ...editDeck,
          hand: testHand.map(c => c.id),
          turn: Number($('calcTurnSelect').value),
          nodeBudget: Number($('calcBudgetInput').value) || 1500
        }
      });
      renderCalcResult($('openingCalcOut'), res);
    } catch (e) { $('openingCalcOut').textContent = e.message; }
  };

  $('playTestHandBtn').onclick = async () => {
    if (!editDeck) return;
    try {
      const state = await api('/api/duel', {
        method: 'POST',
        body: {
          deck0: editDeck.key, deck1: editDeck.key,
          mode0: 'human', mode1: 'bot:passive',
          firstSeat: Number($('calcTurnSelect').value) === 2 ? 1 : 0,
          topCards0: testHand.map(c => c.id),
          paused: false
        }
      });
      currentState = state;
      await refreshSessions();
      attachSession(state.id);
      document.querySelector('.tab[data-tab="duel"]').click();
      toast('Launched test hand in live duel!');
    } catch (e) { toast(e.message); }
  };

  // ---- Endboard Editor ----
  function renderGoalsEditor() {
    if (!editDeck) return;
    const allCards = [...editDeck.main, ...editDeck.extra];
    const opts = allCards.map(c => `<option value="${c.id}">${c.name || '#' + c.id} (#${c.id})</option>`).join('');
    $('reqCardSelect').innerHTML = opts;
    $('hintCardSelect').innerHTML = opts;

    const listEl = $('goalsList');
    listEl.innerHTML = '';
    editDeck.goals.forEach((g, idx) => {
      const div = document.createElement('div');
      div.className = 'goal-item' + (idx === selectedGoalIdx ? ' active' : '');
      div.innerHTML = `<span>${g.active ? '✅' : '⬜'} ${g.name || 'Unnamed'}</span><span class="muted">${(g.requirements || []).length} req · ${(g.actionHints || []).length} hints</span>`;
      div.onclick = () => { selectedGoalIdx = idx; renderGoalsEditor(); };
      listEl.appendChild(div);
    });

    const g = editDeck.goals[selectedGoalIdx];
    $('goalEditorPane').style.opacity = g ? '1' : '0.4';
    if (!g) { $('reqList').innerHTML = ''; $('hintList').innerHTML = ''; return; }

    $('goalNameInput').value = g.name || '';
    $('goalActiveChk').checked = g.active !== false;
    $('goalMirrorChk').checked = g.mirror !== false;
    $('goalMaxSummons').value = g.maxSummons ?? '';

    const reqEl = $('reqList');
    reqEl.innerHTML = '';
    (g.requirements || []).forEach((r, i) => {
      const name = allCards.find(c => c.id === r.cardId)?.name || `#${r.cardId}`;
      const row = document.createElement('div');
      row.className = 'row-item';
      row.innerHTML = `<span><strong>${name}</strong> ×${r.count} @ ${r.zone}${r.column >= 0 ? ` col ${r.column}` : ''} (${r.position})${r.hostId ? ` host:#${r.hostId}` : ''}${r.opponent ? ' [OPP]' : ''}</span>
        <button class="btn small danger">×</button>`;
      row.querySelector('button').onclick = () => { g.requirements.splice(i, 1); renderGoalsEditor(); };
      reqEl.appendChild(row);
    });

    const hintEl = $('hintList');
    hintEl.innerHTML = '';
    (g.actionHints || []).forEach((h, i) => {
      const name = allCards.find(c => c.id === h.cardId)?.name || `#${h.cardId}`;
      const row = document.createElement('div');
      row.className = 'row-item';
      row.innerHTML = `<span>${h.avoid ? '<span class="badge" style="background:#d94c4c">AVOID</span> ' : ''}<strong>${name}</strong> · ${h.actionKind || h.effectId}${h.targetId ? ` → #${h.targetId}` : ''}${h.desc ? ` (desc:${h.desc})` : ''}</span>
        <button class="btn small danger">×</button>`;
      row.querySelector('button').onclick = () => { g.actionHints.splice(i, 1); renderGoalsEditor(); };
      hintEl.appendChild(row);
    });
  }

  $('newGoalBtn').onclick = () => {
    if (!editDeck) return;
    editDeck.goals.push({ name: `Endboard ${editDeck.goals.length + 1}`, active: true, mirror: true, requirements: [], actionHints: [] });
    selectedGoalIdx = editDeck.goals.length - 1;
    renderGoalsEditor();
  };
  $('deleteGoalBtn').onclick = () => {
    if (!editDeck || selectedGoalIdx < 0) return;
    editDeck.goals.splice(selectedGoalIdx, 1);
    selectedGoalIdx = Math.min(selectedGoalIdx, editDeck.goals.length - 1);
    renderGoalsEditor();
  };
  $('goalNameInput').oninput = () => { if (editDeck?.goals[selectedGoalIdx]) { editDeck.goals[selectedGoalIdx].name = $('goalNameInput').value; renderGoalsEditor(); } };
  $('goalActiveChk').onchange = () => { if (editDeck?.goals[selectedGoalIdx]) { editDeck.goals[selectedGoalIdx].active = $('goalActiveChk').checked; renderGoalsEditor(); } };
  $('goalMirrorChk').onchange = () => { if (editDeck?.goals[selectedGoalIdx]) { editDeck.goals[selectedGoalIdx].mirror = $('goalMirrorChk').checked; } };
  $('goalMaxSummons').oninput = () => {
    if (editDeck?.goals[selectedGoalIdx]) {
      const v = $('goalMaxSummons').value;
      if (v === '') delete editDeck.goals[selectedGoalIdx].maxSummons;
      else editDeck.goals[selectedGoalIdx].maxSummons = Number(v);
    }
  };
  $('addReqBtn').onclick = () => {
    const g = editDeck?.goals[selectedGoalIdx];
    if (!g) return;
    g.requirements = g.requirements || [];
    g.requirements.push({
      cardId: Number($('reqCardSelect').value),
      zone: $('reqZoneSelect').value,
      column: Number($('reqColInput').value),
      position: $('reqPosSelect').value,
      count: Number($('reqCountInput').value) || 1,
      hostId: Number($('reqHostInput').value) || 0,
      opponent: $('reqOppChk').checked
    });
    renderGoalsEditor();
  };
  $('addHintBtn').onclick = () => {
    const g = editDeck?.goals[selectedGoalIdx];
    if (!g) return;
    g.actionHints = g.actionHints || [];
    const kind = $('hintKindSelect').value;
    g.actionHints.push({
      cardId: Number($('hintCardSelect').value),
      effectId: kind.toLowerCase(),
      actionKind: kind,
      targetId: Number($('hintTargetInput').value) || 0,
      desc: Number($('hintDescInput').value) || 0,
      avoid: $('hintAvoidChk').checked
    });
    renderGoalsEditor();
  };

  $('sessionSelect').onchange = () => attachSession($('sessionSelect').value);
  $('refreshSessionsBtn').onclick = () => refreshSessions(false);
  $('spectateLatestBtn').onclick = async () => {
    const list = await refreshSessions(false);
    if (list.length === 0) { toast('No active duels on server.'); return; }
    const live = list.find(d => !d.finished) || list[list.length - 1];
    attachSession(live.id);
    document.querySelector('.tab[data-tab="duel"]').click();
    toast(`Spectating ${live.id}`);
  };

  // Boot + auto-discover new agent duels every 2s
  (async () => {
    await loadDecks();
    await refreshSessions(true);
    await searchPool();
    setInterval(() => refreshSessions(!currentSessionId), 2000);
  })();
})();
