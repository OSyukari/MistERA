using System.IO;
using System.Reflection;
using MistEra.Duels;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public static class EraActorChecks
{
    public static void Run()
    {
        string root = Path.Combine(Application.dataPath, "..", "Data", "FactionDefs", "Others_nsfw", "EraDuel");
        var names = JObject.Parse(File.ReadAllText(Path.Combine(root, "era_duel_loc.json")))["Dictionary"]["Entries"];
        void Check(string id, string gender, string race, bool dedicated)
        {
            string json = File.ReadAllText(Path.Combine(root, id + ".json"));
            Assert.IsFalse(json.Contains("eraOcgId"), id + " must not claim cards");
            var actor = JsonConvert.DeserializeObject<Character_SerializableTrainable>(json);
            Assert.AreEqual(id, actor.baseID);
            Assert.AreEqual(gender, actor.Template.Appearance.ToString());
            Assert.AreEqual(race, actor.race);
            Assert.IsFalse(actor.playable);
            Assert.IsTrue(actor.hideFromPortraitSelection);
            Assert.IsEmpty(actor.lastName);
            if (!dedicated) return;
            Assert.IsNotEmpty((string)names["zh-cn"][actor.firstName]);
            Assert.IsNotEmpty((string)names["en-us"][actor.firstName]);
        }

        var composite = new CardsDB.CardInfo { race = "Dragon", eraGender = "Female" };
        foreach (int id in new[] { 1880, 1881, 1883, 1884, 1888, 1930 })
        {
            string template = EraDuelActors.TemplateId(id, composite);
            Assert.AreEqual("era_duel_" + id, template);
            Check(template, id == 1884 ? "Male" : "Female", id == 1884 ? "humanRace_dragon" : "humanRace_human", true);
        }

        foreach (string gender in new[] { "Male", "Female" })
        foreach (var (race, expected) in new[] {
            ("Warrior", "humanRace_human"), ("Machine", "humanRace_android_complex"),
            ("Dragon", "humanRace_dragon"), ("Spellcaster", "humanRace_human")
        })
        {
            var card = new CardsDB.CardInfo { race = race, eraGender = gender };
            string id = EraDuelActors.TemplateId(39650, card);
            Assert.AreEqual("era_duel_" + (race == "Machine" ? "android" : race == "Warrior" ? "human" :
                race == "Spellcaster" ? "magician" : "dragon") + "_" + gender, id);
            Check(id, gender, expected, false);
        }
        Assert.IsNull(EraDuelActors.TemplateId(39771, new CardsDB.CardInfo { race = "Spellcaster" }));
        Assert.IsNull(EraDuelActors.FindProjection(39650));

        // Cards name their character; every card of that identity shares it.
        Assert.AreEqual("Campaign1_Char_Ako", EraDuelActors.Character(6033));
        Assert.AreEqual("Campaign1_Char_Yuuka", EraDuelActors.Character(6007));
        Assert.AreEqual("era_duel_1880", EraDuelActors.Character(1880));
        CollectionAssert.Contains(EraDuelActors.CardsOf("era_duel_1880"), 60303688);
        CollectionAssert.Contains(EraDuelActors.CardsOf("era_duel_1880"), 39630);
        // W:P Fancy Ball has both S:P Little Knight and I:P Masquerena, in source order.
        CollectionAssert.Contains(EraDuelActors.CardsOf("era_duel_1335"), 4993187);
        Assert.AreEqual("era_duel_1335", EraDuelActors.Character(1335));
        Assert.AreEqual("era_duel_6003", EraDuelActors.Character(6003));
        Assert.IsNull(EraDuelActors.Character(39771));
        Assert.IsEmpty(EraDuelActors.CardsOf("missing"));
        MachineControlRemainsScoped();
    }

    [Test]
    public static void MachineControlRemainsScoped()
    {
        const BindingFlags local = BindingFlags.Instance | BindingFlags.NonPublic;
        var ap = new ActionPackage_Sex();
        // The full constructor looks up localized dice strings and the live campaign.
        var ep = (EvaluationPackage)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(EvaluationPackage));
        typeof(EvaluationPackage).GetField("p", local).SetValue(ep, ap);
        typeof(EvaluationPackage).GetField("receiverRef", local).SetValue(ep, -1);
        typeof(EvaluationPackage).GetField("doerRef", local).SetValue(ep, 17);
        var line = new KojoCollector { selfRef = 17 };
        typeof(KojoCollector).GetField("sourceEP", local).SetValue(line, ep);
        var ordinary = new Character_Personality();
        var controller = new Character_Personality();
        var configure = typeof(ActionPackage).GetMethod("ConfigureMachineControl", local);
        var clear = typeof(ActionPackage).GetMethod("ClearMachineControl", local);
        var voice = typeof(KojoCollector).GetMethod("ActionVoice", local);
        object Speaker() => voice.Invoke(line, new object[] { ordinary });
        bool Flag(string name) => (bool)typeof(ActionPackage).GetField(name, local).GetValue(ap);

        Assert.AreSame(ordinary, Speaker());
        configure.Invoke(ap, new object[] { false, null });
        ep.hasPermission = false;
        typeof(EvaluationPackage).GetMethod("CalculateRequestRate", local).Invoke(ep, new object[] { false });
        Assert.AreEqual(100, ep.RequestRate);
        Assert.IsTrue(ep.hasPermission);
        Assert.IsTrue(Flag("SkipPermissions"));
        Assert.IsFalse(Flag("RequestPermissions"));
        Assert.AreSame(ordinary, Speaker());
        clear.Invoke(ap, null);
        Assert.IsFalse(Flag("SkipPermissions"));

        configure.Invoke(ap, new object[] { true, null });
        Assert.IsFalse(Flag("SkipPermissions"), "the duelist keeps their own permission checks");
        Assert.IsNull(Speaker(), "an unnamed machine cannot speak as the host");
        typeof(ActionPackage).GetProperty("MachineVoice", local).SetValue(ap, controller);
        Assert.AreSame(controller, Speaker());
        Assert.AreEqual(17, line.selfRef, "the portrait and action still belong to the host");
        line.selfRef = 23;
        Assert.AreSame(ordinary, Speaker(), "only the possessed doer's voice changes");
        line.selfRef = 17;
        clear.Invoke(ap, null);
        Assert.AreSame(ordinary, Speaker());
        Assert.AreSame(ordinary, voice.Invoke(new KojoCollector(), new object[] { ordinary }));
    }
}
