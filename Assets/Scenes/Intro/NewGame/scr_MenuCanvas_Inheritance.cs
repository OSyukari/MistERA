using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class scr_MenuCanvas_Inheritance : scr_Menu
{
    [SerializeField] private Image background;
    [SerializeField] private TextMeshProUGUI title, heading, detailTemplate;
    [SerializeField] private RectTransform saves, preview;
    [SerializeField] private scr_SelectableText confirm, cancel, remove;
    [SerializeField] private scr_SelectableText general, sexual, relationships, inventory;
    [SerializeField] private scr_SelectableText saveRowPrefab;

    private static string InheritText(string english, string chinese)
        => LocalizeDictionary.Instance.Index.cachedLang == "zh-cn" ? chinese : english;

    public override void Notify(int optionID)
    {
        if (validatorsByID.TryGetValue(optionID, out var validator) && validator is InheritanceAction action)
            action.OnClickButton();
        if (onSelfExit != null) ValidateAll();
    }

    public void InitializeWithArguments(CampaignStartSelection selection, Character_Trainable player,
        Action<CampaignInheritance> finished, string error = null)
    {
        var settings = scr_System_CentralControl.current;
        background.color = settings.DisplaySetting.BackgroundColor_Opaque.Color;
        foreach (var label in new[] { heading, title, detailTemplate })
        {
            label.font = settings.Font;
            label.color = settings.DisplaySetting.TextColor_neutral.Color;
        }
        heading.text = InheritText("Inheritance   /   30 days required", "存档继承   /   至少30天");

        // Edit a cached source in place. An external dismiss counts as cancellation too.
        var original = selection.inheritance;
        var draft = original;
        var result = original;
        bool accepted = false;
        bool oldGeneral = original?.General ?? false, oldSexual = original?.Sexual ?? false;
        bool oldRelations = original?.Relationships ?? false, oldInventory = original?.Inventory ?? false;
        onSelfExit = () =>
        {
            if (!accepted && original != null)
            {
                original.General = oldGeneral;
                original.Sexual = oldSexual;
                original.Relationships = oldRelations;
                original.Inventory = oldInventory;
            }
            finished(result);
        };

        scr_SelectableText selectedRow = null;
        var toggles = new List<(scr_SelectableText button, Func<bool> active)>();
        Bind(confirm, InheritText("Confirm inheritance", "确认继承"), Confirm);
        Bind(cancel, InheritText("Cancel", "取消"), Close);
        Bind(remove, InheritText("Remove inheritance", "取消继承设置"), () => { result = null; Close(); });
        remove.gameObject.SetActive(original != null);

        AddToggle(general, InheritText("General experience", "一般经验"),
            () => draft.General, () => draft.General = !draft.General);
        AddToggle(sexual, InheritText("Sexual experience and firsts", "性经验与初次记录"),
            () => draft.Sexual, () => draft.Sexual = !draft.Sexual);
        AddToggle(relationships, InheritText("Relationship scores", "关系数值"),
            () => draft.Relationships, () => draft.Relationships = !draft.Relationships);
        AddToggle(inventory, InheritText("Faction inventory", "势力库存"),
            () => draft.Inventory, () => draft.Inventory = !draft.Inventory);

        try
        {
            var sources = CampaignInheritance.ListSources();
            if (sources.Count == 0)
                AddDetail(saves, InheritText("No saves found.", "未找到存档。"));
            foreach (var source in sources)
            {
                bool valid = string.IsNullOrEmpty(source.Error);
                var row = Instantiate(saveRowPrefab, saves, false);
                row.optionID = AssertUniqueHash(row.GetHashCode());
                if (row.optionID == -1) row.optionID = AssertUniqueHash(8);
                Bind(row, valid ? source.Label : source.Label + "\n" + source.Error,
                    () => SelectSource(source, row), source.Error, valid);
                if (valid && source.Path == original?.Path)
                {
                    selectedRow = row;
                    row.Toggle(true, true);
                }
            }
        }
        catch (Exception ex)
        {
            AddDetail(saves, CampaignInheritance.ErrorMessage(ex));
        }
        Redraw(error);
        ValidateAll();

        void Close() => scr_System_SceneManager.current.UnloadLastCanvasFromScene(typeof(scr_MenuCanvas_Inheritance));

        void SelectSource(InheritanceSource source, scr_SelectableText row)
        {
            if (selectedRow != null) selectedRow.Toggle(true, false);
            selectedRow = null;
            try { draft = CampaignInheritance.Read(source.Path); }
            catch (Exception ex)
            {
                draft = null;
                // The fast header scan cannot detect damage further down the file.
                ((InheritanceAction)row.Validator).Disable(CampaignInheritance.ErrorMessage(ex));
                row.SetText(source.Label + "\n" + InheritText("Cannot read progression", "无法读取进度"));
                Redraw(CampaignInheritance.ErrorMessage(ex));
                return;
            }
            selectedRow = row;
            row.Toggle(true, true);
            Redraw();
        }

        void Confirm()
        {
            if (draft == null) return;
            string problem;
            try { problem = draft.Validate(selection, player); }
            catch (Exception ex) { problem = CampaignInheritance.ErrorMessage(ex); }
            if (string.IsNullOrEmpty(problem))
            {
                accepted = true;
                result = draft;
                Close();
            }
            else Redraw(problem);
        }

        void Redraw(string problem = null)
        {
            title.text = draft?.Label ?? InheritText("Preview", "继承预览");
            foreach (var toggle in toggles)
            {
                bool on = draft != null && toggle.active();
                toggle.button.Toggle(true, on);
                ((InheritanceAction)toggle.button.Validator).Available = draft != null;
            }
            ClearPreview();
            if (draft == null)
                AddDetail(preview, InheritText("Select a save to preview this campaign.", "请选择存档以预览可继承的内容。"));
            else
            {
                try { draft.Preview(selection, player, AddPreviewRow); }
                catch (Exception ex)
                {
                    ClearPreview();
                    problem = CampaignInheritance.ErrorMessage(ex);
                }
            }
            if (!string.IsNullOrEmpty(problem))
                AddDetail(preview, problem).transform.SetAsFirstSibling();
            ((InheritanceAction)confirm.Validator).Available = draft != null && draft.Applicable && string.IsNullOrEmpty(problem);
            LayoutRebuilder.ForceRebuildLayoutImmediate(preview);
            preview.anchoredPosition = new Vector2(preview.anchoredPosition.x, 0);
        }

        void AddToggle(scr_SelectableText button, string label, Func<bool> active, System.Action flip)
        {
            Bind(button, label, () => { flip(); Redraw(); });
            toggles.Add((button, active));
        }
    }

    private void Bind(scr_SelectableText button, string label, System.Action click,
        string hint = null, bool enabled = true)
    {
        var validator = new InheritanceAction(this, click, hint, enabled);
        button.SetTextPreInit(label);
        button.Initialize(this, validator);
        buttonsByID.Add(button.optionID, button);
        validatorsByID.Add(button.optionID, validator);
    }

    private sealed class InheritanceAction : ButtonValidator, I_ButtonClickable
    {
        public bool Available;
        private readonly System.Action click;

        public InheritanceAction(scr_Menu menu, System.Action click, string hint, bool enabled) : base(menu)
        {
            this.click = click;
            tooltip = hint ?? "";
            Available = enabled;
        }

        public override bool IsButtonValid()
        {
            state = Available ? ButtonValidator_States.Valid : ButtonValidator_States.Invalid;
            return Available;
        }

        public void Disable(string reason)
        {
            tooltip = reason;
            Available = false;
        }

        public void OnClickButton() { if (Available) click(); }
    }

    private TextMeshProUGUI AddDetail(RectTransform host, string text)
    {
        var label = Instantiate(detailTemplate, host, false);
        label.text = text;
        label.gameObject.SetActive(true);
        return label;
    }

    private void AddPreviewRow(string text, List<string> lines)
    {
        var label = AddDetail(preview, text);
        if (lines == null || lines.Count == 0) return;
        label.raycastTarget = true;
        var hover = label.gameObject.AddComponent<scr_HoverableText>();
        hover.SetText(text);
        InheritanceTooltip.Bind(hover, lines);
    }

    private void ClearPreview()
    {
        foreach (Transform old in preview)
        {
            if (old == detailTemplate.transform) continue;
            old.gameObject.SetActive(false);
            Destroy(old.gameObject);
        }
    }
}
