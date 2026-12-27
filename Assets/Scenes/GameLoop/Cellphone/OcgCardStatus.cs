using System.Collections.Generic;
using System.Text;
using MistEra.Duels.Ocg;
using UnityEngine;

public abstract partial class scr_Menu_DuelCanvas
{
    // Bit order from constant.lua. Never substitute a description-string index for an effect number.
    private static readonly string[] EffectCategories = {
        "destroy", "release", "banish", "hand", "deck", "grave", null, "discard",
        "normal", "summon", "token", null, "position", "control", "negate_effect", "negate_summon",
        "draw", "search", "equip", "damage", "recover", "atk", "def", "counter",
        "coin", "dice", null, null, "negate_activation", "announce", "fusion", "to_extra",
        "set", "set", "discard", "summon"
    };
    private static readonly string[] EffectZones = {
        "in_deck", "in_hand", "monster_zone", "spell_zone", "in_grave", "removed", "extra"
    };

    private static string StatusText(string key) => CoreLabel("status_" + key);
    private static string StatusText(string key, string value) => string.Format(StatusText(key), value);

    private static string StatusBits(ulong bits, string[] keys)
    {
        var result = new List<string>();
        for (int i = 0; i < keys.Length; ++i)
            if ((bits & (1UL << i)) != 0 && keys[i] != null)
            {
                string word = StatusText(keys[i]);
                if (!result.Contains(word)) result.Add(word);
            }
        return string.Join(" / ", result);
    }

    private static string UsageText(OcgEffectInfo e)
    {
        if (e.Maximum == 0) return null;
        string period = e.PerDuel ? "duel" : e.PerChain ? "perchain" : e.NoTurnReset ? "persistent" : "turn";
        return string.Format(StatusText("used"), e.Used, e.Maximum) + " · " +
            StatusText(e.Shared ? "shared" : "copy") + " · " + StatusText(period);
    }

    private static string EffectTokens(string[] tokens, int limit = int.MaxValue)
    {
        var parts = new List<string>();
        foreach (string token in tokens)
        {
            OcgScriptAnalysis.Split(token, out string key, out string amount);
            string word = StatusText(key);
            if (amount != null) word += " ×" + amount;
            if (!parts.Contains(word)) parts.Add(word);
            if (parts.Count == limit) break;
        }
        return string.Join(" / ", parts);
    }

    private static (string name, string tip) DescribeEffect(OcgEffectInfo e)
    {
        var script = OcgLibrary.CardScript(e.Script);
        var summary = script == null ? null :
            OcgScriptAnalysis.Analyze(script).Find((int)e.OperationLine, e.Description, e.CountCode,
                e.TargetLine, e.CostLine, e.ConditionLine);
        string type = (e.Type & 0x500) != 0 ? "quick" : (e.Type & 0x2a0) != 0 ? "trigger" :
            (e.Type & 0x40) != 0 ? "ignition" : (e.Type & 0x10) != 0 ? "spell" : "continuous";
        string categories = StatusBits(e.Category, EffectCategories);
        string name = summary != null ? EffectTokens(summary.Operations, 2) : null;
        if (string.IsNullOrEmpty(name)) name = categories;
        if (string.IsNullOrEmpty(name)) name = OcgChoiceText(e.Description) ?? StatusText(type);
        var tip = new StringBuilder(name);
        void Line(string value)
        {
            if (!string.IsNullOrWhiteSpace(value)) tip.Append('\n').Append(value);
        }
        void Group(string label, string value)
        {
            if (!string.IsNullOrWhiteSpace(value)) Line(StatusText(label, value));
        }
        if (name != StatusText(type)) Line(StatusText(type));
        Group("zone", StatusBits(e.Range, EffectZones));
        if (summary != null)
        {
            Group("condition", EffectTokens(summary.Conditions));
            Group("cost", EffectTokens(summary.Costs));
            Group("targets", EffectTokens(summary.Targets));
            Group("possible", EffectTokens(summary.Operations));
        }
        if (e.Targets && (summary == null || summary.Targets.Length == 0)) Line(StatusText("target"));
        if (categories != name) Group("categories", categories);
        Line(UsageText(e));
        Line(StatusText(summary == null ? "basic" : "generated"));
        return (name, tip.ToString());
    }

    private static string CounterName(uint packed)
    {
        string id = (packed & 0xffff).ToString("x");
        string name = LocalizeDictionary.HasKey("duel_Board_status_c" + id)
            ? StatusText("c" + id) : StatusText("unknown", id.ToUpperInvariant());
        return name;
    }

    private static string CounterLabel(uint packed) => CounterName(packed) + " ×" + (packed >> 16);

    private static string StatusOrigin(OcgEffectInfo e)
    {
        // RegisterFlagEffect is owned by the recipient, not the card that applied Arousal.
        string text = e.Source == 0 || e.Code == 0x2000e0e5 ? null : StatusText("source", OcgCardName(e.Source));
        string reset = null;
        if ((e.Reset & 0x80000000) != 0) reset = StatusText("chain");
        else if ((e.Reset & 0x40000000) != 0)
        {
            reset = StatusText((e.Reset & 0x3ff) == 0x200 ? "end" : "phase");
            uint side = e.Reset & 0x30000000;
            if (side == 0x10000000 || side == 0x20000000)
                reset += " · " + StatusText(side == 0x10000000 ? "own" : "other");
            if (e.ResetCount > 1) reset += " ×" + e.ResetCount;
        }
        if (reset == null) return text;
        return string.IsNullOrEmpty(text) ? reset : text + " · " + reset;
    }

    private readonly List<OcgEffectInfo> inspectedEffects = new List<OcgEffectInfo>();
    private readonly List<string> overlayLines = new List<string>();
    private readonly HashSet<uint> displayedLimits = new HashSet<uint>();

    private bool FirstLimit(OcgEffectInfo e) => e.Action && e.Maximum > 0 &&
        (e.CountCode == 0 || displayedLimits.Add(e.CountCode));

    private static string AddedArchetype(OcgEffectInfo e) =>
        e.Granted && !e.Action && e.Code == 334 && e.Value != 0 ? OcgEraCards.ArchetypeName(e.Value) : null;

    private static HashSet<string> AddLiveMembers(List<OcgEffectInfo> effects, HashSet<string> seen, List<string> members)
    {
        HashSet<string> added = null;
        foreach (var e in effects)
            if (!e.Conditional && AddedArchetype(e) is string key && seen.Add(key))
            {
                members.Add(key);
                (added ??= new HashSet<string>(seen.Comparer)).Add(key);
            }
        return added;
    }

    private static bool InactiveArousalLimit(OcgEffectInfo e, List<OcgEffectInfo> effects)
    {
        // Era.SetAroused installs a conditional, non-disableable single effect in era.lua.
        // Card-script conditions have a script ID. Keep independent attack limits visible.
        if (e.Code != 85 || e.Type != 1 || !e.Conditional || e.Script != 0 || (e.Flags & 0x400) == 0)
            return false;
        bool installed = false, aroused = false, exempt = false;
        foreach (var other in effects)
        {
            installed |= other.Code == 0x2000e0e7; // ERA_FLAG_AROUSED_EFFECT
            aroused |= other.Aroused;
            exempt |= other.Code == 0x2000e0e6 || (other.Code == 191 && !other.Conditional);
        }
        return installed && (!aroused || exempt);
    }

    private static (string label, string color) Protection(OcgEffectInfo e)
    {
        string label = StatusText("s" + e.Code);
        if (e.Conditional) label = StatusText("conditional", label);
        string color = e.Code is 1 or 3 or 5 or 40 or 41 or 42 or 47 or 70 or 71 or 74 or 194 or 201 or 346
            ? "good" : "limit";
        if (e.Code == 47 && e.Maximum != 0)
        {
            uint left = e.Maximum > e.Used ? e.Maximum - e.Used : 0;
            label += " · " + string.Format(StatusText("remaining"), left, e.Maximum);
            if (left == 0) color = null;
        }
        return (label, color);
    }

    private void InspectPreviewEffects(bool hasLive)
    {
        inspectedEffects.Clear();
        if (!hasLive || previewSlot < 0) return;
        var meta = ocgSlotMeta[previewSlot];
        OcgInspection.Card(ocgHost, meta.seat, meta.location, meta.sequence, inspectedEffects, OcgViewer);
    }

    private static bool TouchFieldPreview(OcgCardInfo card, byte location, bool presenting) =>
        !presenting && card != null && card.FaceUp &&
        (location == OcgLocation.MZone || location == OcgLocation.SZone);

    private static (System.Action click, string hint) TouchBinding(bool isEditor, System.Action available)
    {
        if (!isEditor) return (null, "touch_wip");
        return (available, available == null ? "touch_blocked" : "touch_hint");
    }

    private bool DrawTouchAction(OcgCardInfo card)
    {
        var display = BoardCanvas.cardInfo;
        int slot = previewSlot;
        var meta = (uint)slot < (uint)ocgSlotMeta.Count ? ocgSlotMeta[slot] : default;
        bool visible = ReferenceEquals(meta.info, card) && TouchFieldPreview(card, meta.location, playbackHost != null)
            && Session.HasTouchStatus(meta.seat, meta.location, meta.sequence);
        display.SetTouchVisible(visible);
        if (!visible) return false;

        var panel = opener != null ? opener.GetComponentInParent<scr_Panel_SexComTarget>(true) : null;
        var host = ocgHost;
        long version = ocgBoardVersion;
        bool Current() => panel != null && panel.isActiveAndEnabled && !closing && liveBoard &&
            cardPage != null && cardPage.activeInHierarchy && cardCampaign.CurrentViewMode == ViewMode.View_Duel &&
            playbackHost == null && ocgHost == host && ocgBoardVersion == version && previewSlot == slot &&
            slot < ocgSlotMeta.Count && ReferenceEquals(ocgSlotMeta[slot].info, card);
        void Begin()
        {
            // The displayed copy or human prompt may have changed since hover.
            if (Current() && Session.TryBeginTouch(meta.seat, meta.location, meta.sequence, panel.ResumeTouchDuel))
                StepAwayFromDuel();
        }
        bool editor = Application.isEditor;
        bool ready = editor && Current() && Session.CanTouch(meta.seat, meta.location, meta.sequence);
        var binding = TouchBinding(editor, ready ? Begin : (System.Action)null);
        BindButton(null, display.touchButton, CoreLabel("touch"), binding.click, CoreLabel(binding.hint));
        return true;
    }

    private void DrawStatus(Transform root, OcgCardInfo card, OcgCardHints hints)
    {
        overlayLines.Clear();
        displayedLimits.Clear();
        string heading = null;
        void Row(string section, string label, string color, string detail = null, string tooltip = null)
        {
            if (section != heading)
            {
                heading = section;
                AddRow(root, StatusText(section));
            }
            AddRow(root, string.IsNullOrEmpty(detail) ? label : label + "\n" + detail, tip: tooltip);
            if (color == null) return;
            string compact = StatusText(color, label);
            if (!overlayLines.Contains(compact)) overlayLines.Add(compact);
        }

        if (DrawTouchAction(card)) Row("current", StatusText("touch"), "era");
        if (card != null)
        {
            if (card.Disabled) Row("current", BuilderText("live_negated"), "bad");
            if (card.Forbidden) Row("current", BuilderText("live_forbidden"), "bad");
            foreach (uint packed in card.Counters)
                if ((packed >> 16) != 0) Row("current", CounterLabel(packed), "count");
            if (card is OcgDuelistInfo duelist)
            {
                if (duelRoster?.DuelistAroused(previewDuelistSeat) == true)
                    Row("current", DuelText("aroused"), "era");
                if (duelist.HypnosisStage > 0)
                    Row("current", StatusText("hypnosis", duelist.HypnosisStage.ToString()), "era");
                if (duelist.CountdownTurns > 0)
                    Row("current", StatusText("countdown", duelist.CountdownTurns.ToString()), "count");
                foreach (int effect in duelist.PlayerEffects)
                    Row("current", StatusText("player_" + effect), "era");
            }
            foreach (var e in inspectedEffects)
                if (e.Aroused)
                    Row("current", e.Conditional ? StatusText("conditional", DuelText("aroused")) : DuelText("aroused"),
                        "era", StatusOrigin(e));
        }
        else if (previewSlot >= 0 && previewSlot < boardSnapshot.Length)
        {
            var item = boardSnapshot[previewSlot];
            if (item.aroused) Row("current", DuelText("aroused"), "era");
            if (item.counters > 0) Row("current", BoardLabel("Counters") + " ×" + item.counters, "count");
        }

        foreach (var e in inspectedEffects)
        {
            if (e.Action || e.Aroused || InactiveArousalLimit(e, inspectedEffects) ||
                !LocalizeDictionary.HasKey("duel_Board_status_s" + e.Code)) continue;
            var (label, color) = Protection(e);
            Row("protection", label, color, StatusOrigin(e), UsageText(e));
        }

        int limits = 0, exhausted = 0;
        foreach (var e in inspectedEffects)
        {
            if (!FirstLimit(e)) continue;
            var effect = DescribeEffect(e);
            string name = effect.name, tip = effect.tip;
            if (e.CountCode != 0)
                foreach (var other in inspectedEffects)
                {
                    if (!other.Action || other.Id == e.Id || other.CountCode != e.CountCode ||
                        other.OperationLine == e.OperationLine && other.Description == e.Description &&
                        other.Category == e.Category && other.CostLine == e.CostLine &&
                        other.TargetLine == e.TargetLine && other.ConditionLine == e.ConditionLine) continue;
                    var alt = DescribeEffect(other);
                    if (alt.name != effect.name) name += " / " + alt.name;
                    if (alt.tip != effect.tip) tip += "\n\n" + alt.tip;
                }
            Row("usage", name, null, UsageText(e), tip);
            overlayLines.Add(StatusText(e.Used >= e.Maximum ? "spent" : "unused",
                e.Used + "/" + e.Maximum + " · " + name));
            ++limits;
            if (e.Used >= e.Maximum) ++exhausted;
        }

        foreach (var e in inspectedEffects)
            if (AddedArchetype(e) is string tag)
            {
                string label = StatusText("archetype", BuilderValue(tag));
                Row("granted", e.Conditional ? StatusText("conditional", label) : label, "added", StatusOrigin(e));
            }
            else if (e.Granted && e.Action)
            {
                var effect = DescribeEffect(e);
                Row("granted", effect.name, "added", StatusOrigin(e), effect.tip);
            }
        if (hints != null)
            foreach (uint desc in hints.Descriptions)
            {
                bool fan = false;
                foreach (string key in OcgCardHints.FanStatusKeys(desc))
                {
                    Row("granted", BuilderText("effect_added", StatusText(key)), "added");
                    fan = true;
                }
                if (!fan) Row("granted", BuilderText("effect_added", OcgCardHintDescText(desc)), "added");
            }
        BoardCanvas.cardInfo.SetStatus(overlayLines,
            limits == 0 ? null : string.Format(StatusText("summary"), exhausted, limits));
    }
}
