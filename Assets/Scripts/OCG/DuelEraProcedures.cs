using System.Collections.Generic;
using static MistEra.Duels.CardZone;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        int goblinBattleEnd;
        bool GoblinEquip(int equip, int host, int p)
        {
            if (!HasBackRowSpace(p) || Zone(host) != Monster || !cards[host].up ||
                !Move(equip, BackRow, MoveReason.Move, p)) return false;
            equipment.Add((equip,host));
            return true;
        }

        bool GoblinMaterial(int source, int slot)
        {
            if (!Has(slot) || Zone(source) != Monster || !cards[source].up || cards[slot].card.type == "Token" ||
                cards[slot].eraNoMaterial) return false;
            return Move(slot,Attached,MoveReason.Move,parent:source);
        }

        bool RoyalMaterial(int p, int slot)
        {
            if (cards[slot].eraNoMaterial || cards[slot].card.type == "Token") return false;
            if (Zone(slot) == Graveyard) return Goblin(slot);
            foreach (int s in deck) if (Controller(s)==p) return s == slot;
            return false;
        }

        bool GoblinShield(int slot)
        {
            if (cards[slot].card.id != 59651 || Zone(slot)!=Monster || !cards[slot].up || HasChange(slot,Change.Silence)) return false;
            foreach (var binding in equipment)
                if (binding.host == slot && cards[binding.equip].card.type.Contains("Monster"))
                    return Move(binding.equip,Graveyard,MoveReason.Destroy);
            return false;
        }

        bool GoblinGuarded(int slot)
        {
            if (cards[slot].card.id != 59651 || Zone(slot)!=Monster || !cards[slot].up || HasChange(slot,Change.Silence)) return false;
            for (int i=0;i<Count;i++)
                if (i!=slot && Controller(i)==Controller(slot) && Zone(i)==Monster && cards[i].up && Goblin(i)) return true;
            return false;
        }

        bool GoblinRedirect(int target)
        {
            bool required = false;
            for (int i=0;i<Count;i++)
            {
                if (Controller(i)==ActivePlayer || !cards[i].up) continue;
                int id=cards[i].card.id;
                if (id==39653 && Zone(i)==Monster && !HasChange(i,Change.Silence))
                {
                    if (target==i) return true;
                    required=true;
                }
                if (id==39652 && IsEquip(i) && !HasChange(i,Change.Silence))
                {
                    if (target==EquippedTo(i)) return true;
                    required=true;
                }
            }
            return !required;
        }

        bool GoblinDefenseTarget(int slot)
        {
            var c = cards[slot];
            return c.zone == Monster && c.up && c.card.linkRating == 0 && EraGender(slot) == "Female";
        }

        bool GoblinForcesDefense(int slot) =>
            (cards[slot].card.id == 59650 || ActiveId(0, 59650) || ActiveId(1, 59650)) && GoblinDefenseTarget(slot);

        void GoblinPositions(int moved)
        {
            bool alpha = cards[moved].card.id==59650;
            if (!alpha)
            {
                if (GoblinForcesDefense(moved)) SetGoblinDefense(moved);
                return;
            }
            for (int i = 0; i < Count; i++)
                if (GoblinDefenseTarget(i)) SetGoblinDefense(i);
        }

        void SetGoblinDefense(int slot)
        {
            var c = cards[slot];
            c.defending = true;
            cards[slot] = c;
        }

        bool GoblinCrown(int p,int summon,int victim,int tribute,int position=-1)
        {
            int dest = Placement(p,true,false,new[] { victim,tribute },position);
            if (dest<0 || !CanSpecial(p,cards[summon].card,ExtraDeck) || !CanMove(victim,Banished,MoveReason.Banish)) return false;
            if (tribute>=0 && !Move(tribute,Graveyard,MoveReason.Move)) return false;
            int victimActor = EraActorId(victim);
            if (!Move(victim,Banished,MoveReason.Banish) ||
                !Move(summon,Monster,MoveReason.Summon,p,procedure:true,position:dest)) return false;
            var c=cards[summon]; c.copiedName=cards[victim].card.id; c.eraActorId=victimActor; cards[summon]=c;
            return true;
        }

        void CollectGoblinProcedures(int p,List<SummonOffer> offers)
        {
            if (p!=ActivePlayer || chain.Count!=0 || Finished || attackLive) return;
            for (int s=0;s<Count;s++)
            {
                if (Controller(s)!=p || Zone(s)!=ExtraDeck) continue;
                int id=cards[s].card.id;
                if (id!=59650 && id!=59652 && id!=59655) continue;
                for (int i=0;i<Count;i++)
                {
                    if (Zone(i)!=Monster || !cards[i].up || id!=59655 && (!Goblin(i) || Controller(i)!=p)) continue;
                    if (id==59655) Try(new[]{i});
                    else for(int j=0;j<Count;j++)
                        if (Zone(j)==(id==59650?Monster:Graveyard)) Try(new[]{i,j});
                }
                void Try(int[] group)
                {
                    if (GoblinProcedure(p,s,group,-1,false)) offers.Add(new SummonOffer(s,false,group));
                }
            }
        }

        bool GoblinProcedure(int p,int s,IReadOnlyList<int> group,int pos,bool commit)
        {
            if (!Has(s) || Zone(s)!=ExtraDeck || Controller(s)!=p || p!=ActivePlayer || Finished ||
                chain.Count!=0 || attackLive || group==null) return false;
            int id=cards[s].card.id;
            if (id!=59650 && id!=59652 && id!=59655 || group.Count!=(id==59655?1:2) ||
                CurrentPhase!=(id==59650?Phase.Battle:Phase.Main) || procedureUsed.Contains((p,id)) ||
                !CanSpecial(p,cards[s].card,ExtraDeck)) return false;
            int i=group[0];
            if (!Has(i) || Zone(i)!=Monster || !cards[i].up || cards[i].eraNoMaterial) return false;
            int dest=Placement(p,true,false,group,pos);
            if (dest<0) return false;
            if (id==59655)
            {
                if (Goblin(i) || cards[i].card.tags?.Contains("Diabell")!=true || cards[i].card.type=="Token") return false;
                if (!commit) return true;
                events.Clear();
                for(int j=0;j<Count;j++) if (AttachedTo(j)==i)
                {
                    var mat=cards[j]; mat.parent=s; cards[j]=mat;
                }
                if (!Move(i,Attached,MoveReason.Move,parent:s) || !Move(s,Monster,MoveReason.Summon,p,procedure:true,position:dest)) return false;
            }
            else
            {
                int j=group[1];
                if (!Has(j) || i==j || !Goblin(i) || Controller(i)!=p || EraGender(j)!="Female" ||
                    cards[j].eraNoMaterial || !cards[j].up || !cards[j].card.type.Contains("Monster")) return false;
                if (id==59652)
                {
                    if (Level(i)!=4 || EraGender(i)!="Male" || Zone(j)!=Graveyard || Controller(j)==p ||
                        !CanMove(j,Banished,MoveReason.Banish)) return false;
                    if (!commit) return true;
                    events.Clear();
                    if (!GoblinCrown(p,s,j,i,pos)) return false;
                }
                else
                {
                    if (Zone(j)!=Monster || Goblin(j) || !HasBackRowSpace(p) || cards[j].banishOnLeave) return false;
                    if (!commit) return true;
                    events.Clear();
                    if (!Move(i,Graveyard,MoveReason.Move) || !Move(j,Graveyard,MoveReason.Move) ||
                        !Move(s,Monster,MoveReason.Summon,p,procedure:true,position:dest)) return false;
                    GoblinEquip(j,s,p);
                    EmitEraTrigger(59650, "equip", p, s, new[] { j });
                }
            }
            procedureUsed.Add((p,id));
            return true;
        }

        internal bool EraReplacement(int p,int victim,int substitute)
        {
            if (!Has(victim) || !Has(substitute) || Controller(victim)!=p || !Field(Zone(victim)) ||
                !cards[victim].up || victim==substitute) return false;
            if (cards[victim].card.id==39770 && Zone(victim)==Monster)
                return Zone(substitute)==Monster && Controller(substitute)==p && cards[substitute].up &&
                    EraGender(substitute)=="Female" && !HasChange(victim,Change.Silence);
            if (!Goblin(victim) || Zone(substitute)!=Attached) return false;
            foreach(var e in equipment)
                if (e.host==AttachedTo(substitute) && cards[e.equip].card.id==79653 &&
                    Controller(e.equip)==p && ActiveEquipment(e.equip)) return true;
            return false;
        }

        internal bool EraSelected(int s) => cards[s].replacement!=0 && cards[s].replacementTurn==Turn;
    }
}
