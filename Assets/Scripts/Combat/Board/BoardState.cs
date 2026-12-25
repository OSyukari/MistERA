using System.Collections.Generic;

namespace CombatBoard
{
    /// <summary>Extra hit a natural fighter adds to every attack in a grapple</summary>
    public class BoardNaturalHit
    {
        public string ID = "";
        public double Damage = 0;
        public string Type = "";
    }

    /// <summary>A weapon on the ground. Never changed in place, so snapshots can share it.</summary>
    public class BoardDropped
    {
        public BoardWeapon Weapon;
        public int Pos;
        /// <summary>Actions already spent on picking it up</summary>
        public int Step;
    }

    /// <summary>
    /// One fighter. Lists and dictionaries are replaced, never changed in place, so Clone() is a cheap snapshot.
    /// </summary>
    public class BoardActor
    {
        // who it is, fixed for the fight (except for riders, see BoardBattle.Ride)
        public int Index;
        public Side Side;
        /// <summary>The game's character</summary>
        public object Source = null;
        public string Kind = "";
        public int Str = 10;
        public double Weight = 60;
        public int MaxHp = 10;
        /// <summary>Base speed, also decides how much an action can be delayed for free</summary>
        public int Speed = 0;
        public List<BoardArmor> Worn = new List<BoardArmor>();
        public List<BoardWeapon> Weapons = new List<BoardWeapon>();
        public Dictionary<string, int> Skills = new Dictionary<string, int>();
        public List<BoardNaturalHit> NaturalHits = new List<BoardNaturalHit>();
        /// <summary>As a mount: what its rider adds to every attack in a grapple instead of the own NaturalHits</summary>
        public List<BoardNaturalHit> MountedHits = new List<BoardNaturalHit>();
        /// <summary>IDs of the sets it knows, null = everything its weapons allow that is not Listed</summary>
        public HashSet<string> Moveset = null;
        /// <summary>Goals repeated in order, null = none</summary>
        public List<string> Rhythm = null;
        public BoardRole Role = BoardRole.None;
        /// <summary>Animal: plans before people. Swarm: moves and strikes as a pack. Coward: flees when it goes badly. Elite: keeps cowards fighting.
        /// Clever: goes for the least armored part. Grabber: can start a hold without training. Wrestler: can also keep wrestling.
        /// Gunner: takes a front or back role. NightEyes: sees in the dark. Charger: knows how to charge</summary>
        public bool Animal, Swarm, Coward, Elite, Clever, Grabber, Wrestler, Gunner, NightEyes, Charger;
        /// <summary>Can be ridden, see BoardSetup.Battle</summary>
        public bool CanCarry = false;

        // riding: only the rider acts and is a target. They share one posture, each keeps its own HP
        /// <summary>Index of the animal this one rides, -1 = on foot</summary>
        public int Mount = -1;
        /// <summary>Index of the rider on top of this one, -1 = nobody</summary>
        public int Rider = -1;
        /// <summary>Who the rider is on foot, null if not riding</summary>
        public BoardActor OnFoot = null;

        // state
        public int Hp, Posture;
        /// <summary>HP the game's character already knows about</summary>
        public int SyncedHp;
        public PostureState PostureState = PostureState.Neutral;
        /// <summary>Round the posture broke in</summary>
        public int BrokeAt = -10;
        public int Pos, Home;
        /// <summary>Order within a column, left to right. Decides who stands in whose way</summary>
        public int Lane;
        public int Roll;
        /// <summary>Movement built up toward the next column, and its direction</summary>
        public int Move, Dir;
        /// <summary>Who this move is an attack on, -1 = nobody</summary>
        public int RushTarget = -1;
        /// <summary>Count up only, so an aim can tell what was gained after it</summary>
        public int GotMove, GotEvasion;
        public double Evasion;
        /// <summary>The slot this move was made in is over: if it could not leave it stays built up, but no longer dodges</summary>
        public bool Still;
        /// <summary>The last action was a move, so the next one may include drawing a weapon, or be a charge in the same direction</summary>
        public bool Moved;
        /// <summary>Direction of the last move action</summary>
        public int MovedDir;
        public bool Cover, Pinned, Prone, Subdued, Escaped;
        /// <summary>Direction of flight, 0 = not fleeing</summary>
        public int Flee;
        /// <summary>Index of who this one holds, -1 = nobody</summary>
        public int Hold = -1;
        public BoardWeapon Weapon = null;
        public int Ammo;
        public Dictionary<BoardWeapon, int> Mags = new Dictionary<BoardWeapon, int>();
        /// <summary>null = the fight has not started, whatever is used first will be in hand</summary>
        public List<BoardWeapon> Hands = null;
        public List<BoardDropped> Dropped = new List<BoardDropped>();
        public bool AimLost, Reloading;
        public int PrevCount = 2;
        public int Beat;

        public bool CanAct { get { return Hp >= 1 && !Subdued && !Escaped && Rider < 0; } }
        /// <summary>May use more than two actions this round</summary>
        public bool CanPush { get { return PrevCount < 3; } }
        public bool Broken { get { return PostureState != PostureState.Neutral; } }
        public bool Fighting { get { return CanAct && Flee == 0 && !Pinned; } }
        /// <summary>How much an action can be delayed without losing the next one. Not counting the speed die</summary>
        public int FreeDelay { get { return Speed > 0 ? 2 * Speed : 0; } }
        public int Skill(string id) { return Skills.TryGetValue(id, out var v) ? v : 0; }
        public int CloseCombat { get { return Skill("melee"); } }

        public BoardActor Clone() { return (BoardActor)MemberwiseClone(); }

        /// <summary>Take over body and traits of another one</summary>
        public void Become(BoardActor o)
        {
            Str = o.Str; Weight = o.Weight; Speed = o.Speed; NaturalHits = o.NaturalHits;
            Swarm = o.Swarm; Coward = o.Coward; Elite = o.Elite; Grabber = o.Grabber; Wrestler = o.Wrestler; NightEyes = o.NightEyes; Charger = o.Charger;
        }

        /// <summary>Call once everything about who it is has been filled in</summary>
        public void Ready(int column)
        {
            Pos = Home = column;
            Lane = Side == Side.A ? 0 : 1;
            Weapon = Weapons[0];
            Ammo = Weapon.Magazine;
            Mags = new Dictionary<BoardWeapon, int>();
            for (int i = 1; i < Weapons.Count; i++) Mags[Weapons[i]] = Weapons[i].Magazine;
        }
    }

    /// <summary>A planned action</summary>
    public class BoardOrder
    {
        public int Owner;
        public BoardAction Action;
        /// <summary>null = whichever carried weapon fits</summary>
        public BoardWeapon Weapon = null;
        public int Target = -1;
        /// <summary>Column for moves measured against a column</summary>
        public int Zone = 0;
        public int Slot = 0;
        /// <summary>Draw this on the way, right after a move</summary>
        public BoardWeapon Take = null;
        /// <summary>Body part to aim for in a grapple, "weak" = the least armored, empty = random. On a rider these are the rider's, "mount" = hit the mount</summary>
        public string Part = "";
        public int Delay = 0;
        /// <summary>Order in which the player planned things, decides full ties</summary>
        public int Seq = 0;

        public BoardOrder Clone() { return (BoardOrder)MemberwiseClone(); }
    }

    public class BoardMessage
    {
        public string Key;
        public int Self = -1, Name = -1;
        public BoardWeapon Weapon;
        public BoardArmor Armor;
        public string Part, Terrain, Action;
        public int Column = -1;
        public double Have, Need, Amount, HpDamage;
    }

    public class StepMove
    {
        public bool Lunge, Push;
        /// <summary>Rush: who this move is an attack on. Blocker: who stands in the way, so it has to wait. -1 = nobody</summary>
        public int Rush = -1, Blocker = -1;
        public int Dir, Add, From, To, Move, Need;
        /// <summary>Charge: movement still there when it hits, to push on with if it breaks through</summary>
        public int Left;
    }

    /// <summary>What an aim remembers about its target</summary>
    public class StepAim
    {
        public int GotMove, GotEvasion, Move;
        public double Evasion;
    }

    public class StepHand
    {
        public string Fail;
        public BoardWeapon Take, Drop, Stow, PutDown, PickUp;
        public int Step;
    }

    /// <summary>What a non-attack changed</summary>
    public class StepGain
    {
        public double EvasionFrom, EvasionTo;
        public int Posture, Dir, Pos, PosFrom;
        public bool Moved;
        public int DistanceFrom = -1, DistanceTo = -1, BestRange;
    }

    /// <summary>What happens to a hit on one body part</summary>
    public struct BoardSpot
    {
        public string Part;
        public BoardArmor Armor;
        public double Damage;
        /// <summary>pierce, reduce, block, null = no armor there</summary>
        public string How;
    }

    public class StepCover
    {
        public BoardTerrain Terrain;
        public double From, To;
        public string How;
    }

    /// <summary>Both sides of every check of an attack, for the comparison panel</summary>
    public class StepCompare
    {
        public int Reach, Closest, Distance;
        public double Tracking, TrackingBase, Evasion, VsMove, VsEvasion, Ignored;
        public int Rush;
        public bool Aimed, AimLost, CannotEvade, InGrapple, Tied, Unseen, Blind, Execution, Charge;
        public int Grip;
        public double Damage, Tough = 1, Steady = 1;
        public List<BoardNaturalHit> Extra;
        public BoardSpot? Spot;
        public StepCover Cover;
        public bool MoveStopped, BrokeAim, BrokeReload;
        public int SelfHp, SelfPosture, SelfPos, TargetHp, TargetPosture, TargetPos;
    }

    /// <summary>A planned action on its way through a round, and what came of it</summary>
    public class BoardStep
    {
        public BoardOrder Order;
        public int Owner, Target, Slot, Round, Delay, Index, Number;
        public BoardAction Action;
        public BoardWeapon Weapon, Take;
        public List<string> WeaponTags;
        public bool IsExtra, IsCounter, Reacted, Triggered, Hidden;
        /// <summary>Number of the action that waited too long and cost this one, 0 = not lost</summary>
        public int LostTo;
        public double Speed;
        public StepResult Result = StepResult.None;
        /// <summary>Why it did not work, null if it did</summary>
        public BoardMessage Why;
        public List<BoardMessage> Messages;
        public BoardStep Previous;

        public StepAim Aim;
        public StepMove Move;
        public StepHand Hand;
        public StepGain Gain;
        public StepCompare Compare;
        public string CoverTaken;
        public bool LeavesCover, Execution, Grabbed, Stopped, Knockout;
        public int GripFrom = -1, GripTo = -1;
        public int Pins = -1, Frees = -1, Subdues = -1, Fells = -1;
        /// <summary>Rider thrown off by this</summary>
        public int Throws = -1;
        public List<int> Breaks;
        public BoardSpot? Armor;

        /// <summary>Everybody right before and after this action. Only recorded for previews on screen and real rounds</summary>
        public BoardActor[] Before, After;
        /// <summary>Real rounds: enemies the party could not make out at that moment, and whether this action itself went unseen</summary>
        public List<int> Dark;
        public bool Secret;
    }

    /// <summary>Someone whose move changed column once everybody was done with a slot</summary>
    public struct BoardColumnChange
    {
        public int Actor, Slot, From;
        /// <summary>-1 = off the field</summary>
        public int To;
        /// <summary>Real rounds: the party could not make it out</summary>
        public bool Secret;
    }

    public class BoardRound
    {
        public List<BoardStep> Steps = new List<BoardStep>();
        public List<BoardColumnChange> Moves = new List<BoardColumnChange>();
        /// <summary>Everybody after each slot, once moves changed column. Only recorded for previews on screen and real rounds</summary>
        public List<BoardActor[]> SlotEnds = new List<BoardActor[]>();
        public BoardActor[] Start, Final;
        public int MaxActions = 2;
        /// <summary>By actor: may use the end-of-turn action</summary>
        public bool[] ExtraAllowed;
    }

    /// <summary>What an enemy decided to do</summary>
    public class BoardPlan
    {
        public int Target;
        public BoardSet Set;
        public string Goal;
    }

    public class BoardBattle
    {
        public int Round = 0;
        public BoardResult Result = BoardResult.Ongoing;
        public bool Started = false;
        public BoardField Field;
        public BoardActor[] Actors;
        /// <summary>Sides of the speed die, 0 = none</summary>
        public int Die = 0;

        /// <summary>Last action of everyone, by actor, and the order they first appeared in</summary>
        public BoardStep[] Last;
        public List<int> LastOrder = new List<int>();

        public List<BoardOrder> EnemyPlan = new List<BoardOrder>();
        /// <summary>What each enemy is after, by actor, for the enemy panels</summary>
        public string[] Goals;
        public List<BoardMessage> StartMessages = new List<BoardMessage>();
        /// <summary>One more loss and the cowards run</summary>
        public bool Wavering = false;
        /// <summary>Isolated opponent the pack prefers, -1 = none</summary>
        public int Prey = -1;
        /// <summary>Rounds the pack has waited</summary>
        public int Waited = 0;
        /// <summary>Sets teammates already picked this round</summary>
        public List<string> UsedSets = new List<string>();
        public BoardPlan[] Pack = null;

        public BoardBattle(BoardField field, List<BoardActor> actors)
        {
            Field = field;
            Actors = actors.ToArray();
            Last = new BoardStep[Actors.Length];
            Goals = new string[Actors.Length];
            for (int i = 0; i < Actors.Length; i++) Actors[i].Index = i;
        }

        /// <summary>
        /// Before the first round: put one fighter on another. The rider brings weapon and hands, the mount weight, strength, speed, charge and tusks.<br/>
        /// Riding makes an elite that decides alone. After a fall both are who they were before
        /// </summary>
        public void Ride(BoardActor rider, BoardActor mount)
        {
            rider.OnFoot = rider.Clone();
            rider.Mount = mount.Index;
            mount.Rider = rider.Index;
            rider.Str = mount.Str;
            rider.Weight += mount.Weight;
            rider.Speed = mount.Speed;
            rider.NaturalHits = mount.MountedHits;
            rider.Swarm = rider.Coward = rider.Grabber = rider.Wrestler = false;
            rider.Elite = true;
            rider.NightEyes |= mount.NightEyes;
            rider.Charger = mount.Charger;
            rider.Posture = mount.Hp;
        }

        /// <summary>A copy that can be played out without changing this one</summary>
        public BoardBattle Copy()
        {
            var b = (BoardBattle)MemberwiseClone();
            b.Actors = Snapshot(Actors);
            return b;
        }

        public static BoardActor[] Snapshot(BoardActor[] actors)
        {
            var copy = new BoardActor[actors.Length];
            for (int i = 0; i < copy.Length; i++) copy[i] = actors[i].Clone();
            return copy;
        }

        public bool Any(Side side)
        {
            foreach (var a in Actors) if (a.Side == side && a.CanAct) return true;
            return false;
        }

        public int Count(Side side)
        {
            int n = 0;
            foreach (var a in Actors) if (a.Side == side && a.CanAct) n++;
            return n;
        }

        /// <summary>Everyone on this side who can still act</summary>
        public List<BoardActor> Able(Side side)
        {
            var l = new List<BoardActor>();
            foreach (var a in Actors) if (a.Side == side && a.CanAct) l.Add(a);
            return l;
        }
    }
}
