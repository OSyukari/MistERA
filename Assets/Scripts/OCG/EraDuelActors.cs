namespace MistEra.Duels
{
    public static class EraDuelActors
    {
        // Only specific source character records can match a recruited actor.
        // Two unrelated monsters may use the same racial base.
        private static string Dedicated(int identity)
        {
            switch (identity)
            {
                case 1880: return "era_duel_1880";
                case 1881: return "era_duel_1881";
                case 1883: return "era_duel_1883";
                case 1884: return "era_duel_1884";
                case 1888: return "era_duel_1888";
                case 1930: return "era_duel_1930";
                default: return null;
            }
        }

        public static string TemplateId(int identity, CardsDB.CardInfo card)
        {
            string dedicated = Dedicated(identity);
            if (dedicated != null) return dedicated;
            // Do not turn a genderless monster into an eligible target for a gendered effect.
            if (card == null || (card.eraGender != "Male" && card.eraGender != "Female" && card.eraGender != "Futanari")) return null;
            string suffix = card.eraGender == "Male" ? "Male" : "Female";
            switch (card.race)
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
                if (actor == null || actor.isTemporaryActor ||
                    (actor.BaseID != id && actor.baseTemplateID != id)) continue;
                if (result == null || actor.RefID < result.RefID) result = actor;
            }
            return result;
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

        public static Character_Trainable CreateTemporary(int identity, CardsDB.CardInfo card)
        {
            string id = TemplateId(identity, card);
            var campaign = scr_System_CampaignManager.current;
            if (id == null || campaign == null) return null;
            var actor = campaign.InstantiateCharacter_FromBaseID(id, campaign.TemporaryRoom, temporaryActor: true);
            if (actor == null) return null;
            if (Dedicated(identity) == null) actor.SetName(DuelNames.Card(card), "", "", "");
            return actor;
        }
    }
}
