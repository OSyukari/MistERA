using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Choice = Event.EventEntry.Options;
using CommandQuestion = Event.EventEntry.EventEntry_QuestionCommands;

/// <summary>One log question with local navigation. Only an event option can finish the question.</summary>
public sealed class scr_QuestionCommands : scr_menu_question
{
    public RectTransform Header, Navigation, Preparation, ExtraOptions;
    public GridLayoutGroup CommandGrid;
    public scr_SelectableText Direction, Exit;

    const int SwapID = 1, ExitID = 3;
    int nextID = ExitID + 1;
    readonly List<scr_SelectableText> rows = new List<scr_SelectableText>();
    readonly List<scr_SelectableText> popupRows = new List<scr_SelectableText>();
    scr_childCOMs popup;
    bool reverse, canSwap;
    string directionLabel, entryLabel;

    public override void Initialize()
    {
        base.Initialize();
        Header.gameObject.SetActive(true);
        Text.gameObject.SetActive(true);
        Grid.gameObject.SetActive(false);
        RegisterButton(SwapID, Direction, new NavigationButton(this, SwapID), Direction.transform.parent);
        RegisterButton(ExitID, Exit, new NavigationButton(this, ExitID), Exit.transform.parent);
    }

    protected override void BuildOptions(EventInstance instance, Event.EventEntry.EventEntry_Question query)
    {
        var block = (CommandQuestion)query;
        entryLabel = block.label;
        SelfGroup.interactable = SelfGroup.blocksRaycasts = true;
        var choices = EventUtility.ExpandOptions(instance, block);
        foreach (var choice in choices)
        {
            if (choice.isCommand) continue;
            var extra = AddOption(choice, ExtraOptions, prefab_text_linkbutton);
            if (choice.isDefaultCancel && defaultCancel == null) defaultCancel = extra;
        }
        ExtraOptions.gameObject.SetActive(options.Count > 0);
        Exit.gameObject.SetActive(defaultCancel != null);
        DisplayDirection(block, choices, false);
    }

    internal void DisplayDirection(CommandQuestion block, List<Choice> choices, bool reversed)
    {
        ClosePopup();
        RemoveRows(rows);
        bool forward = choices.Exists(c => c.isCommand && !c.commandReverse);
        bool backward = choices.Exists(c => c.isCommand && c.commandReverse);
        reverse = backward && (reversed || !forward);
        canSwap = forward && backward;
        string from = "", to = "";
        if (block.commandGroups.Count > 0)
        {
            var first = block.commandGroups[0];
            from = EventUtility.ResolvePreviewActor(evInstance, first.template, first.doer)?.FullName ?? "";
            foreach (var group in block.commandGroups)
            {
                var key = group.doer == first.doer ? group.receiver : group.doer;
                var other = EventUtility.ResolvePreviewActor(evInstance, group.template, key);
                if (other == null) continue;
                to = other.FullName;
                break;
            }
        }
        directionLabel = string.IsNullOrEmpty(to) ? from : LocalizeDictionary.QueryThenParse("qc_direction")
            .Replace("$from$", reverse ? to : from).Replace("$to$", reverse ? from : to);
        Navigation.gameObject.SetActive(canSwap && (forward || backward));
        Direction.gameObject.SetActive(canSwap && (forward || backward));
        // Count choices per (preparation, folder) so 1-item folders flatten directly into action buttons
        var folderCounts = new Dictionary<(bool, string), int>();
        foreach (var choice in choices)
        {
            if (!choice.isCommand || choice.commandReverse != reverse || string.IsNullOrEmpty(choice.commandFolder)) continue;
            var fKey = (choice.commandPreparation, choice.commandFolder);
            folderCounts[fKey] = folderCounts.TryGetValue(fKey, out var n) ? n + 1 : 1;
        }
        var folders = new Dictionary<(bool, string), NavigationButton>();
        bool commands = false, preparation = false;
        foreach (var choice in choices)
        {
            if (!choice.isCommand || choice.commandReverse != reverse) continue;
            if (choice.commandPreparation) preparation = true;
            else commands = true;
            var parent = choice.commandPreparation ? Preparation : (RectTransform)CommandGrid.transform;
            if (string.IsNullOrEmpty(choice.commandFolder)
                || (folderCounts.TryGetValue((choice.commandPreparation, choice.commandFolder), out var fCount) && fCount <= 1))
            {
                rows.Add(AddOption(choice, parent, prefab_text_linkbutton).button);
                continue;
            }
            var key = (choice.commandPreparation, choice.commandFolder);
            if (!folders.TryGetValue(key, out var nav))
            {
                nav = new NavigationButton(this, 0, choice.commandFolder);
                folders.Add(key, nav);
                var button = Instantiate(prefab_text_linkbutton, parent, false).GetComponent<scr_SelectableText>();
                button.gameObject.SetActive(true);
                RegisterButton(nextID++, button, nav, parent);
                button.SetText(LocalizeDictionary.QueryThenParse("qc_open_folder").Replace("$folder$", nav.Folder));
                rows.Add(button);
            }
            nav.Choices.Add(choice);
        }
        CommandGrid.gameObject.SetActive(commands);
        Preparation.gameObject.SetActive(preparation);
        ValidateAll();
    }

    Button_OptionBtn AddOption(Choice choice, RectTransform container, RectTransform prefab)
    {
        var button = Instantiate(prefab, container, false).GetComponent<scr_SelectableText>();
        button.gameObject.SetActive(true);
        var validator = new Button_OptionBtn(this, button, evInstance, choice);
        RegisterButton(nextID++, button, validator, container);
        button.SetText(EventUtility.GetOptionText(evInstance, choice));
        options.Add(validator);
        return validator;
    }

    void RemoveRows(List<scr_SelectableText> buttons)
    {
        foreach (var button in buttons)
        {
            if (button == null) continue;
            if (button.Validator is Button_OptionBtn option) options.Remove(option);
            buttonsByID.Remove(button.optionID);
            validatorsByID.Remove(button.optionID);
            button.Validator.Destroy();
            button.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(button.gameObject);
            else DestroyImmediate(button.gameObject);
        }
        buttons.Clear();
    }

    void OpenFolder(NavigationButton folder, RectTransform anchor)
    {
        var manager = scr_System_CampaignManager.current.COMmanager;
        manager.OpenQuestionFolder(this, folder.Folder, anchor);
        popup = manager.childCOMPanel;
        foreach (var choice in folder.Choices)
        {
            var button = AddOption(choice, popup.comList, manager.buttonPrefab_COM).button;
            button.AttachOnRightClick(ClosePopup);
            popupRows.Add(button);
        }
        ValidateAll();
    }

    internal void ReleasePopup()
    {
        popup = null;
        RemoveRows(popupRows);
    }

    void ClosePopup()
    {
        if (popup != null && popup.questionOwner == this) popup.Active = false;
    }

    void OnDisable() => ClosePopup();

    void LateUpdate()
    {
        if (popup != null && !Waiting) ClosePopup();
    }

    bool Waiting => Active && InnerQuestion != null && !InnerQuestion.answered && evInstance != null &&
        evInstance.Status == EventStatus.waiting && evInstance.CurrentEntryLabel == entryLabel;

    public override void Notify(int optionID)
    {
        if (!Waiting || !buttonsByID.TryGetValue(optionID, out var button) || !button.gameObject.activeSelf) return;
        if (button.Validator is NavigationButton nav)
        {
            if (!nav.IsButtonValid()) return;
            if (optionID == ExitID) base.Notify(defaultCancel.button.optionID);
            else if (optionID == SwapID) InnerQuestion.SwapCommands(!reverse);
            else OpenFolder(nav, (RectTransform)button.transform);
        }
        else base.Notify(optionID);
    }

    protected override QuestionBoxCollector CaptureAnswer()
    {
        var collector = new QuestionBoxCollector { timestamp = scr_UpdateHandler.current.UpdateTime, message = Text.Text };
        foreach (var opt in options)
        {
            if (!opt.selected) continue;
            if (opt.button.transform.parent != ExtraOptions) collector.message += "\n" + directionLabel;
            collector.options.Add(new QuestionBoxCollector.QuestionBoxOptions(opt));
        }
        ClosePopup();
        return collector;
    }

    protected override void ClearOptions()
    {
        ClosePopup();
        RemoveRows(rows);
        base.ClearOptions();
        Exit.gameObject.SetActive(false);
        Navigation.gameObject.SetActive(false);
        CommandGrid.gameObject.SetActive(false);
        Preparation.gameObject.SetActive(false);
        ExtraOptions.gameObject.SetActive(false);
        Grid.gameObject.SetActive(true);
    }

    sealed class NavigationButton : ButtonValidator
    {
        readonly scr_QuestionCommands menu;
        readonly int id;
        public readonly string Folder;
        public readonly List<Choice> Choices;

        public NavigationButton(scr_QuestionCommands menu, int id, string folder = "") : base(menu)
        {
            this.menu = menu;
            this.id = id;
            Folder = folder;
            if (!string.IsNullOrEmpty(folder)) Choices = new List<Choice>();
        }

        public override bool IsButtonValid()
        {
            switch (id)
            {
                case SwapID:
                    menu.Direction.SetText(menu.directionLabel ?? "");
                    tooltip = menu.canSwap ? LocalizeDictionary.QueryThenParse("qc_swap_tooltip") : "";
                    return menu.canSwap && menu.Waiting;
                case ExitID:
                    menu.Exit.SetText("qc_exit");
                    tooltip = menu.defaultCancel?.Tooltip ?? "";
                    return menu.Waiting && menu.defaultCancel != null && menu.defaultCancel.IsButtonValid();
                default:
                    tooltip = LocalizeDictionary.QueryThenParse("qc_open_folder_tooltip");
                    break;
            }
            return menu.Waiting;
        }
    }
}
