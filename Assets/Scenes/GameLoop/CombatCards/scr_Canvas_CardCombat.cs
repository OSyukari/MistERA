using System.Collections;
using CombatBoard;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The screen of the card combat. Draws the CardScreen of a CardSession and sends back the Command of what was clicked, the same way as
/// scr_Canvas_BoardCombat. No rules in here: those are in Assets/Scripts/Combat/Cards.
/// </summary>
public class scr_Canvas_CardCombat : scr_Menu, IPointerClickHandler
{
    public Image background;
    public initScript_CardField field;
    public initScript_CardTeam allies, enemies;
    public initScript_CardTimeline timeline;
    public initScript_CardHand hand;
    public scr_SelectableText btn_exit, btn_auto, btn_clear, btn_undo, btn_go, btn_resolve;

    CardFight fight = null;
    public CardFight Fight { get { return fight; } }

    /// <summary>Command of the canvas itself, the session does not know it</summary>
    const string Leave = "leave";
    /// <summary>Seconds the pointer has to rest on something before its preview is worked out</summary>
    const float HoverDelay = 0.03f;

    readonly UiButton exit = new UiButton { Text = "X", Command = Leave }, close = new UiButton { Command = Leave };
    /// <summary>Command under the pointer, and the one the preview on screen belongs to</summary>
    string pointed = "", previewed = "";
    float pointedAt = 0;

    protected override void Awake()
    {
        base.Awake();
        m_Canvas.overrideSorting = true;
    }

    public void InitializeWithArgument(CardFight fight)
    {
        if (!initialized) Initialize();
        this.fight = fight;
        pointed = previewed = "";
        close.Text = LocalizeDictionary.QueryThenParse("card_ui_leave");
        if (fight.backgroundImgPath != "") StartCoroutine(LoadBackground(fight.backgroundImgPath));
        Draw();
    }

    IEnumerator LoadBackground(string path)
    {
        if (!scr_System_CentralControl.current.GetSprite(path, out var sprite))
        {
            Texture2D loaded = null;
            yield return AssetsLoader.LoadTextureCoroutine(path, texture => loaded = texture);
            if (loaded == null) yield break;
            sprite = scr_System_CentralControl.current.MakeSprite(path, loaded);
        }
        background.sprite = sprite;
        background.color = Color.white;
    }

    /* ---------- drawing ---------- */

    void Draw()
    {
        var s = fight.Session.View();
        field.Draw(this, s);
        allies.Draw(this, s.TitleAllies, s.Allies);
        enemies.Draw(this, s.TitleEnemies, s.Enemies);
        timeline.Draw(this, s);
        hand.Draw(this, s.Hand);

        exit.Tip = !fight.Ongoing ? "" : LocalizeDictionary.QueryThenParse(fight.canLeave ? "card_ui_leaveTip" : "card_ui_leaveNo");
        exit.Enabled = !fight.Ongoing || fight.canLeave;
        Show(btn_exit, exit);
        Show(btn_go, fight.Ongoing ? s.Go : close);
        Show(btn_auto, s.Auto);
        Show(btn_clear, s.Clear);
        Show(btn_undo, s.Undo);
        Show(btn_resolve, s.Resolve);
    }
    public Character_Trainable Character(int index) { return fight.Character(index); }

    /// <summary>
    /// Fill a button, hidden if b is null. rightClick = command for the right mouse button, otherwise that takes back the chosen card.<br/>
    /// A button without a command does nothing but show its tooltip
    /// </summary>
    public void Show(scr_SelectableText button, UiButton b, string rightClick = "")
    {
        if (button.gameObject.activeSelf != (b != null)) button.gameObject.SetActive(b != null);
        if (b == null) return;
        var v = button.Validator as Button_Command ?? Register(button);
        v.Show(b, rightClick);
    }
    Button_Command Register(scr_SelectableText button)
    {
        var v = new Button_Command(this, button);
        int id = AssertUniqueHash(button.optionID != -1 ? button.optionID : button.GetHashCode());
        button.Initialize(this, v);
        button.optionID = id;
        button.isButtonToggle = true;
        button.Hover.UseButtonBounds = true;
        button.AttachOnHoverEnter(v.Enter);
        button.AttachOnHoverExit(v.Exit);
        button.AttachOnRightClick(v.RightClick);
        buttonsByID.Add(id, button);
        validatorsByID.Add(id, v);
        return v;
    }

    /// <summary>The buttons validate themselves when they are filled, only the picture has to be made anew</summary>
    public override void ValidateAll()
    {
        if (fight != null) Draw();
    }

    /* ---------- input ---------- */

    public override void Notify(int optionID)
    {
        if (validatorsByID[optionID] is I_ButtonClickable button) button.OnClickButton();
    }

    public void Do(string command)
    {
        if (string.IsNullOrEmpty(command)) return;
        if (command == Leave) { Close(); return; }
        previewed = "";
        fight.Session.Do(command);
        Draw();
    }
    /// <summary>Take back the chosen card</summary>
    public void Back() { Do("back"); }

    /// <summary>The pointer is on something with this command, empty = no longer</summary>
    public void Point(string command)
    {
        if (!command.StartsWith("foe:") && !command.StartsWith("col:") && !command.StartsWith("use:")) command = "";
        if (command == pointed) return;
        pointed = command;
        pointedAt = Time.unscaledTime;
    }

    void Update()
    {
        if (fight == null) return;
        if (pointed != previewed && !Input.GetMouseButton(0) && Time.unscaledTime - pointedAt >= HoverDelay)
        {
            previewed = pointed;
            if (fight.Session.Hover(pointed)) Draw();
        }
        if (Input.GetKeyDown(KeyCode.Backspace)) Do("undo");
        if (Input.GetKeyDown(KeyCode.Escape)) Back();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Right && UtilityEX.isClickBelowDragThreshold(eventData)) Back();
    }

    void Close()
    {
        if (fight.Ongoing) fight.Abandon();
        scr_System_SceneManager.current.UnloadLastCanvasFromScene(typeof(scr_Canvas_CardCombat));
        scr_System_CampaignManager.current.ChangeCurrentViewMode(ViewMode.View_Room); // starts the event of the fight's end
    }

    /// <summary>Any button of the canvas: shows an UiButton and sends its command</summary>
    class Button_Command : ButtonValidator, I_ButtonClickable
    {
        readonly scr_Canvas_CardCombat board;
        readonly scr_SelectableText button;
        UiButton b = new UiButton();
        string rightClick = "";
        bool filled = false;
        public Button_Command(scr_Canvas_CardCombat board, scr_SelectableText button) : base(board) { this.board = board; this.button = button; }

        public void Show(UiButton b, string rightClick)
        {
            bool same = filled && b.Text == this.b.Text && b.Tip == this.b.Tip && b.Enabled == this.b.Enabled && b.On == this.b.On;
            this.b = b;
            this.rightClick = rightClick;
            button.forbidNotify = b.Command == "";
            if (same) return; // keeps the color of what the pointer is on
            filled = true;
            button.SetText(b.Text);
            button.Toggle(true, b.On);
            button.Validate();
        }
        public override bool IsButtonValid()
        {
            tooltip = b.Tip;
            state = b.Enabled ? ButtonValidator_States.Valid : ButtonValidator_States.Invalid;
            return b.Enabled;
        }
        public void OnClickButton() { board.Do(b.Command); }
        public void Enter() { board.Point(b.Command); }
        public void Exit() { board.Point(""); }
        public void RightClick() { board.Do(b.Enabled && rightClick != "" ? rightClick : "back"); }
    }
}
