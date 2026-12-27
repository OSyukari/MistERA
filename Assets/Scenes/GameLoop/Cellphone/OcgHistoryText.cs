using System.Text;
using MistEra.Duels.Ocg;

public abstract partial class scr_Menu_DuelCanvas
{
    // History is formatted at display time. Never resolve a historical location against the live board.
    private static string HistoryLabel(string key) => CoreLabel("log_" + key);
    private static string HistorySeat(int seat) => seat == 0 ? DuelText("p1") : seat == 1 ? DuelText("p2") : null;
    private static string HistoryCard(uint code) => code == 0 ? BoardLabel("Hidden") : OcgCardName(code);
    private static string HistoryJoin(string left, string right) =>
        string.IsNullOrEmpty(left) ? right : string.IsNullOrEmpty(right) ? left : left + " " + right;

    private static string OcgLocationTip(int location, int sequence, int seat)
    {
        string zone;
        switch (location)
        {
            case DuelHistoryIcon.Cost: zone = HistoryLabel("cost"); break;
            case DuelHistoryIcon.Target: zone = BoardLabel("Target"); break;
            case DuelHistoryIcon.Chain: zone = sequence > 0 ? BoardLabel("Chain") + " " + sequence : HistoryLabel("end"); break;
            case DuelHistoryIcon.Negation: zone = HistoryLabel("negate"); break;
            case 0: return null;
            default:
                // Indices always count from the controller's side, even on the opponent's miniature.
                int field = location & ~OcgLocation.Overlay;
                if (field == OcgLocation.MZone && sequence >= 5)
                    zone = HistoryLabel("emz") + " " + (sequence - 4);
                else if (field == OcgLocation.SZone && sequence >= 6)
                    zone = HistoryLabel("pendulum") + " " + (sequence - 5);
                else if (field == 0)
                    zone = null;
                else
                {
                    zone = OcgZoneName(new OcgCardRef { Location = (byte)field, Sequence = (byte)sequence });
                    if ((field & OcgLocation.OnField) != 0 && sequence < 5) zone += " " + (sequence + 1);
                }
                if ((location & OcgLocation.Overlay) != 0) zone = HistoryJoin(zone, HistoryLabel("material"));
                break;
        }
        return HistoryJoin(HistorySeat(seat), zone);
    }

    private static string HistoryZone(OcgCardRef card, int seat) =>
        OcgLocationTip(card.Location, card.Sequence, card.Controller == seat ? -1 : card.Controller);

    private static string HistoryPosition(OcgCardRef card)
    {
        if (card.Location == OcgLocation.MZone)
        {
            switch (card.Position)
            {
                case OcgPosition.FaceUpAttack: return HistoryLabel("attack_position");
                case OcgPosition.FaceUpDefense: return HistoryLabel("defense_position");
                case OcgPosition.FaceDownAttack: return CoreLabel("facedown_attack");
                case OcgPosition.FaceDownDefense: return CoreLabel("facedown_defense");
            }
        }
        if (card.Location == OcgLocation.SZone || card.Location == OcgLocation.Removed)
        {
            if ((card.Position & OcgPosition.FaceDown) != 0) return HistoryLabel("down");
            if ((card.Position & OcgPosition.FaceUp) != 0) return HistoryLabel("up");
        }
        return null;
    }

    private const uint ReasonMaterial = 0x8, ReasonReturn = 0x20000, ReasonFusion = 0x40000, ReasonSynchro = 0x80000,
        ReasonRitual = 0x100000, ReasonXyz = 0x200000, ReasonLink = 0x10000000;

    private static string HistoryMoveAction(OcgLogEntry e)
    {
        // Native REASON_* flags (common.h). A cost by itself does not imply a discard.
        if ((e.Reason & ReasonDestroy) != 0) return HistoryLabel((e.Reason & ReasonBattle) != 0 ? "battle_destroy" : "destroy");
        if ((e.Reason & ReasonDiscard) != 0) return HistoryLabel("discard");
        if ((e.Reason & ReasonRitual) != 0) return HistoryLabel("ritual");
        if ((e.Reason & ReasonRelease) != 0) return HistoryLabel("tribute");
        if ((e.To.Location & OcgLocation.Overlay) != 0) return HistoryLabel("attach");
        if ((e.From.Location & OcgLocation.Overlay) != 0) return HistoryLabel("detach");
        if ((e.Reason & ReasonFusion) != 0) return HistoryLabel("fusion");
        if ((e.Reason & ReasonSynchro) != 0) return HistoryLabel("synchro");
        if ((e.Reason & ReasonXyz) != 0) return HistoryLabel("material");
        if ((e.Reason & ReasonLink) != 0) return HistoryLabel("link");
        if ((e.Reason & ReasonMaterial) != 0) return HistoryLabel("use");
        if ((e.Reason & ReasonReturn) != 0) return HistoryLabel("return");
        switch (e.To.Location)
        {
            case 0: return HistoryLabel("leave");
            case OcgLocation.Grave: return null; // The destination already says GY.
            case OcgLocation.Removed: return HistoryLabel((e.To.Position & OcgPosition.FaceDown) != 0 ? "banish_down" : "banish");
            case OcgLocation.Hand: return HistoryLabel(e.From.Location == OcgLocation.Deck ? "add" : "return");
            case OcgLocation.Deck: return HistoryLabel("return");
            case OcgLocation.MZone:
            case OcgLocation.SZone:
                if ((e.From.Location & OcgLocation.OnField) != 0 && e.From.Controller != e.To.Controller)
                    return HistoryLabel("control");
                break;
        }
        return null;
    }

    private static string MovementZone(OcgCardRef card)
    {
        if (card.Location == OcgLocation.MZone)
            return card.Sequence < 5 ? HistoryLabel("mz") + (card.Sequence + 1) : HistoryLabel("extra_mz") + (card.Sequence - 4);
        if (card.Location == OcgLocation.SZone && card.Sequence < 5)
            return HistoryLabel("st") + (card.Sequence + 1);
        if ((card.Location & OcgLocation.Overlay) != 0) return HistoryLabel("material");
        return OcgLocationTip(card.Location, card.Sequence, -1);
    }

    private static string MovementCost(OcgLogEntry e)
    {
        string reason = (e.Reason & (ReasonDiscard | ReasonRelease)) != 0 ||
            (e.From.Location & OcgLocation.Overlay) != 0 ? HistoryMoveAction(e) : null;
        return HistoryJoin(reason, HistoryLabel("cost_note"));
    }

    private static string MovementHeading(OcgLogEntry e)
    {
        string name = HistoryCard(e.Code);
        if (e.Kind == OcgMsg.Swap)
            return HistoryJoin(HistorySeat(e.Seat), HistoryJoin(HistoryLabel("swap"), name + " ↔ " + HistoryCard(e.To.Code)));
        string reason = HistoryMoveAction(e);
        if ((e.Reason & 0x80) != 0) reason = HistoryJoin(reason, HistoryLabel("cost_note"));
        return HistoryJoin(HistorySeat(e.Seat), HistoryJoin(reason, name));
    }

    private static string SummonLabel(byte kind) => kind == OcgMsg.Set ? BoardLabel("Set") :
        kind == OcgMsg.FlipSummoning ? HistoryLabel("flip") :
        kind == OcgMsg.SpSummoning ? BoardLabel("Special summon") : BoardLabel("Normal summon");

    private static string CompactHistoryAction(OcgLogEntry e)
    {
        string verb = e.Kind == OcgMsg.Chaining ? HistoryLabel("activate_short") : SummonLabel(e.Kind);
        if (e.Kind == OcgMsg.Chaining && e.Link > 1) verb = HistoryJoin(BoardLabel("Chain") + " " + e.Link, verb);
        return HistoryJoin(HistorySeat(e.Seat), HistoryJoin(verb, HistoryCard(e.Code)));
    }

    private static string HistoryPair(OcgLogEntry e, string action)
    {
        string source = HistoryJoin(HistoryCard(e.Code), HistoryZone(e.From, e.Seat));
        string target = HistoryJoin(HistoryCard(e.To.Code), HistoryZone(e.To, e.Seat));
        if (e.Kind == OcgMsg.Battle)
        {
            source += " (" + e.Value + ")";
            target += " (" + e.DefenderValue + ")";
        }
        if (e.To.Location == 0) return HistoryJoin(action, source);
        return HistoryJoin(action, source + " → " + target);
    }

    private static string OcgHistoryText(OcgLogEntry e)
    {
        string line;
        switch (e.Kind)
        {
            case OcgMsg.NewTurn: line = BoardLabel("Turn") + " " + e.Turn; break;
            case OcgMsg.NewPhase: return CoreLabel("ev_phase_" + OcgPhaseStage(e.Value));
            case OcgMsg.Hint:
                // HINT_ZONE specifies a perspective. The other player may have made the choice.
                line = HistoryJoin(HistoryLabel("zone"), HistoryZone(e.To, -1));
                break;
            case OcgMsg.Draw: line = string.Format(CoreLabel("drew"), e.Value); break;
            case OcgMsg.Summoning:
            case OcgMsg.SpSummoning:
            case OcgMsg.FlipSummoning:
            case OcgMsg.Set:
                return HistoryJoin(CompactHistoryAction(e), HistoryJoin(HistoryZone(e.To, e.Seat), HistoryPosition(e.To)));
            case OcgMsg.Chaining:
                line = string.Format(HistoryLabel("activate"), HistoryZone(e.From, e.Seat), HistoryCard(e.Code));
                if (e.Effect != null) line = HistoryJoin(line, DescribeEffect(e.Effect.Info).name);
                break;
            case OcgMsg.ChainSolving: line = string.Format(HistoryLabel("resolve"), HistoryCard(e.Code)); break;
            case OcgMsg.ChainSolved: line = string.Format(HistoryLabel("resolved"), HistoryCard(e.Code)); break;
            case OcgMsg.ChainNegated: line = string.Format(HistoryLabel("negated"), HistoryCard(e.Code)); break;
            case OcgMsg.ChainDisabled: line = string.Format(HistoryLabel("disabled"), HistoryCard(e.Code)); break;
            case OcgMsg.ChainEnd: return HistoryLabel("end");
            case OcgMsg.MissedEffect: line = string.Format(HistoryLabel("missed"), HistoryCard(e.Code)); break;
            case OcgMsg.PosChange:
                line = HistoryJoin(HistoryJoin(HistoryLabel("change"), HistoryCard(e.Code)), HistoryZone(e.To, e.Seat));
                line = HistoryJoin(line, HistoryPosition(e.From) + " → " + HistoryPosition(e.To));
                break;
            case OcgMsg.Equip: line = HistoryPair(e, HistoryLabel("equip")); break;
            case OcgMsg.CardTarget: line = HistoryPair(e, HistoryLabel("target")); break;
            case OcgMsg.CancelTarget: line = HistoryPair(e, HistoryLabel("untarget")); break;
            case OcgMsg.ConfirmCards:
            case OcgMsg.ConfirmDecktop:
            case OcgMsg.ConfirmExtratop:
            case OcgMsg.RandomSelected:
            case OcgMsg.BecomeTarget:
                string verb = e.Kind == OcgMsg.RandomSelected ? "random" : e.Kind == OcgMsg.BecomeTarget ? "targeted" : "show";
                line = HistoryJoin(HistoryJoin(HistoryLabel(verb), HistoryCard(e.Code)), HistoryZone(e.From, e.Seat));
                break;
            case OcgMsg.ShuffleDeck: line = HistoryJoin(HistoryLabel("shuffle"), CoreLabel("zone_deck")); break;
            case OcgMsg.ShuffleExtra: line = HistoryJoin(HistoryLabel("shuffle"), CoreLabel("zone_extra")); break;
            case OcgMsg.ShuffleHand: line = HistoryJoin(HistoryLabel("shuffle"), CoreLabel("zone_hand")); break;
            case OcgMsg.ShuffleSetCard: line = HistoryLabel("shuffle_set"); break;
            case OcgMsg.SwapGraveDeck: line = HistoryLabel("swap_gy"); break;
            case OcgMsg.ReverseDeck: line = HistoryLabel("reverse"); break;
            case OcgMsg.Damage: line = string.Format(HistoryLabel("damage"), e.Value); break;
            case OcgMsg.Recover: line = string.Format(HistoryLabel("recover"), e.Value); break;
            case OcgMsg.PayLpCost: line = string.Format(HistoryLabel("pay"), e.Value); break;
            case OcgMsg.LpUpdate: line = string.Format(HistoryLabel("lp"), e.Value); break;
            case OcgMsg.Attack: line = HistoryPair(e, e.To.Location == 0 ? BoardLabel("Direct attack") : HistoryLabel("attack")); break;
            case OcgMsg.Battle: line = HistoryPair(e, HistoryLabel("battle")); break;
            case OcgMsg.AttackDisabled: line = HistoryLabel("stop_attack"); break;
            case OcgMsg.DamageStepStart: line = BoardLabel("Damage Start"); break;
            case OcgMsg.DamageStepEnd: line = BoardLabel("Damage End"); break;
            case OcgMsg.AddCounter:
            case OcgMsg.RemoveCounter:
                line = string.Format(HistoryLabel(e.Kind == OcgMsg.AddCounter ? "put" : "remove"), e.Value);
                line = HistoryJoin(HistoryJoin(line + " · " + CounterName(e.Description), HistoryCard(e.Code)), HistoryZone(e.From, e.Seat));
                break;
            case OcgMsg.TossCoin: line = HistoryLabel(e.Value == 1 ? "heads" : "tails"); break;
            case OcgMsg.TossDice: line = string.Format(HistoryLabel("dice"), e.Value); break;
            case OcgMsg.StageNotify:
                if (string.IsNullOrEmpty(e.Text) || e.Text.StartsWith("duel:", System.StringComparison.Ordinal)) return null;
                line = e.Text == "player_counter" ? PlayerCounterText(e) : e.Text;
                if (string.IsNullOrEmpty(line)) return null;
                break;
            case OcgMsg.WinIntercepted:
            case OcgMsg.Win: return OcgResult(e.Seat, null);
            default: return null;
        }
        if (e.Link > 0 && (e.Kind == OcgMsg.Chaining && e.Link > 1 || e.Kind == OcgMsg.ChainSolving ||
            e.Kind == OcgMsg.ChainSolved || e.Kind == OcgMsg.ChainNegated || e.Kind == OcgMsg.ChainDisabled))
            line = HistoryJoin(BoardLabel("Chain") + " " + e.Link, line);
        return e.Kind == OcgMsg.Hint ? line : HistoryJoin(HistorySeat(e.Seat), line);
    }

    private static string PlayerCounterText(OcgLogEntry e)
    {
        if (e.Value == 0) return null;
        string action = string.Format(HistoryLabel(e.Value > 0 ? "put" : "remove"), System.Math.Abs(e.Value));
        return e.Description != 0 ? action + " · " + CounterName(e.Description) : action;
    }

    private static string HistoryCardTip(uint code, uint description = 0)
    {
        if (code == 0) return null;
        string title = OcgCardName(code);
        if ((description >> 4) == code) title = HistoryJoin(title, OcgEffectLabel(description));
        var card = OcgCard(code);
        return card == null ? title : title + "\n" + Description(card);
    }

    private static string OcgHistoryTip(OcgLogEntry e)
    {
        if (e.Kind == OcgMsg.Draw && e.Cards != null)
        {
            var tips = new StringBuilder();
            foreach (uint code in e.Cards)
            {
                if (code == 0) continue;
                if (tips.Length != 0) tips.Append('\n');
                tips.Append(e.Cards.Length == 1 ? HistoryCardTip(code) : OcgCardName(code));
            }
            return tips.Length == 0 ? null : tips.ToString();
        }
        bool effect = e.Kind == OcgMsg.Chaining || e.Kind == OcgMsg.ChainSolving || e.Kind == OcgMsg.ChainSolved ||
            e.Kind == OcgMsg.ChainDisabled || e.Kind == OcgMsg.ChainNegated;
        string tip = HistoryCardTip(e.Code, effect && e.Effect == null ? e.Description : 0);
        if (effect && e.Effect != null) tip = DescribeEffect(e.Effect.Info).tip + "\n\n" + tip;
        if (e.To.Code == 0 || e.To.Code == e.Code) return tip;
        string second = HistoryCardTip(e.To.Code);
        return tip == null ? second : tip + "\n\n" + second;
    }
}
