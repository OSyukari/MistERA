namespace MistEra.Duels
{
    public static class EraDuelActors
    {
        // Only specific source character records can match a recruited actor.
        // Two unrelated monsters may use the same racial base.
        // A card names its character with eraCharacter (character baseID). One card serves every card
        // of its identity. Characters never claim cards.
        private static System.Collections.Generic.Dictionary<int, string> dedicated;
        private static System.Collections.Generic.Dictionary<string, int[]> characterCards;
        private static System.Collections.Generic.Dictionary<string, int> primaryMonsters;

        // Second pass once every card is serialized: which character maps to which cards.
        public static void Configure(System.Collections.Generic.IReadOnlyList<CardsDB.CardInfo> cards)
        {
            var byIdentity = new System.Collections.Generic.Dictionary<int, string>();
            var declared = new System.Collections.Generic.Dictionary<int, string>();
            var monsters = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.Ordinal);
            foreach (var card in cards)
            {
                if (string.IsNullOrEmpty(card.eraCharacter)) continue;
                int assigned = card.AssignedEraId();
                if (assigned > 0) declared[assigned] = card.eraCharacter;
                // Alternate forms share the character, but only the original has its ERA number.
                if (assigned > 0 && assigned == card.eraocgId && card.id != DeckCatalog.PlayerCardId &&
                    card.type?.EndsWith("Monster", System.StringComparison.Ordinal) == true)
                    monsters.TryAdd(card.eraCharacter, card.id);
                int identity = Identity(card);
                if (byIdentity.TryGetValue(identity, out var other))
                {
                    if (other != card.eraCharacter)
                        UnityEngine.Debug.LogWarning($"Identity {identity} names both {other} and {card.eraCharacter}. Using {other}.");
                }
                else byIdentity.Add(identity, card.eraCharacter);
            }
            // A generated character can occur only in a secondary slot. Character_Bases is
            // registered before Cards in MasterList. Standalone catalogs still have declarations.
            var bases = scr_System_Serializer.current?.MasterList?.Character_Bases;
            foreach (var card in cards)
            {
                var links = card.LinkedIdentities();
                if (links == null) continue;
                foreach (int link in links)
                {
                    if (link <= 0 || byIdentity.ContainsKey(link)) continue;
                    if (!declared.TryGetValue(link, out var template))
                    {
                        template = "era_duel_" + link;
                        if (bases?.GetByID(template) == null) continue;
                    }
                    byIdentity.Add(link, template);
                }
            }
            dedicated = byIdentity;
            primaryMonsters = monsters;
            characterCards = new System.Collections.Generic.Dictionary<string, int[]>(System.StringComparer.Ordinal);
            var lists = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<int>>(System.StringComparer.Ordinal);
            void Register(int identity, int cardId)
            {
                if (!byIdentity.TryGetValue(identity, out var baseID)) return;
                if (!lists.TryGetValue(baseID, out var list)) lists.Add(baseID, list = new System.Collections.Generic.List<int>());
                if (!list.Contains(cardId)) list.Add(cardId);
            }
            // Primary appearances stay first for character selection.
            foreach (var card in cards) Register(Identity(card), card.id);
            foreach (var card in cards)
            {
                var links = card.LinkedIdentities();
                if (links == null) continue;
                for (int i = 1; i < links.Length; i++) Register(links[i], card.id);
            }
            foreach (var pair in lists) characterCards.Add(pair.Key, pair.Value.ToArray());
            // A reloaded master list brings a new catalog and replaces the definitions.
            if (!ReferenceEquals(previewSource, cards))
            {
                previews.Clear();
                templateStills.Clear();
            }
            previewSource = cards;
        }

        private static object previewSource;

        public static int[] CardsOf(string baseID) =>
            characterCards != null && characterCards.TryGetValue(baseID, out var ids) ? ids : System.Array.Empty<int>();

        internal static int PrimaryMonster(string baseID) =>
            !string.IsNullOrEmpty(baseID) && primaryMonsters != null && primaryMonsters.TryGetValue(baseID, out int code)
                ? code : 0;

        // Character baseID standing for an identity, else null.
        public static string Character(int identity) => Dedicated(identity);

        /// <summary>
        /// True when the actor was instantiated from a dedicated character template (e.g. Ecclesia, Fleurdelis, Raye, Roze)
        /// rather than a generic racial template (e.g. era_duel_human_Female).
        /// </summary>
        public static bool IsDedicatedCharacter(Character_Trainable actor)
        {
            if (actor == null || characterCards == null) return false;
            return (!string.IsNullOrEmpty(actor.BaseID) && characterCards.ContainsKey(actor.BaseID))
                || (!string.IsNullOrEmpty(actor.baseTemplateID) && characterCards.ContainsKey(actor.baseTemplateID));
        }

        private static string Dedicated(int identity) =>
            dedicated != null && dedicated.TryGetValue(identity, out var id) ? id : null;

        public static string TemplateId(int identity, CardsDB.CardInfo card) =>
            Dedicated(identity) ?? GenericTemplate(card);

        static string GenericTemplate(CardsDB.CardInfo card, bool human = false)
        {
            // Do not turn a genderless monster into an eligible target for a gendered effect.
            if (card == null || (card.eraGender != "Male" && card.eraGender != "Female" && card.eraGender != "Futanari")) return null;
            string suffix = card.eraGender == "Male" ? "Male" : "Female";
            switch (human ? null : card.race)
            {
                case "Machine": return "era_duel_android_" + suffix;
                case "Dragon": return "era_duel_dragon_" + suffix;
                case "Spellcaster": return "era_duel_magician_" + suffix;
                default: return "era_duel_human_" + suffix;
            }
        }

        public static Character_Trainable FindProjection(int identity)
        {
            string id = Dedicated(identity);
            var campaign = scr_System_CampaignManager.current;
            if (id == null || campaign == null) return null;
            Character_Trainable result = null;
            foreach (var actor in campaign.AllCharacters)
            {
                if (actor == null || actor.isTemporaryActor || actor.SpiritOwnerRef.HasValue ||
                    (actor.BaseID != id && actor.baseTemplateID != id) || campaign.IsStasisCopy(actor)) continue;
                if (result == null || actor.RefID < result.RefID) result = actor;
            }
            return result;
        }

        // World characters (including practice opponents) remain independent of owner-specific spirits.
        private static readonly System.Collections.Generic.Dictionary<int, int> residents =
            new System.Collections.Generic.Dictionary<int, int>();
        private static scr_System_CampaignManager residentCampaign;

        public static bool HasResident(int identity) => Dedicated(identity) != null;

        public static int Identity(CardsDB.CardInfo card) =>
            card.eraLinks?.Length > 0 ? card.eraLinks[0] : card.CompatibleSourceLinks()?[0] ?? card.id;

        internal static int IdentityForCharacter(CardsDB.CardInfo card, string baseID)
        {
            var links = card.LinkedIdentities();
            if (links != null)
                foreach (int identity in links)
                    if (Dedicated(identity) == baseID) return identity;
            return Identity(card);
        }

        // Outside duels, a defined character that does not exist yet is shown from its definition: an owner-less
        // portrait (portraits, generated handlers and icon), so browsing cards never instantiates anyone.
        private static readonly System.Collections.Generic.Dictionary<string, PortraitManager> previews =
            new System.Collections.Generic.Dictionary<string, PortraitManager>();

        public static PortraitManager PreviewPortrait(int identity)
        {
            string id = Dedicated(identity);
            if (id == null) return null;
            if (!previews.TryGetValue(id, out var preview))
            {
                preview = new PortraitManager();
                preview.InitFromTemplate(id);
                previews.Add(id, preview);
            }
            return preview;
        }

        // Outside duels, the still image of a defined character that does not exist yet: its template's last portrait
        // handler, without building a portrait manager. Uses portrait_path first (fixed still injected for generated
        // ERAOCG characters), else a random pick from random_portrait_folder (campaign characters), else an exact
        // literal entry in Variants. Regex patterns are intentionally not scanned here. Full path, or "" when none.
        private static readonly System.Collections.Generic.Dictionary<string,
            (string path, PortraitManager.CharaPortrait_Image image)> templateStills = new();

        public static string TemplateStill(int identity) => TemplateStillInfo(identity).path;

        // Setup also needs the template's framing and flip settings for the full-size still.
        internal static (string path, PortraitManager.CharaPortrait_Image image) TemplateStillInfo(int identity)
        {
            string id = Dedicated(identity);
            if (id == null) return ("", null);
            if (templateStills.TryGetValue(id, out var cached)) return cached;
            var serializer = scr_System_Serializer.current;
            var list = serializer?.MasterList?.Character_Bases?.GetByID(id)?.Portrait?.portraitPriorityList;
            if (list != null && list.Count > 0 && list[list.Count - 1] is PortraitManager.CharaPortrait_Image image &&
                image.isValid())
            {
                string key = !string.IsNullOrEmpty(image.portrait_path) && serializer.ImageFileExists(image.portrait_path)
                    ? image.portrait_path : null;
                if (string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(image.random_portrait_folder))
                {
                    var files = serializer.GetAllImageFilesInFolder(image.random_portrait_folder);
                    if (files.Count > 0) key = Utility.GetRandomElement(files);
                }
                if (string.IsNullOrEmpty(key) && image.Variants != null)
                {
                    foreach (var variant in image.Variants)
                    {
                        if (variant == null || !variant.Enable || variant.PortraitVariantData == null) continue;
                        foreach (var entry in variant.PortraitVariantData)
                        {
                            if (!string.IsNullOrEmpty(entry) && serializer.ImageFileExists(entry)) { key = entry; break; }
                        }
                        if (!string.IsNullOrEmpty(key)) break;
                    }
                }
                if (!string.IsNullOrEmpty(key)) return templateStills[id] = (serializer.GetFullPath(key), image);
            }
            return templateStills[id] = ("", null);
        }

        public static Character_Trainable Resident(int identity)
        {
            var campaign = scr_System_CampaignManager.current;
            if (campaign == null || Dedicated(identity) == null) return null;
            if (residentCampaign != campaign)
            {
                residents.Clear();
                residentCampaign = campaign;
            }
            if (residents.TryGetValue(identity, out int refId) && campaign.FindInstanceByID(refId) is Character_Trainable known &&
                !known.isTemporaryActor && !known.SpiritOwnerRef.HasValue &&
                (known.BaseID == Dedicated(identity) || known.baseTemplateID == Dedicated(identity)))
                return known;
            var actor = FindProjection(identity);
            if (actor == null) actor = campaign.InstantiateReserved(Dedicated(identity));
            if (actor == null) return null;
            residents[identity] = actor.RefID;
            return actor;
        }

        internal static Character_Trainable Spirit(Character_Trainable owner, int identity, bool create)
        {
            var campaign = scr_System_CampaignManager.current;
            string template = Dedicated(identity);
            var collection = owner?.ExistingCardCollection;
            if (campaign == null || template == null || collection?.HasSpirit(template) != true) return null;
            int id = collection.SpiritActor(template);
            // A campaign can reuse a released RefID. Require both ends of the binding and the same template.
            if (id >= 0 && campaign.FindInstanceByID(id) is Character_Trainable actor &&
                actor.SpiritOwnerRef == owner.RefID && !actor.isTemporaryActor &&
                (actor.BaseID == template || actor.baseTemplateID == template)) return actor;
            if (!create || scr_System_Serializer.current?.MasterList?.Character_Bases?.GetByID(template) == null)
                return null;
            var spirit = campaign.InstantiateReserved(template);
            if (spirit == null) return null;
            spirit.SpiritOwnerRef = owner.RefID;
            collection.RememberSpirit(template, spirit.RefID);
            return spirit;
        }

        internal static string TemporaryName(int identity, CardsDB.CardInfo card)
        {
            string id = Dedicated(identity);
            if (id != null && LocalizeDictionary.Instance?.Index != null)
            {
                var template = scr_System_Serializer.current?.MasterList?.Character_Bases?.GetByID(id);
                if (template != null) return template.FullName;
            }
            return DuelNames.Card(card);
        }

        // Localized character full name for a numeric eraOCG identity / base ID (e.g. 1881 -> Fleurdelis),
        // checking live campaign actors, Character_Bases templates (dedicated or "era_duel_<id>"), then catalog cards.
        public static string CharacterFullName(int charId)
        {
            if (charId <= 0) return "";
            var actor = FindProjection(charId);
            if (actor != null && !string.IsNullOrEmpty(actor.FullName)) return actor.FullName;
            var bases = scr_System_Serializer.current?.MasterList?.Character_Bases;
            if (bases != null)
            {
                string dedicatedId = Dedicated(charId);
                var template = !string.IsNullOrEmpty(dedicatedId) ? bases.GetByID(dedicatedId) : null;
                if (template == null) template = bases.GetByID("era_duel_" + charId);
                if (template != null && !string.IsNullOrEmpty(template.FullName)) return template.FullName;
            }
            var catalog = DuelCatalog.Current;
            if (catalog != null)
            {
                var all = catalog.AllCards;
                for (int i = 0; i < all.Count; i++)
                {
                    var c = all[i];
                    if (c == null) continue;
                    if (Identity(c) == charId || c.eraocgId == charId || c.id == charId)
                    {
                        string cardName = DuelNames.Card(c);
                        if (!string.IsNullOrEmpty(cardName)) return cardName;
                    }
                }
            }
            return null;
        }

        public static Character_Trainable CreateTemporary(int identity, CardsDB.CardInfo card)
        {
            string dedicatedId = Dedicated(identity);
            string id = dedicatedId ?? GenericTemplate(card);
            var campaign = scr_System_CampaignManager.current;
            if (id == null || campaign == null)
            {
                UnityEngine.Debug.LogError($"Cannot prepare duel character {identity} for card {card?.id}: missing template or campaign.");
                return null;
            }
            var bases = scr_System_Serializer.current.MasterList.Character_Bases;
            bool Available(string template) => template != null &&
                (bases.GetByID(template) != null || bases.GetGeneratorByID(template) != null);
            if (!Available(id))
            {
                string fallback = GenericTemplate(card);
                if (!Available(fallback)) fallback = GenericTemplate(card, human: true);
                if (!Available(fallback)) fallback = null;
                UnityEngine.Debug.LogError($"Missing duel character {id} for card {card.id} ({card.name}), " +
                    $"identity {identity}. Temporary placeholder: {fallback ?? "unavailable"}.");
                if (fallback == null) return null;
                id = fallback;
            }
            var actor = campaign.InstantiateCharacter_FromBaseID(id, campaign.TemporaryRoom, temporaryActor: true);
            if (actor == null) return null;
            if (id != dedicatedId) actor.SetName(DuelNames.Card(card), "", "", "");
            return actor;
        }
    }
}
