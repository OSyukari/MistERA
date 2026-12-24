using System.Collections.Generic;

namespace CombatBoard
{
    // Everything a combat screen shows, ready to draw: finished texts, tooltips and which buttons work. Filled in by BoardSession.
    // The Unity canvas and the web page (Tools/CombatWeb) both draw this and nothing else, so neither contains any rule.
    // A Command goes back to BoardSession.Do when clicked and to BoardSession.Hover when pointed at.

    public class UiButton
    {
        public string Text = "", Tip = "", Command = "";
        public bool Enabled = true;
        /// <summary>Switched on: the chosen body part, a weapon taken along...</summary>
        public bool On = false;
        /// <summary>Costs something the player may not expect: the next action, a dropped weapon</summary>
        public bool Warn = false;
    }

    /// <summary>A piece of text with a meaning a screen can show by color. Kind: "", warn, late, charge, dim, exec, cover, grapple</summary>
    public class UiNote
    {
        public string Text = "", Tip = "", Kind = "";
    }

    public class UiBar { public string Label = ""; public int Value, Max; }

    public class UiHand
    {
        public string Text = "", Tip = "";
        /// <summary>empty, start, ready, held, stowed, dropped</summary>
        public string State = "empty";
        /// <summary>Takes both hands</summary>
        public bool Both = false;
    }

    /// <summary>One planned or played action in a character panel</summary>
    public class UiSlot
    {
        public string Label = "", Text = "", Tip = "";
        /// <summary>Success, Failure, Miss, Blocked, Hit, Unknown, empty = nothing planned</summary>
        public string Result = "", ResultText = "";
        public List<UiNote> Notes = new List<UiNote>();
        public bool Selected = false, Enabled = true;
        /// <summary>Only a preview of what the pointer is on</summary>
        public bool Ghost = false;
        /// <summary>empty = cannot be clicked</summary>
        public string Command = "";
        /// <summary>Act earlier / later in this slot, null = none</summary>
        public UiButton Earlier = null, Later = null;
    }

    public class UiActor
    {
        public int Id;
        public bool Ally, Down, Targeted, Open;
        public string Name = "";
        /// <summary>HP (two bars for a rider) and posture</summary>
        public List<UiBar> Bars = new List<UiBar>();
        /// <summary>Where they are and end up</summary>
        public string Place = "";
        public List<UiNote> Marks = new List<UiNote>();
        /// <summary>Move, speed, role and goal</summary>
        public string Stats = "", StatsTip = "";
        public List<UiHand> Hands = new List<UiHand>();
        /// <summary>null when the number of actions cannot be changed</summary>
        public UiButton More = null, Less = null;
        public string Count = "";
        public List<UiSlot> Slots = new List<UiSlot>();
        /// <summary>Clicking the panel targets them, empty = cannot</summary>
        public string Command = "";
        /// <summary>Several unseen enemies in the dark, not a real character</summary>
        public bool Unknown = false;
        /// <summary>What the selected ally can do, null if closed</summary>
        public UiMenu Menu = null;
    }

    /// <summary>An action that can be put into the selected slot</summary>
    public class UiOption
    {
        public UiButton Button = new UiButton();
        /// <summary>Second move in the same direction</summary>
        public bool Push = false;
        /// <summary>Number key</summary>
        public int Key = 0;
        /// <summary>Speed it would have, empty = not shown. Earlier / Later choose the delay before picking it</summary>
        public string Speed = "", SpeedTip = "";
        public bool SpeedWarn = false, SpeedLate = false;
        public UiButton Earlier = null, Later = null;
        /// <summary>Put it into every open slot, null = not offered</summary>
        public UiButton Fill = null;
    }

    public class UiWeapon
    {
        public string Name = "", State = "", StateText = "", StateTip = "";
        /// <summary>Take, stow, pick up...</summary>
        public List<UiButton> Controls = new List<UiButton>();
        public List<UiOption> Options = new List<UiOption>();
    }

    public class UiMenu
    {
        public UiButton Close = null, Clear = null;
        public string BasicTitle = "", MoveTitle = "", FreeMoveTitle = "", FreeMoveHint = "", PartTitle = "", PartTip = "";
        public List<UiOption> Basic = new List<UiOption>();
        public List<UiWeapon> Weapons = new List<UiWeapon>();
        /// <summary>Order: back, forward, keep range, run. Left column keeps distance, right closes in. null = does not have it</summary>
        public List<UiOption> Moves = new List<UiOption>();
        /// <summary>Run left, left, right, run right</summary>
        public List<UiButton> FreeMoves = new List<UiButton>();
        /// <summary>In a grapple instead of moves: where to hit</summary>
        public List<UiButton> Parts = new List<UiButton>();
    }

    /// <summary>One line of a comparison: left side, verdict, right side</summary>
    public class UiCompareLine
    {
        public string Left = "", LeftNote = "", Verdict = "", Right = "", RightNote = "";
        /// <summary>empty = neutral, good, bad, off = not checked any more, exec</summary>
        public string State = "";
    }
    public class UiCompare
    {
        public List<UiCompareLine> Lines = new List<UiCompareLine>();
        public List<string> Notes = new List<string>();
    }

    /// <summary>One action in the action order</summary>
    public class UiRow
    {
        public bool Ally, Hot, Unknown;
        public string Speed = "", SpeedTip = "", Owner = "", Text = "", Result = "", ResultText = "", Command = "";
        public bool Lost = false;
        public List<UiNote> Notes = new List<UiNote>();
        /// <summary>What happened, after the round was played</summary>
        public List<string> Messages = new List<string>();
        /// <summary>Only on the selected row</summary>
        public UiCompare Compare = null;
    }
    public class UiBlock
    {
        public string Title = "", Hint = "", Empty = "";
        public List<UiRow> Rows = new List<UiRow>();
    }

    public class UiToken
    {
        public int Id;
        public string Name = "", Letter = "";
        public bool Ally, Selected, Targeted, Down, Ghost, Unknown, InGrapple, Pinned, Cover, Alone;
        /// <summary>-1 leans left, 1 right: the way they are moving</summary>
        public int Lean = 0;
        public int Move = 0, Evasion = 0;
        public string Command = "";
    }
    public class UiColumn
    {
        public string Name = "", Note = "";
        /// <summary>Dark: not lit. Blind: cannot be seen from the selected character. InRange: can be hit from there. CanGo: click to move there</summary>
        public bool Dark, Blind, InRange;
        public string Command = "";
        public List<UiNote> Terrain = new List<UiNote>();
        public List<UiToken> Tokens = new List<UiToken>();
        /// <summary>Weapons on the ground</summary>
        public List<string> Ground = new List<string>();
    }

    public class BoardScreen
    {
        public string TitleAllies = "", TitleOrder = "", TitleEnemies = "", Round = "";
        /// <summary>True: choose actions. False: a round was played and its results are shown</summary>
        public bool Planning = false;
        /// <summary>Ongoing, Victory, Defeat, Draw</summary>
        public string Result = "Ongoing";

        public string FieldTitle = "", FieldInfo = "";
        public List<UiNote> FieldNotes = new List<UiNote>();
        public List<UiColumn> Columns = new List<UiColumn>();

        public List<UiActor> Allies = new List<UiActor>(), Enemies = new List<UiActor>();

        /// <summary>Above the action order: what happened between rounds, warnings, the outcome</summary>
        public List<string> Notes = new List<string>();
        public List<UiBlock> Blocks = new List<UiBlock>();
        /// <summary>Who changed column when the round ended</summary>
        public string EndsTitle = "";
        public List<string> Ends = new List<string>();
        public string Hint = "";

        public UiButton Go = null, Auto = null, Copy = null, Repeat = null, Undo = null, Resolve = null;
    }
}
