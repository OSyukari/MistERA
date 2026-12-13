using System;
using UnityEngine;

public partial class scr_MenuCanvas_NewGame
{
    public RectTransform prefab_menuCanvas_Inheritance;
    [SerializeField] private scr_newgame_charaselect inheritanceRow;
    private scr_MenuCanvas_Inheritance inheritancePanel;
    private CampaignInheritance inheritance;

    private static string InheritText(string english, string chinese)
        => LocalizeDictionary.Instance.Index.cachedLang == "zh-cn" ? chinese : english;

    private static string InheritTitle => InheritText("Inheritance", "存档继承");

    private void InitializeInheritance()
    {
        inheritanceRow.title.SetText(InheritTitle + ":");
        var option = inheritanceRow.option;
        option.optionID = 1001;
        RegisterFixedButton(option, new SelectInheritanceButton(this));
        option.Hover.UseButtonBounds = true;
        // Let the selector's flexible column take only the space left after the title and clear button.
        var layout = option.GetComponent<UnityEngine.UI.LayoutElement>();
        layout.minWidth = 0;
        layout.preferredWidth = 0;
        var filename = option.Text;
        filename.enableAutoSizing = false;
        filename.fontSize = filename.fontSizeMax;
        filename.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        filename.overflowMode = TMPro.TextOverflowModes.Ellipsis;
        RegisterFixedButton(inheritanceRow.clearSelection, new ClearInheritanceButton(this));
        inheritanceRow.clearSelection.SetText(" x ");
    }

    private sealed class SelectInheritanceButton : ButtonValidator
    {
        private string page = "";

        public SelectInheritanceButton(scr_MenuCanvas_NewGame menu) : base(menu) { }

        public void SetPage(string text)
        {
            page = text;
            IsButtonValid();
        }

        public override bool IsButtonValid()
        {
            bool hasPlayer = ((scr_MenuCanvas_NewGame)parent).c != null;
            state = hasPlayer ? ButtonValidator_States.Valid : ButtonValidator_States.Invalid;
            tooltip = hasPlayer ? page : InheritText("Select a player character first.", "请先选择玩家角色。");
            return hasPlayer;
        }
    }

    private sealed class ClearInheritanceButton : ButtonValidator, I_ButtonClickable
    {
        private readonly scr_MenuCanvas_NewGame menu;

        public ClearInheritanceButton(scr_MenuCanvas_NewGame menu) : base(menu)
        {
            this.menu = menu;
            tooltip = InheritText("Clear selection and keep the save file.", "清除选择，保留存档文件。");
        }

        public override bool IsButtonValid()
        {
            bool selected = menu.inheritance != null;
            state = selected ? ButtonValidator_States.Valid : ButtonValidator_States.Invalid;
            return selected;
        }

        public void OnClickButton() => menu.OnInheritanceClosed(null);
    }

    private void RefreshInheritance()
    {
        var option = inheritanceRow.option;
        option.SetText(inheritance == null ? InheritText("Select save", "选择存档") :
            System.IO.Path.GetFileName(inheritance.Path));
        inheritanceRow.clearSelection.Validate();
        var lines = new System.Collections.Generic.List<string>();
        try
        {
            if (inheritance != null && c != null)
                lines.Add(inheritance.Preview(BuildStartSelection(), c, compact: true));
            else if (c != null)
                lines.Add(InheritText("Choose a save with at least 30 days of play.", "请选择已游玩至少30天的存档。"));
        }
        catch (Exception error)
        {
            lines.Add(CampaignInheritance.ErrorMessage(error));
        }
        if (c != null && inheritance != null) lines.Add(System.IO.Path.GetFileName(inheritance.Path));
        var validator = (SelectInheritanceButton)option.Validator;
        // Validation runs again after every New Game click. Keep the current page on the validator.
        InheritanceTooltip.Bind(option.Hover, lines, validator.SetPage);
        option.Validate();
    }

    private bool CheckInheritanceBeforeStart(CampaignStartSelection selection)
    {
        if (inheritance == null) return true;
        string problem;
        try { problem = inheritance.Validate(selection, c); }
        catch (Exception error) { problem = CampaignInheritance.ErrorMessage(error); }
        if (string.IsNullOrEmpty(problem)) return true;
        OpenInheritance(problem);
        return false;
    }

    private void OpenInheritance(string error = null)
    {
        if (c == null || inheritancePanel != null) return;
        inheritancePanel = scr_System_SceneManager.current
            .LoadCanvasIntoScene(prefab_menuCanvas_Inheritance, SelfRect)
            .GetComponent<scr_MenuCanvas_Inheritance>();
        inheritancePanel.InitializeWithArguments(BuildStartSelection(), c, OnInheritanceClosed, error);
    }

    private void OnInheritanceClosed(CampaignInheritance confirmed)
    {
        inheritancePanel = null;
        inheritance = confirmed;
        RefreshInheritance();
    }
}
