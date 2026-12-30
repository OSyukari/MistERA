using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MistEra.Duels
{
    public static class DuelistCardStats
    {
        public static (int attack, int level) ForSize(string size) => size switch
        {
            "trait_Size_P_tiny" => (500, 1),
            "trait_Size_P_small" => (1000, 2),
            "trait_Size_P_average" => (1500, 3),
            "trait_Size_P_big" => (2000, 4),
            "trait_Size_P_huge" => (2500, 6),
            _ => (0, 1)
        };

        // Read the live body at each reply. ATK and Level can independently remain automatic.
        public static (int attack, int level) Effective(string size, CardOverrides edits)
        {
            var stats = ForSize(size);
            return (edits?.atk ?? stats.attack, edits?.level ?? stats.level);
        }

        // Apply to the per-character view only. The catalog template must remain immutable.
        public static void Apply(CardsDB.CardInfo card, Character_Trainable actor)
        {
            if (actor == null) return;
            var edits = actor.SavedCardOverrides;
            card.name = actor.FullName;
            card.type = "Normal Monster";
            card.race = string.IsNullOrEmpty(edits?.race) ? "Warrior" : edits.race;
            card.attribute = Enum.TryParse<CardAttribute>(edits?.attribute, true, out var attr) &&
                attr >= CardAttribute.DARK && attr <= CardAttribute.DIVINE ? attr : CardAttribute.DARK;
            card.eraGender = EraDuelRoster.ExactGender(actor);
            (card.atk, card.level) = ForSize(actor.Body?.Size_P?.ID);
            card.def = 0;
            card.tuner = false;
            edits?.ApplyStats(card);
        }
    }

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
        // Null in old matches whose single table served both decks. New matches keep
        // the two owners separate even if one deck has no assigned actors.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] private Dictionary<int, int> opponentAutomatic;
        internal bool OwnerScoped => opponentAutomatic != null;
        [JsonProperty] private Dictionary<int, int> duelistCards = new Dictionary<int, int>();
        [JsonProperty] private HashSet<int> owned = new HashSet<int>();
        [JsonProperty] private Dictionary<int,int> practiceCopies;
        [JsonProperty] private int firstDuelist = -1, secondDuelist = -1;

        [NonSerialized, JsonIgnore] private Dictionary<int, int[]> links;
        [NonSerialized, JsonIgnore] internal HashSet<int> CorruptedActorRefs;

        public void Configure(IEnumerable<CardsDB.CardInfo> cards)
        {
            if (cards == null) throw new ArgumentNullException(nameof(cards));
            var index = new Dictionary<int, int[]>();
            var primary = new Dictionary<string,int>(StringComparer.Ordinal);
            foreach (var card in cards)
            {
                var identities = card.LinkedIdentities();
                index[card.id] = identities;
                if (card.id == DeckCatalog.PlayerCardId || card.id != CustomCards.BaseId(card.id) ||
                    string.IsNullOrEmpty(card.name)) continue;
                if (identities?.Length > 0) primary[card.name] = identities[0];
                else if (!primary.ContainsKey(card.name)) primary.Add(card.name, card.id);
            }
            foreach (var card in cards)
            {
                if (card.id == DeckCatalog.PlayerCardId || card.id != CustomCards.BaseId(card.id) ||
                    string.IsNullOrEmpty(card.name) || index[card.id]?.Length > 0) continue;
                int key = primary[card.name];
                if (key == card.id) continue;
                index[card.id] = new[] {key};
                if (bindings.TryGetValue(card.id, out int manual) && !bindings.ContainsKey(key))
                    bindings[key] = manual;
                bindings.Remove(card.id);
            }
            // Older saves used the card ID until its first source link was imported.
            if (bindings.Count > 0 || automatic.Count > 0 || opponentAutomatic?.Count > 0)
            {
                var slots = new HashSet<int>();
                foreach (var group in index.Values)
                    if (group != null) slots.UnionWith(group);
                MigrateSourceBindings(cards, slots, bindings);
                MigrateSourceBindings(cards, slots, automatic);
                if (OwnerScoped) MigrateSourceBindings(cards, slots, opponentAutomatic);
            }
            links = index;
        }

        private int[] Links(int originalCardId)
        {
            originalCardId = CustomCards.BaseId(originalCardId);
            if (links == null) throw new InvalidOperationException("Configure the duel roster with the card catalog first.");
            if (originalCardId <= 0) throw new ArgumentOutOfRangeException(nameof(originalCardId));
            links.TryGetValue(originalCardId, out var ids);
            return ids != null && ids.Length != 0 ? ids : null;
        }

        // Slot count is stable even when one or more linked characters are absent.
        public int Count(int originalCardId) => Links(originalCardId)?.Length ?? 1;

        // 59740 ERB L270–274. Keep the first deck representation for each saint,
        // including secondary slots, but always perform the scene in source order.
        static readonly string[] LubellionSaints =
            { "era_duel_1880", "era_duel_1881", "era_duel_1882", "era_duel_1883", "era_duel_1888" };

        internal (int code, int slot)[] LubellionSlots(IEnumerable<int> startingDeck)
        {
            var matches = new (int code, int slot)[LubellionSaints.Length];
            foreach (int code in startingDeck)
            {
                if (code <= 0) continue;
                var ids = Links(code);
                for (int slot = 0; slot < (ids?.Length ?? 1); slot++)
                {
                    int key = ids == null ? CustomCards.BaseId(code) : ids[slot];
                    int index = Array.IndexOf(LubellionSaints, EraDuelActors.Character(key));
                    if (index >= 0 && matches[index].code == 0) matches[index] = (code, slot);
                }
            }
            return matches;
        }

        internal void AddLubellionSaints(IEnumerable<int> startingDeck, List<Character_Trainable> targets, int ownerSeat = -1)
        {
            foreach (var (code, slot) in LubellionSlots(startingDeck))
            {
                if (code == 0) continue;
                var actor = UnnumberedActor(code, Resolve(code, slot, ownerSeat));
                if (actor != null && !targets.Contains(actor)) targets.Add(actor);
            }
        }

        internal void AddLubellionSaints(List<CardsDB.CardInfo> deck, List<Character_Trainable> targets)
        {
            IEnumerable<int> StartingCodes()
            {
                foreach (var card in deck)
                    if (card.copies > 0) yield return card.id;
            }
            AddLubellionSaints(StartingCodes(), targets);
        }

        private static void MigrateSourceBindings(IEnumerable<CardsDB.CardInfo> cards,
            HashSet<int> slots, Dictionary<int, int> table)
        {
            if (table.Count == 0) return;
            Dictionary<int, int> candidates = null;
            foreach (var card in cards)
            {
                if (!table.TryGetValue(card.id, out int actor) || slots.Contains(card.id) ||
                    card.eraLinks?.Length > 0 || card.CompatibleSourceLinks() == null) continue;
                int key = card.eraSourceLinks[0];
                if (table.ContainsKey(key)) continue;
                candidates ??= new Dictionary<int, int>();
                // Different old assignments for the same identity cannot be merged safely.
                if (candidates.TryGetValue(key, out int prior) && prior != actor) actor = -1;
                candidates[key] = actor;
            }
            if (candidates == null) return;
            foreach (var card in cards)
            {
                if (card.eraLinks?.Length > 0 || card.CompatibleSourceLinks() == null ||
                    slots.Contains(card.id)) continue;
                int key = card.eraSourceLinks[0];
                if (!candidates.TryGetValue(key, out int actor) || actor == -1) continue;
                table[key] = actor;
                table.Remove(card.id);
            }
        }

        private int Identity(int originalCardId, int slot)
        {
            var ids = Links(originalCardId);
            if ((uint)slot >= (uint)(ids?.Length ?? 1)) throw new ArgumentOutOfRangeException(nameof(slot));
            return ids == null ? CustomCards.BaseId(originalCardId) : ids[slot];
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
            if (opponentAutomatic != null)
                foreach (int id in opponentAutomatic.Values)
                    if (Find(id) is Character_Trainable actor) yield return actor;
            if (bindings != null)
                foreach (int id in bindings.Values)
                    if (Participant(id) is Character_Trainable actor) yield return actor;
        }

        // Use the campaign preload path. Each actor can have custom portraits, while
        // global handlers and Spine data are shared with later physical copies.
        public System.Collections.IEnumerator CacheDuelPortraits(Action<float, string> progress, Ocg.OcgDuelHost host = null)
        {
            var actors = new List<Character_Trainable>();
            var seen = new HashSet<int>();
            void Add(Character_Trainable actor)
            {
                if (actor != null && seen.Add(actor.RefID)) actors.Add(actor);
            }

            // Seat artwork uses the original even when the event runs on a practice copy.
            for (int seat = 0; seat < 2; seat++)
            {
                Add(Find(DuelistId(seat)));
                Add(ResolveDuelist(seat));
            }
            foreach (var actor in CardActors()) Add(actor);
            if (bodies != null)
                foreach (int id in bodies.Values)
                {
                    var body = Find(id);
                    Add(body);
                    // DuelIdentity is restored lazily after loading a save.
                    if (body?.DuelSourceRef is int source) Add(Find(source));
                }

            // Raw tournament decks can have linked artwork without a roster assignment.
            // Warm those shared handlers without spawning actors or changing bindings.
            var templates = new List<string>();
            if (host != null)
            {
                var known = new HashSet<string>(StringComparer.Ordinal);
                foreach (var actor in actors) known.Add(actor.PortraitManager.PortraitTemplateID);
                for (int seat = 0; seat < 2; seat++)
                    foreach (int code in host.InitialDeckCodes(seat))
                    {
                        if (code <= 0) continue;
                        for (int slot = 0; slot < Count(code); slot++)
                        {
                            if (Resolve(code, slot) != null) continue;
                            string template = EraDuelActors.Character(Identity(code, slot));
                            if (!string.IsNullOrEmpty(template) && known.Add(template)) templates.Add(template);
                        }
                    }
            }
            double lastYield = UnityEngine.Time.realtimeSinceStartupAsDouble;
            int total = actors.Count + templates.Count;
            for (int i = 0; i < total; i++)
            {
                bool actorSlot = i < actors.Count;
                var actor = actorSlot ? actors[i] : null;
                if (actorSlot && actor == null) continue;
                string template = actorSlot ? actor.PortraitManager.PortraitTemplateID : templates[i - actors.Count];
                string name = actorSlot ? actor.CallName :
                    scr_System_Serializer.current?.MasterList?.Character_Bases?.GetByID(template)?.FullName;
                progress?.Invoke((float)i / total, name);
                // Let the name render before cold preparation. Batch warm entries on resume.
                if (i == 0 || scr_System_CentralControl.current?.NeedsGlobalPortraitCache(template) == true ||
                    UnityEngine.Time.realtimeSinceStartupAsDouble - lastYield >= 0.016)
                {
                    yield return null;
                    lastYield = UnityEngine.Time.realtimeSinceStartupAsDouble;
                }
                if (!actorSlot) yield return scr_System_CentralControl.current.CacheGlobalPortraitHandlers(template);
                else if (actor != null) yield return actor.PortraitManager.CacheInternal(actor);
            }
            progress?.Invoke(1f, null);
        }

        private int DuelistId(int player)
        {
            if (player == 0) return firstDuelist;
            if (player == 1) return secondDuelist;
            throw new ArgumentOutOfRangeException(nameof(player));
        }

        // The original seat IDs survive practice copies and projected card bodies.
        internal bool HasPlayerDuelist => firstDuelist == 0 || secondDuelist == 0;

        public Character_Trainable ResolveDuelist(int player) => Participant(DuelistId(player));

        // Card snapshots have positive IDs. Reserve -1 and -2 for the two seats,
        // even when the same identity also appears on a physical card.
        internal Character_Trainable DuelistBody(int seat)
        {
            var identity = ResolveDuelist(seat);
            return Isolated ? identity : PhysicalActor(-1 - seat, identity);
        }

        // Inspection must not create a physical actor just to read the seat's status.
        internal bool DuelistAroused(int seat)
        {
            if (Isolated) return IsOcgAroused(ResolveDuelist(seat));
            return bodies != null && bodies.TryGetValue(-1 - seat, out int id) && Owns(id) && IsOcgAroused(Find(id));
        }

        // Older notifications supply a definition but no physical card ID.
        internal Character_Trainable UnnumberedActor(int code, Character_Trainable identity)
        {
            if (identity == null || Isolated) return identity;
            if (code == -1 || code == DeckCatalog.PlayerCardId || code == Ocg.OcgDuelHost.DuelistAvatarSeat0)
                return DuelistBody(0);
            if (code == -2 || code == Ocg.OcgDuelHost.DuelistAvatarSeat1) return DuelistBody(1);
            return identity.isTemporaryActor ? identity : PhysicalActor(-3 - identity.RefID, identity);
        }

        // Art always belongs to the original seat occupant.
        public PortraitManager ResolveDuelistPortrait(int player) => Find(DuelistId(player))?.PortraitManager;

        public Character_Trainable Resolve(int originalCardId, int slot = 0, int ownerSeat = -1)
        {
            if (originalCardId == DeckCatalog.PlayerCardId && slot == 0) return ResolveDuelist(0);
            if (originalCardId == Ocg.OcgDuelHost.DuelistAvatarSeat0 && slot == 0) return ResolveDuelist(0);
            if (originalCardId == Ocg.OcgDuelHost.DuelistAvatarSeat1 && slot == 0) return ResolveDuelist(1);
            int key = Identity(originalCardId, slot);
            if (bindings.TryGetValue(key, out int manual) && Participant(manual) is Character_Trainable actor)
                return actor;
            if (ownerSeat == 1 && OwnerScoped)
                return opponentAutomatic.TryGetValue(key, out int other) ? Find(other) : null;
            if (automatic.TryGetValue(key, out int id)) return Find(id);
            // Only old callers that lack owner information may search either deck.
            return ownerSeat == -1 && OwnerScoped && opponentAutomatic.TryGetValue(key, out id) ? Find(id) : null;
        }

        internal bool HasBindingTables => owned != null && automatic != null && bindings != null;
        public bool Owns(int refId) => owned?.Contains(refId) == true;
        internal bool Isolated => practiceCopies != null;

        // Both physical cards and practice stand-ins are temporary, even when their
        // original character is a resident. Resolve both layers before testing it.
        internal bool HasDefinedActor(Character_Trainable actor)
        {
            var identity = actor?.SocialIdentity;
            if (identity == null) return false;
            if (!identity.isTemporaryActor) return true;
            if (EraDuelActors.IsDedicatedCharacter(identity)) return true;
            if (practiceCopies != null)
                foreach (var pair in practiceCopies)
                    if (pair.Value == identity.RefID)
                        return Find(pair.Key) is Character_Trainable original && !original.isTemporaryActor;
            return false;
        }

        internal Character_Trainable EventActor(int id, bool reflectExperience)
        {
            if (id == DuelState.MaterialTokenId) return null;
            var actor = id < 0 ? ResolveDuelist(-id-1) : Resolve(id);
            if (!reflectExperience && Isolated && (actor == null || !actor.isTemporaryActor || !Owns(actor.RefID))) return null;
            return actor;
        }

        // Physical IDs are stable within a replayed duel. The campaign already serializes
        // owned temporary actors, so the roster only needs their references.
        [JsonProperty] private Dictionary<int, int> bodies;
        // Unlike a monster's status, Wind affects a duelist body outside the board snapshot.
        [JsonProperty] private HashSet<int> windBodies;
        [NonSerialized, JsonIgnore] Character_Trainable firstTaggedSeat, secondTaggedSeat;
        internal void SetSeatTags(Character_Trainable owner = null, string[] ownerTags = null,
            Character_Trainable opponent = null, string[] opponentTags = null)
        {
            if (firstTaggedSeat != null) firstTaggedSeat.DuelSeatTags = null;
            if (secondTaggedSeat != null) secondTaggedSeat.DuelSeatTags = null;
            firstTaggedSeat = ownerTags == null ? null : owner;
            secondTaggedSeat = opponentTags == null ? null : opponent;
            if (firstTaggedSeat != null) firstTaggedSeat.DuelSeatTags = ownerTags;
            if (secondTaggedSeat != null) secondTaggedSeat.DuelSeatTags = opponentTags;
        }

        internal Character_Trainable BodyActor(int physicalId, Character_Trainable identity,
            string gender, int status, CardsDB.CardInfo card, List<string> providers = null)
        {
            if (identity == null || physicalId <= 0) return identity;
            var actor = PhysicalActor(physicalId, identity);
            if (actor == null) return null;
            actor.Body.ApplyDuelGender(gender);
            actor.SetDuelPresentation(status, EraCardTags.Resolve(card, status, providers));
            SetOcgArousal(actor, (status & 16) != 0);
            return actor;
        }

        Character_Trainable PhysicalActor(int physicalId, Character_Trainable identity)
        {
            if (identity == null) return null;
            var campaign = scr_System_CampaignManager.current;
            if (campaign == null) return null;
            bodies ??= new Dictionary<int, int>();
            var actor = bodies.TryGetValue(physicalId, out int id) && Owns(id) ? Find(id) : null;
            // A storage card may replace its represented character without changing zones.
            if (actor != null && actor.DuelSourceRef.HasValue && actor.DuelSourceRef != identity.RefID)
            {
                Forget(actor.RefID);
                campaign.RemoveDuelActor(actor);
                actor = null;
            }
            if (actor == null)
            {
                var seed = identity;
                if (practiceCopies != null)
                    foreach (var pair in practiceCopies)
                        if (pair.Value == identity.RefID) { seed = Find(pair.Key) ?? identity; break; }
                if (seed.Body == null) return null;
                actor = campaign.CreateDuelCopy(seed, true);
                if (actor == null) return null;
                owned.Add(actor.RefID);
                bodies[physicalId] = actor.RefID;
            }
            actor.DuelSourceRef = identity.RefID;
            actor.DuelIdentity = identity;
            return actor;
        }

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
                var actor = PhysicalActor(i + 1, EventActor(state.EraActorId(i), reflectExperience));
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

        internal bool IsOcgAroused(Character_Trainable actor) => actor != null &&
            (arousedActors?.Contains(actor) == true || windBodies?.Contains(actor.RefID) == true);

        internal void ApplyWind(Character_Trainable actor)
        {
            if (actor == null) return;
            (windBodies ??= new HashSet<int>()).Add(actor.RefID);
            SetOcgArousal(actor, true);
        }

        internal void RestoreWind()
        {
            if (windBodies == null) return;
            foreach (int id in windBodies) SetOcgArousal(Find(id), true);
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
            windBodies = null;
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

        // Compatibility for pre-projection practice saves and their serialization fixtures.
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
            if (OwnerScoped)
                foreach (var pair in new List<KeyValuePair<int,int>>(opponentAutomatic))
                {
                    if (!owned.Contains(pair.Value)) Copy(pair.Value);
                    if (practiceCopies.TryGetValue(pair.Value, out int copy)) opponentAutomatic[pair.Key] = copy;
                }
        }

        // Campaign reference numbers can be recycled immediately after removal.
        public void Forget(int refId)
        {
            windBodies?.Remove(refId);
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
            RemoveMatches(bodies, refId);
            RemoveMatches(bindings, refId);
            RemoveMatches(automatic, refId);
            RemoveMatches(opponentAutomatic, refId);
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
            IEnumerable<CardsDB.CardInfo> cards, int ownerSeat = -1)
        {
            var seen = new HashSet<int>();
            foreach (var card in cards)
            {
                if (card.id == DeckCatalog.PlayerCardId) continue;
                bool isMonsterOrToken = card.type == "Token" || card.type?.Contains("Monster") == true;
                if (!isMonsterOrToken && string.IsNullOrEmpty(card.eraGender)) continue;
                if (string.IsNullOrEmpty(card.eraGender) && Links(card.id) == null) continue;
                for (int slot = 0; slot < Count(card.id); slot++)
                {
                    int key = Identity(card.id, slot);
                    if (seen.Contains(key)) continue;
                    var bound = Resolve(card.id, slot, ownerSeat);
                    // A source link can identify artwork without providing a character template.
                    // Leave the slot available for manual binding or a later, gendered card.
                    if (bound == null && card.CompatibleSourceLinks() != null &&
                        EraDuelActors.TemplateId(key, card) == null) continue;
                    seen.Add(key);
                    yield return (card, key, bound);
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
                if (bound == null && !PrepareActor(card, key, project, generate, automatic))
                    throw new InvalidOperationException($"Cannot create duel character {key} for {card.name}");
        }

        internal IEnumerable<(CardsDB.CardInfo card, string name, bool temporary)> PreviewDeck(
            IEnumerable<CardsDB.CardInfo> cards, int seat, Character_Trainable owner, bool practice)
        {
            foreach (var (card, key, bound) in Assignments(cards, seat))
            {
                var actor = bound ?? (practice ? null : EraDuelActors.Spirit(owner, key, false));
                bool unlocked = !practice && EraDuelActors.Character(key) is string template &&
                    owner?.ExistingCardCollection?.HasSpirit(template) == true;
                yield return (card, actor?.FullName ?? EraDuelActors.TemporaryName(key, card),
                    actor != null ? actor.isTemporaryActor : !unlocked);
            }
        }

        // Give the loader a checkpoint after each complete assignment. Practice
        // never requests or mutates any owner's unlocked characters.
        internal IEnumerable<int> PrepareDeck(IEnumerable<CardsDB.CardInfo> cards, int seat, bool practice)
        {
            var owner = practice ? null : Find(DuelistId(seat));
            opponentAutomatic ??= new Dictionary<int, int>();
            var table = seat == 1 ? opponentAutomatic : automatic;
            Character_Trainable Project(int key) => EraDuelActors.Spirit(owner, key, true);
            foreach (var (card, key, bound) in Assignments(cards, seat))
            {
                if (bound == null && !PrepareActor(card, key, Project, EraDuelActors.CreateTemporary, table)) continue;
                yield return key;
            }
        }

        bool PrepareActor(CardsDB.CardInfo card, int key, Func<int, Character_Trainable> project,
            Func<int, CardsDB.CardInfo, Character_Trainable> generate, Dictionary<int, int> table)
        {
            var actor = project(key);
            if (actor == null)
            {
                actor = generate(key, card);
                // The live factory logs missing definitions. Leave an unavailable slot
                // unbound when even a gender-compatible placeholder is unavailable.
                if (actor == null) return false;
                if (!actor.isTemporaryActor || actor.RefID <= 0)
                    throw new InvalidOperationException($"Cannot create duel character {key} for {card.name}");
                owned.Add(actor.RefID);
            }
            table.Add(key, actor.RefID);
            return true;
        }

        internal void ResetBodies(Action<Character_Trainable> unregister)
        {
            ClearArousal();
            var retiring = bodies;
            bodies = null;
            SetSeatTags();
            if (retiring == null) return;
            foreach (int id in retiring.Values)
                if (owned.Remove(id) && Find(id) is Character_Trainable actor && actor.isTemporaryActor)
                    unregister(actor);
        }

        public void Release(Action<Character_Trainable> unregister)
        {
            ClearArousal();
            var retiring = owned;
            bodies = null;
            SetSeatTags();
            owned = new HashSet<int>();
            automatic?.Clear();
            opponentAutomatic = null;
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

        // Resolve once when starting a duel. Restored hosts keep their saved codes.
        public int OpponentMonster(int originalRef, int actorRef, string baseID, string templateID)
        {
            static bool Valid(int code) => code > 0 && code != DeckCatalog.PlayerCardId &&
                Ocg.OcgLibrary.TryGetCard((uint)code, out var row) && (row.type & Ocg.OcgEraCards.TypeMonster) != 0;

            if (duelistCards != null)
            {
                if (duelistCards.TryGetValue(originalRef, out int direct) && Valid(direct)) return direct;
                if (actorRef != originalRef && duelistCards.TryGetValue(actorRef, out int copy) && Valid(copy)) return copy;
            }
            int primary = EraDuelActors.PrimaryMonster(baseID);
            if (primary == 0) primary = EraDuelActors.PrimaryMonster(templateID);
            if (Valid(primary)) return primary;

            // Legacy bindings are indexed by identity. Only a printed card can stand in for a duelist.
            int Bound(Dictionary<int, int> map, int refId)
            {
                foreach (var pair in map)
                    if (pair.Value == refId && links.ContainsKey(pair.Key) && Valid(pair.Key)) return pair.Key;
                return 0;
            }
            int bound = Bound(bindings, originalRef);
            if (bound == 0) bound = Bound(automatic, originalRef);
            if (bound == 0 && actorRef != originalRef)
            {
                bound = Bound(bindings, actorRef);
                if (bound == 0) bound = Bound(automatic, actorRef);
            }
            return bound != 0 ? bound : Ocg.OcgDuelHost.DuelistAvatarSeat1;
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
            if (actor.Body != null)
            {
                bool hasPenis = actor.Body.HasBodyTag("penis");
                bool hasVagina = actor.Body.HasBodyTag("vagina");
                if (hasPenis && hasVagina) return "Futanari";
                if (hasVagina) return "Female";
                if (hasPenis) return "Male";
            }
            return actor.isFemale ? "Female" : "Male";
        }

        /// <summary>Capture exact gender strings (Female / Male / Futanari) once at setup.</summary>
        public Dictionary<int, string> SnapshotGenderStrings(int ownerSeat = -1)
        {
            if (links == null) throw new InvalidOperationException("Configure the duel roster with the card catalog first.");
            var result = new Dictionary<int, string>();
            if (bindings.Count == 0 && automatic.Count == 0 && !OwnerScoped) return result;
            foreach (int id in links.Keys)
            {
                int slots = Count(id);
                for (int i = 0; i < slots; i++)
                {
                    var actor = Resolve(id, i, ownerSeat);
                    if (actor == null) continue;
                    result.Add(id, ExactGender(actor));
                    break;
                }
            }
            return result;
        }

        /// <summary>Capture character baseIDs (baseTemplateID ?? BaseID) once at setup for Lua material matching.</summary>
        public Dictionary<int, string> SnapshotCharacterBaseIds()
        {
            if (links == null) throw new InvalidOperationException("Configure the duel roster with the card catalog first.");
            var result = new Dictionary<int, string>();
            if (bindings.Count == 0 && automatic.Count == 0 && !OwnerScoped) return result;
            foreach (int id in links.Keys)
            {
                int slots = Count(id);
                for (int i = 0; i < slots; i++)
                {
                    var actor = Resolve(id, i);
                    if (actor == null) continue;
                    string baseId = !string.IsNullOrEmpty(actor.baseTemplateID) ? actor.baseTemplateID : actor.BaseID;
                    if (!string.IsNullOrEmpty(baseId)) result.Add(id, baseId);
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
