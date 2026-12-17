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
                rows.labels.Add(Instantiate(CardPrefab("CardText"), parent, false).GetComponent<scr_HoverableText>());
            var text = rows.labels[rows.labelCount++];
            text.gameObject.SetActive(true);
            PlaceDirectRow(text.transform, insertBefore);
            text.SetText(title);
            text.SetExternalTooltip(tip);
            return null;
        }
        if (rows.buttonCount == rows.buttons.Count)
        {
            var prefab = CardPrefab(liveBoard ? "CardButton" : "DeckButton");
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

    protected static void PlaceDirectRow(Transform row, Transform insertBefore)
    {
        row.SetAsLastSibling();
        if (insertBefore != null && insertBefore.parent == row.parent)
            row.SetSiblingIndex(insertBefore.GetSiblingIndex());
    }

    protected scr_SelectableText BindButton(Transform group, scr_SelectableText button, string label, System.Action click,
        string tooltip = null, bool? toggled = null)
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
        ((FixedDuelButton)button.Validator).Show(label, click, tooltip);
        return button;
    }

    protected void BindLabel(Transform group, scr_HoverableText label, string text, string tip = null)
    {
        if (group != null)
        {
            if (!directFixedLabels.TryGetValue(group, out var labels))
                directFixedLabels.Add(group, labels = new List<GameObject>());
            if (!labels.Contains(label.gameObject)) labels.Add(label.gameObject);
        }
        label.gameObject.SetActive(true);
        label.SetText(text);
        label.SetExternalTooltip(tip);
    }

    protected void TrimStrip(Transform parent)
    {
        if (parent != null && directStrips.TryGetValue(parent, out var strip)) strip.Trim();
    }

    private BoardTile TakeDirectTile(Transform parent, bool boardStyle)
    {
        if (!directStrips.TryGetValue(parent, out var strip)) directStrips[parent] = strip = new TileStrip();
        if (strip.used == strip.tiles.Count)
        {
            var root = Instantiate(CardPrefab(boardStyle ? "DuelBoardTile" : "CardTile"), parent, false);
            var tile = new BoardTile { root = root, input = root.AddComponent<CardPointer>() };
            if (boardStyle)
            {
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
        return current;
    }
    private int historyCount = -1, historyPage;
    private bool historyDebug;

    private sealed class BoardTile
    {
        internal GameObject root;
        internal CardPointer input;
        internal DuelCardView view;
        internal Card card;
        internal Character_Trainable actor;
        internal string caption, iconLabel;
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
    private readonly List<(GameObject root, Transform cards, Transform location)> choiceSections =
        new List<(GameObject, Transform, Transform)>();
    private int usedSections;
    private Texture2D fallbackBack;

    private BoardTile TakeTile(Transform parent, TileStrip strip)
    {
        if (strip.used == strip.tiles.Count)
        {
            var root = Instantiate(CardPrefab("DuelBoardTile"), parent, false);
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

    private Transform BeginSection(string label, string tooltip = null)
    {
        if (usedSections == choiceSections.Count)
        {
            var section = Instantiate(CardPrefab("DuelChoiceSection"), BoardCanvas.picker.choicesContent, false);
            choiceSections.Add((section, section.transform.Find("Cards"), section.transform.Find("Location")));
        }
        var group = choiceSections[usedSections++];
        if (!group.root.activeSelf) group.root.SetActive(true);
        ClearRows(group.location);
        AddRow(group.location, label, null, tooltip);
        return group.cards;
    }

    private void EndSections()
    {
        for (int i = 0; i < choiceSections.Count; i++)
        {
            if (i >= usedSections) choiceSections[i].root.SetActive(false);
            TrimStrip(choiceSections[i].cards);
        }
        usedSections = 0;
    }

    private void ClearBoardPool()
    {
        // The duel setup page shares these pools with the builder and board.
        if (liveBoard) ClearCalculator();
        directRows.Clear();
        directFixedGroups.Clear();
        directFixedLabels.Clear();
        directStrips.Clear();
        historyBlocks.Clear();
        boardTiles.Clear();
        choiceSections.Clear();
        usedSections = 0;
        historyCount = -1;
        boardSnapshot = null;
        boardOptions = null;
        boardMoves = null;
        boardSession = null;
        if (liveBoard) ClearBoardFocus();
    }
}
