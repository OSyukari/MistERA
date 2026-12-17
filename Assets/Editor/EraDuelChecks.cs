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

    public static void CheckAtriizard(CardsDB db)
    {
        const int knight = 59794, rabbit = 59790, baronne = 84815190;
        var game = new DuelState(db, 8000, 50000);
        int a = game.Add(rabbit, 0, Monster);
        int b = game.Add(rabbit, 0, Monster);
        int xyz = game.Add(knight, 0, ExtraDeck);
        Assert.IsTrue(game.TrySummon(0, xyz, new[] { a, b }, defense: false));
        var idle = game.Fork();
        idle.BeginPhase(Phase.Battle);
        Assert.IsFalse(idle.TryActivate(0, xyz, 0));

        // Include prior ATK changes and count materials only at resolution.
        var combat = game.Fork();
        int enemy = combat.Add(39650, 1, Monster);
        Assert.IsTrue(combat.AddMaterialTokens(xyz, 1));
        Assert.IsTrue((bool)typeof(DuelState).GetMethod("Modify", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(combat, new object[] { xyz, xyz, new ModifyAction { change = Change.Attack, amount = 400 } }));
        combat.BeginPhase(Phase.Battle);
        Assert.IsTrue(combat.IsAroused(xyz));
        Assert.IsTrue(combat.TryActivate(0, xyz, 0) && combat.ResolveTop());
        Assert.AreEqual(6800, combat.VisibleAttack(0, xyz));
        Assert.IsTrue(combat.AddMaterialTokens(xyz, 1), "A later attachment must not grant another attack");
        for (int i = 0; i < 4; i++)
        {
            Assert.IsTrue(combat.DeclareAttack(xyz, i == 0 ? enemy : -1), "Attack " + (i + 1));
            do Assert.IsTrue(combat.AdvanceDamageStep()); while (combat.CurrentDamageStep != DamageStep.None);
            Assert.IsFalse(combat.IsAroused(xyz));
        }
        Assert.IsFalse(combat.DeclareAttack(xyz));
        combat.BeginPhase(Phase.Draw, true);
        Assert.AreEqual(3000, combat.VisibleAttack(0, xyz));

        // Battle replacement is optional even without Arousal.
        var battle = game.Fork();
        int rival = battle.Add(baronne, 1, Monster);
        battle.BeginPhase(Phase.Battle);
        Assert.IsTrue(battle.DeclareAttack(xyz, rival));
        while (battle.CurrentDamageStep != DamageStep.AfterCalculation) Assert.IsTrue(battle.AdvanceDamageStep());
        Assert.IsFalse(battle.AdvanceDamageStep());
        Assert.IsTrue(battle.PendingChoice && battle.MaySkip);
        Assert.IsTrue(battle.ResolveTop(a));
        Assert.AreEqual(Monster, battle.Zone(xyz));
        Assert.AreEqual(Graveyard, battle.Zone(a));
        Assert.AreEqual(Graveyard, battle.Zone(rival));

        var effect = game.Fork();
        int other = effect.Add(knight, 0, Monster);
        int foreign = effect.Count;
        Assert.IsTrue(effect.AddMaterialTokens(other, 1));
        int generated = effect.Count;
        Assert.IsTrue(effect.AddMaterialTokens(xyz, 1));
        int foe = effect.Add(baronne, 1, Monster);
        effect.BeginPhase(Phase.Main, true);
        Assert.IsTrue(effect.TryActivate(1, foe, 0, target: xyz));
        Assert.IsFalse(effect.ResolveTop());
        Assert.AreEqual(0, effect.ChoosingPlayer);
        var choices = new List<int>();
        effect.CollectChoices(0, choices);
        CollectionAssert.AreEquivalent(new[] { a, b, generated }, choices);
        Assert.IsFalse(effect.ResolveTop(foreign));
        var decline = effect.Fork();
        Assert.IsTrue(decline.ResolveTop(accept: false));
        Assert.AreEqual(Graveyard, decline.Zone(xyz));
        Assert.IsTrue(effect.ResolveTop(generated));
        Assert.AreEqual(Monster, effect.Zone(xyz));
        Assert.AreEqual(CardZone.None, effect.Zone(generated));
        Assert.AreEqual(other, effect.AttachedTo(foreign));
        Assert.AreEqual(xyz, effect.AttachedTo(b));

        // Mirrorjade destroys the whole opposing board at once. Each replacement
        // is local to one monster and must leave the other decisions available.
        var wipe = new DuelState(db);
        int albaz = wipe.Add(68468459, 0, Hand);
        int discard = wipe.Add(95515789, 0, Hand);
        int ice = wipe.Add(44146295, 0, ExtraDeck);
        int fusionMaterial = wipe.Add(baronne, 1, Monster);
        Assert.IsTrue(wipe.TryNormalSummon(0, albaz));
        Assert.IsTrue(wipe.TryActivate(0, albaz, 0, discard));
        Assert.IsTrue(wipe.ResolveTop(ice, materials: new[] { albaz, fusionMaterial }));
        wipe.BeginPhase(Phase.Main, true);
        int destroyer = wipe.Add(baronne, 1, Monster);
        Assert.IsTrue(wipe.TryActivate(1, destroyer, 0, target: ice) && wipe.ResolveTop());
        Assert.IsTrue(wipe.TryActivate(0, ice, 1) && wipe.ResolveTop());
        int first = wipe.Add(knight, 1, Monster);
        int second = wipe.Add(knight, 1, Monster);
        int payment = wipe.Count;
        Assert.IsTrue(wipe.AddMaterialTokens(first, 1) && wipe.AddMaterialTokens(second, 1));
        wipe.BeginPhase(Phase.End);
        Assert.IsTrue(wipe.TryActivate(0, ice, 2));
        Assert.IsFalse(wipe.ResolveTop());
        Assert.IsFalse(wipe.ResolveTop(payment));
        Assert.IsTrue(wipe.PendingChoice && wipe.MaySkip);
        Assert.IsTrue(wipe.ResolveTop(accept: false));
        Assert.AreEqual(Monster, wipe.Zone(first));
        Assert.AreEqual(Graveyard, wipe.Zone(second));
        Assert.AreEqual(Graveyard, wipe.Zone(destroyer));
    }

    public static void Run()
    {
        var db = EraDuelHost.LoadDeck("EraGoblin");
        CheckAtriizard(db);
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
        Assert.IsFalse(protect.ChooseDestructionReplacement(0,angel,ally), "39770 uses reactive destruction replacement");
        var ambush = new DuelState(db);
        int ambushA = ambush.Add(39650, 0, Hand);
        int ambushB = ambush.Add(39650, 0, Hand);
        ambush.Add(39773, 1, Monster);
        Assert.IsTrue(ambush.TryActivate(0, ambushA, 0));
        Assert.IsFalse(ambush.TryActivate(0, ambushA, 0), "Same copy cannot self-chain Ambush");
        Assert.IsTrue(ambush.TryActivate(0, ambushB, 0), "Second copy in hand can chain Ambush");
        Assert.IsTrue(ambush.ResolveTop());
        Assert.IsTrue(ambush.ResolveTop());
        Assert.AreEqual(Monster, ambush.Zone(ambushA));
        Assert.AreEqual(Monster, ambush.Zone(ambushB));
        Assert.AreEqual(0, ambush.ChainCount);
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
