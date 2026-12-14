using System;
using System.Linq;
using static MistEra.Duels.DeckAnalysis;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        internal bool InSecondMain { get; private set; }
        internal string PhaseLabel => CurrentPhase switch {
            Phase.Main => InSecondMain ? "MP2" : "MP1", Phase.Battle => "BP", _ => CurrentPhase.ToString()
        };
        internal bool InDefense(int slot) => Zone(slot) == CardZone.Monster && cards[slot].defending;
        internal bool BattleProtected(int slot) => cards[slot].battleProof;
        internal int AttackLimit(int slot) => Math.Max(1, cards[slot].attackLimit);
        internal int BattleDraw(int slot) => cards[slot].battleDraw;
        internal bool StopsAttack(int slot) => cards[slot].stopAttack;
        internal int Revision(int slot) => Has(slot) ? cards[slot].revision : -1;

        internal void AddPosition(int slot, bool defense = false, bool protectedBattle = false,
            int attacks = 1, int draw = 0, bool stop = false, int? atk = null, int? def = null, bool fresh = false)
        {
            var copy = cards[slot];
            if (defense && copy.card.linkRating > 0) throw new ArgumentException("Link Monsters must be in attack position.");
            copy.defending = defense;
            copy.battleProof = protectedBattle;
            copy.attackLimit = attacks;
            copy.battleDraw = draw;
            copy.stopAttack = stop;
            copy.originalAttack = atk ?? copy.originalAttack;
            copy.originalDefense = def ?? copy.originalDefense;
            copy.entered = fresh ? Turn : 0;
            cards[slot] = copy;
        }

        internal string PositionReason(int slot)
        {
            var c = cards[slot];
            if (c.card.linkRating > 0) return "Link Monster · attack required";
            if (c.changed == Turn) return c.defending ? "Reduce exposure" : "Committed for battle";
            if (c.entered != Turn) return "Starting position";
            if (!c.special) return "Normal Summon · attack required";
            if (c.defending) return Turn == 1 ? "No Battle Phase on turn one" : "Defend until needed for battle";
            return "Attack chosen at Special Summon for this battle line";
        }

        internal bool ChangeStance(int i, bool defense)
        {
            var c = cards[i];
            if (CurrentPhase != Phase.Main || ChainCount != 0 || c.player != ActivePlayer ||
                c.zone != CardZone.Monster || !c.up && defense || c.card.linkRating > 0 || c.entered == Turn ||
                c.changed == Turn || c.defending == defense || attackers.Contains((i,c.revision))) return false;
            bool flip = !c.up;
            c.up = true;
            c.defending = defense;
            c.changed = Turn;
            cards[i] = c;
            events.Clear();
            if (flip)
            {
                BattleEvent(DuelEvent.Flipped, i);
                BattleEvent(DuelEvent.Summoned, i);
                summoned[c.player]++;
            }
            return true;
        }

        // Bound to the exact instance entering the field in the enclosing action.
        internal bool ChooseAttack(int i, int previousRevision)
        {
            var c = cards[i];
            if (Turn < 2 || InSecondMain || CurrentPhase != Phase.Main || c.revision == previousRevision ||
                c.player != ActivePlayer || c.zone != CardZone.Monster || !c.special || !c.defending ||
                c.entered != Turn) return false;
            c.defending = false;
            cards[i] = c;
            return true;
        }
    }

    internal enum TurnKind { Deploy, Change, Battle, Attack, Trigger, SecondMain }

    internal sealed record TurnAction(TurnKind Kind, int Slot = -1, int Target = -1, bool Defense = false,
        ComboPlay Summon = null, int[] Attackers = null, string Detail = "", bool Verified = true, int Damage = 0,
        DamageStep PauseAt = DamageStep.None)
    {
        internal ComboPlay Play() => new ComboPlay { turnAction = this, source = Slot };

        internal bool Apply(DuelState s)
        {
            if (s.Finished || s.ChainCount != 0 || s.PendingChoice || s.ActivePlayer != 0) return false;
            switch (Kind)
            {
                case TurnKind.Deploy:
                    int[] prior = Attackers.Select(s.Revision).ToArray();
                    if (!Summon.Replay(s)) return false;
                    for (int n = 0; n < prior.Length; n++)
                        if (!s.ChooseAttack(Attackers[n], prior[n])) return false;
                    return true;
                case TurnKind.Change: return s.ChangeStance(Slot, Defense);
                case TurnKind.Trigger: return s.CurrentPhase == Phase.Battle && Summon.Replay(s) &&
                    s.FinishProjectedBattle();
                case TurnKind.Battle:
                    if (s.Turn == 1 || s.CurrentPhase != Phase.Main || s.InSecondMain) return false;
                    s.BeginPhase(Phase.Battle);
                    return true;
                case TurnKind.SecondMain:
                    if (s.CurrentPhase != Phase.Battle) return false;
                    s.BeginPhase(Phase.Main);
                    return true;
                case TurnKind.Attack:
                    return s.Fight(Slot, Target, out var detail, out var verified, out var damage, PauseAt) &&
                        detail == Detail && verified == Verified && damage == Damage;
                default: return false;
            }
        }
    }
}
