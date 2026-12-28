using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class scr_menu_question : scr_Menu
{

    public scr_HoverableText Text;
    public GridLayoutGroup Grid;
    public scr_QuestionCommands CommandsPrefab;

    public CanvasGroup SelfGroup;
    public Image SelfImage;

    float preferredLen = 0;


    public Message_Question InnerQuestion = null;

    scr_panel_logs logs;
    bool _active = true;
    public bool Active 
    { 
        get
        {
            return _active;
        }
        set
        {
            _active = value;
            if (!_active)
            {
                SelfImage.color = scr_System_CentralControl.current.DisplaySetting.TextColor_transparent;
                SelfGroup.blocksRaycasts = false;
                SelfGroup.interactable = false;
            }
        }
    }

    public List<Button_OptionBtn> options = new List<Button_OptionBtn>();
    public EventInstance evInstance = null;

    Dictionary<string, string> replaceStrings = null;
    public void InitializeWithArgs(Canvas mainCanvas, EventInstance instance, Event.EventEntry.EventEntry_Question query, scr_panel_logs logs)
    {
        if (!initialized) Initialize();
        this.logs = logs;
        this.evInstance = instance;
        SetCanvas(mainCanvas, true);
        this.Text.SetText(UtilityEX.ParseEventEntry(instance, query.question));
        SelfImage.color = scr_System_CentralControl.current.DisplaySetting.BackgroundColor_Transparent.Color;
        BuildOptions(instance, query);
        ValidateAll();
        scr_UpdateHandler.current.InvokeEventStatus(EventStatus.waiting, true);

        if (defaultCancel != null && logs != null)
        {
            promptShownTime = Time.unscaledTime;
            logs.Observer_OnClick += OnClick;
        }
    }

    protected virtual void BuildOptions(EventInstance instance, Event.EventEntry.EventEntry_Question query)
    {
        foreach (var option in EventUtility.ExpandOptions(instance, query.options, query.loadOptionsKey, query.loadOptionsResults))
        {
            var button = Instantiate(prefab_text_linkbutton).GetComponent<scr_SelectableText>();
            RegisterButton(option.GetHashCode(), button, new Button_OptionBtn(this, button, instance, option));
            preferredLen = Math.Max(preferredLen, button.GetComponent<TMP_Text>().preferredWidth);
            button.SetText(EventUtility.GetOptionText(instance, option));
            if (option.isDefaultCancel && defaultCancel == null) defaultCancel = button.Validator as Button_OptionBtn;

            this.options.Add(button.Validator as Button_OptionBtn);
        }
    }
    
    public void InitializeWithArgs(Canvas mainCanvas, QuestionBoxCollector collect, scr_panel_logs logs, Dictionary<string, string> replaceStrings = null)
    {
        if (!initialized) Initialize();
        this.logs = logs;
        this.replaceStrings = replaceStrings;
        SetCanvas(mainCanvas, true);

        var cmes = collect.message;
        if (this.replaceStrings != null)
        {
            foreach(var kvp in this.replaceStrings)
            {
                cmes = cmes.Replace(kvp.Key, kvp.Value);
            }
        }

        this.Text.SetText(cmes);
        foreach (var option in collect.options)
        {
            var button = Instantiate(prefab_text_link).GetComponent<scr_HoverableText>();
            button.transform.SetParent(this.Grid.transform, false);
            preferredLen = Math.Max(preferredLen, button.GetComponent<TMP_Text>().preferredWidth);

            var optext = option.message;
            if (this.replaceStrings != null)
            {
                foreach (var kvp in this.replaceStrings)
                {
                    optext = optext.Replace(kvp.Key, kvp.Value);
                }
            }

            button.SetText(Utility.WrapTextColor(optext, option.selected ? scr_System_CentralControl.current.DisplaySetting.TextColor_neutral.Color : scr_System_CentralControl.current.DisplaySetting.TextColor_disabled.Color));
            button.SetExternalTooltip(option.tooltip);
        }
        this.Active = false;
    }

    public override void Initialize()
    {
        base.Initialize();
    }

    public override void ValidateAll()
    {
        base.ValidateAll();
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        if (this.defaultCancel != null && logs != null) logs.Observer_OnClick -= OnClick;
    }

    private float promptShownTime = 0f;
    private const float RightClickCancelGraceSeconds = 0.4f;

    protected void OnClick(PointerEventData pointer)
    {
        if (defaultCancel == null || logs == null) return;
        if (pointer.button != PointerEventData.InputButton.Right) return;
        if (Time.unscaledTime - promptShownTime < RightClickCancelGraceSeconds) return;
        if (!defaultCancel.IsButtonValid()) return;
        Notify(defaultCancel.button.optionID);
    }

    protected Button_OptionBtn defaultCancel = null;

    public override void Notify(int optionID)
    {
        //Debug.Log("Parent Notified ! [" + optionID + "]");
        ButtonValidator validator = validatorsByID[optionID];
        I_ButtonClickable button = validator as I_ButtonClickable;
        if (button != null)
        {
            button.OnClickButton();
        }
        else
        {
            switch (optionID)
            {
                default: break;
            }
        }
        ValidateAll();
    }

    protected void RegisterButton(int optionID, scr_SelectableText button, ButtonValidator validator, Transform container = null)
    {
        optionID = AssertUniqueHash(optionID);
        button.transform.SetParent(container != null ? container : Grid.transform, false);

        button.Initialize(this, validator);
        button.optionID = optionID;
        buttonsByID.Add(button.optionID, button);
        validatorsByID.Add(button.optionID, button.Validator);
        button.Validate();
    }

    protected virtual QuestionBoxCollector CaptureAnswer() => new QuestionBoxCollector(this);

    public QuestionBoxCollector FinalizeQuestion()
    {
        var box = CaptureAnswer();
        scr_System_CampaignManager.current.FinalizeLog_Question(box, evInstance == null || evInstance.Self == null ? null : evInstance.Self.CurrentRoom);
        return box;
    }

    /// <summary>
    /// Destroys this box's currently-live interactive option buttons, so it can be re-initialized
    /// (e.g. into the read-only "answered" rendering via ShowAnswered) without leftover stale buttons.
    /// </summary>
    protected virtual void ClearOptions()
    {
        if (defaultCancel != null && logs != null) logs.Observer_OnClick -= OnClick;
        foreach (var opt in options)
        {
            if (opt.button != null) Destroy(opt.button.gameObject);
        }
        options.Clear();
        buttonsByID.Clear();
        validatorsByID.Clear();
        defaultCancel = null;
    }

    QuestionBoxCollector pendingAnsweredCollector = null;

    /// <summary>
    /// Called on the sibling of whichever box just answered this question (see Message_Question.ResolveSibling),
    /// so it reflects the same chosen answer read-only instead of remaining live/clickable with stale state.
    /// Does NOT re-render synchronously: this is invoked from deep inside the OTHER box's click handler
    /// (which can itself be re-entrantly advancing the event / destroying and rebuilding log entries via
    /// scr_panel_logs.AnimateOneStep), so touching Grid/layout/TMP APIs on this box right now can hit a
    /// half-destroyed object. Instead, just remember the collector and apply it lazily on the next Update
    /// tick, once the current call stack has fully unwound.
    /// </summary>
    public void ShowAnswered(QuestionBoxCollector collector)
    {
        pendingAnsweredCollector = collector;
    }

    protected void Update()
    {
        if (pendingAnsweredCollector == null) return;
        var collector = pendingAnsweredCollector;
        pendingAnsweredCollector = null;
        ClearOptions();
        InitializeWithArgs(m_Canvas, collector, logs);
    }


    protected override void Awake()
    {
        base.Awake();
        //this.sourceFaction = null;
        button_alwaysValid = new ButtonValidator_AlwaysTrue(this);
    }

    public class Button_OptionBtn : ButtonValidator, I_ButtonClickable
    {
        new scr_menu_question parent;
        public scr_SelectableText button;
        Event.EventEntry.EventEntry_Question.Options option;
        EventInstance instance;
        public bool selected = false;
        /// <summary>
        /// Attach a custom validator, isbuttonvalid check validator, onclick apply validator
        /// </summary>
        /// <param name="parent"></param>
        public Button_OptionBtn(scr_menu_question parent, scr_SelectableText button, EventInstance instance, Event.EventEntry.EventEntry_Question.Options option) :base(parent)
        {
            this.parent = parent;
            this.button = button;
            this.instance = instance;
            this.option = option;

            var tooltip1 = option.option + "_tooltip";
            var tooltip2 = LocalizeDictionary.QueryThenParse(tooltip1, tooltip1);
            if (tooltip2 != tooltip1) this.tooltip += tooltip2;

            string optionDetail = "";
            if (option.tooltip != "")
            {
                if (instance.AppendStrings.ContainsKey(option.tooltip)) optionDetail = String.Join("\n", instance.AppendStrings[option.tooltip]);
                else optionDetail = option.tooltip;
            }

            string disabledPrefix = "";
            if (!string.IsNullOrEmpty(option.disabledReasonText)) disabledPrefix = option.disabledReasonText;
            else if (!string.IsNullOrEmpty(option.disabledReasonKey)) disabledPrefix = LocalizeDictionary.QueryThenParse(option.disabledReasonKey);

            if (!string.IsNullOrEmpty(disabledPrefix))
            {
                if (string.IsNullOrEmpty(optionDetail)) disabledPrefix = disabledPrefix.TrimEnd('：', ':');
                this.tooltip += (this.tooltip.Length > 0 ? "\n" : "") + disabledPrefix;
            }
            if (!string.IsNullOrEmpty(optionDetail))
                this.tooltip += (this.tooltip.Length > 0 ? "\n" : "") + optionDetail;

            // the packages this option runs: acceptance, DC and permission consequence, built now like a command button
            var apPreview = EventUtility.BuildAPPreviewTooltip(instance, option);
            if (apPreview.Length > 0) this.tooltip += (this.tooltip.Length > 0 ? "\n" : "") + apPreview;

            if (option.isDefaultCancel) this.tooltip += (this.tooltip.Length > 0 ? "\n":"") + LocalizeDictionary.QueryThenParse("event_isDefaultCancel_tooltip");
            // authored reason for a fixed option whose conditions currently fail
            if (string.IsNullOrEmpty(disabledPrefix) && !string.IsNullOrEmpty(option.invalidTooltip) && !EventUtility.isValid(option, instance))
                this.tooltip += (this.tooltip.Length > 0 ? "\n" : "") + LocalizeDictionary.QueryThenParse(option.invalidTooltip);
            this.tooltip = UtilityEX.ParseEventEntry(instance, this.tooltip);
        }

        public override bool IsButtonValid()
        {
            if (selected) return true;
            if (parent.InnerQuestion != null && parent.InnerQuestion.answered) return false;
            return parent.Active && EventUtility.isValid( option,instance);
        }

        public void OnClickButton()
        {
            if (parent.InnerQuestion != null && parent.InnerQuestion.answered) return;
            if (parent is scr_QuestionCommands && (!parent.Active || !IsButtonValid())) return;
            if ((option.RunsAP || option.isCommand) && !EventUtility.CanSelectOption(instance, option)) return;
            if (!selected)
            {
                if (parent.InnerQuestion != null) parent.InnerQuestion.answered = true;
                parent.Active = false;
                selected = true;
                var collector = parent.FinalizeQuestion();
                scr_UpdateHandler.current.InvokeEventStatus(EventStatus.running, true);
                EventUtility.Execute(instance, option, true);// option.Execute(instance, true);
                parent.InnerQuestion?.ResolveSibling(parent, collector);
            }
        }
    }
}
