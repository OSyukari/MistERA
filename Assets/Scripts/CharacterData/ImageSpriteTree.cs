using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using UnityEngine;
using SpritePiece = PortraitManager.CharaPortrait_ImageSprite.SpritePiece;

// Tree configs for CharaPortrait_ImageSprite (Docs/Portraits/Plan_ImageSpriteTree.md):
// and/or groups of leaves selected by equipment slot / layer / visibility / item tag, drawn in z order,
// with multi-axis states (e.g. belly flat/bote, then pose normal/kakusu) decided after the leaves are collected.

/// <summary>One drawable state entry of a tree leaf: a single piece, several pieces, or none (supported, draws nothing).</summary>
public class ImageSpriteTreePiece : SpritePiece
{
    public bool none = false;
    public List<SpritePiece> pieces = null;
}

/// <summary>
/// Matches when some worn item satisfies every set field. Candidates: body part equip and cover entries, and organ equips
/// (nipples / clitoris live on organs).
/// </summary>
public class ImageSpriteEquipSelector
{
    /// <summary>Any of these slots; null/empty = any slot.</summary>
    [JsonProperty(ItemConverterType = typeof(StringEnumConverter))] public List<BodyPartEquipSlot> slots = null;
    /// <summary>Any of these layers; null/empty = Skin / Inner / Outer.</summary>
    [JsonProperty(ItemConverterType = typeof(StringEnumConverter))] public List<BodyEquipLayer> layers = null;
    /// <summary>Item has any of these tags; null/empty = any item.</summary>
    public List<string> itemTags = null;
    public List<string> itemTagsExclude = null;
    public List<string> itemBaseIDs = null;
    /// <summary>true = must be visible, false = must be hidden, null = ignore visibility.</summary>
    public bool? visible = null;

    static readonly BodyEquipLayer[] WearLayers = { BodyEquipLayer.Skin, BodyEquipLayer.Inner, BodyEquipLayer.Outer };

    /// <summary>
    /// True when drawing a template preview (c == null) or an unregistered character with nothing equipped (e.g. character editor).
    /// In this case ImageSprite treats the character as wearing neutral Inner clothing on Torso/Lower instead of drawing naked.
    /// </summary>
    public static bool AssumeNeutralClothing(Character_Trainable c)
    {
        if (c == null) return true;
        if (c.HasDuelPresentation) return !c.IsDuelNaked;
        return c.RefID < 0 && (c.Body == null || c.Body.EquippedItemRefs == null || c.Body.EquippedItemRefs.Count == 0);
    }

    /// <summary>Matches as if wearing a generic visible Inner-layer outfit covering Torso and Lower (no special item tags).</summary>
    public bool MatchesNeutral()
    {
        if (itemTags?.Count > 0 || itemBaseIDs?.Count > 0) return false;
        if (visible.HasValue && !visible.Value) return false;
        if (!LayerAllowed(BodyEquipLayer.Inner)) return false;
        return SlotAllowed(BodyPartEquipSlot.Torso) || SlotAllowed(BodyPartEquipSlot.Lower);
    }

    public static bool IsNeutralSlotClothed(BodyPartEquipSlot slot)
    {
        return slot == BodyPartEquipSlot.Torso || slot == BodyPartEquipSlot.Lower;
    }

    public static bool IsNeutralSlotExposed(BodyPartEquipSlot slot)
    {
        switch (slot)
        {
            case BodyPartEquipSlot.Torso:
            case BodyPartEquipSlot.Breasts:
            case BodyPartEquipSlot.Nipples:
            case BodyPartEquipSlot.Lower:
            case BodyPartEquipSlot.Vagina:
            case BodyPartEquipSlot.Clitoris:
            case BodyPartEquipSlot.Anus:
                return false;
            default:
                return true;
        }
    }

    public bool Matches(Character_Body body)
    {
        var parts = body?.Body;
        if (parts == null) return false;
        Item_Instance item;
        for (int p = 0; p < parts.Count; p++)
        {
            var part = parts[p];
            if (part == null) continue;
            var partSlots = part.availableSlots;
            if (partSlots != null)
            {
                for (int s = 0; s < partSlots.Count; s++)
                {
                    var slot = partSlots[s];
                    if (!SlotAllowed(slot)) continue;
                    for (int l = 0; l < WearLayers.Length; l++)
                    {
                        var layer = WearLayers[l];
                        if (!LayerAllowed(layer)) continue;
                        // coverage by the layers above the item's own layer (below 2 = visible)
                        if (part.TryGetEquip(out item, layer, slot) && ItemAllowed(item)
                            && (!visible.HasValue || visible.Value == part.GetSlotRevealingScore(slot, layer) < 2)) return true;
                        if (part.TryGetCover(out item, layer, slot) && ItemAllowed(item)
                            && (!visible.HasValue || visible.Value == part.GetSlotRevealingScore(slot, layer) < 2)) return true;
                    }
                }
            }
            var organs = part.internals;
            if (organs == null) continue;
            for (int o = 0; o < organs.Count; o++)
            {
                var organ = organs[o];
                var organSlots = organ?.availableSlots;
                if (organSlots == null) continue;
                for (int s = 0; s < organSlots.Count; s++)
                {
                    var slot = organSlots[s];
                    if (!SlotAllowed(slot)) continue;
                    for (int l = 0; l < WearLayers.Length; l++)
                    {
                        var layer = WearLayers[l];
                        if (!LayerAllowed(layer)) continue;
                        if (organ.TryGetEquip(out item, layer, slot) && ItemAllowed(item)
                            && (!visible.HasValue || visible.Value == IsOrganItemVisible(body, organ, item))) return true;
                    }
                }
            }
        }
        return false;
    }

    /// <summary>
    /// Wardrobe editor "supported" check: an item-specific selector (itemTags set) that this item would satisfy once worn -
    /// tags, layer, and one of its equip / cover slots (the slots Matches reaches it through). Visibility is not checked.
    /// </summary>
    public bool MatchesItem(Item_Instance item)
    {
        if (!(itemTags?.Count > 0 || itemBaseIDs?.Count > 0) || !ItemAllowed(item)) return false;
        var comp = item.Comp_Equippable;
        if (comp == null || System.Array.IndexOf(WearLayers, comp.equipLayer) < 0 || !LayerAllowed(comp.equipLayer)) return false;
        return AnySlotAllowed(comp.equipSlot) || AnySlotAllowed(comp.coverSlot);
    }

    bool AnySlotAllowed(List<BodyPartEquipSlot> itemSlots)
    {
        if (itemSlots == null) return false;
        for (int i = 0; i < itemSlots.Count; i++)
            if (itemSlots[i] != BodyPartEquipSlot.None && SlotAllowed(itemSlots[i])) return true;
        return false;
    }

    bool SlotAllowed(BodyPartEquipSlot slot) { return slots == null || slots.Count == 0 || slots.Contains(slot); }
    bool LayerAllowed(BodyEquipLayer layer) { return layers == null || layers.Count == 0 || layers.Contains(layer); }

    bool ItemAllowed(Item_Instance item)
    {
        if (item == null) return false;
        if (itemBaseIDs?.Count > 0 && !itemBaseIDs.Contains(item.BaseID)) return false;
        var tags = item.Tags;
        if (itemTags != null && itemTags.Count > 0 && (tags == null || !ImageSpriteGate.ContainsAny(tags, itemTags))) return false;
        if (itemTagsExclude != null && tags != null && ImageSpriteGate.ContainsAny(tags, itemTagsExclude)) return false;
        return true;
    }

    static readonly BodyEquipLayer[] CoverLayers = { BodyEquipLayer.Skin, BodyEquipLayer.Inner, BodyEquipLayer.Outer };

    /// <summary>
    /// Organ item visibility. Items with alwaysVisible / concealWhenSlots keep Character_Body.IsOrganEquipmentVisible. Otherwise
    /// the same rule (most covered parent cover slot, Skin + Inner + Outer, at most 1 = visible) but without the item's own
    /// coverage: a NonRevealing nipple bandage (coversNipple) or crotch bandage (cover Lower) would otherwise hide itself.
    /// </summary>
    static bool IsOrganItemVisible(Character_Body body, BodyInternal_Instance organ, Item_Instance item)
    {
        var comp = item.Comp_Equippable;
        if (comp != null && (comp.AlwaysVisible || (comp.ConcealWhenSlots != null && comp.ConcealWhenSlots.Count > 0)))
            return body.IsOrganEquipmentVisible(item, organ);
        var parent = organ.Parent;
        if (parent == null || parent.availableSlots == null) return true;
        var slots = organ.UnderSlots.Count > 0 ? organ.UnderSlots : parent.availableSlots;
        int score = 0;
        Item_Instance other;
        for (int s = 0; s < slots.Count; s++)
        {
            var slot = slots[s];
            if (!parent.availableSlots.Contains(slot)) continue;
            int slotScore = 0;
            for (int l = 0; l < CoverLayers.Length; l++)
            {
                var layer = CoverLayers[l];
                if (parent.TryGetEquip(out other, layer, slot) && !ReferenceEquals(other, item))
                    slotScore += (int)(other.Comp_Equippable?.revealing ?? 0);
                if (parent.TryGetCover(out other, layer, slot) && !ReferenceEquals(other, item))
                    slotScore += (int)(other.Comp_Equippable?.revealing ?? 0);
            }
            if (slotScore > score) score = slotScore;
        }
        return score <= 1;
    }

    /// <summary>
    /// Every body part carrying the slot is covered by its Inner + Outer layers (GetSlotRevealingScore above Skin, equips and
    /// covers, at least 1 = ShapeReveal or more; SeeThrough / Erotic do not clothe); false when no part carries it.
    /// </summary>
    public static bool IsSlotClothed(Character_Body body, BodyPartEquipSlot slot)
    {
        var parts = body?.Body;
        if (parts == null) return false;
        bool found = false;
        for (int p = 0; p < parts.Count; p++)
        {
            var part = parts[p];
            if (part?.availableSlots == null || !part.availableSlots.Contains(slot)) continue;
            found = true;
            if (part.GetSlotRevealingScore(slot, BodyEquipLayer.Skin) < 1) return false;
        }
        return found;
    }

    /// <summary>Some carrier of the slot (body part or organ) is uncovered (existing IsSlotVisible rules).</summary>
    public static bool IsSlotExposed(Character_Body body, BodyPartEquipSlot slot)
    {
        var parts = body?.Body;
        if (parts == null) return false;
        for (int p = 0; p < parts.Count; p++)
        {
            var part = parts[p];
            if (part == null) continue;
            if (part.availableSlots != null && part.availableSlots.Contains(slot) && part.IsSlotVisible(slot)) return true;
            var organs = part.internals;
            if (organs == null) continue;
            for (int o = 0; o < organs.Count; o++)
            {
                var organ = organs[o];
                if (organ?.availableSlots != null && organ.availableSlots.Contains(slot) && organ.IsSlotVisible(slot)) return true;
            }
        }
        return false;
    }
}

/// <summary>Gating shared by tree nodes and state default rules. All set fields must pass.</summary>
public class ImageSpriteGate
{
    public bool Enable = true;
    public List<string> tagsMatch = null;
    public List<string> tagsExclude = null;
    public CharaReq charaReq = null;
    public List<PortraitManager.PortraitValidators> Conditions = null;
    /// <summary>Exclusive HP threshold on a 0-100 scale.</summary>
    public float? hpBelowPercent = null;
    /// <summary>Every selector must match.</summary>
    public List<ImageSpriteEquipSelector> equip = null;
    /// <summary>At least one selector must match.</summary>
    public List<ImageSpriteEquipSelector> equipAny = null;
    /// <summary>No selector may match.</summary>
    public List<ImageSpriteEquipSelector> equipExclude = null;
    /// <summary>Every slot must be uncovered; no item needed.</summary>
    [JsonProperty(ItemConverterType = typeof(StringEnumConverter))] public List<BodyPartEquipSlot> exposed = null;
    /// <summary>Every slot must be clothed: Inner + Outer coverage at least 1 (skin wear does not count, Erotic lowers it).</summary>
    [JsonProperty(ItemConverterType = typeof(StringEnumConverter))] public List<BodyPartEquipSlot> clothed = null;

    public bool Passes(List<string> tags, Character_Trainable c)
    {
        if (!Enable) return false;
        if (tagsExclude != null && tags != null && ContainsAny(tags, tagsExclude)) return false;
        if (!Utility.ListContainsStrict(tags, tagsMatch)) return false;
        if (hpBelowPercent.HasValue)
        {
            var hp = c?.Stats?.HP;
            if (hp == null || hp.ValuePercentile >= hpBelowPercent.Value / 100f) return false;
        }
        if (charaReq != null)
        {
            if (c == null) return false;
            List<string> tooltip = null;
            if (!CharaReqUtility.Validate(charaReq, ref tooltip, c, out bool _)) return false;
        }
        if (Conditions != null)
        {
            for (int i = 0; i < Conditions.Count; i++)
                if (c == null || !Conditions[i].Validate(c, tags)) return false;
        }
        bool bareCard = tags?.Contains("portrait_card_naked") == true;
        var body = bareCard ? null : c?.Body;
        bool neutral = !bareCard && (tags?.Contains("portrait_card_clothed") == true || ImageSpriteEquipSelector.AssumeNeutralClothing(c));
        if (equip != null)
        {
            for (int i = 0; i < equip.Count; i++)
            {
                if (equip[i] == null) return false;
                if (neutral) { if (!equip[i].MatchesNeutral()) return false; }
                else if (body == null || !equip[i].Matches(body)) return false;
            }
        }
        if (equipAny != null && equipAny.Count > 0)
        {
            bool any = false;
            for (int i = 0; i < equipAny.Count && !any; i++)
            {
                if (equipAny[i] == null) continue;
                any = neutral ? equipAny[i].MatchesNeutral() : (body != null && equipAny[i].Matches(body));
            }
            if (!any) return false;
        }
        if (equipExclude != null && (neutral || body != null))
        {
            for (int i = 0; i < equipExclude.Count; i++)
            {
                if (equipExclude[i] == null) continue;
                if (neutral ? equipExclude[i].MatchesNeutral() : equipExclude[i].Matches(body)) return false;
            }
        }
        if (exposed != null)
        {
            for (int i = 0; i < exposed.Count; i++)
            {
                if (neutral) { if (!ImageSpriteEquipSelector.IsNeutralSlotExposed(exposed[i])) return false; }
                else if (!bareCard && (body == null || !ImageSpriteEquipSelector.IsSlotExposed(body, exposed[i]))) return false;
            }
        }
        if (clothed != null)
        {
            for (int i = 0; i < clothed.Count; i++)
            {
                if (neutral) { if (!ImageSpriteEquipSelector.IsNeutralSlotClothed(clothed[i])) return false; }
                else if (body == null || !ImageSpriteEquipSelector.IsSlotClothed(body, clothed[i])) return false;
            }
        }
        return true;
    }

    public static bool ContainsAny(List<string> source, List<string> wanted)
    {
        for (int i = 0; i < wanted.Count; i++)
            if (source.Contains(wanted[i])) return true;
        return false;
    }
}

public enum ImageSpriteGroupType { and, or }

/// <summary>
/// Group (has children) or leaf. Group "or" = first valid child, "and" = every valid child; a node is valid when its gating
/// passes and it yields at least one leaf. A leaf draws its inline piece (valid in every state) or one entry of "states".
/// </summary>
public class ImageSpriteTreeNode : ImageSpriteGate
{
    public string id = "";
    [JsonConverter(typeof(StringEnumConverter))] public ImageSpriteGroupType type = ImageSpriteGroupType.and;
    public List<ImageSpriteTreeNode> children = null;
    /// <summary>Draw order; null = inherited from the nearest ancestor (root 0). Ties keep tree order.</summary>
    public int? z = null;
    /// <summary>Axes this node (and its children) depend on even without keys for them: only their base value is supported.</summary>
    public List<string> axes = null;

    // Inline neutral piece (like SpriteLayerVariant)
    public bool none = false;
    public string sprite = "";
    public string image = "";
    public int[] src = null;
    public int[] dst = null;
    public bool flipX = false;
    public bool flipY = false;
    public float opacity = 1f;
    public float? speed = null;
    public bool? loop = null;
    public List<SpritePiece> pieces = null;

    /// <summary>State key ("kakusu", "bote+kakusu", ...) -> piece. A varied axis missing from a key means its base value.</summary>
    public Dictionary<string, ImageSpriteTreePiece> states = null;

    [JsonConverter(typeof(StringEnumConverter))] public PortraitOverlayAnchor overlay_anchor = PortraitOverlayAnchor.None;
    public float overlay_offset_x = 0f;
    public float overlay_offset_y = 0f;
    public float overlay_scale = 1f;

    [JsonIgnore] public bool IsGroup { get { return children != null && children.Count > 0; } }

    // Prepared by ImageSpriteTreeResolver (config data is shared between handler copies; preparing is deterministic)
    [JsonIgnore] internal int resolvedZ;
    [JsonIgnore] internal int variedMask;
    /// <summary>Linked axis group the leaf's keyed axes belong to; -1 = none.</summary>
    [JsonIgnore] internal int componentIndex = -1;
    /// <summary>Keyed axes (axis order) and their radix in the leaf's own key code.</summary>
    [JsonIgnore] internal int[] leafAxes, leafRadix;
    /// <summary>Leaf key code (over leafAxes only) -> piece; null = neutral leaf.</summary>
    [JsonIgnore] internal Dictionary<int, ImageSpriteTreePiece> stateCodes;
    [JsonIgnore] internal ImageSpriteTreePiece neutralPiece;

    internal bool HasInlinePiece
    {
        get
        {
            return none || (pieces != null && pieces.Count > 0) || !string.IsNullOrEmpty(sprite) || !string.IsNullOrEmpty(image)
                || (src != null && src.Length >= 4);
        }
    }

    internal ImageSpriteTreePiece BuildInlinePiece()
    {
        return new ImageSpriteTreePiece
        {
            none = none, sprite = sprite, image = image, src = src, dst = dst, flipX = flipX, flipY = flipY,
            opacity = opacity, speed = speed, loop = loop, pieces = pieces
        };
    }
}

public class ImageSpriteStateRule : ImageSpriteGate
{
    public string state = "";
}

/// <summary>One state axis. order[0] is the base value; defaults are tried in order when the value is still possible.</summary>
public class ImageSpriteStateAxis
{
    public string axis = "";
    public List<string> order = new List<string>();
    public List<ImageSpriteStateRule> defaults = null;
    /// <summary>
    /// Debug preview axis: when clicked to a non-base value, every actor tag starting with this prefix is replaced by the
    /// value itself (e.g. "bust_" with values ["bust_actual", "bust_large", ...]). The base value keeps the actor's tags.
    /// </summary>
    public string tagPrefix = null;
}

/// <summary>
/// One draw's decision (written by the resolver, kept on the box for the debug state panel): the chosen value per axis and
/// the supported combinations of each linked axis group.
/// </summary>
public class ImageSpriteDrawState
{
    internal ImageSpriteTreeResolver owner;
    /// <summary>Chosen value index per axis.</summary>
    internal int[] values;
    /// <summary>Per component: local combination code -> supported.</summary>
    internal bool[][] supported;
}

/// <summary>
/// Prepared tree + axes. "states" axes are body variation that may combine (one leaf keys several of them, e.g.
/// "late+爆乳"); "overlays" axes are independent channels (expression, face effects, bubble, insets) keyed one per leaf.
/// Values are chosen per axis. Only axes that some leaf keys together form a component whose combinations are checked
/// together; every other axis is its own component. There is no combination across components.
/// </summary>
public class ImageSpriteTreeResolver
{
    /// <summary>Axes linked by leaves that key them together. Local codes: first axis most significant.</summary>
    class StateComponent
    {
        public int[] axes;
        public int[] localRadix;
        public int count;
    }

    readonly ImageSpriteTreeNode root;
    readonly List<ImageSpriteStateAxis> axes = new List<ImageSpriteStateAxis>();
    int[] sizes;
    readonly Dictionary<string, int> axisByName = new Dictionary<string, int>();
    readonly Dictionary<string, int> axisByValue = new Dictionary<string, int>();
    StateComponent[] components;
    /// <summary>Axis -> its component, and its position inside the component.</summary>
    int[] componentOfAxis, positionInComponent;
    /// <summary>Axes from this index on are overlay axes.</summary>
    int overlayStart;
    const int ComponentWarnSize = 4096;
    readonly string label;
    readonly bool log;

    ImageSpriteTreeResolver(ImageSpriteTreeNode root, string label, bool log)
    {
        this.root = root;
        this.label = label;
        this.log = log;
    }

    public static ImageSpriteTreeResolver Build(ImageSpriteTreeNode root, List<ImageSpriteStateAxis> stateAxes,
        List<ImageSpriteStateAxis> overlayAxes, string label, bool log)
    {
        if (root == null) return null;
        var r = new ImageSpriteTreeResolver(root, label, log);
        r.BuildAxes(stateAxes, overlayAxes);
        r.Prepare(root, 0, 0);
        r.BuildComponents();
        return r;
    }

    void Warn(string msg)
    {
        if (log) Debug.LogWarning($"CharaPortrait_ImageSprite tree [{label}]: {msg}");
    }

    void BuildAxes(List<ImageSpriteStateAxis> stateAxes, List<ImageSpriteStateAxis> overlayAxes)
    {
        AddAxes(stateAxes, "state");
        if (axes.Count == 0)
        {
            axes.Add(new ImageSpriteStateAxis { axis = "pose", order = new List<string> { "normal" } });
            axisByName["pose"] = 0;
        }
        overlayStart = axes.Count;
        AddAxes(overlayAxes, "overlay");
        // leaf masks are ints
        if (axes.Count > 31)
        {
            Warn("more than 31 state + overlay axes, extra axes ignored.");
            for (int r = 31; r < axes.Count; r++) axisByName.Remove(axes[r].axis ?? "");
            axes.RemoveRange(31, axes.Count - 31);
            if (overlayStart > axes.Count) overlayStart = axes.Count;
        }

        sizes = new int[axes.Count];
        for (int a = 0; a < axes.Count; a++) sizes[a] = axes[a].order.Count;

        for (int a = 0; a < axes.Count; a++)
        {
            var order = axes[a].order;
            for (int v = 0; v < order.Count; v++)
            {
                if (axisByValue.ContainsKey(order[v])) { Warn($"state value [{order[v]}] is used by more than one axis; first one kept."); continue; }
                axisByValue[order[v]] = a;
            }
            var defaults = axes[a].defaults;
            if (defaults == null) continue;
            for (int d = 0; d < defaults.Count; d++)
            {
                if (defaults[d] != null && order.IndexOf(defaults[d].state) < 0)
                    Warn($"default rule names [{defaults[d].state}], not a value of axis [{axes[a].axis}].");
            }
        }
    }

    void AddAxes(List<ImageSpriteStateAxis> list, string kind)
    {
        if (list == null) return;
        for (int i = 0; i < list.Count; i++)
        {
            var a = list[i];
            if (a == null || a.order == null || a.order.Count == 0) { Warn($"{kind} axis #{i} has no values, ignored."); continue; }
            if (axisByName.ContainsKey(a.axis ?? "")) { Warn($"duplicate axis [{a.axis}], ignored."); continue; }
            axisByName[a.axis ?? ""] = axes.Count;
            axes.Add(a);
        }
    }

    /// <summary>Union the axes every stateful leaf keys together, then build each component's local code table.</summary>
    void BuildComponents()
    {
        int n = axes.Count;
        var parent = new int[n];
        for (int a = 0; a < n; a++) parent[a] = a;
        LinkAxes(root, parent);

        componentOfAxis = new int[n];
        positionInComponent = new int[n];
        var list = new List<StateComponent>(n);
        var rootToComponent = new Dictionary<int, int>(n);
        var members = new List<List<int>>(n);
        for (int a = 0; a < n; a++)
        {
            int r = Find(parent, a);
            if (!rootToComponent.TryGetValue(r, out int ci))
            {
                ci = members.Count;
                rootToComponent[r] = ci;
                members.Add(new List<int>(2));
            }
            positionInComponent[a] = members[ci].Count;
            members[ci].Add(a);
            componentOfAxis[a] = ci;
        }
        for (int ci = 0; ci < members.Count; ci++)
        {
            var m = members[ci];
            var comp = new StateComponent { axes = m.ToArray(), localRadix = new int[m.Count], count = 1 };
            long count = 1;
            for (int i = m.Count - 1; i >= 0; i--)
            {
                comp.localRadix[i] = (int)count;
                count *= sizes[m[i]];
            }
            if (count > ComponentWarnSize)
                Warn($"axes [{AxisNames(comp)}] are keyed together into {count} combinations; key fewer of them together.");
            comp.count = (int)System.Math.Min(count, int.MaxValue);
            list.Add(comp);
        }
        components = list.ToArray();
        AssignComponents(root);
    }

    string AxisNames(StateComponent comp)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < comp.axes.Length; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(axes[comp.axes[i]].axis);
        }
        return sb.ToString();
    }

    void LinkAxes(ImageSpriteTreeNode node, int[] parent)
    {
        if (node == null) return;
        if (node.IsGroup)
        {
            for (int i = 0; i < node.children.Count; i++) LinkAxes(node.children[i], parent);
            return;
        }
        if (node.stateCodes == null) return;
        var leafAxes = node.leafAxes;
        for (int i = 1; i < leafAxes.Length; i++) parent[Find(parent, leafAxes[i])] = Find(parent, leafAxes[0]);
        if (leafAxes.Length > 1 && leafAxes[leafAxes.Length - 1] >= overlayStart)
            Warn($"leaf [{node.id}] keys overlay axis [{axes[leafAxes[leafAxes.Length - 1]].axis}] together with another axis; an overlay leaf should key one overlay axis only.");
    }

    static int Find(int[] parent, int a)
    {
        while (parent[a] != a)
        {
            parent[a] = parent[parent[a]];
            a = parent[a];
        }
        return a;
    }

    void AssignComponents(ImageSpriteTreeNode node)
    {
        if (node == null) return;
        if (node.IsGroup)
        {
            for (int i = 0; i < node.children.Count; i++) AssignComponents(node.children[i]);
            return;
        }
        node.componentIndex = node.stateCodes != null && node.leafAxes.Length > 0 ? componentOfAxis[node.leafAxes[0]] : -1;
    }

    void Prepare(ImageSpriteTreeNode node, int inheritedMask, int inheritedZ)
    {
        if (node == null) return;
        int mask = inheritedMask;
        if (node.axes != null)
        {
            for (int i = 0; i < node.axes.Count; i++)
            {
                if (axisByName.TryGetValue(node.axes[i] ?? "", out int a)) mask |= 1 << a;
                else Warn($"node [{node.id}] lists unknown axis [{node.axes[i]}].");
            }
        }
        node.resolvedZ = node.z ?? inheritedZ;

        if (node.IsGroup)
        {
            for (int i = 0; i < node.children.Count; i++) Prepare(node.children[i], mask, node.resolvedZ);
            return;
        }

        bool hasInline = node.HasInlinePiece;
        node.neutralPiece = hasInline ? node.BuildInlinePiece() : null;
        if (node.states != null && node.states.Count > 0)
        {
            if (hasInline) Warn($"leaf [{node.id}] has both an inline piece and states; states win.");
            // first pass: every axis a key mentions is varied
            foreach (var kv in node.states)
            {
                var tokens = (kv.Key ?? "").Split('+');
                for (int t = 0; t < tokens.Length; t++)
                {
                    if (axisByValue.TryGetValue(tokens[t].Trim(), out int a)) mask |= 1 << a;
                }
            }
            SetLeafAxes(node, mask);
            var codes = new Dictionary<int, ImageSpriteTreePiece>();
            foreach (var kv in node.states)
            {
                int code = 0;
                bool ok = true;
                var tokens = (kv.Key ?? "").Split('+');
                for (int t = 0; t < tokens.Length; t++)
                {
                    string token = tokens[t].Trim();
                    if (!axisByValue.TryGetValue(token, out int a)) { Warn($"leaf [{node.id}] state key [{kv.Key}]: unknown state [{token}], key ignored."); ok = false; break; }
                    code += axes[a].order.IndexOf(token) * node.leafRadix[System.Array.IndexOf(node.leafAxes, a)];
                }
                if (!ok) continue;
                codes[code] = kv.Value ?? new ImageSpriteTreePiece { none = true };
            }
            if (!codes.ContainsKey(0)) Warn($"leaf [{node.id}] has no all-base state key; the base values of its axes draw nothing.");
            node.variedMask = mask;
            node.stateCodes = codes;
        }
        else if (mask != 0)
        {
            // declared axes without keys: only the base values are supported
            SetLeafAxes(node, mask);
            node.variedMask = mask;
            node.stateCodes = new Dictionary<int, ImageSpriteTreePiece> { { 0, node.neutralPiece ?? new ImageSpriteTreePiece { none = true } } };
        }
        else
        {
            node.variedMask = 0;
            node.stateCodes = null;
            node.leafAxes = null;
            node.leafRadix = null;
        }
    }

    /// <summary>The leaf's keyed axes in axis order, and the radix of each in the leaf's own key code (last axis 1).</summary>
    void SetLeafAxes(ImageSpriteTreeNode node, int mask)
    {
        int count = 0;
        for (int a = 0; a < axes.Count; a++) if ((mask & (1 << a)) != 0) count++;
        node.leafAxes = new int[count];
        node.leafRadix = new int[count];
        int i = 0;
        for (int a = 0; a < axes.Count; a++) if ((mask & (1 << a)) != 0) node.leafAxes[i++] = a;
        int r = 1;
        for (i = count - 1; i >= 0; i--)
        {
            node.leafRadix[i] = r;
            r *= sizes[node.leafAxes[i]];
        }
    }

    /// <summary>The leaf's key code for the given value per axis.</summary>
    static int LeafCode(ImageSpriteTreeNode leaf, int[] values)
    {
        int code = 0;
        for (int i = 0; i < leaf.leafAxes.Length; i++) code += values[leaf.leafAxes[i]] * leaf.leafRadix[i];
        return code;
    }

    public int AxisCount { get { return axes.Count; } }
    public string AxisName(int a) { return axes[a].axis; }
    public int AxisSize(int a) { return sizes[a]; }
    public string AxisValue(int a, int v) { return axes[a].order[v]; }
    public bool IsOverlayAxis(int a) { return a >= overlayStart; }
    public int AxisIndex(string name) { return axisByName.TryGetValue(name ?? "", out int a) ? a : -1; }

    /// <summary>
    /// Collects the matched leaves (sorted by z, ties in tree order) and fills state with the chosen value per axis and the
    /// supported combinations per component. Each component is decided on its own, axis by axis: clicked value if still
    /// possible, first passing default still possible, base, first possible. clicked: axis name -> value (debug panel).
    /// </summary>
    public void Resolve(List<string> tags, Character_Trainable c, Dictionary<string, string> clicked, List<ImageSpriteTreeNode> leaves,
        ImageSpriteDrawState state)
    {
        PrepareState(state);
        var values = state.values;
        var clickIdx = ClickIndices(clicked);
        tags = ApplyTagOverrides(tags, clickIdx);

        leaves.Clear();
        Collect(root, tags, c, leaves);
        SortByZ(leaves);

        for (int ci = 0; ci < components.Length; ci++)
        {
            var comp = components[ci];
            var supported = state.supported[ci];
            for (int lc = 0; lc < comp.count; lc++)
            {
                SetLocal(comp, lc, values);
                bool ok = true;
                for (int i = 0; i < leaves.Count; i++)
                {
                    var leaf = leaves[i];
                    if (leaf.componentIndex == ci && !leaf.stateCodes.ContainsKey(LeafCode(leaf, values))) { ok = false; break; }
                }
                supported[lc] = ok;
            }
            SetLocal(comp, Decide(comp, supported, clickIdx, tags, c), values);
        }
    }

    /// <summary>Sizes the state's arrays to this resolver (reused when they already fit).</summary>
    void PrepareState(ImageSpriteDrawState state)
    {
        if (state.owner == this && state.values != null && state.values.Length == axes.Count) return;
        state.owner = this;
        state.values = new int[axes.Count];
        state.supported = new bool[components.Length][];
        for (int ci = 0; ci < components.Length; ci++) state.supported[ci] = new bool[components[ci].count];
    }

    /// <summary>Clicked value index per axis; null = nothing clicked, -1 = axis not clicked.</summary>
    int[] ClickIndices(Dictionary<string, string> clicked)
    {
        if (clicked == null || clicked.Count == 0) return null;
        var idx = new int[axes.Count];
        for (int a = 0; a < axes.Count; a++)
            idx[a] = clicked.TryGetValue(axes[a].axis ?? "", out var value) ? axes[a].order.IndexOf(value) : -1;
        return idx;
    }

    /// <summary>Writes a component's local combination into values (its axes only).</summary>
    void SetLocal(StateComponent comp, int local, int[] values)
    {
        for (int i = 0; i < comp.axes.Length; i++)
        {
            int a = comp.axes[i];
            values[a] = (local / comp.localRadix[i]) % sizes[a];
        }
    }

    /// <summary>Local combination code of one component.</summary>
    int Decide(StateComponent comp, bool[] supported, int[] clickIdx, List<string> tags, Character_Trainable c)
    {
        int prefix = 0;
        for (int i = 0; i < comp.axes.Length; i++)
        {
            int a = comp.axes[i];
            int chosen = -1;
            // keep the clicked value when still possible (tag-override axes: the leaves were collected with its tags)
            if (clickIdx != null && clickIdx[a] >= 0 && IsPossible(comp, i, clickIdx[a], prefix, supported)) chosen = clickIdx[a];
            var defaults = axes[a].defaults;
            if (defaults != null)
            {
                for (int d = 0; d < defaults.Count && chosen < 0; d++)
                {
                    var rule = defaults[d];
                    if (rule == null) continue;
                    int v = axes[a].order.IndexOf(rule.state);
                    if (v >= 0 && IsPossible(comp, i, v, prefix, supported) && rule.Passes(tags, c)) chosen = v;
                }
            }
            for (int v = 0; v < sizes[a] && chosen < 0; v++)
            {
                if (IsPossible(comp, i, v, prefix, supported)) chosen = v;
            }
            if (chosen < 0) chosen = 0; // nothing supported at all (config warned at build)
            prefix += chosen * comp.localRadix[i];
        }
        return prefix;
    }

    /// <summary>Value index of axis a chosen at the draw that filled state; -1 = state is not from this resolver.</summary>
    public int ValueOf(ImageSpriteDrawState state, int a)
    {
        if (state == null || state.owner != this || a < 0 || a >= axes.Count) return -1;
        return state.values[a];
    }

    /// <summary>
    /// Debug state panel: the next (dir 1) or previous (dir -1) value of axis a that the draw supported, with the other axes
    /// of its component as drawn; -1 = no other value.
    /// </summary>
    public int StepValue(ImageSpriteDrawState state, int a, int dir)
    {
        if (state == null || state.owner != this || a < 0 || a >= axes.Count) return -1;
        int ci = componentOfAxis[a];
        var comp = components[ci];
        int pos = positionInComponent[a];
        int baseLocal = 0;
        for (int i = 0; i < comp.axes.Length; i++)
            if (i != pos) baseLocal += state.values[comp.axes[i]] * comp.localRadix[i];
        int size = sizes[a];
        int current = state.values[a];
        for (int k = 1; k < size; k++)
        {
            int v = ((current + dir * k) % size + size) % size;
            if (state.supported[ci][baseLocal + v * comp.localRadix[pos]]) return v;
        }
        return -1;
    }

    /// <summary>
    /// Axes with tagPrefix clicked to a non-base value: a copy of tags with the prefix tags replaced by the value.
    /// Returns tags itself when nothing is overridden.
    /// </summary>
    List<string> ApplyTagOverrides(List<string> tags, int[] clickIdx)
    {
        if (clickIdx == null) return tags;
        List<string> result = tags;
        for (int a = 0; a < axes.Count; a++)
        {
            string tagPrefix = axes[a].tagPrefix;
            if (string.IsNullOrEmpty(tagPrefix)) continue;
            int v = clickIdx[a];
            if (v <= 0) continue;
            if (result == tags) result = tags != null ? new List<string>(tags) : new List<string>();
            for (int i = result.Count - 1; i >= 0; i--)
            {
                if (result[i] != null && result[i].StartsWith(tagPrefix, System.StringComparison.Ordinal)) result.RemoveAt(i);
            }
            result.Add(axes[a].order[v]);
        }
        return result;
    }

    /// <summary>Some supported local combination has the component's axes before i as decided in prefix and value v on axis i.</summary>
    static bool IsPossible(StateComponent comp, int i, int v, int prefix, bool[] supported)
    {
        int step = comp.localRadix[i];
        int start = prefix + v * step;
        for (int k = 0; k < step; k++)
            if (supported[start + k]) return true;
        return false;
    }

    /// <summary>The piece a matched leaf draws for the chosen values; null = nothing.</summary>
    public ImageSpriteTreePiece PieceFor(ImageSpriteTreeNode leaf, ImageSpriteDrawState state)
    {
        if (leaf.stateCodes == null) return leaf.neutralPiece;
        return leaf.stateCodes.TryGetValue(LeafCode(leaf, state.values), out var piece) ? piece : null;
    }

    static bool Collect(ImageSpriteTreeNode node, List<string> tags, Character_Trainable c, List<ImageSpriteTreeNode> leaves)
    {
        if (node == null || !node.Passes(tags, c)) return false;
        if (!node.IsGroup)
        {
            leaves.Add(node);
            return true;
        }
        if (node.type == ImageSpriteGroupType.or)
        {
            for (int i = 0; i < node.children.Count; i++)
                if (Collect(node.children[i], tags, c, leaves)) return true;
            return false;
        }
        bool any = false;
        for (int i = 0; i < node.children.Count; i++)
            any |= Collect(node.children[i], tags, c, leaves);
        return any;
    }

    /// <summary>Stable insertion sort by resolvedZ (leaf counts are small).</summary>
    static void SortByZ(List<ImageSpriteTreeNode> leaves)
    {
        for (int i = 1; i < leaves.Count; i++)
        {
            var cur = leaves[i];
            int j = i - 1;
            while (j >= 0 && leaves[j].resolvedZ > cur.resolvedZ)
            {
                leaves[j + 1] = leaves[j];
                j--;
            }
            leaves[j + 1] = cur;
        }
    }
}
