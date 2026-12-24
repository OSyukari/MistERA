using System.Collections;
using CombatBoard;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The screen of the new combat. Draws the BoardScreen of a BoardSession and sends back the Command of what was clicked, like the web page
/// in Tools/CombatWeb. No rules in here: those are in Assets/Scripts/Combat/Board and shared by both.
/// </summary>
public class scr_Canvas_BoardCombat : scr_Menu, IPointerClickHandler
{
    public Image background;
    public initScript_BoardField field;
    public initScript_BoardTeam allies, enemies;
    public initScript_BoardOrder order;
    /// <summary>What the selected ally can do. Opens below their panel</summary>
    public initScript_BoardActions actions;
    public scr_SelectableText btn_exit, btn_auto, btn_copy, btn_repeat, btn_undo, btn_go, btn_resolve;

    BoardFight fight = null;
    public BoardFight Fight { get { return fight; } }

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

    public void InitializeWithArgument(BoardFight fight)
    {
        if (!initialized) Initialize();
        this.fight = fight;
        pointed = previewed = "";
        close.Text = LocalizeDictionary.QueryThenParse("board_ui_leave");
        if (fight.backgroundImgPath != "") StartCoroutine(LoadBackground(fight.backgroundImgPath));
        allies.Restart();
        order.Restart();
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
        order.Draw(this, s);

        exit.Tip = !fight.Ongoing ? "" : LocalizeDictionary.QueryThenParse(fight.canLeave ? "board_ui_leaveTip" : "board_ui_leaveNo");
        exit.Enabled = !fight.Ongoing || fight.canLeave;
        Show(btn_exit, exit);
        Show(btn_go, fight.Ongoing ? s.Go : close);
        Show(btn_auto, s.Auto);
        Show(btn_copy, s.Copy);
        Show(btn_repeat, s.Repeat);
        Show(btn_undo, s.Undo);
        Show(btn_resolve, s.Resolve);
    }
    public Character_Trainable Character(int index) { return fight.Character(index); }

    scr_SelectableText linkButton = null;
    /// <summary>The project's text button, for lists of buttons</summary>
    public scr_SelectableText LinkButton { get { return linkButton != null ? linkButton : linkButton = prefab_text_linkbutton.GetComponent<scr_SelectableText>(); } }

    /// <summary>
    /// Fill a button, hidden if b is null. rightClick = command for the right mouse button, otherwise that closes the open menu.<br/>
    /// A button without a command does nothing but show its tooltip
    /// </summary>
    public void Show(scr_SelectableText button, UiButton b, string text = null, string rightClick = "")
    {
        if (button.gameObject.activeSelf != (b != null)) button.gameObject.SetActive(b != null);
        if (b == null) return;
        var v = button.Validator as Button_Command ?? Register(button);
        v.Show(b, text ?? b.Text, rightClick);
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
    /// <summary>Close the open menu</summary>
    public void Back() { Do("back"); }

    /// <summary>The pointer is on something with this command, empty = no longer</summary>
    public void Point(string command)
    {
        if (!HasPreview(command)) command = "";
        if (command == pointed) return;
        pointed = command;
        pointedAt = Time.unscaledTime;
    }
    static bool HasPreview(string command)
    {
        int end = command.IndexOf(':');
        switch (end < 0 ? command : command.Substring(0, end))
        {
            case "act": case "fill": case "hand": case "zone": case "copy": case "repeat": case "delay": return true;
            default: return false;
        }
    }

    void Update()
    {
        if (fight == null) return;
        if (pointed != previewed && !Input.GetMouseButton(0) && Time.unscaledTime - pointedAt >= HoverDelay)
        {
            previewed = pointed;
            if (fight.Session.Hover(pointed)) Draw();
        }
        for (int i = 1; i <= 9; i++) if (Input.GetKeyDown(KeyCode.Alpha0 + i))
        {
            previewed = "";
            if (fight.Session.PressNumber(i, Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))) Draw();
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
        scr_System_SceneManager.current.UnloadLastCanvasFromScene(typeof(scr_Canvas_BoardCombat));
        scr_System_CampaignManager.current.ChangeCurrentViewMode(ViewMode.View_Room); // starts the event of the fight's end
    }

    /// <summary>Any button of the canvas: shows an UiButton and sends its command</summary>
    class Button_Command : ButtonValidator, I_ButtonClickable
    {
        readonly scr_Canvas_BoardCombat board;
        readonly scr_SelectableText button;
        UiButton b = new UiButton();
        string text = null, rightClick = "";
        public Button_Command(scr_Canvas_BoardCombat board, scr_SelectableText button) : base(board) { this.board = board; this.button = button; }

        public void Show(UiButton b, string text, string rightClick)
        {
            bool same = text == this.text && b.Tip == this.b.Tip && b.Enabled == this.b.Enabled && b.On == this.b.On && b.Warn == this.b.Warn;
            this.b = b;
            this.rightClick = rightClick;
            button.forbidNotify = b.Command == "";
            if (same) return; // keeps the color of what the pointer is on
            this.text = text;
            button.SetText(b.Warn && b.Enabled ? BoardCanvasUtility.Paint(text, "warn") : text);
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
