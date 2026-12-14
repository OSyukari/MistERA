using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MistEra.Duels;
using NUnit.Framework;
using static MistEra.Duels.CardZone;

public static class EraDuelChecks
{
    private static void CheckBoardGroups(CardsDB db)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object Call(DuelState state, string method, params object[] args) =>
            typeof(DuelState).GetMethod(method, flags).Invoke(state, args);
        List<int[]> Groups(DuelState state) =>
            ((IEnumerable<int[]>)Call(state, "BoardGroups")).ToList();
        void Choose(DuelState state, params int[] group) => Call(state, "ResolveBoardGroup", group);

        var zero = new DuelState(db);
        int source = zero.Add(76072561, 0, Monster);
        int raye = zero.Add(26077387, 0, Deck);
        int alternate = zero.Add(26077387, 0, Graveyard);
        int roze = zero.Add(37351133, 0, Deck);
        int hidden = zero.Add(63166095, 0, Deck);
        Assert.IsTrue(zero.TryActivate(0, source, 1, source));
        Assert.IsEmpty(Groups(zero));
        var legacy = zero.Fork();
        Assert.IsTrue(legacy.ResolveTop(accept: false));
        Call(zero, "ResolveBoardTop");
        Assert.AreEqual(0, zero.ChoosingPlayer);
        Assert.AreEqual(2, Groups(zero).Count);
        Assert.AreEqual(true, Call(zero, "BoardGroupVisible", 0, raye));
        Assert.AreEqual(false, Call(zero, "BoardGroupVisible", 1, raye));
        Assert.AreEqual(false, Call(zero, "BoardGroupVisible", 0, hidden));
        var invalid = Assert.Throws<TargetInvocationException>(() => Choose(zero, raye, alternate));
        Assert.IsInstanceOf<System.IO.InvalidDataException>(invalid.InnerException);
        Assert.AreEqual(Deck, zero.Zone(raye));
        Assert.AreEqual(Graveyard, zero.Zone(alternate));
        Choose(zero, roze, alternate);
        Assert.AreEqual(Deck, zero.Zone(raye));
        Assert.AreEqual(Monster, zero.Zone(alternate));
        Assert.AreEqual(legacy.MonsterPosition(raye), zero.MonsterPosition(roze));
        Assert.IsTrue(zero.MaySkip, "Zero's optional destruction is a separate decision");
        Assert.IsTrue(zero.ResolveTop(accept: false));

        var twins = new DuelState(db);
        int sunny = twins.Add(93672138, 0, Monster);
        int ki = twins.Add(36326160, 0, Graveyard);
        int lil = twins.Add(73810864, 0, Graveyard);
        int extraKi = twins.Add(36326160, 0, Graveyard);
        Assert.IsTrue(twins.TryActivate(0, sunny, 0, sunny));
        Assert.IsFalse(twins.ResolveTop());
        var options = Groups(twins);
        Assert.AreEqual(3, options.Count(g => g.Length == 1));
        Assert.AreEqual(2, options.Count(g => g.Length == 2));
        Assert.IsFalse(options.Any(g => g.Contains(ki) && g.Contains(extraKi)));
        var single = twins.Fork();
        Choose(single, ki);
        Assert.AreEqual(0, single.ChainCount);
        Assert.AreEqual(Graveyard, single.Zone(lil));
        Choose(twins, lil, ki);
        Assert.AreEqual(0, twins.ChainCount);
        Assert.AreEqual(2, twins.SummonCount(0));

        var goblins = new DuelState(db);
        int cloud = goblins.Add(59651, 0, Monster);
        int first = goblins.Add(39650, 0, Graveyard);
        int second = goblins.Add(39653, 0, Graveyard);
        Assert.IsTrue(goblins.TryActivate(0, cloud, 0));
        Assert.IsFalse(goblins.ResolveTop());
        CollectionAssert.AreEquivalent(new[] { first, second }, Groups(goblins).Single());
        Choose(goblins, first, second);
        Assert.AreEqual(2, goblins.SummonCount(0));
        Assert.AreEqual(0, goblins.ChainCount);
    }

    public static void Run()
    {
        var db = EraDuelHost.LoadDeck("EraGoblin");
        CheckBoardGroups(db);
        var live=new DuelState(db);
        live.Add(59775,0,Monster);
        int events=0;
        System.Action<int,int,string> sink=(actor,target,command)=>events++;
        typeof(DuelState).GetMethod("BindEra",System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Invoke(live,new object[]{new Dictionary<int,bool>(),sink,null,null});
        live.Fork().BeginPhase(Phase.End);
        Assert.AreEqual(0,events,"Planning cannot start campaign interactions");
        live.BeginPhase(Phase.End);
        Assert.AreEqual(2,events);
        Assert.AreEqual(7, db.GetDefinition(59651).linkMarkers);
        var game = new DuelState(db);
        int princess = game.Add(59652,0,Monster);
        int guard = game.Add(39650,0,Monster);
        int victim = game.Add(39651,1,Monster);
        int grave = game.Add(39652,0,Graveyard);
        int top = game.Add(66676,0,Deck);
        int hidden = game.Add(39653,0,Deck);
        game.BeginPhase(Phase.Battle);
        Assert.IsTrue(game.TryActivate(0,princess,1));
        Assert.IsTrue(game.ResolveTop(victim));
        Assert.AreEqual(Attached,game.Zone(victim));
        Assert.AreEqual(princess,game.AttachedTo(victim));
        var detach = game.Fork();
        detach.BeginPhase(Phase.Main);
        Assert.IsTrue(detach.TryActivate(0,princess,0,victim));
        Assert.AreEqual(Graveyard,detach.Zone(victim));
        Assert.AreEqual(1,detach.Controller(victim));
        Assert.IsTrue(detach.ResolveTop(grave));
        game.BeginPhase(Phase.End);
        Assert.IsTrue(game.TryActivate(0,princess,2));
        Assert.IsFalse(game.ResolveTop());
        var options = new List<int>();
        game.CollectChoices(0,options);
        CollectionAssert.AreEquivalent(new[]{top,grave},options);
        Assert.AreEqual(0,game.ChoiceId(0,top));
        Assert.AreEqual(0,game.VisibleId(0,top));
        Assert.AreEqual(0,game.VisibleId(1,top));
        var fork=game.Fork();
        Assert.IsTrue(fork.ResolveTop(top));
        Assert.AreEqual(princess,fork.AttachedTo(top));
        Assert.AreEqual(66676,fork.VisibleId(0,top));
        Assert.AreEqual(66676,fork.VisibleId(1,top));
        Assert.AreEqual(0,fork.VisibleId(1,hidden));
        Assert.AreEqual(Deck,game.Zone(top));
        Assert.IsTrue(game.ResolveTop(grave));
        Assert.AreEqual(princess,game.AttachedTo(grave));
        Assert.AreEqual(Deck,game.Zone(hidden));
        Assert.AreEqual(1300,game.VisibleAttack(0,guard));
        var setup=new DuelState(db);
        int crown=setup.Add(59652,0,ExtraDeck);
        int tribute=setup.Add(39650,0,Monster);
        int female=setup.Add(39773,1,Graveyard);
        Assert.IsFalse(setup.TrySummon(0,crown,new[]{tribute}));
        Assert.IsTrue(setup.TrySummon(0,crown,new[]{tribute,female}));
        Assert.AreEqual(Banished,setup.Zone(female));
        Assert.AreEqual(Graveyard,setup.Zone(tribute));
        var protect=new DuelState(db);
        int angel=protect.Add(39770,0,Monster);
        int ally=protect.Add(39773,0,Monster);
        Assert.IsTrue(protect.ChooseDestructionReplacement(0,angel,ally));
        Assert.IsTrue(protect.ChooseDestructionReplacement(0,angel,-1));
        var host = new EraDuelHost(db,EraDuelHost.LoadDeck("EraMachines"),new EraDuelRoster(),"EraGoblin","EraMachines");
        var rows=host.Options();
        Assert.IsNotEmpty(rows);
        int changed=0;
        host.Changed+=()=>changed++;
        rows[rows.Count-1].run();
        rows[rows.Count-1].run();
        Assert.AreEqual(1,changed,"Expired actions cannot run twice");
    }
}
