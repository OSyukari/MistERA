using System.Collections.Generic;
using CombatBoard;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The middle column: every action of the round in the order it happens</summary>
public class initScript_BoardOrder : MonoBehaviour
{
    public scr_HoverableText title, notes, ends, hint;
    public ScrollRect scroll;
    public RectTransform blockList;
    public prefab_BoardBlock prefab_block;

    readonly List<prefab_BoardBlock> blocks = new List<prefab_BoardBlock>();
    string centred = "";
    public void Restart() { centred = ""; }

    public void Draw(scr_Canvas_BoardCombat board, BoardScreen s)
    {
        title.Show($"{s.TitleOrder}  <size=80%>{BoardCanvasUtility.Paint(s.Round, "dim")}</size>");
        notes.Show(string.Join("\n", s.Notes));
        prefab_BoardRow hot = null;
        for (int i = 0; i < s.Blocks.Count; i++)
        {
            var found = BoardCanvasUtility.Item(blocks, i, prefab_block, blockList).Draw(board, s.Blocks[i]);
            if (found != null) hot = found;
        }
        BoardCanvasUtility.Trim(blocks, s.Blocks.Count);
        ends.Show(s.Ends.Count == 0 ? "" : $"<b>{s.EndsTitle}</b>\n{string.Join("\n", s.Ends)}");
        hint.Show(BoardCanvasUtility.Paint(s.Hint, "dim"));

        string key = hot != null ? hot.Command + s.Round : "";
        if (key == centred) return;
        centred = key;
        if (hot != null) BoardCanvasUtility.Centre(scroll, (RectTransform)hot.transform);
    }
}
