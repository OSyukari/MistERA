using System.Collections.Generic;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.UI;
using Card = CardsDB.CardInfo;

public abstract partial class scr_Menu_DuelCanvas
{
    // One pool per live canvas. A row's validator lives as long as the button,
    // but its command is detached as soon as the popup closes.
    private sealed class BoardRows
    {
        internal readonly List<scr_SelectableText> buttons = new List<scr_SelectableText>();
        internal readonly List<scr_HoverableText> labels = new List<scr_HoverableText>();
        internal int buttonCount, labelCount;
    }

    private readonly Dictionary<Transform, BoardRows> directRows = new Dictionary<Transform, BoardRows>();
    private readonly Dictionary<Transform, List<scr_SelectableText>> directFixedGroups =
        new Dictionary<Transform, List<scr_SelectableText>>();
    private readonly Dictionary<Transform, List<GameObject>> directFixedLabels =
        new Dictionary<Transform, List<GameObject>>();
    private readonly Dictionary<Transform, TileStrip> directStrips = new Dictionary<Transform, TileStrip>();
    // Which canvas this is. Set once by the subclass.
    protected bool liveBoard, liveBuilder;

    protected void ClearRows(Transform parent)
    {
        if (parent == null) return;
        if (directFixedLabels.TryGetValue(parent, out var labels))
            foreach (var label in labels)
                if (label != null) label.SetActive(false);
        if (directFixedGroups.TryGetValue(parent, out var controls))
            foreach (var control in controls)
            {
                if (control == null) continue;
                ((DuelButton)control.Validator)?.Bind(null, null);
                control.gameObject.SetActive(false);
            }
        if (!directRows.TryGetValue(parent, out var rows)) return;
        for (int i = 0; i < rows.buttonCount; i++)
        {
            var button = rows.buttons[i];
            ((DuelButton)button.Validator).Bind(null, null);
            var ptr = button.GetComponent<CardPointer>();
            if (ptr != null) ptr.hover = ptr.exit = null;
            var relay = button.GetComponent<RightClickRelay>();
            if (relay != null) relay.localAction = null;
            button.gameObject.SetActive(false);
        }
        for (int i = 0; i < rows.labelCount; i++)
            rows.labels[i].gameObject.SetActive(false);
        rows.buttonCount = rows.labelCount = 0;
    }

    protected scr_SelectableText AddRow(Transform parent, string title, System.Action action = null, string tip = null,
        bool? toggled = null, Transform insertBefore = null)
    {
        if (!directRows.TryGetValue(parent, out var rows)) directRows.Add(parent, rows = new BoardRows());
        if (action == null)
        {
            if (rows.labelCount == rows.labels.Count)
                rows.labels.Add(Instantiate(cardTextPrefab, parent, false).GetComponent<scr_HoverableText>());
            var text = rows.labels[rows.labelCount++];
            text.gameObject.SetActive(true);
            PlaceDirectRow(text.transform, insertBefore);
            text.SetText(title);
            text.SetExternalTooltip(tip);
            return null;
        }
        // Command menu rows use the menu's own button prefab.
        if (liveBoard)
        {
            var menu = BoardCanvas.commandMenu;
            if (menu != null && parent == menu.commandsContent && menu.commandButtonPrefab != null)
                return AddButtonRow(parent, menu.commandButtonPrefab, title, action, tip);
        }
        if (rows.buttonCount == rows.buttons.Count)
        {
            var prefab = liveBoard ? BoardCanvas.cardButtonPrefab : deckButtonPrefab;
            var button = Instantiate(prefab, parent, false).GetComponent<scr_SelectableText>();
            RegisterDynamicButton(button, new DuelButton(this, action, tip ?? title), pageButtons);
            button.Hover.UseButtonBounds = true;
            rows.buttons.Add(button);
        }
        var current = rows.buttons[rows.buttonCount++];
        current.gameObject.SetActive(true);
        PlaceDirectRow(current.transform, insertBefore);
        ((DuelButton)current.Validator).Bind(action, tip ?? title);
        if (current.isButtonToggle || toggled.HasValue)
        {
            current.isButtonToggle = true;
            current.Toggle(true, toggled ?? false);
        }
        current.Validate();
        current.SetText(title);
        return current;
    }

    // A pooled runtime button spawned from the given prefab. One container always uses one prefab.
    protected scr_SelectableText AddButtonRow(Transform parent, scr_SelectableText prefab, string title, System.Action action,
        string tip = null)
    {
        if (!directRows.TryGetValue(parent, out var rows)) directRows.Add(parent, rows = new BoardRows());
        if (rows.buttonCount == rows.buttons.Count)
        {
            var button = Instantiate(prefab, parent, false);
            RegisterDynamicButton(button, new DuelButton(this, action, tip ?? title), pageButtons);
            button.Hover.UseButtonBounds = true;
            rows.buttons.Add(button);
        }
        var current = rows.buttons[rows.buttonCount++];
        current.gameObject.SetActive(true);
        PlaceDirectRow(current.transform, null);
        ((DuelButton)current.Validator).Bind(action, tip ?? title);
        current.Validate();
        current.SetText(title);
        return current;
    }

    protected static void PlaceDirectRow(Transform row, Transform insertBefore)
    {
        row.SetAsLastSibling();
        if (insertBefore != null && insertBefore.parent == row.parent)
            row.SetSiblingIndex(insertBefore.GetSiblingIndex());
    }

    // A conflict shows the button red and inert, for an action blocked by something to resolve first.
    protected scr_SelectableText BindButton(Transform group, scr_SelectableText button, string label, System.Action click,
        string tooltip = null, bool? toggled = null, bool conflict = false)
    {
        if (button.Validator == null) RegisterPersistentButton(button);
        if (group != null)
        {
            if (!directFixedGroups.TryGetValue(group, out var list))
                directFixedGroups.Add(group, list = new List<scr_SelectableText>());
            if (!list.Contains(button)) list.Add(button);
        }
        button.gameObject.SetActive(true);
        if (toggled.HasValue)
        {
            button.isButtonToggle = true;
            button.Toggle(true, toggled.Value);
        }
        ((FixedDuelButton)button.Validator).Show(label, click, tooltip, conflict);
        return button;
    }

    // A null text keeps the title authored in the prefab.
    protected void BindLabel(Transform group, scr_HoverableText label, string text, string tip = null)
    {
        if (group != null)
        {
            if (!directFixedLabels.TryGetValue(group, out var labels))
                directFixedLabels.Add(group, labels = new List<GameObject>());
            if (!labels.Contains(label.gameObject)) labels.Add(label.gameObject);
        }
        label.gameObject.SetActive(true);
        if (text != null) label.SetText(text);
        label.SetExternalTooltip(tip);
    }

    protected void TrimStrip(Transform parent)
    {
        if (parent != null && directStrips.TryGetValue(parent, out var strip)) strip.Trim();
    }

    protected void ClearStrip(Transform parent)
    {
        if (parent != null && directStrips.TryGetValue(parent, out var strip))
        {
            strip.used = 0;
            strip.Trim();
        }
    }

    // Batch-clones missing card tiles and DuelCardView prefabs off the main thread via InstantiateAsync,
    // then attaches them inactive into each strip's pool so subsequent Tile() calls only bind (~0.7ms/card).
    private System.Collections.IEnumerator PrewarmDirectTilesAsync(
        Transform mainParent, int mainNeeded,
        Transform extraParent, int extraNeeded,
        Transform sideParent, int sideNeeded,
        System.Func<bool> alive)
    {
        int Missing(Transform parent, int needed)
        {
            if (parent == null || needed <= 0) return 0;
            if (!directStrips.TryGetValue(parent, out var strip)) directStrips[parent] = strip = new TileStrip();
            return Mathf.Max(0, needed - strip.tiles.Count);
        }

        int mMissing = Missing(mainParent, mainNeeded);
        int eMissing = Missing(extraParent, extraNeeded);
        int sMissing = Missing(sideParent, sideNeeded);
        int total = mMissing + eMissing + sMissing;
        if (total <= 0) yield break;

        DuelCardView.EnsurePalette(duelCardViewPrefab);
        var staging = new GameObject("Duel tile staging", typeof(RectTransform));
        staging.SetActive(false);
        activeTileStagings.Add(staging);
        AsyncInstantiateOperation<GameObject> tileOp = null;
        AsyncInstantiateOperation<prefab_DuelCardView> viewOp = null;
        try
        {
            tileOp = InstantiateAsync(cardTilePrefab, total, staging.transform);
            viewOp = InstantiateAsync(duelCardViewPrefab, total, staging.transform);
            while (!tileOp.isDone || !viewOp.isDone)
            {
                if (!alive()) yield break;
                yield return null;
            }
            if (!alive()) yield break;

            var tiles = tileOp.Result;
            var views = viewOp.Result;
            int cursor = 0;
            double deadline = Time.realtimeSinceStartupAsDouble + TileFillFrameBudget;

            Transform[] parents = { mainParent, extraParent, sideParent };
            int[] counts = { mMissing, eMissing, sMissing };
            for (int p = 0; p < 3; p++)
            {
                int count = counts[p];
                if (count <= 0) continue;
                var parent = parents[p];
                var strip = directStrips[parent];
                for (int i = 0; i < count; i++)
                {
                    if (!alive()) yield break;
                    var root = tiles[cursor];
                    var viewRoot = views[cursor++];
                    root.SetActive(false);
                    root.transform.SetParent(parent, false);
                    var area = root.transform.Find("Art");
                    if (area != null) area.GetComponent<Image>().enabled = false;
                    var tile = new BoardTile
                    {
                        root = root,
                        input = root.AddComponent<CardPointer>(),
                        view = DuelCardView.Attach(viewRoot, area ?? root.transform)
                    };
                    tile.view.Fit();
                    boardTiles.Add(root, tile);
                    strip.tiles.Add(tile);
                    if (cursor < total && Time.realtimeSinceStartupAsDouble >= deadline)
                    {
                        yield return null;
                        deadline = Time.realtimeSinceStartupAsDouble + TileFillFrameBudget;
                    }
                }
            }
        }
        finally
        {
            if (tileOp != null && !tileOp.isDone) tileOp.Cancel();
            if (viewOp != null && !viewOp.isDone) viewOp.Cancel();
            activeTileStagings.Remove(staging);
            if (staging != null) Destroy(staging);
        }
    }

    // A pair of decks plus picker previews can leave hundreds of card views
    // queued for Unity's end-of-frame destruction if closed in one operation.
    private System.Collections.IEnumerator ReleaseSetupTiles()
    {
        CancelTileFills();
        artwork.CancelPending();
        m_Canvas.enabled = false;
        int batch = 0;
        foreach (var strip in directStrips.Values)
            foreach (var tile in strip.tiles)
            {
                if (tile.root == null) continue;
                boardTiles.Remove(tile.root);
                Destroy(tile.root);
                if (++batch < 12) continue;
                batch = 0;
                yield return null;
            }
        directStrips.Clear();
    }

    // DrawOcgBoard always fills five rows of seven zones. Allocate those dynamic
    // tiles into their normal pools while the board is still hidden.
    private System.Collections.IEnumerator PrepareBoardTiles()
    {
        var board = BoardCanvas;
        fallbackBack = celestialBackTexture;
        const double budget = 0.008;
        double deadline = Time.realtimeSinceStartupAsDouble + budget;
        foreach (Transform row in new Transform[] { board.frontZones, board.backZones, board.oppFront, board.oppBack, board.sharedZones })
        {
            for (int i = 0; i < 7; ++i)
            {
                TakeDirectTile(row, true);
                if (Time.realtimeSinceStartupAsDouble < deadline) continue;
                yield return null;
                deadline = Time.realtimeSinceStartupAsDouble + budget;
            }
            TrimStrip(row);
        }
        // A resumed match draws both hands immediately. The opening animation
        // creates its own views as each card arrives.
        var host = ocgHost;
        if (host == null || (host.OpeningPending && board.animationSettings.Speed > 0)) yield break;
        scr_System_LoadingScreen.DuelStage("board hands");
        for (int seat = 0; seat < 2; ++seat)
        {
            var row = seat == 0 ? board.hand : board.oppHand;
            int count = host.Board.Players[host.SeatToCore(seat)].Hand.Count;
            for (int i = 0; i < count; ++i)
            {
                var tile = TakeDirectTile(row, true);
                tile.view = DuelCardView.CreateFrom(duelCardViewPrefab, tile.parts["Art"].transform);
                tile.view.Fit();
                if (Time.realtimeSinceStartupAsDouble < deadline) continue;
                yield return null;
                deadline = Time.realtimeSinceStartupAsDouble + budget;
            }
            TrimStrip(row);
        }
    }

    private BoardTile TakeDirectTile(Transform parent, bool boardStyle)
    {
        if (!directStrips.TryGetValue(parent, out var strip)) directStrips[parent] = strip = new TileStrip();
        if (strip.used == strip.tiles.Count)
        {
            var root = Instantiate(boardStyle ? duelBoardTilePrefab : cardTilePrefab, parent, false);
            var tile = new BoardTile { root = root, input = root.AddComponent<CardPointer>() };
            if (boardStyle)
            {
                tile.highlight = root.GetComponent<DuelSourceHighlight>();
                foreach (Transform child in root.transform) tile.parts.Add(child.name, child.gameObject);
                var stat = tile.parts["ActiveStat"].transform;
                tile.attackLabel = stat.Find("Attack").GetComponent<scr_HoverableText>();
                tile.defenseLabel = stat.Find("Defense").GetComponent<scr_HoverableText>();
                tile.parts["Art"].GetComponent<Image>().enabled = false;
                foreach (var raw in tile.parts["Stack"].GetComponentsInChildren<RawImage>(true))
                    raw.texture = artwork.Back() != null ? artwork.Back().texture : fallbackBack;
            }
            boardTiles.Add(root, tile);
            strip.tiles.Add(tile);
        }
        var current = strip.tiles[strip.used++];
        if (!current.root.activeSelf) current.root.SetActive(true);
        current.Fade(false);
        return current;
    }

    private sealed class BoardTile
    {
        internal GameObject root;
        internal CardPointer input;
        internal DuelSourceHighlight highlight;
        internal DuelCardView view;
        internal DuelCardView[] extraFaces;
        internal Card card;
        internal Character_Trainable actor;
        internal PortraitManager face;
        internal string caption, iconLabel;
        internal (uint type, uint attribute, uint markers) liveFace;
        // The art choice the tile shows, and where a deck copy reads it. Null uses the card's default choice.
        internal string art;
        internal System.Func<string> readArt;
        internal bool hidden, portrait, artPending;
        // Fixed art (a catalog card outside the deck): never a portrait, unaffected by art choices.
        internal bool fixedArt;
        internal readonly Dictionary<string, GameObject> parts = new Dictionary<string, GameObject>();
        internal int number;
        internal scr_HoverableText attackLabel, defenseLabel;
        private int? activeStat;
        private bool showingDefense, statAtTop;
        private string zoneFrame;
        private bool opponentZone;

        internal void OrientCard(CardZone zone, int seat, bool defending)
        {
            // Deck backs live in Stack. Captions, badges and stat banners are siblings.
            bool stack = zone == CardZone.Deck || zone == CardZone.ExtraDeck;
            var area = parts[stack ? "Stack" : "Art"].transform;
            var rotation = BoardArtRotation(zone, seat, defending);
            if (area.localRotation != rotation) area.localRotation = rotation;
            if (!stack) view?.AlignBoardCounters(rotation);
        }

        internal void SetZoneOwner(string frame, bool opponent)
        {
            if (zoneFrame == frame && opponentZone == opponent) return;
            zoneFrame = frame;
            opponentZone = opponent;
            // Use the seat hue from the prefab, retaining the dimmer idle border.
            var palette = parts[opponent ? "OpponentPlayable" : "Playable"].transform;
            var tint = palette.Find("North").GetComponent<Image>().color;
            var edges = parts[frame].transform;
            for (int i = 0; i < edges.childCount; i++)
            {
                var edge = edges.GetChild(i).GetComponent<Image>();
                tint.a = edge.color.a;
                edge.color = tint;
            }
        }

        internal void ShowStat(int? value, bool defending, bool opponent)
        {
            if (value.HasValue && statAtTop != opponent)
            {
                // Mirror only the banner's layout. The labels stay upright on both sides.
                RectTransformUtility.FlipLayoutOnAxis((RectTransform)parts["ActiveStat"].transform, 1, false, false);
                statAtTop = opponent;
            }
            if (activeStat == value && (!value.HasValue || showingDefense == defending)) return;
            activeStat = value;
            showingDefense = defending;
            Visible("ActiveStat", value.HasValue);
            if (!value.HasValue) return;
            attackLabel.gameObject.SetActive(!defending);
            defenseLabel.gameObject.SetActive(defending);
            if (defending) defenseLabel.SetText(DuelFaceLabels.Defense(value.Value));
            else attackLabel.SetText(DuelFaceLabels.Attack(value.Value));
        }
        internal void Visible(string name, bool show)
        {
            var part = parts[name];
            if (part.activeSelf != show) part.SetActive(show);
        }

        private CanvasGroup fade;
        // Translucent while the selection is full and this card is not in it. The group is added on first use.
        internal void Fade(bool faded)
        {
            if (fade == null)
            {
                if (!faded) return;
                fade = root.AddComponent<CanvasGroup>();
            }
            float alpha = faded ? 0.45f : 1f;
            if (fade.alpha != alpha) fade.alpha = alpha;
        }
    }

    private sealed class TileStrip
    {
        internal readonly List<BoardTile> tiles = new List<BoardTile>();
        internal int used;
        internal void Trim()
        {
            for (int i = used; i < tiles.Count; i++)
            {
                var tile = tiles[i];
                if (!tile.root.activeSelf) continue;
                tile.root.SetActive(false);
                tile.input.click = tile.input.right = tile.input.hover = tile.input.exit = tile.input.inspect = null;
                tile.input.drop = null;
            }
            used = 0;
        }
    }

    private readonly Dictionary<GameObject,BoardTile> boardTiles = new Dictionary<GameObject,BoardTile>();
    // One pool per card list (decision panel, folder picker).
    private sealed class SectionPool
    {
        internal readonly List<DuelChoiceSection> sections = new List<DuelChoiceSection>();
        internal int used;
    }
    private readonly Dictionary<Transform, SectionPool> choiceSections = new Dictionary<Transform, SectionPool>();
    private Texture2D fallbackBack;

    private BoardTile TakeTile(Transform parent, TileStrip strip)
    {
        if (strip.used == strip.tiles.Count)
        {
            var root = Instantiate(duelBoardTilePrefab, parent, false);
            var tile = new BoardTile { root = root, input = root.AddComponent<CardPointer>() };
            foreach (Transform child in root.transform) tile.parts.Add(child.name, child.gameObject);
            var stat = tile.parts["ActiveStat"].transform;
            tile.attackLabel = stat.Find("Attack").GetComponent<scr_HoverableText>();
            tile.defenseLabel = stat.Find("Defense").GetComponent<scr_HoverableText>();
            tile.parts["Art"].GetComponent<Image>().enabled = false;
            foreach (var raw in tile.parts["Stack"].GetComponentsInChildren<RawImage>(true))
                raw.texture = artwork.Back() != null ? artwork.Back().texture : fallbackBack;
            boardTiles.Add(root, tile);
            strip.tiles.Add(tile);
        }
        var current = strip.tiles[strip.used++];
        if (!current.root.activeSelf) current.root.SetActive(true);
        current.Fade(false);
        return current;
    }

    private void TrimBuilderStrips()
    {
        if (builderPage == BuilderPage.Hand)
        {
            TrimStrip(BuilderCanvas.testHandSection.sampleCards);
            return;
        }
        if (builderPage != BuilderPage.Deck) return;
        var ed = BuilderCanvas.editorSection;
        TrimStrip(ed.mainCards);
        TrimStrip(ed.extraCards);
        TrimStrip(ed.sideCards);
    }

    private Transform BeginSection(Transform content, string label, string tooltip = null)
    {
        if (!choiceSections.TryGetValue(content, out var pool)) choiceSections.Add(content, pool = new SectionPool());
        if (pool.used == pool.sections.Count)
            pool.sections.Add(Instantiate(BoardCanvas.choiceSectionPrefab, content, false));
        var group = pool.sections[pool.used++];
        group.cardsLayoutGroup.constraintCount = content == BoardCanvas.decision.choicesContent ? 1 : 3;
        if (!group.gameObject.activeSelf) group.gameObject.SetActive(true);
        ClearRows(group.location);
        AddRow(group.location, label, null, tooltip);
        return group.cards;
    }

    private void EndSections()
    {
        foreach (var pool in choiceSections.Values)
        {
            for (int i = 0; i < pool.sections.Count; i++)
            {
                if (i >= pool.used) pool.sections[i].gameObject.SetActive(false);
                TrimStrip(pool.sections[i].cards);
            }
            pool.used = 0;
        }
    }

    private void ClearBoardPool()
    {
        // The duel setup page shares these pools with the builder and board.
        if (liveBoard) ClearCalculator();
        directRows.Clear();
        directFixedGroups.Clear();
        directFixedLabels.Clear();
        directStrips.Clear();
        eventRows.Clear();
        movementRows.Clear();
        movementCount = 0;
        transitions.Clear();
        eventCount = transitionCount = 0;
        ReleaseOcgHistory();
        boardTiles.Clear();
        choiceSections.Clear();
        boardSnapshot = null;
        if (liveBoard) ClearBoardFocus();
    }
}
