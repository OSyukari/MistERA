using System.Globalization;

namespace MistEra.Duels
{
    internal static class DuelFaceLabels
    {
        private static string Label(string key, string fallback) =>
            LocalizeDictionary.HasKey(key) ? LocalizeDictionary.QueryThenParse(key) : fallback;

        private static string DeckValue(string value) => Label("deck_value_" + value, value);

        public static string Type(CardsDB.CardInfo card)
        {
            if (string.IsNullOrEmpty(card?.type)) return string.Empty;
            if (string.IsNullOrEmpty(card.race)) return DeckValue(card.type);
            string race = DeckValue(card.race);
            if (card.type == "Spell Card")
                return string.Format(Label("duel_face_spell", "{0} Spell"), race);
            if (card.type == "Trap Card")
                return string.Format(Label("duel_face_trap", "{0} Trap"), race);
            return string.Format(Label("duel_face_monster", "{0}/{1}"), DeckValue(card.type), race);
        }

        // Single-character emblems stay the same in every interface language.
        public static string Attribute(CardsDB.CardInfo card)
        {
            if (card == null) return string.Empty;
            if (card.type == "Spell Card") return Label("duel_face_attr_spell", "魔");
            if (card.type == "Trap Card") return Label("duel_face_attr_trap", "罠");
            return card.attribute switch
            {
                CardAttribute.DARK => Label("duel_face_attr_dark", "暗"),
                CardAttribute.LIGHT => Label("duel_face_attr_light", "光"),
                CardAttribute.WIND => Label("duel_face_attr_wind", "風"),
                CardAttribute.FIRE => Label("duel_face_attr_fire", "炎"),
                CardAttribute.WATER => Label("duel_face_attr_water", "水"),
                CardAttribute.EARTH => Label("duel_face_attr_earth", "地"),
                CardAttribute.DIVINE => Label("duel_face_attr_divine", "神"),
                _ => string.Empty
            };
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
        public static string Attack(int value) => Label("duel_face_attack", "ATK") + Number(value);
        public static string Defense(int value) => Label("duel_face_defense", "DEF") + Number(value);
        public static string Link(int rating) => Label("duel_face_link", "LINK-") + Number(rating);

        public static string Stars(int count, bool rank, bool compact)
        {
            if (count <= 0) return string.Empty;
            string star = Label(rank ? "duel_face_rank" : "duel_face_level", "★");
            return compact ? star + "×" + Number(count) : new string(star[0], count);
        }
    }
}
