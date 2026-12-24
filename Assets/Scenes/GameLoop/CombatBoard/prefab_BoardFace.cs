using UnityEngine;

/// <summary>Icon of a character, or their first letter while there is none</summary>
public class prefab_BoardFace : MonoBehaviour
{
    public scr_HoverableText letter;
    public scr_CharIconBox icon;

    static readonly Color32 letterColor = new Color32(34, 37, 44, 255), clear = new Color32(0, 0, 0, 0);
    Character_Trainable shown = null;

    /// <summary>chara = null: only the letter</summary>
    public void Draw(Character_Trainable chara, string text)
    {
        letter.SetText(text);
        if (icon.gameObject.activeSelf != (chara != null)) icon.gameObject.SetActive(chara != null);
        if (chara == shown) return;
        shown = chara;
        if (chara != null) icon.BindCardIcon(chara);
        LateUpdate();
    }
    /// <summary>Icons load over several frames, and characters without one get a transparent picture</summary>
    void LateUpdate()
    {
        bool picture = shown != null && icon.picture.enabled && icon.picture.sprite != null && icon.picture.sprite != SpriteAsset.transparent;
        letter.SetColor(picture ? clear : letterColor);
    }
}
