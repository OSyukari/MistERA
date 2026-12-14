using System;
using System.Collections.Generic;
using Card = CardsDB.CardInfo;
using static MistEra.Duels.CardZone;

namespace MistEra.Duels
{
    public enum GoblinEffect { Weaken, Capture, Heal, Train, Transform, Stop, Equip, Attach, Boost,
        LevelTwo, Den, Crown, Rope, ReturnRope, Rescue, TakeHand }

    [Serializable]
    public sealed class EraAction : CardAction
    {
        public GoblinEffect kind;
        internal override bool Run(DuelState state, int player, int slot, int source) =>
            state.GoblinRun(kind, player, slot, source);
    }

    public sealed partial class DuelState
    {
        const string GoblinTag = "ゴブリン";

        bool Goblin(int s) => cards[s].card.tags?.Contains(GoblinTag) == true;
        bool GoblinChoice(int player, int slot)
        {
            int power = 0;
            for (int i = 0; i < Count; i++)
                if (Controller(i) == player && Zone(i) == Monster && cards[i].up && Goblin(i)) power += Attack(i);
            return Attack(slot) <= power && Placement(player,false,false) >= 0;
        }

        bool EraAvailable(int p, int source, DuelAbility a)
        {
            switch (a.id)
            {
                case "Regroup": case "Ambush": return SpecialCandidate(p,source);
                case "Train": case "Absorb": return HasBackRowSpace(p);
                case "Transform": return EquippedTo(source) >= 0 && EraGender(EquippedTo(source)) == "Female";
                case "Raid": return chain.Count > 0 && EraGender(chain[chain.Count-1].source) == "Female";
                case "Evade": return attackLive && Has(defending) && EraGender(source == attacking ? defending : attacking) == "Female";
                case "Ransom": return cards[source].hostageTurn == Turn && cards.Exists(c => c.player != p && c.zone == Hand);
                default: return true;
            }
        }

        internal bool GoblinRun(GoblinEffect kind, int p, int slot, int source)
        {
            void ChangeStat(int s, Change change, int amount) =>
                Modify(s,source,new ModifyAction { change = change, amount = amount, duration = Duration.UntilLeaves });
            int cardId = cards[source].card.id;
            switch (kind)
            {
                case GoblinEffect.Weaken:
                    ChangeStat(slot,Change.Attack,-1000); ChangeStat(slot,Change.Defense,-1000);
                    EmitEraTrigger(cardId, "weaken", p, source, new[] { slot }); return true;
                case GoblinEffect.Capture: case GoblinEffect.Train:
                    if (!GoblinChoice(p,slot) || kind == GoblinEffect.Train && !HasBackRowSpace(p) || !TransferMonster(slot,p)) return false;
                    if (kind == GoblinEffect.Capture) { EmitEraTrigger(cardId, "capture", p, source, new[] { slot }); return true; }
                    if (!GoblinEquip(source,slot,p)) return false;
                    EmitEraTrigger(cardId, "train", p, source, new[] { slot }); return true;
                case GoblinEffect.Transform:
                    var link = chain[chain.Count-1];
                    int victim = link.eraHost;
                    if (!StillHere(victim,link.eraHostVersion)) return false;
                    var transformed = cards[victim];
                    transformed.eraOriginal = transformed.card;
                    transformed.card = new Card { id = 100051, type = "Token", name = "奴隷トークン", atk = 50, def = 50,
                        eraGender = "Female" };
                    transformed.originalAttack = transformed.originalDefense = 50;
                    cards[victim] = transformed;
                    modifiers.RemoveAll(m => m.slot == victim);
                    EmitEraTrigger(cardId, "transform", p, source, new[] { victim });
                    return true;
                case GoblinEffect.Heal:
                    int n = 0;
                    for (int i=0;i<Count;i++) if (Zone(i)==Monster && Controller(i)==p && cards[i].up && EraGender(i)=="Female") n++;
                    return Adjust(p,400*n);
                case GoblinEffect.Stop:
                    int other = source == attacking ? defending : attacking;
                    if (!Has(other) || !NegateAttack()) return false;
                    ChangeStat(other,Change.Silence,1);
                    EmitEraTrigger(cardId, "stop", p, source, new[] { other }); return true;
                case GoblinEffect.Equip:
                    if (!GoblinEquip(slot,source,p)) return false;
                    EmitEraTrigger(cardId, "equip", p, source, new[] { slot }); return true;
                case GoblinEffect.Attach:
                    bool searched = Zone(slot) == Deck;
                    if (!GoblinMaterial(source,slot)) return false;
                    if (searched) Shuffle(p);
                    EmitEraTrigger(cardId, "attach", p, source, new[] { slot });
                    return true;
                case GoblinEffect.Boost:
                    GoblinMaterial(source,slot);
                    for (int i=0;i<Count;i++) if (Zone(i)==Monster && Controller(i)==p && cards[i].up && Goblin(i))
                        ChangeStat(i,Change.Attack,300);
                    EmitEraTrigger(cardId, "boost", p, source, new[] { slot });
                    return true;
                case GoblinEffect.LevelTwo:
                    ChangeStat(source,Change.Level,2-Level(source));
                    EmitEraTrigger(cardId, "levelTwo", p, source, new[] { slot }); return true;
                case GoblinEffect.Den:
                    for (int i=0;i<Count;i++) if (i!=source && Zone(i)==BackRow && Controller(i)==p &&
                        cards[i].up && cards[i].card.race=="Field") Move(i,Graveyard,MoveReason.Move);
                    EmitEraTrigger(cardId, "den", p, source);
                    return true;
                case GoblinEffect.Crown:
                    for (int i=0;i<Count;i++) if (Zone(i)==ExtraDeck && Controller(i)==p && cards[i].card.id==59652)
                    {
                        if (!GoblinCrown(p,i,slot,-1)) return false;
                        EmitEraTrigger(cardId, "crown", p, source, new[] { slot }); return true;
                    }
                    return false;
                case GoblinEffect.Rope:
                    if (Zone(source)!=BackRow || Zone(slot)!=Monster) return false;
                    equipment.Add((source,slot));
                    EmitEraTrigger(cardId, "rope", p, source, new[] { slot }); return true;
                case GoblinEffect.ReturnRope: return Move(source,Hand,MoveReason.Move);
                case GoblinEffect.Rescue:
                    if (!Move(slot,Monster,MoveReason.Summon,p)) return false;
                    NegateAttack(); goblinBattleEnd = Turn;
                    EmitEraTrigger(cardId, "rescue", p, source, new[] { slot });
                    return true;
                case GoblinEffect.TakeHand:
                    int selected = -1, seen = 0;
                    for (int i=0;i<Count;i++) if (Zone(i)==Hand && Controller(i)!=p && RandomIndex(++seen)==0) selected=i;
                    if (selected<0) return false;
                    var taken = cards[selected]; taken.player=p; cards[selected]=taken;
                    EmitEraTrigger(cardId, "takeHand", p, source, new[] { selected }); return true;
                default: return false;
            }
        }
    }
}
