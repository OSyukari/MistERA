using Newtonsoft.Json;

/// <summary>
/// A folder button in the command panel (Docs/Heat/Plan_HeatApproach.md §5.1): never executable itself, clicking it opens
/// the child panel with its members. Authored folders list the commands naming them in COM.comFolder (linked in
/// Index_COM.LateInitialize - COM.FolderCOM, not ParentCOM, so a member keeps its own parent's inheritance, kojo and
/// comTags); COM_ItemFolder builds one per item instead. Unlike a hidden parent, it keeps its own button while it has
/// members, and every folder button reads "name+" (scr_panel_COMmanager).
/// </summary>
public class COM_Folder : COM
{
    [JsonIgnore] public override bool isHiddenParent { get { return false; } }
    [JsonIgnore] public override bool isValid { get { return childCOMs.Count > 0; } }
}
