using System.Globalization;

namespace MistEra.Duels
{
    internal static class DuelFaceLabels
    {
        private static string Label(string key, string fallback) =>
            LocalizeDictionary.HasKey(key) ? LocalizeDictionary.QueryThenParse(key) : fallback;

        private static string DeckValue(string value) => Label("deck_value_" + value, value);

        public static bool IsTuner(CardsDB.CardInfo card) =>
            card.tuner || card.typeline?.Contains("Tuner") == true ||
            card.type?.IndexOf("Tuner", System.StringComparison.OrdinalIgnoreCase) >= 0;

        public static bool IsPendulum(CardsDB.CardInfo card) =>
            card != null && (
                card.typeline?.Contains("Pendulum") == true ||
                card.type?.IndexOf("Pendulum", System.StringComparison.OrdinalIgnoreCase) >= 0);

        public static bool TryPendulumScales(CardsDB.CardInfo card, out int left, out int right)
        {
            left = right = 0;
            if (!IsPendulum(card)) return false;
            if (Ocg.OcgLibrary.CardCount == 0)
                scr_Menu_DuelCanvas.EnsureOcgLibrary();
            Ocg.OcgLibrary.CardRow row = default;
            bool found = (card.id > 0 && Ocg.OcgLibrary.TryGetCard((uint)card.id, out row))
                || (card.ocgId > 0 && Ocg.OcgLibrary.TryGetCard((uint)card.ocgId, out row));
            if (!found) return false;
            left = (int)((row.level >> 24) & 0xff);
            right = (int)((row.level >> 16) & 0xff);
            return true;
        }

        public static bool IsEraToken(CardsDB.CardInfo card) =>
            card != null && card.type == "Token" && (card.typeline?.Contains("Persistent") == true ||
                (Ocg.OcgEraCards.UsesEraTokenRules(card.tags) && card.race != "Continuous" &&
                 card.typeline?.Contains("Overlay") != true && card.typeline?.Contains("Spell") != true &&
                 card.typeline?.Contains("Trap") != true));

        public static string TypeName(CardsDB.CardInfo card) =>
            IsEraToken(card) ? DeckValue("EraToken") : TypeName(card?.type);

        public static string LiveTypeName(string type, uint flags, CardsDB.CardInfo printed) =>
            type == "Token" && ((flags & Ocg.OcgEraCards.TypeEraToken) != 0 || IsEraToken(printed))
                ? DeckValue("EraToken") : TypeName(type);

        public static string TypeName(string type) => type switch
        {
            "Effect Monster" => Label("duel_face_effect", type),
            "Normal Monster" => Label("duel_face_normal", type),
            _ => DeckValue(type)
        };

        public static string Gender(CardsDB.CardInfo card) => Gender(card?.eraGender);

        public static string Gender(string eraGender) => string.IsNullOrEmpty(eraGender)
            ? string.Empty : Label("deck_builder_gender_" + eraGender, string.Empty);

        public static string Type(CardsDB.CardInfo card)
        {
            if (string.IsNullOrEmpty(card?.type)) return string.Empty;
            if (string.IsNullOrEmpty(card.race)) return TypeName(card);
            string race = DeckValue(card.race);
            if (card.type == "Spell Card")
                return string.Format(Label("duel_face_spell", "{0} Spell"), race);
            if (card.type == "Trap Card")
                return string.Format(Label("duel_face_trap", "{0} Trap"), race);
            return string.Format(Label("duel_face_monster", "{0}/{1}"), TypeName(card), race);
        }

        public static string LiveType(Ocg.OcgCardInfo info, CardsDB.CardInfo printed)
        {
            if (info == null || info.Type == 0) return Type(printed);
            string cardType = Ocg.OcgEraCards.CardTypeName(info.Type) ?? printed?.type;
            if (string.IsNullOrEmpty(cardType)) return string.Empty;
            if (cardType == "Spell Card")
                return string.Format(Label("duel_face_spell", "{0} Spell"), DeckValue(Ocg.OcgEraCards.SpellTrapSubType(info.Type)));
            if (cardType == "Trap Card")
                return string.Format(Label("duel_face_trap", "{0} Trap"), DeckValue(Ocg.OcgEraCards.SpellTrapSubType(info.Type)));
            string typeLabel = LiveTypeName(cardType, info.Type, printed);
            var races = Ocg.OcgEraCards.RaceNames(info.Race, printed?.race);
            if (races.Count == 0) return typeLabel;
            for (int i = 0; i < races.Count; i++) races[i] = DeckValue(races[i]);
            return string.Format(Label("duel_face_monster", "{0}/{1}"), typeLabel, string.Join("/", races));
        }

        public static CardAttribute ParseAttribute(string name) => name switch
        {
            "DARK" => CardAttribute.DARK,
            "LIGHT" => CardAttribute.LIGHT,
            "WIND" => CardAttribute.WIND,
            "FIRE" => CardAttribute.FIRE,
            "WATER" => CardAttribute.WATER,
            "EARTH" => CardAttribute.EARTH,
            "DIVINE" => CardAttribute.DIVINE,
            _ => CardAttribute.None
        };

        // Single-character emblems stay the same in every interface language.
        public static string Attribute(CardsDB.CardInfo card) =>
            card == null ? string.Empty : Attribute(card.type, card.attribute);

        public static string Attribute(string cardType, CardAttribute attr)
        {
            if (cardType == "Spell Card") return Label("duel_face_attr_spell", "魔");
            if (cardType == "Trap Card") return Label("duel_face_attr_trap", "罠");
            return attr switch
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

        private static string Number(int value) => value < 0 ? "?" : value.ToString(CultureInfo.InvariantCulture);
        public static string Attack(int value) => Label("duel_face_attack", "ATK") + Number(value);
        public static string Defense(int value) => Label("duel_face_defense", "DEF") + Number(value);
        public static string Link(int rating) => Label("duel_face_link", "LINK-") + Number(rating);
        public static string PendulumScale(int value) => Number(value);

    }
}
