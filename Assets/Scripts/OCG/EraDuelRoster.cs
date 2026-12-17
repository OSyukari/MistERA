using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MistEra.Duels
{
    /// <summary>
    /// Campaign bindings use trainable RefIDs, including zero for the player.
    /// Configure with the full catalog after loading. Always pass the original
    /// definition ID, independent of the copy's current name, zone or controller.
    /// </summary>
    [Serializable]
    public sealed class EraDuelRoster
    {
        [JsonProperty] private Dictionary<int, int> bindings = new Dictionary<int, int>();
        [JsonProperty] private Dictionary<int, int> automatic = new Dictionary<int, int>();
        [JsonProperty] private Dictionary<int, int> duelistCards = new Dictionary<int, int>();
        [JsonProperty] private HashSet<int> owned = new HashSet<int>();
        [JsonProperty] private Dictionary<int,int> practiceCopies;
        [JsonProperty] private int firstDuelist = -1, secondDuelist = -1;

        [NonSerialized, JsonIgnore] private Dictionary<int, int[]> links;

        public void Configure(IEnumerable<CardsDB.CardInfo> cards)
        {
            if (cards == null) throw new ArgumentNullException(nameof(cards));
            var index = new Dictionary<int, int[]>();
            var primary = new Dictionary<string,int>(StringComparer.Ordinal);
            foreach (var card in cards)
            {
                index[card.id] = card.eraLinks;
                if (string.IsNullOrEmpty(card.name)) continue;
                if (card.eraLinks?.Length > 0) primary[card.name] = card.eraLinks[0];
                else if (!primary.ContainsKey(card.name)) primary.Add(card.name, card.id);
            }
            foreach (var card in cards)
            {
                if (string.IsNullOrEmpty(card.name) || card.eraLinks?.Length > 0) continue;
                int key = primary[card.name];
                if (key == card.id) continue;
                index[card.id] = new[] {key};
                if (bindings.TryGetValue(card.id, out int manual) && !bindings.ContainsKey(key))
                    bindings[key] = manual;
                bindings.Remove(card.id);
            }
            links = index;
        }

        private int[] Links(int originalCardId)
        {
            if (links == null) throw new InvalidOperationException("Configure the duel roster with the card catalog first.");
            if (originalCardId <= 0) throw new ArgumentOutOfRangeException(nameof(originalCardId));
            links.TryGetValue(originalCardId, out var ids);
            return ids != null && ids.Length != 0 ? ids : null;
        }

        // Slot count is stable even when one or more linked characters are absent.
        public int Count(int originalCardId) => Links(originalCardId)?.Length ?? 1;

        private int Identity(int originalCardId, int slot)
        {
            var ids = Links(originalCardId);
            if ((uint)slot >= (uint)(ids?.Length ?? 1)) throw new ArgumentOutOfRangeException(nameof(slot));
            return ids == null ? originalCardId : ids[slot];
        }

        public void Bind(int originalCardId, int refId, int slot = 0)
        {
            int key = Identity(originalCardId, slot);
            if (refId < -1) throw new ArgumentOutOfRangeException(nameof(refId));
            if (refId == -1) bindings.Remove(key);
            else bindings[key] = refId;
        }

        public void BindDuelist(int player, int refId)
        {
            if (refId < -1) throw new ArgumentOutOfRangeException(nameof(refId));
            if (player == 0) firstDuelist = refId;
            else if (player == 1) secondDuelist = refId;
            else throw new ArgumentOutOfRangeException(nameof(player));
        }

        private static Character_Trainable Find(int refId)
        {
            var campaign = scr_System_CampaignManager.current;
            if (refId < 0 || campaign == null) return null;
            var actor = campaign.FindInstanceByID(refId);
            return actor == null ? null : actor;
        }

        // Characters standing in for cards in the current duel (practice copies once isolated).
        public IEnumerable<Character_Trainable> CardActors()
        {
            if (automatic != null)
                foreach (int id in automatic.Values)
                    if (Find(id) is Character_Trainable actor) yield return actor;
            if (bindings != null)
                foreach (int id in bindings.Values)
                    if (Participant(id) is Character_Trainable actor) yield return actor;
        }

        public Character_Trainable ResolveDuelist(int player)
        {
            if (player == 0) return Participant(firstDuelist);
            if (player == 1) return Participant(secondDuelist);
            throw new ArgumentOutOfRangeException(nameof(player));
        }

        public Character_Trainable Resolve(int originalCardId, int slot = 0)
        {
            int key = Identity(originalCardId, slot);
            if (bindings.TryGetValue(key, out int manual) && Participant(manual) is Character_Trainable actor)
                return actor;
            return automatic.TryGetValue(key, out int id) ? Find(id) : null;
        }

        internal bool HasBindingTables => owned != null && automatic != null && bindings != null;
        public bool Owns(int refId) => owned?.Contains(refId) == true;

        internal Character_Trainable EventActor(int id, bool reflectExperience)
        {
            if (id == DuelState.MaterialTokenId) return null;
            var actor = id < 0 ? ResolveDuelist(-id-1) : Resolve(id);
            if (!reflectExperience && (actor == null || !actor.isTemporaryActor || !Owns(actor.RefID))) return null;
            return actor;
        }

        // Copies share an actor, but their rule states belong to their individual board slots.
        [NonSerialized, JsonIgnore] HashSet<Character_Trainable> arousedActors, nextArousedActors;
        internal void SyncArousal(DuelState state, bool reflectExperience)
        {
            if (state.Finished)
            {
                ClearArousal();
                return;
            }
            for (int i = 0; i < state.Count; i++)
            {
                if (state.Zone(i) != CardZone.Monster || !state.IsAroused(i)) continue;
                var actor = EventActor(state.EraActorId(i), reflectExperience);
                if (actor != null) (nextArousedActors ??= new HashSet<Character_Trainable>()).Add(actor);
            }
            if (arousedActors != null)
            {
                foreach (var actor in arousedActors)
                    if (actor != null && nextArousedActors?.Contains(actor) != true) actor.Stats.SetDuelArousal(false);
                arousedActors.Clear();
            }
            if (nextArousedActors != null)
                foreach (var actor in nextArousedActors) actor.Stats.SetDuelArousal(true);
            (arousedActors, nextArousedActors) = (nextArousedActors, arousedActors);
        }

        internal void SetOcgArousal(Character_Trainable actor, bool aroused)
        {
            if (actor == null) return;
            if (aroused)
            {
                (arousedActors ??= new HashSet<Character_Trainable>()).Add(actor);
                actor.Stats.SetDuelArousal(true);
            }
            else
            {
                arousedActors?.Remove(actor);
                actor.Stats.SetDuelArousal(false);
            }
        }

        void ClearArousal()
        {
            if (arousedActors == null) return;
            foreach (var actor in arousedActors)
                if (actor != null) actor.Stats.SetDuelArousal(false);
            arousedActors.Clear();
        }

        Character_Trainable Participant(int id)
        {
            if (practiceCopies == null) return Find(id);
            return practiceCopies.TryGetValue(id, out int copy) ? Find(copy) : null;
        }

        public void IsolatePractice(Func<Character_Trainable,Character_Trainable> duplicate)
        {
            practiceCopies = new Dictionary<int,int>();
            void Copy(int id)
            {
                if (practiceCopies.ContainsKey(id)) return;
                var actor = Find(id);
                if (actor == null) return;
                var copy = duplicate(actor);
                if (copy == null || !copy.isTemporaryActor || copy.RefID <= 0 || copy == actor)
                    throw new InvalidOperationException("Practice copy failed");
                owned.Add(copy.RefID);
                practiceCopies.Add(id, copy.RefID);
            }
            Copy(firstDuelist);
            Copy(secondDuelist);
            foreach (int id in bindings.Values) Copy(id);
            foreach (int id in automatic.Values) if (!owned.Contains(id)) Copy(id);
            foreach (var pair in new List<KeyValuePair<int,int>>(automatic))
                if (practiceCopies.TryGetValue(pair.Value, out int copy)) automatic[pair.Key] = copy;
        }

        // Campaign reference numbers can be recycled immediately after removal.
        public void Forget(int refId)
        {
            if (arousedActors != null)
            {
                foreach (var actor in arousedActors)
                    if (actor != null && actor.RefID == refId)
                    {
                        actor.Stats.SetDuelArousal(false);
                        arousedActors.Remove(actor);
                        break;
                    }
            }
            if (firstDuelist == refId) firstDuelist = -1;
            if (secondDuelist == refId) secondDuelist = -1;
            owned?.Remove(refId);
            RemoveMatches(bindings, refId);
            RemoveMatches(automatic, refId);
            duelistCards?.Remove(refId);
            if (practiceCopies != null) RemoveMatches(practiceCopies, refId);
        }

        static void RemoveMatches(Dictionary<int,int> map, int refId)
        {
            if (map == null) return;
            List<int> keys = null;
            foreach (var pair in map)
                if (pair.Value == refId) (keys ??= new List<int>()).Add(pair.Key);
            if (keys != null) foreach (var key in keys) map.Remove(key);
        }

        private IEnumerable<(CardsDB.CardInfo card, int key, Character_Trainable bound)> Assignments(
            IEnumerable<CardsDB.CardInfo> cards)
        {
            var seen = new HashSet<int>();
            foreach (var card in cards)
            {
                if (card.type != "Token" && card.type?.Contains("Monster") != true) continue;
                if (string.IsNullOrEmpty(card.eraGender) && Links(card.id) == null) continue;
                for (int slot = 0; slot < Count(card.id); slot++)
                {
                    int key = Identity(card.id, slot);
                    if (seen.Add(key)) yield return (card, key, Resolve(card.id, slot));
                }
            }
        }

        internal IEnumerable<(CardsDB.CardInfo card, string name, bool temporary)> PreviewAssignments(
            IEnumerable<CardsDB.CardInfo> cards)
        {
            foreach (var (card, key, bound) in Assignments(cards))
            {
                var actor = bound ?? EraDuelActors.FindProjection(key);
                if (actor != null) yield return (card, actor.FullName, actor.isTemporaryActor);
                // A defined character is created as a persistent resident when the duel starts.
                else yield return (card, EraDuelActors.TemporaryName(key, card), !EraDuelActors.HasResident(key));
            }
        }

        public void Prepare(IEnumerable<CardsDB.CardInfo> cards, Func<int, Character_Trainable> project,
            Func<int, CardsDB.CardInfo, Character_Trainable> generate)
        {
            foreach (var (card, key, bound) in Assignments(cards))
            {
                if (bound != null) continue;
                var actor = project(key);
                if (actor == null)
                {
                    actor = generate(key, card);
                    if (actor == null || !actor.isTemporaryActor || actor.RefID <= 0)
                        throw new InvalidOperationException($"Cannot create duel character {key} for {card.name}");
                    owned.Add(actor.RefID);
                }
                automatic.Add(key, actor.RefID);
            }
        }

        public void Release(Action<Character_Trainable> unregister)
        {
            ClearArousal();
            var retiring = owned;
            owned = new HashSet<int>();
            automatic?.Clear();
            practiceCopies = null;
            if (retiring == null) return;
            foreach (int id in retiring)
            {
                var actor = Find(id);
                if (actor != null && actor.isTemporaryActor) unregister(actor);
            }
        }

        public bool IsFemale(int originalCardId, bool fallback, int slot = 0)
        {
            var actor = Resolve(originalCardId, slot);
            return actor == null ? fallback : actor.isFemale;
        }

        /// <summary>Reverse registry: duelist RefID -> spawned/linked card ID.</summary>
        public void RegisterDuelistCard(int duelistRefId, int cardId)
        {
            if (duelistRefId < 0 || cardId <= 0) return;
            duelistCards ??= new Dictionary<int, int>();
            duelistCards[duelistRefId] = cardId;
        }

        public bool TryGetDuelistCard(int duelistRefId, out int cardId)
        {
            cardId = 0;
            if (duelistRefId < 0) return false;
            if (duelistCards != null && duelistCards.TryGetValue(duelistRefId, out cardId) && cardId > 0) return true;
            // Also check if any card binding already points to this duelist character
            foreach (var pair in bindings)
                if (pair.Value == duelistRefId && pair.Key > 0) { cardId = pair.Key; return true; }
            foreach (var pair in automatic)
                if (pair.Value == duelistRefId && pair.Key > 0) { cardId = pair.Key; return true; }
            return false;
        }

        public bool IsValidDuelist(int player)
        {
            var actor = ResolveDuelist(player);
            if (actor == null) return false;
            if (actor.isTemporaryActor && (string.IsNullOrEmpty(actor.BaseID) || actor.BaseID.Contains("dummy", StringComparison.OrdinalIgnoreCase)))
                return false;
            return true;
        }

        public static string ExactGender(Character_Trainable actor)
        {
            if (actor == null) return null;
            bool femaleApp = actor.Appearance == Humanoid_GenderAppearance.Female;
            bool hasPenis = actor.Body != null && actor.Body.HasBodyTag("penis");
            if (femaleApp && hasPenis) return "Futanari";
            return actor.isFemale ? "Female" : "Male";
        }

        /// <summary>Capture exact gender strings (Female / Male / Futanari) once at setup.</summary>
        public Dictionary<int, string> SnapshotGenderStrings()
        {
            if (links == null) throw new InvalidOperationException("Configure the duel roster with the card catalog first.");
            var result = new Dictionary<int, string>();
            if (bindings.Count == 0 && automatic.Count == 0) return result;
            foreach (int id in links.Keys)
            {
                int slots = Count(id);
                for (int i = 0; i < slots; i++)
                {
                    var actor = Resolve(id, i);
                    if (actor == null) continue;
                    result.Add(id, ExactGender(actor));
                    break;
                }
            }
            return result;
        }

        /// <summary>Capture once at setup. Forks and replay never consult the live campaign.</summary>
        public Dictionary<int, bool> SnapshotGenders()
        {
            if (links == null) throw new InvalidOperationException("Configure the duel roster with the card catalog first.");
            var result = new Dictionary<int, bool>();
            if (bindings.Count == 0 && automatic.Count == 0) return result;
            foreach (int id in links.Keys)
            {
                int slots = Count(id);
                for (int i = 0; i < slots; i++)
                {
                    var actor = Resolve(id, i);
                    if (actor == null) continue;
                    result.Add(id, actor.isFemale);
                    break;
                }
            }
            return result;
        }
    }
}
