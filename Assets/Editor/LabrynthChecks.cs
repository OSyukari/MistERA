using MistEra.Duels;
using NUnit.Framework;

public static class LabrynthChecks
{
    private const int Cooclock = 2511;
    private const int Arianna = 1225009;
    private const int Lovely = 2347656;
    private const int Welcome = 5380979;
    private const int Farewelcome = 32785578;
    private const int Labyrinth = 33407125;
    private const int Chandraglier = 37629703;
    private const int Archfiend = 48745395;
    private const int Barrage = 68779682;
    private const int SetUp = 69895264;
    private const int Arias = 73602965;
    private const int Stovie = 74018812;
    private const int Ariane = 75730490;
    private const int Lady = 81497285;
    private const int BigWelcome = 92714517;
    private const int Impermanence = 10045474; // Non-Labrynth Normal Trap
    private const int AshBlossom = 14558128;   // Opponent monster hand-trap
    private const int ToonMermaid = 65458948;  // Non-Fiend monster

    public static void Run(CardsDB db)
    {
        CheckCooclockAndFurniture(db);
        CheckServants(db);
        CheckLovelyAndLady(db);
        CheckWelcomeAndLabyrinth(db);
        CheckBigWelcomeAndArias(db);
        CheckFarewelcomeAndArchfiend(db);
        CheckBarrageAndSetUp(db);
    }

    private static void CheckCooclockAndFurniture(CardsDB db)
    {
        var duel = new DuelState(db);
        int clock = duel.Add(Cooclock, 0, CardZone.Hand);
        int stovie = duel.Add(Stovie, 0, CardZone.Hand);
        int fodder = duel.Add(Arianna, 0, CardZone.Hand);
        int welcomeInDeck = duel.Add(Welcome, 0, CardZone.Deck);
        int ladyInDeck = duel.Add(Lady, 0, CardZone.Deck);
        int chand = duel.Add(Chandraglier, 0, CardZone.Monster);

        // Cooclock (1): discard self -> allows 1 Set-this-turn Normal Trap while controlling a Labrynth monster
        Assert.IsTrue(duel.TryActivate(0, clock, 0, clock));
        Assert.IsTrue(duel.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(clock));

        // Stovie (1): send self + discard fodder -> Set Welcome Labrynth from Deck (this turn)
        Assert.IsTrue(duel.TryActivate(0, stovie, 0, fodder));
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.PendingChoice);
        Assert.IsTrue(duel.ResolveTop(welcomeInDeck));
        Assert.AreEqual(CardZone.BackRow, duel.Zone(welcomeInDeck));
        Assert.AreEqual(0, duel.VisibleId(1, welcomeInDeck));

        // Cooclock (2) in GY triggers because a card was sent from hand to GY as cost for Stovie!
        Assert.IsTrue(duel.TryActivate(0, clock, 1));
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.PendingChoice);
        // accept: true -> Special Summon Cooclock
        Assert.IsTrue(duel.ResolveTop(accept: true));
        Assert.AreEqual(CardZone.Monster, duel.Zone(clock));

        // Now activate Set-this-turn Welcome Labrynth using Cooclock's once-per-turn grant
        Assert.IsTrue(duel.TryActivate(0, welcomeInDeck, 0));
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.ResolveTop(ladyInDeck));
        Assert.AreEqual(CardZone.Monster, duel.Zone(ladyInDeck));

        // A second Set-this-turn Normal Trap cannot use Cooclock again this turn
        int welcome2 = duel.Add(BigWelcome, 0, CardZone.Hand);
        Assert.IsTrue(duel.TrySet(0, welcome2));
        Assert.IsFalse(duel.TryActivate(0, welcome2, 0));
        Assert.AreEqual(CardZone.Monster, duel.Zone(chand));
    }

    private static void CheckServants(CardsDB db)
    {
        // Arianna: search on summon + shared HOPT blocks (2) same turn
        var duel = new DuelState(db);
        int arianna = duel.Add(Arianna, 0, CardZone.Hand);
        int lovelyInDeck = duel.Add(Lovely, 0, CardZone.Deck);
        int arianna2InDeck = duel.Add(Arianna, 0, CardZone.Deck);
        Assert.IsTrue(duel.TryNormalSummon(0, arianna));
        Assert.IsTrue(duel.TryActivate(0, arianna, 0));
        Assert.IsFalse(duel.ResolveTop());
        // Cannot search another Arianna
        Assert.IsFalse(duel.ResolveTop(arianna2InDeck));
        Assert.IsTrue(duel.ResolveTop(lovelyInDeck));
        Assert.AreEqual(CardZone.Hand, duel.Zone(lovelyInDeck));

        // Ariane: send Set Normal Trap as cost -> SS Lv<=4 Fiend in Defense Position, except self
        duel = new DuelState(db);
        int ariane = duel.Add(Ariane, 0, CardZone.Monster);
        int trapSet = duel.Add(Welcome, 0, CardZone.BackRow, faceUp: false);
        int chandInDeck = duel.Add(Chandraglier, 0, CardZone.Deck);
        int lovelyDeck = duel.Add(Lovely, 0, CardZone.Deck); // Lv8, illegal
        Assert.IsTrue(duel.TryActivate(0, ariane, 0, trapSet));
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsFalse(duel.ResolveTop(lovelyDeck));
        Assert.IsTrue(duel.ResolveTop(chandInDeck));
        Assert.AreEqual(CardZone.Monster, duel.Zone(chandInDeck));
        duel.BeginPhase(Phase.Battle);
        Assert.IsFalse(duel.DeclareAttack(chandInDeck), "Ariane must Special Summon in Defense Position");
    }

    private static void CheckLovelyAndLady(CardsDB db)
    {
        var duel = new DuelState(db);
        int lovely = duel.Add(Lovely, 0, CardZone.Monster);
        int lady = duel.Add(Lady, 0, CardZone.Hand);
        int welcome = duel.Add(Welcome, 0, CardZone.BackRow, faceUp: false);
        int ariannaDeck = duel.Add(Arianna, 0, CardZone.Deck);
        int stovieDeck = duel.Add(Stovie, 0, CardZone.Deck);
        int oppAsh = duel.Add(AshBlossom, 1, CardZone.Hand);
        int bigWelcomeDeck = duel.Add(BigWelcome, 0, CardZone.Deck);

        // Lady cannot SS from hand before a Labrynth/Normal Trap activation this turn
        Assert.IsFalse(duel.TryActivate(0, lady, 0));

        // Activate Welcome Labrynth -> Lovely (1) blocks opponent's Ash Blossom (monster effect)
        Assert.IsTrue(duel.TryActivate(0, welcome, 0));
        Assert.IsFalse(duel.TryActivate(1, oppAsh, 0), "Lovely must block opponent monster effects in response to Normal Traps");
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.ResolveTop(ariannaDeck));
        Assert.AreEqual(CardZone.Monster, duel.Zone(ariannaDeck));

        // Now Lady (1) can SS from hand in Defense Position!
        Assert.IsTrue(duel.TryActivate(0, lady, 0));
        Assert.IsTrue(duel.ResolveTop());
        Assert.AreEqual(CardZone.Monster, duel.Zone(lady));
        // Lovely (2): Set Normal Trap from GY -> cannot activate if you lose all Fiends
        Assert.IsTrue(duel.TryActivate(0, lovely, 0, target: welcome));
        Assert.IsTrue(duel.ResolveTop());
        Assert.AreEqual(CardZone.BackRow, duel.Zone(welcome));
        Assert.AreEqual(0, duel.VisibleId(1, welcome));

        // Lady (2): while controlling a Set card (welcome), opponent cannot target or destroy Lady by effect
        duel.BeginPhase(Phase.Main, nextTurn: true);
        int oppField = duel.Add(Farewelcome, 1, CardZone.BackRow, faceUp: false);
        // Lady (3): when any Normal Trap is activated, Lady can chain to Set a different-name Normal Trap from Deck
        Assert.IsTrue(duel.TryActivate(0, welcome, 0));
        Assert.IsTrue(duel.TryActivate(0, lady, 1));
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.ResolveTop(bigWelcomeDeck));
        Assert.AreEqual(CardZone.BackRow, duel.Zone(bigWelcomeDeck));
        Assert.AreEqual(CardZone.BackRow, duel.Zone(oppField));
    }

    private static void CheckWelcomeAndLabyrinth(CardsDB db)
    {
        var duel = new DuelState(db);
        int field = duel.Add(Labyrinth, 0, CardZone.BackRow, faceUp: true);
        int welcome = duel.Add(Welcome, 0, CardZone.BackRow, faceUp: false);
        int ariannaDeck = duel.Add(Arianna, 0, CardZone.Deck);
        int oppMonster = duel.Add(ToonMermaid, 1, CardZone.Monster);
        int nonFiendDeck = duel.Add(ToonMermaid, 0, CardZone.Deck);

        // Welcome Labrynth resolves: SS Arianna + Labrynth Labyrinth (1) bonus non-targeting destroy!
        Assert.IsTrue(duel.TryActivate(0, welcome, 0));
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsFalse(duel.ResolveTop(ariannaDeck)); // Now prompts for Labrynth Labyrinth (1) bonus destroy
        Assert.IsTrue(duel.PendingChoice);
        Assert.IsTrue(duel.MaySkip);
        Assert.IsTrue(duel.ResolveTop(oppMonster));
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(oppMonster));

        // Welcome Labrynth (2) CANNOT trigger on the same turn it was sent to GY
        Assert.IsFalse(duel.TryActivate(0, welcome, 1));

        // Next turn: Welcome's Fiend Deck/Extra lock still lasts through end of next turn!
        duel.BeginPhase(Phase.Main, nextTurn: true);
        duel.BeginPhase(Phase.Main, nextTurn: true); // Turn 3: lock expired, Welcome in GY from Turn 1 can now reset!
        Assert.AreEqual(CardZone.BackRow, duel.Zone(field));
        Assert.AreEqual(CardZone.Deck, duel.Zone(nonFiendDeck));

        // Labrynth Labyrinth (2): activating a non-Labrynth Normal Trap triggers SS Fiend from hand/GY
        int imperm = duel.Add(Impermanence, 0, CardZone.BackRow, faceUp: false);
        int oppTarget = duel.Add(ToonMermaid, 1, CardZone.Monster);
        int gyFiend = duel.Add(Stovie, 0, CardZone.Graveyard);
        duel.BeginPhase(Phase.Main, nextTurn: true); // Turn 4 (opponent turn) so imperm set Turn 3 is live
        Assert.IsTrue(duel.TryActivate(0, imperm, 0, target: oppTarget));
        Assert.IsTrue(duel.ResolveTop());
        Assert.IsTrue(duel.TryActivate(0, field, 1));
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.ResolveTop(gyFiend));
        Assert.AreEqual(CardZone.Monster, duel.Zone(gyFiend));
    }

    private static void CheckBigWelcomeAndArias(CardsDB db)
    {
        var duel = new DuelState(db);
        int big = duel.Add(BigWelcome, 0, CardZone.BackRow, faceUp: false);
        int lovelyDeck = duel.Add(Lovely, 0, CardZone.Deck);
        int ariannaField = duel.Add(Arianna, 0, CardZone.Monster);
        int chandGy = duel.Add(Chandraglier, 0, CardZone.Graveyard);
        int stovieGy = duel.Add(Stovie, 0, CardZone.Graveyard);
        int oppCard = duel.Add(ToonMermaid, 1, CardZone.Monster);
        int oppHand = duel.Add(ToonMermaid, 1, CardZone.Hand);

        // Big Welcome (1): SS Lovely from Deck, then bounce Arianna -> triggers Normal Trap monster-leave effects!
        Assert.IsTrue(duel.TryActivate(0, big, 0));
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsFalse(duel.ResolveTop(lovelyDeck));
        Assert.IsTrue(duel.ResolveTop(ariannaField));
        Assert.AreEqual(CardZone.Monster, duel.Zone(lovelyDeck));
        Assert.AreEqual(CardZone.Hand, duel.Zone(ariannaField));

        // Lovely (3), Chandraglier (2), Stovie (2) can all trigger!
        Assert.IsTrue(duel.TryActivate(0, chandGy, 1));
        Assert.IsTrue(duel.TryActivate(0, stovieGy, 1));
        Assert.IsTrue(duel.TryActivate(0, lovelyDeck, 1));
        // Resolve Lovely (3): destroy opponent's field card
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.ResolveTop(oppCard));
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(oppCard));
        // Resolve Stovie (2) -> SS
        Assert.IsTrue(duel.ResolveTop());
        Assert.AreEqual(CardZone.Monster, duel.Zone(stovieGy));
        // Resolve Chandraglier (2) -> Hand
        Assert.IsTrue(duel.ResolveTop());
        Assert.AreEqual(CardZone.Hand, duel.Zone(chandGy));

        // Big Welcome shared HOPT blocks (2) on same turn
        Assert.IsFalse(duel.TryActivate(0, big, 1, target: oppHand));

        // Next turn: Big Welcome (2) banishes self to bounce opponent's card because Lovely (Lv8 Fiend) is on field!
        duel.BeginPhase(Phase.Main, nextTurn: true);
        int oppField2 = duel.Add(ToonMermaid, 1, CardZone.Monster);
        Assert.IsTrue(duel.TryActivate(0, big, 1, target: oppField2));
        Assert.IsTrue(duel.ResolveTop());
        Assert.AreEqual(CardZone.Banished, duel.Zone(big));
        Assert.AreEqual(CardZone.Hand, duel.Zone(oppField2));

        // Arias (1): Main Phase send self -> Set Normal Trap from hand playable this turn
        int arias = duel.Add(Arias, 0, CardZone.Hand);
        int welcomeHand = duel.Add(Welcome, 0, CardZone.Hand);
        int stovieDeck = duel.Add(Stovie, 0, CardZone.Deck);
        Assert.IsTrue(duel.TryActivate(0, arias, 0));
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.ResolveTop(welcomeHand));
        Assert.AreEqual(CardZone.BackRow, duel.Zone(welcomeHand));
        // Can activate Welcome Labrynth on the same turn it was Set by Arias!
        Assert.IsTrue(duel.TryActivate(0, welcomeHand, 0));
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.ResolveTop(stovieDeck));
        Assert.AreEqual(CardZone.Monster, duel.Zone(stovieDeck));
    }

    private static void CheckFarewelcomeAndArchfiend(CardsDB db)
    {
        var duel = new DuelState(db);
        int archfiendHand = duel.Add(Archfiend, 0, CardZone.Hand);
        int fareDeck = duel.Add(Farewelcome, 0, CardZone.Deck);
        int gyTrap1 = duel.Add(Welcome, 0, CardZone.Graveyard);
        int gyTrap2 = duel.Add(Welcome, 0, CardZone.Graveyard); // duplicate name
        int gyTrap3 = duel.Add(BigWelcome, 0, CardZone.Graveyard);
        int imperm = duel.Add(Impermanence, 0, CardZone.BackRow, faceUp: false);
        int oppAttacker = duel.Add(ToonMermaid, 1, CardZone.Monster);
        int otherFiend = duel.Add(Arianna, 0, CardZone.Monster);

        // Activate Impermanence -> Archfiend (1) triggers in hand!
        Assert.IsTrue(duel.TryActivate(0, imperm, 0, target: oppAttacker));
        Assert.IsTrue(duel.ResolveTop());
        Assert.IsTrue(duel.TryActivate(0, archfiendHand, 0));
        Assert.IsTrue(duel.ResolveTop());
        Assert.AreEqual(CardZone.Monster, duel.Zone(archfiendHand));

        // Archfiend (2) triggers on Special Summon -> Set Farewelcome Labrynth (attack-only Normal Trap)
        Assert.IsTrue(duel.TryActivate(0, archfiendHand, 1));
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.ResolveTop(fareDeck));
        Assert.AreEqual(CardZone.BackRow, duel.Zone(fareDeck));

        // Archfiend (3): +400 ATK per distinct Normal Trap in GY (Welcome, BigWelcome, Impermanence = 3 -> 2000 + 1200 = 3200)
        Assert.AreEqual(3200, duel.VisibleAttack(0, archfiendHand));
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(gyTrap1));
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(gyTrap2));
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(gyTrap3));

        // Opponent's Battle Phase: cannot attack otherFiend while Archfiend is on field, CAN attack Archfiend!
        duel.BeginPhase(Phase.Battle, nextTurn: true);
        Assert.IsFalse(duel.DeclareAttack(oppAttacker, otherFiend), "Archfiend must block attacks on other Fiends");
        Assert.IsTrue(duel.DeclareAttack(oppAttacker, archfiendHand));

        // Farewelcome Labrynth activates on attack declaration -> negate attack & destroy oppAttacker
        Assert.IsTrue(duel.TryActivate(0, fareDeck, 0, target: oppAttacker));
        Assert.IsTrue(duel.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(oppAttacker));
    }

    private static void CheckBarrageAndSetUp(CardsDB db)
    {
        // Labrynth Barrage copying Welcome Labrynth
        var duel = new DuelState(db);
        int welcome = duel.Add(Welcome, 0, CardZone.BackRow, faceUp: false);
        int barrage = duel.Add(Barrage, 0, CardZone.BackRow, faceUp: false);
        int ariannaDeck = duel.Add(Arianna, 0, CardZone.Deck);
        int stovieDeck = duel.Add(Stovie, 0, CardZone.Deck);

        Assert.IsTrue(duel.TryActivate(0, welcome, 0));
        Assert.IsTrue(duel.TryActivate(0, barrage, 0));
        // Resolve Barrage first (copies Welcome Labrynth)
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.ResolveTop(ariannaDeck));
        Assert.AreEqual(CardZone.Monster, duel.Zone(ariannaDeck));
        // Resolve Welcome Labrynth second
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.ResolveTop(stovieDeck));
        Assert.AreEqual(CardZone.Monster, duel.Zone(stovieDeck));

        // Labrynth Set-Up: shuffle 2 Labrynth S/Ts from GY/Banished -> Set 2 distinct non-Labrynth Normal Traps
        duel = new DuelState(db);
        int fiend = duel.Add(Arianna, 0, CardZone.Monster);
        int setup = duel.Add(SetUp, 0, CardZone.Hand);
        int gyWelcome = duel.Add(Welcome, 0, CardZone.Graveyard);
        int banBig = duel.Add(BigWelcome, 0, CardZone.Banished, faceUp: true);
        int imperm1 = duel.Add(Impermanence, 0, CardZone.Deck);
        int imperm2 = duel.Add(Impermanence, 0, CardZone.Deck); // same name, cannot pick both
        int toonBriefcase = duel.Add(5832914, 0, CardZone.Deck); // another non-Labrynth Normal Trap

        Assert.IsTrue(duel.TryActivate(0, setup, 0, targets: new[] { gyWelcome, banBig }));
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.PendingChoice);
        Assert.AreEqual(CardZone.Deck, duel.Zone(gyWelcome));
        Assert.AreEqual(CardZone.Deck, duel.Zone(banBig));
        Assert.IsFalse(duel.ResolveTop(imperm1)); // pick 1st
        Assert.IsFalse(duel.ResolveTop(imperm2)); // duplicate name rejected!
        Assert.IsTrue(duel.ResolveTop(toonBriefcase)); // pick 2nd distinct name -> both Set!
        Assert.AreEqual(CardZone.BackRow, duel.Zone(imperm1));
        Assert.AreEqual(CardZone.BackRow, duel.Zone(toonBriefcase));
        Assert.AreEqual(CardZone.Monster, duel.Zone(fiend));
    }
}
