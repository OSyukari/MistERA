using System.Collections.Generic;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.UI;
using Card = CardsDB.CardInfo;

public partial class scr_panel_Cellphone
{
    // One pool per live canvas. A row's validator lives as long as the button,
    // but its command is detached as soon as the popup closes.
    private sealed class BoardRows
    {
        internal readonly List<scr_SelectableText> buttons = new List<scr_SelectableText>();
        internal readonly List<scr_HoverableText> labels = new List<scr_HoverableText>();
        internal int buttonCount, labelCount;
    }

    private readonly Dictionary<string, BoardRows> boardRows = new Dictionary<string, BoardRows>();
    private bool liveBoard, liveBuilder;
    private int historyCount = -1, historyPage;
    private bool historyDebug;
    private Vector2 menuSize, menuTitleMin, menuContentMax;

    private void ClearBoardRows(string zone)
    {
        if (fixedLabels.TryGetValue(zone, out var labels))
            foreach (var label in labels)
                if (label != null) label.SetActive(false);
        if (fixedGroups.TryGetValue(zone, out var controls))
            foreach (var control in controls)
            {
                if (control == null) continue;
                ((DuelButton)control.Validator).Bind(null, null);
                control.gameObject.SetActive(false);
            }
        if (!boardRows.TryGetValue(zone, out var rows)) return;
        for (int i = 0; i < rows.buttonCount; i++)
        {
            var button = rows.buttons[i];
            ((DuelButton)button.Validator).Bind(null, null);
            var ptr = button.GetComponent<CardPointer>();
            if (ptr != null) ptr.hover = ptr.exit = null;
            button.gameObject.SetActive(false);
        }
        for (int i = 0; i < rows.labelCount; i++)
            rows.labels[i].gameObject.SetActive(false);
        rows.buttonCount = rows.labelCount = 0;
    }

    private scr_SelectableText BoardRow(string zone, string title, System.Action action, string tip,
        bool? toggled = null)
    {
        if (!boardRows.TryGetValue(zone, out var rows)) boardRows.Add(zone, rows = new BoardRows());
        var parent = Zone(zone);
        if (action == null)
        {
            if (rows.labelCount == rows.labels.Count)
                rows.labels.Add(Instantiate(CardPrefab("CardText"), parent, false).GetComponent<scr_HoverableText>());
            var text = rows.labels[rows.labelCount++];
            text.gameObject.SetActive(true);
            canvasControls.PlaceRow(text.transform);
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
        canvasControls.PlaceRow(current.transform);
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

    private sealed class BoardTile
    {
        internal GameObject root;
        internal CardPointer input;
        internal DuelCardView view;
        internal Card card;
        internal Character_Trainable actor;
        internal string caption, iconLabel;
        internal bool hidden, portrait, artPending;
        internal readonly Dictionary<string, GameObject> parts = new Dictionary<string, GameObject>();
        internal int number;
        internal scr_HoverableText attackLabel, defenseLabel;
        private int? activeStat;
        private bool showingDefense;

        internal void ShowStat(int? value, bool defending)
        {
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

    private readonly Dictionary<string, TileStrip> boardStrips = new Dictionary<string, TileStrip>();
    private readonly Dictionary<GameObject,BoardTile> boardTiles = new Dictionary<GameObject,BoardTile>();
    private readonly List<GameObject> choiceSections = new List<GameObject>();
    private int usedSections;
    private Texture2D fallbackBack;
    private BoardTile TakeTile(string zone)
    {
        if (!boardStrips.TryGetValue(zone, out var strip)) boardStrips[zone] = strip = new TileStrip();
        return TakeTile(zone, strip);
    }

    private BoardTile TakeTile(string zone, TileStrip strip)
    {
        if (strip.used == strip.tiles.Count)
        {
            var root = Instantiate(CardPrefab("DuelBoardTile"), Zone(zone), false);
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

    private BoardTile TakeBuilderTile(string zone)
    {
        if (!boardStrips.TryGetValue(zone, out var strip)) boardStrips[zone] = strip = new TileStrip();
        if (strip.used == strip.tiles.Count)
        {
            var root = Instantiate(CardPrefab("CardTile"), Zone(zone), false);
            var tile = new BoardTile { root = root, input = root.AddComponent<CardPointer>() };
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
            if (boardStrips.TryGetValue("Sample", out var hand)) hand.Trim();
            return;
        }
        if (builderPage != BuilderPage.Deck) return;
        foreach (string zone in new[] { "Main", "Extra", "Side" })
            if (boardStrips.TryGetValue(zone, out var strip)) strip.Trim();
    }

    private string BeginSection(string label)
    {
        string key = "Choices" + usedSections;
        if (usedSections == choiceSections.Count)
        {
            var section = Instantiate(CardPrefab("DuelChoiceSection"), Zone("Choices"), false);
            choiceSections.Add(section);
            cardZones[key] = section.transform.Find("Cards");
            cardZones[key + "Location"] = section.transform.Find("Location");
        }
        var group = choiceSections[usedSections++];
        if (!group.activeSelf) group.SetActive(true);
        ClearBoardRows(key + "Location");
        Row(key + "Location", label);
        return key;
    }

    private void EndSections()
    {
        for (int i = 0; i < choiceSections.Count; i++)
        {
            if (i >= usedSections) choiceSections[i].SetActive(false);
            if (boardStrips.TryGetValue("Choices" + i, out var strip)) strip.Trim();
        }
        usedSections = 0;
    }

    private void ClearBoardPool()
    {
        // The duel setup page shares these pools with the builder and board.
        if (liveBoard) ClearCalculator();
        boardRows.Clear();
        boardStrips.Clear();
        boardTiles.Clear();
        choiceSections.Clear();
        usedSections = 0;
        historyCount = -1;
        boardSnapshot = null;
        boardOptions = null;
        boardMoves = null;
        boardSession = null;
        if (liveBoard) ClearBoardFocus();
        liveBoard = false;
        liveBuilder = false;
    }
}
