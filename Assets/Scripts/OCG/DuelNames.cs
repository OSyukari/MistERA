using System.Globalization;

namespace MistEra.Duels
{
    // Card identities, filters and deck lists always use the original definitions.
    public static class DuelNames
    {
        public static string Description(CardsDB.CardInfo card)
        {
            if (card == null) return string.Empty;
            string key = "duel_card_desc_" + card.id.ToString(CultureInfo.InvariantCulture);
            // Only the curated dictionary supplies Simplified Chinese card text.
            // An untranslated card or a token without its own effect stays blank.
            string text;
            if (LocalizeDictionary.Instance != null && LocalizeDictionary.HasKey(key))
                text = LocalizeDictionary.QueryThenParse(key);
            else if (LocalizeDictionary.Instance?.Index?.cachedLang == "zh-cn")
                return string.Empty;
            else
                text = !string.IsNullOrEmpty(card.desc) ? card.desc : LocalCardText.Get(card.id);
            // The campaign font lacks the circled digits used by both source catalogs.
            for (int n = 0; n < 20; n++)
            {
                char marker = (char)('①' + n);
                if (text.IndexOf(marker) >= 0)
                    text = text.Replace(marker.ToString(), "(" + (n + 1).ToString(CultureInfo.InvariantCulture) + ")");
            }
            return text;
        }

        public static string Card(CardsDB.CardInfo card) =>
            card == null ? string.Empty : Card(card.id, card.name);

        public static string Card(int id, string fallback)
        {
            if (id <= 0 || LocalizeDictionary.Instance == null) return fallback;
            string key = "duel_card_" + id.ToString(CultureInfo.InvariantCulture);
            return LocalizeDictionary.HasKey(key) ? LocalizeDictionary.QueryThenParse(key) : fallback;
        }

        public static string AlternateName(CardsDB.CardInfo card) =>
            card == null ? string.Empty : AlternateName(card.id);

        public static string AlternateName(int id)
        {
            if (id <= 0 || LocalizeDictionary.Instance == null) return string.Empty;
            string key = "duel_card_alt_" + id.ToString(CultureInfo.InvariantCulture);
            return LocalizeDictionary.HasKey(key) ? LocalizeDictionary.QueryThenParse(key) : string.Empty;
        }
    }
}
