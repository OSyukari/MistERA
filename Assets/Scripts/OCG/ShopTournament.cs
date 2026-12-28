using System;
using System.Linq;

namespace MistEra.Duels
{
    // The snapshot belongs to the campaign. No path lookup after registration.
    public sealed class ShopTournament
    {
        public const int Fee = 500;
        public int saturday, owner, wins, paid, pending;
        public string name, registered, current, payerId;
        public TournamentDecks.Entry[] opponents;
        public bool playing, ended, withdrawn;

        public static int NextSaturday(int day, int weekday) => day + (5 - weekday + 7) % 7;
        public static int Prize(int wins) => wins switch { 1 => 500, 2 => 1500, 3 => 3000, _ => 0 };

        public DuelDecks.Entry Snapshot(DeckCatalog catalog)
        {
            var draft = catalog.Preview(current);
            return new DuelDecks.Entry(name, false, current, draft);
        }

        internal static DuelDecks.Entry ActiveDeck(DeckCatalog catalog)
        {
            var entry = scr_System_CampaignManager.current?.LocalTournament;
            if (entry == null || entry.ended || entry.saturday < scr_System_Time.current.getAbsoluteDay()) return null;
            try { return entry.Snapshot(catalog); }
            catch (Newtonsoft.Json.JsonException) { return null; }
        }

        internal static bool Supported(DuelDecks.Entry deck, DeckCatalog catalog) =>
            catalog.Preview(deck.json).DeckCards.All(c => c.id > 0 && Ocg.OcgDuelHost.Supports((uint)c.id));

        public bool Swap(DeckCatalog catalog, int outgoing, int incoming)
        {
            if (ended || playing || wins == 0 || outgoing == incoming) return false;
            var draft = catalog.Preview(current);
            int main = draft.Main, extra = draft.Extra, side = draft.Side;
            if (draft.Count(outgoing) == 0 || draft.SideCount(incoming) == 0 ||
                !draft.Move(catalog.Definition(outgoing), true) ||
                !draft.Move(catalog.Definition(incoming), false) ||
                draft.Main != main || draft.Extra != extra || draft.Side != side ||
                draft.IssueFor(DuelDecks.Ruleset.MasterRule) != DuelDecks.DeckIssue.None) return false;
            current = draft.Json();
            return true;
        }

        public bool Ready(int day, int player) => !ended && !playing && saturday == day &&
            owner == player && opponents?.Length == 3 && wins >= 0 && wins < 3;

        // Draws and aborted engine loads leave the same opponent pending.
        public int Resolve(int winner)
        {
            if (!playing || ended) return 0;
            playing = false;
            if (winner != 0 && winner != 1) return 0;
            if (winner == 0 && ++wins < 3) return 0;
            ended = true;
            return pending = Prize(wins);
        }

        internal void Pay(scr_System_CampaignManager campaign)
        {
            if (pending <= 0 || !ended || campaign.Player.RefID != owner) return;
            var payer = string.IsNullOrEmpty(payerId) ? null : campaign.FindFactionByID(payerId);
            if (payer?.isPlayerFaction != true) payer = CardShop.Payer(campaign.Player, scr_System_CampaignManager.CardShopVenue);
            var inventory = payer?.Inventory;
            if (inventory == null || inventory.GetLocalItemCount(CardShop.Currency) > int.MaxValue - pending) return;
            inventory.AddItem(WorldManager.Instantiate(CardShop.Currency, "", pending));
            paid = pending;
            pending = 0;
        }

        public static bool Staffed(scr_System_CampaignManager campaign)
        {
            var room = campaign.Player?.CurrentRoom;
            if (room?.TemplateRoomID != "hobbyshop_floor") return false;
            foreach (int id in room.RoomCharaRefs)
                if (campaign.CanBrowseCardPacks(campaign.FindInstanceByID(id) as Character_Trainable)) return true;
            return false;
        }

        public static bool Register(scr_System_CampaignManager campaign, DuelDecks.Entry deck, int day, int weekday)
        {
            var player = campaign.Player;
            if (!Staffed(campaign) || weekday == 5 || campaign.ActiveOcgDuelHost != null ||
                campaign.LocalTournament?.saturday >= day || campaign.LocalTournament?.pending > 0 || deck == null ||
                !deck.Playable(DuelDecks.Ruleset.MasterRule, deck.banlist) ||
                !Supported(deck, DuelCatalog.Current) ||
                DeckOwnership.Missing(deck, DuelCatalog.Current, player.CardCollection, false, 0).Any()) return false;
            var pool = TournamentDecks.All().Where(d => d.IsPlayable(Ocg.OcgDuelHost.Supports)).ToList();
            if (pool.Count < 3) return false;
            var entry = new ShopTournament
            {
                saturday = NextSaturday(day, weekday), owner = player.RefID, name = deck.name,
                registered = deck.json, current = deck.json, opponents = new TournamentDecks.Entry[3]
            };
            for (int i = 0; i < 3; i++)
            {
                int index = UnityEngine.Random.Range(0, pool.Count);
                entry.opponents[i] = pool[index];
                pool.RemoveAt(index);
            }
            var payer = CardShop.Payer(player, scr_System_CampaignManager.CardShopVenue);
            var inventory = payer?.Inventory;
            if (inventory == null || inventory.GetItemCount(CardShop.Currency) < Fee) return false;
            int spent = inventory.ConsumeStock(CardShop.Currency, Fee);
            if (spent != Fee)
            {
                if (spent > 0) inventory.AddItem(WorldManager.Instantiate(CardShop.Currency, "", spent));
                return false;
            }
            entry.payerId = payer.ID;
            campaign.LocalTournament = entry;
            return true;
        }
    }
}
