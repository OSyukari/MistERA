using System;
using MistEra.Duels;

public abstract partial class scr_Menu_DuelCanvas
{
    bool localEvent, confirmWithdrawal, badSwap, choseEvent;
    int outgoing, incoming;
    ShopTournament LocalEntry
    {
        get
        {
            var entry = scr_System_CampaignManager.current.LocalTournament;
            return entry != null && (entry.pending > 0 || entry.saturday >= scr_System_Time.current.getAbsoluteDay()) ? entry : null;
        }
    }

    bool CanSideLocal => localEvent && LocalEntry is { wins: > 0, ended: false, playing: false };

    void PickLocalSwap(int id, bool side)
    {
        if (!CanSideLocal) return;
        confirmWithdrawal = badSwap = false;
        if (side) incoming = incoming == id ? 0 : id;
        else outgoing = outgoing == id ? 0 : id;
        if (incoming != 0 && outgoing != 0)
        {
            badSwap = !LocalEntry.Swap(DuelCatalog.Current, outgoing, incoming);
            incoming = outgoing = 0;
        }
        RefreshSetupPage();
    }

    void DrawLocalEvent(DuelDecks.Entry first)
    {
        var campaign = scr_System_CampaignManager.current;
        var setup = SetupCanvas;
        var settings = setup.settings;
        var clock = scr_System_Time.current;
        var entry = LocalEntry;
        entry?.Pay(campaign);
        bool locked = entry != null;
        duelRule = DuelDecks.Ruleset.MasterRule;
        if (locked)
        {
            try { first = entry.Snapshot(DuelCatalog.Current); }
            catch (Exception) { first = null; }
            if (first != null) duelBan = first.banlist;
        }
        string missing = MissingCopies(first, 0);
        string progress = !locked ? DuelText("local_signup") :
            entry.withdrawn ? DuelText("local_dropped") :
            entry.pending > 0 ? string.Format(DuelText("local_pending"), entry.pending) :
            entry.ended ? string.Format(DuelText("local_result"), entry.wins, entry.paid) :
            string.Format(DuelText("local_round"), entry.wins + 1, entry.saturday - clock.getAbsoluteDay());
        AddRow(setup.headerPanel, progress);
        artwork.BeginPage();
        RefreshDuelistPortraits();
        AddRow(setup.seat0.seatNameRow, duelPlayer.FullName);
        AddRow(setup.seat1.seatNameRow, entry is { ended: false } ? entry.opponents[entry.wins].DisplayName : DuelText("local_event"));
        DrawSetupDeck(0, first, false, online: locked, missing: missing);
        DrawSetupDeck(1, null, true, true, true);
        artwork.KeepSetupCards();
        artwork.Trim();
        DrawOpponentSelect(null, false);
        DrawDuelConfig(locked);
        rulesetDropdown.interactable = false;
        DrawFirstTurn(false, false);
        string hint = DuelText("local_rules");
        if (CanSideLocal)
        {
            int pick = incoming != 0 ? incoming : outgoing;
            string label = badSwap ? DuelText("local_bad_swap") : pick == 0 ? DuelText("local_side") :
                string.Format(DuelText("local_selected"), DuelNames.Card(DuelCatalog.Current.Definition(pick)));
            BindButton(setup.seat0.playerRow, setup.seat0.selectDeckButton, label, null, DuelText("local_side"));
        }
        void Withdraw()
        {
            if (LocalEntry != entry || entry.ended || entry.playing || !ShopTournament.Staffed(campaign)) return;
            if (confirmWithdrawal) entry.ended = entry.withdrawn = true;
            confirmWithdrawal = !confirmWithdrawal;
            RefreshSetupPage();
        }
        BindButton(setup.seat1.playerRow, settings.randomDeckButton,
            DuelText(confirmWithdrawal ? "local_confirm" : "local_withdraw"),
            entry is { ended: false } ? Withdraw : null, DuelText("local_forfeit"));
        bool ready = first != null && first.Playable(duelRule, duelBan) && missing == null &&
            EnsureOcgLibrary() && ShopTournament.Supported(first, DuelCatalog.Current);
        System.Action run = null;
        if (!ready) hint += "\n" + (missing ?? DuelText("need_deck"));
        if (!locked)
        {
            bool open = clock.getCurrentDayInWeek() != 5 &&
                CardShop.Funds(duelPlayer, scr_System_CampaignManager.CardShopVenue) >= ShopTournament.Fee;
            if (ready && open && TournamentDecks.PlayableCount(MistEra.Duels.Ocg.OcgDuelHost.Supports) >= 3)
                run = () =>
                {
                    ShopTournament.Register(campaign, first, clock.getAbsoluteDay(), clock.getCurrentDayInWeek());
                    RefreshSetupPage();
                };
        }
        else if (ready && entry.Ready(clock.getAbsoluteDay(), duelPlayer.RefID) &&
            entry.opponents[entry.wins].IsPlayable(MistEra.Duels.Ocg.OcgDuelHost.Supports))
            run = () => OpenBoard(opener, prefab_Setup, false, this, () => PrepareDuel(first, null, true, false, false, entry));
        BindButton(settings.settingsRoot, settings.startDuelButton, DuelText(locked ? "start" : "local_register"), run, hint);
    }
}
