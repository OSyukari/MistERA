using UnityEngine;

/// <summary>
/// Reusable group block for the wardrobe editor (e.g. "Inner - Torso" in Available Clothing,
/// or "Added pieces" / "Inherited pieces" in the Equipped Gear list).
/// </summary>
public class scr_WardrobeGroupBlock : MonoBehaviour
{
    public scr_HoverableText header;
    public RectTransform itemsContainer;

    public bool IsConfigured => header != null && itemsContainer != null;

    public void InitializeData(string title)
    {
        if (header != null) header.SetText(title);
    }
}
