using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Choice = Event.EventEntry.Options;
using CommandQuestion = Event.EventEntry.EventEntry_QuestionCommands;

/// <summary>One log question with local navigation. Only an event option can finish the question.</summary>
public sealed class scr_QuestionCommands : scr_menu_question
{
    public RectTransform Header, Navigation, LeftColumn, RightColumn, Preparation, ExtraOptions;
    public ScrollRect CommandScroll;
    public scr_SelectableText Direction, Back, Exit;

    const int SwapID = 1, BackID = 2, ExitID = 3;
    int nextID = ExitID + 1;
    readonly List<Row> rows = new List<Row>();
    bool reverse, canSwap;
    string from, to, directionLabel, entryLabel;

    sealed class Row
    {
        public bool reverse, preparation;
        public string page;
        public Choice choice;
        public string folder;
        public scr_SelectableText button;
    }

    public override void Initialize()
    {
        base.Initialize();
        Header.gameObject.SetActive(true);
        Text.gameObject.SetActive(true);
        Grid.gameObject.SetActive(false);
        BindControl(Direction, SwapID);
        BindControl(Back, BackID);
        BindControl(Exit, ExitID);
    }

    void BindControl(scr_SelectableText button, int id)
    {
        RegisterButton(id, button, new NavigationButton(this, id), button.transform.parent);
    }

    protected override void BuildOptions(EventInstance instance, Event.EventEntry.EventEntry_Question query)
    {
        var block = (CommandQuestion)query;
        entryLabel = block.label;
        SelfGroup.interactable = SelfGroup.blocksRaycasts = true;
        LeftColumn.gameObject.SetActive(true);
        RightColumn.gameObject.SetActive(true);
        CommandScroll.content.gameObject.SetActive(true);
        var choices = block.resolvedOptions ?? EventUtility.ExpandOptions(instance, block);
        var folders = new HashSet<(bool reverse, bool preparation, string folder)>();
        bool forward = false, backward = false, extras = false;
        foreach (var choice in choices)
        {
            if (!choice.isCommand)
            {
                var extra = AddOption(choice, ExtraOptions);
                if (choice.isDefaultCancel && defaultCancel == null) defaultCancel = extra;
                extras = true;
                continue;
            }

            forward |= !choice.commandReverse;
            backward |= choice.commandReverse;
            var page = choice.commandFolder ?? "";
            if (page.Length > 0 && folders.Add((choice.commandReverse, choice.commandPreparation, page)))
                rows.Add(new Row { reverse = choice.commandReverse, preparation = choice.commandPreparation, page = "", folder = page });
            rows.Add(new Row { reverse = choice.commandReverse, preparation = choice.commandPreparation, page = page, choice = choice });
        }

        if (block.commandGroups.Count > 0)
        {
            var first = block.commandGroups[0];
            from = EventUtility.ResolvePreviewActor(instance, first.template, first.doer)?.FullName ?? "";
            foreach (var group in block.commandGroups)
            {
                var key = group.doer == first.doer ? group.receiver : group.doer;
                var other = EventUtility.ResolvePreviewActor(instance, group.template, key);
                if (other == null) continue;
                to = other.FullName;
                break;
            }
        }
        canSwap = forward && backward;
        ExtraOptions.gameObject.SetActive(extras);
        Exit.gameObject.SetActive(defaultCancel != null);
        Navigation.gameObject.SetActive(rows.Count > 0);
        Direction.gameObject.SetActive(rows.Count > 0);
        ShowPage(!forward && backward, "");
    }

    Button_OptionBtn AddOption(Choice choice, RectTransform container)
    {
        var button = Instantiate(prefab_text_linkbutton, container, false).GetComponent<scr_SelectableText>();
        button.gameObject.SetActive(true);
        var validator = new Button_OptionBtn(this, button, evInstance, choice);
        RegisterButton(nextID++, button, validator, container);
        button.SetText(EventUtility.GetOptionText(evInstance, choice));
        options.Add(validator);
        return validator;
    }

    // Build each visited row once. Changing direction or opening a folder never expands or executes event options.
    public void ShowPage(bool reversed, string page)
    {
        reverse = reversed;
        directionLabel = string.IsNullOrEmpty(to) ? from ?? "" : LocalizeDictionary.QueryThenParse("qc_direction")
            .Replace("$from$", reversed ? to : from).Replace("$to$", reversed ? from : to);
        Back.gameObject.SetActive(page.Length > 0);
        int count = 0;
        bool preparation = false;
        foreach (var row in rows)
        {
            bool visible = row.reverse == reversed && row.page == page;
            if (row.button != null) row.button.gameObject.SetActive(visible);
            if (!visible) continue;
            preparation |= row.preparation;
            var parent = row.preparation ? Preparation : count++ % 2 == 0 ? LeftColumn : RightColumn;
            if (row.button != null) continue;
            if (row.choice != null)
            {
                row.button = AddOption(row.choice, parent).button;
            }
            else
            {
                row.button = Instantiate(prefab_text_linkbutton, parent, false).GetComponent<scr_SelectableText>();
                row.button.gameObject.SetActive(true);
                RegisterButton(nextID++, row.button, new NavigationButton(this, 0, row.folder), parent);
                row.button.SetText(LocalizeDictionary.QueryThenParse("qc_open_folder").Replace("$folder$", row.folder));
            }
        }
        Preparation.gameObject.SetActive(preparation);
        CommandScroll.gameObject.SetActive(count > 0);
        CommandScroll.enabled = true;
        CommandScroll.StopMovement();
        CommandScroll.content.anchoredPosition = Vector2.zero;
        ValidateAll();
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
            else InnerQuestion.NavigateCommands(optionID == SwapID ? !reverse : reverse, nav.Folder);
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
        return collector;
    }

    protected override void ClearOptions()
    {
        base.ClearOptions();
        rows.Clear();
        Exit.gameObject.SetActive(false);
        Navigation.gameObject.SetActive(false);
        CommandScroll.gameObject.SetActive(false);
        Preparation.gameObject.SetActive(false);
        ExtraOptions.gameObject.SetActive(false);
        Grid.gameObject.SetActive(true);
    }

    sealed class NavigationButton : ButtonValidator
    {
        readonly scr_QuestionCommands menu;
        readonly int id;
        public readonly string Folder;

        public NavigationButton(scr_QuestionCommands menu, int id, string folder = "") : base(menu)
        {
            this.menu = menu;
            this.id = id;
            Folder = folder;
        }

        public override bool IsButtonValid()
        {
            switch (id)
            {
                case SwapID:
                    menu.Direction.SetText(menu.directionLabel ?? "");
                    tooltip = menu.canSwap ? LocalizeDictionary.QueryThenParse("qc_swap_tooltip") : "";
                    return menu.canSwap && menu.Waiting;
                case BackID:
                    menu.Back.SetText("qc_back");
                    tooltip = LocalizeDictionary.QueryThenParse("qc_back_tooltip");
                    break;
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
