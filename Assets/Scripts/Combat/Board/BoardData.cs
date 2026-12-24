using System.Collections.Generic;

/// <summary>
/// Combat rules on a battlefield made of columns. Port of Docs/Combat/combat_rules.js, which is the reference: same rules, same order of
/// random rolls, so both can be compared fight by fight.<br/>
/// Nothing in this namespace touches Unity or game characters. Definitions and actors are filled in from outside.
/// </summary>
namespace CombatBoard
{
    public enum Side { A, B }
    public enum PostureState { Broken, Recovery, Neutral }
    public enum StepResult { None, Success, Failure, Miss, Blocked, Hit, Unknown }
    public enum BoardResult { Ongoing, Draw, Defeat, Victory }
    /// <summary>What a move is measured against</summary>
    public enum MoveRef { Target, Away, Range, Zone, Edge }
    public enum HandMove { None, Take, Stow, PutDown, PickUp }
    public enum BoardRole { None, Front, Back }

    /// <summary>Added value when the previous action has all of these tags</summary>
    public class BoardMod
    {
        public string Stat = "";
        public List<string> RequireTags = new List<string>();
        public double Value = 0;
    }

    public class BoardAction
    {
        public const string StatSpeed = "combat_stat_speed", StatTracking = "combat_stat_tracking";

        public string ID = "";
        public bool IsAttack = false;
        public List<string> Tags = new List<string>();
        public List<string> RequireTags = new List<string>();
        public List<BoardMod> Mods = new List<BoardMod>();
        public int Movement = 0, Evasion = 0, PostureMod = 0, SpeedMod = 0, Range = 0;
        public double Tracking = 0, Strength = 0;
        public string MoveType = "";
        public bool HideInSelect = false;

        public MoveRef Ref = MoveRef.Target;
        public HandMove Hand = HandMove.None;
        /// <summary>Changes column at once</summary>
        public bool Run = false;
        /// <summary>An attack that carries the attacker into the next column</summary>
        public bool Lunge = false;
        public bool Reload = false, Grab = false, Natural = false, Windup = false, Charge = false;
        /// <summary>Shot that needs firearm skill, see BoardRules.HeadshotAim</summary>
        public bool Headshot = false;

        public BoardAction Counter = null;
        public int CounterMaxRange = 0, CounterMaxEvasion = 0;

        // derived, see Prepare
        public bool Aiming, IsShot, NeedsTarget, UsesWeapon;

        public void Prepare()
        {
            Aiming = Tags.Contains("aiming");
            IsShot = IsAttack && (RequireTags.Contains("ranged") || RequireTags.Contains("firearm") || MoveType == "Gunshot" || MoveType == "Projectile");
            UsesWeapon = RequireTags.Count > 0 && Movement == 0;
            NeedsTarget = IsAttack || (Movement > 0 && Ref != MoveRef.Zone && Ref != MoveRef.Edge) || Aiming || Windup;
        }
    }

    public class BoardDamage
    {
        public double Ratio = 0;
        /// <summary>Damage type armor is checked against: Slash, Pierce, Blunt</summary>
        public string Type = "";
    }

    /// <summary>One carried weapon or tool. Compared by reference, so two of the same kind are two objects.</summary>
    public class BoardWeapon
    {
        public string ID = "";
        public List<string> Tags = new List<string>();
        public int Balance = 0;
        /// <summary>By move type (Swing, Thrust...)</summary>
        public Dictionary<string, BoardDamage> Damage = new Dictionary<string, BoardDamage>();
        /// <summary>Hands needed to use it. 0 = part of the body, always ready</summary>
        public int Hands = 1;
        /// <summary>Shots before reloading, 0 = never needs to</summary>
        public int Magazine = 0;
        /// <summary>Range of its shots, 0 = as the action says</summary>
        public int ShotRange = 0;
        /// <summary>Nearest column it can shoot at</summary>
        public int Closest = 0;
        /// <summary>Skill it is handled with, empty = none</summary>
        public string Skill = "";
        public int SkillLevel = 0;
        /// <summary>Tracking per missing skill level, negative</summary>
        public double SkillPenalty = 0;
        /// <summary>Lights the columns around it, in hand or on the ground</summary>
        public bool IsLight = false;
        /// <summary>The item in the game this stands for</summary>
        public object Source = null;

        public bool Has(string tag) { return Tags.Contains(tag); }
    }

    public class BoardArmor
    {
        public string ID = "";
        public double Integrity = 0;
        /// <summary>Plate: has gaps that can be reached in a grapple</summary>
        public bool Rigid = false;
        /// <summary>Reduction by damage type</summary>
        public Dictionary<string, double> Layers = new Dictionary<string, double>();
        public List<string> Parts = new List<string>();
        public object Source = null;
    }

    public class BoardTerrain
    {
        public string ID = "";
        /// <summary>Above 0 = gives cover</summary>
        public double Integrity = 0;
        public double Reduce = 0;
        /// <summary>Difficult: no running, leaving takes two moves</summary>
        public bool Slow = false;
        /// <summary>Can be seen into, not past</summary>
        public bool Blocks = false;
        public bool Light = false;
    }

    public class BoardField
    {
        public string ID = "";
        public int Columns = 5;
        /// <summary>Movement needed to leave a column</summary>
        public int Distance = 2;
        /// <summary>How many columns far anyone can see, -1 = no limit</summary>
        public int Sight = -1;
        public bool Dark = false;
        /// <summary>Terrain by column. May be null or shorter than the field</summary>
        public List<List<BoardTerrain>> Terrain = null;
    }

    public class BoardExecution
    {
        /// <summary>Damage type of the attack that turns into it</summary>
        public string DamageType = "";
        public BoardAction Action = null;
        /// <summary>Vital parts, it lands on the one armor protects least</summary>
        public List<string> Parts = new List<string>();
        /// <summary>Only on someone pinned or prone, not on every broken posture</summary>
        public bool GroundOnly = false;
    }

    /// <summary>Weak point of rigid armor and the body part it belongs to</summary>
    public class BoardGap
    {
        public string Name = "", Part = "";
    }

    /// <summary>When an enemy holds an action back</summary>
    public class BoardHold
    {
        /// <summary>Everything that is free, otherwise By</summary>
        public bool Max = false;
        public int By = 0;
        /// <summary>Only when it costs nothing</summary>
        public bool IfFree = false;
        /// <summary>0 to 1, below 0 = always</summary>
        public double Chance = -1;
    }

    public class BoardSetStep
    {
        public BoardAction Action = null;
        /// <summary>Use this action on the carried weapon with this tag, empty = no particular one</summary>
        public string WeaponTag = "";
        /// <summary>Draw that weapon on the way instead, right after a move</summary>
        public bool TakeFirst = false;
        public BoardHold Hold = null;
    }

    /// <summary>A premade sequence for enemies. Only picked if a dry run reaches its goal.</summary>
    public class BoardSet
    {
        public const string Hit = "hit", Range = "range", Arm = "arm", Load = "load", Close = "close", Away = "away";

        public string ID = "";
        public string Goal = Hit;
        public List<BoardSetStep> Steps = new List<BoardSetStep>();
        /// <summary>Only for those whose moveset names it</summary>
        public bool Listed = false;
        /// <summary>Three times as likely</summary>
        public bool Favourite = false;
        /// <summary>Only for actors that know how to charge</summary>
        public bool ChargerOnly = false;
        /// <summary>Contains shooting, aiming or reloading. See Prepare</summary>
        public bool UsesGun = false;

        public void Prepare()
        {
            UsesGun = false;
            foreach (var step in Steps) if (step.Action.IsShot && step.Action.RequireTags.Contains("firearm") || step.Action.Aiming || step.Action.Reload || step.WeaponTag == "firearm") UsesGun = true;
        }
    }

    /// <summary>Every number and definition the rules use</summary>
    public class BoardRules
    {
        public int TurnLimit = 10;
        /// <summary>Sides of the speed die everyone rolls each round, 0 = none</summary>
        public int SpeedDie = 4;

        public int Move = 2, Run = 3;
        public double Grip = 6;
        public int AimedSpeed = 5;
        /// <summary>Tracking per skill level above what the weapon needs</summary>
        public double Mastery = 1;
        /// <summary>Firearm skill for an aimed / unaimed headshot</summary>
        public int HeadshotAim = 2, HeadshotSnap = 4;

        /// <summary>Heavier than this takes less posture damage</summary>
        public double SteadyWeight = 90;
        /// <summary>Chance that a hit on a rider lands on the mount</summary>
        public double MountHitChance = 0.7;

        public int ChargeMove = 6;
        public double ChargePower = 1.5, ChargeMax = 20, ChargeChance = 0.5;

        public int LightRadius = 1;
        public int PackPerTarget = 3, PackPatience = 2;

        // close combat skill
        public int WrestleLevel = 1, KnockoutLevel = 1;
        public double ToughPerLevel = 0.25, FistDamage = 4, FistPerLevel = 2;

        /// <summary>Body parts a random hit can land on. Listed twice = twice as likely</summary>
        public List<string> Parts = new List<string>();
        public List<BoardGap> Gaps = new List<BoardGap>();
        /// <summary>Damage types that fit through a gap</summary>
        public List<string> GapTypes = new List<string>();
        public List<BoardExecution> Executions = new List<BoardExecution>();

        /// <summary>In a fixed order: the best range of a weapon and available actions are looked up in it</summary>
        public List<BoardAction> Actions = new List<BoardAction>();
        /// <summary>Presets first, then the sets made for this system</summary>
        public List<BoardSet> Sets = new List<BoardSet>();

        // derived, see Prepare
        public List<string> PartNames = new List<string>();
        readonly Dictionary<string, BoardAction> actionByID = new Dictionary<string, BoardAction>();
        readonly Dictionary<string, BoardSet> setByID = new Dictionary<string, BoardSet>();

        public void Prepare()
        {
            actionByID.Clear(); setByID.Clear(); PartNames.Clear();
            foreach (var a in Actions) { a.Prepare(); actionByID[a.ID] = a; }
            foreach (var s in Sets) { s.Prepare(); setByID[s.ID] = s; }
            foreach (var p in Parts) if (!PartNames.Contains(p)) PartNames.Add(p);
        }

        public BoardAction Action(string id) { return actionByID.TryGetValue(id, out var a) ? a : null; }
        public BoardSet Set(string id) { return setByID.TryGetValue(id, out var s) ? s : null; }
        public BoardExecution Execution(string damageType)
        {
            foreach (var x in Executions) if (x.DamageType == damageType) return x;
            return null;
        }
        public BoardGap Gap(string name)
        {
            foreach (var g in Gaps) if (g.Name == name) return g;
            return null;
        }
    }
}
