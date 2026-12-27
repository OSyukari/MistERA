using UnityEngine;
using TMPro;

// Shared by the deck builder and the duel sidebar.
[DisallowMultipleComponent]
public sealed class DuelCardDetails : MonoBehaviour
{
    [System.Serializable]
    public struct Slot
    {
        [Tooltip("Hidden while the slot is empty.")]
        public GameObject root;
        public scr_HoverableText label;
    }

    [System.Serializable]
    public struct ListSlot
    {
        [Tooltip("Hidden while the list is empty.")]
        public GameObject root;
        [Tooltip("Heading for the rows.")]
        public scr_HoverableText heading;
        [Tooltip("Rows are added here.")]
        public RectTransform rows;
    }

    public Slot title, ids, typeData, stats, description;
    public ListSlot linkedCharacters, memberFields, referenceFields, parentCards, childCards;
    public scr_HoverableText duelEffect;
    public GameObject exclusionFields;

    void Awake()
    {
        description.label.GetComponent<TextMeshProUGUI>().OnPreRenderText += DrawHeaderRules;
    }

    // The TMP styles supply two colored hyphens and nonbreaking gaps. Stretch only
    // those glyphs after layout, so the rules never contribute to preferred width.
    public static void DrawHeaderRules(TMP_TextInfo info)
    {
        var label = info.textComponent;
        string source = label.text;
        if (string.IsNullOrEmpty(source) || !source.Contains("<style=")) return;
        var rect = label.rectTransform.rect;
        for (int i = 0; i < info.lineCount; i++)
        {
            var line = info.lineInfo[i];
            if (line.visibleCharacterCount < 2) continue;
            var first = info.characterInfo[line.firstVisibleCharacterIndex];
            var last = info.characterInfo[line.lastVisibleCharacterIndex];
            // TMP maps inserted glyphs to their source style tags. Leave literal hyphens alone.
            // A long title may wrap, leaving its two rules on different lines.
            if (first.character == '-' && first.stringLength > 1)
                Extend(first, rect.xMin + label.margin.x, true);
            if (last.character == '-' && last.stringLength > 1)
                Extend(last, rect.xMax - label.margin.z, false);
        }

        void Extend(TMP_CharacterInfo glyph, float edge, bool left)
        {
            var mesh = info.meshInfo[glyph.materialReferenceIndex];
            int start = glyph.vertexIndex + (left ? 0 : 2);
            for (int v = start; v < start + 2; v++)
            {
                mesh.vertices[v].x = edge;
                mesh.colors32[v].a = 0;
            }
        }
    }
}
