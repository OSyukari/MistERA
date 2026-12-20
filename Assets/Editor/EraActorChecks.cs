using System.IO;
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
        Assert.AreEqual("era_duel_6003", EraDuelActors.Character(6003));
        Assert.IsNull(EraDuelActors.Character(39771));
        Assert.IsEmpty(EraDuelActors.CardsOf("missing"));
    }
}
