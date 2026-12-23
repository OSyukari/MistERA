using System;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using NUnit.Framework;

public class CharacterPresetTests
{
    [Test]
    public void PresetNamesSurviveSaveAndReload()
    {
        string root = Path.Combine(UnityEngine.Application.temporaryCachePath, "PresetTest-" + Guid.NewGuid().ToString("N"));
        var write = typeof(scr_System_Serializer).GetMethod("TryWritePreset", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(write);

        bool Save(string directory, Character_SerializableBase preset) =>
            (bool)write.Invoke(null, new object[] { directory, preset, preset.firstName, preset.middleName, preset.lastName });

        string RoundTrip(Character_SerializableBase preset)
        {
            Assert.IsTrue(Save(root, preset));
            Assert.AreEqual(Path.GetFileName(preset.baseID), preset.baseID);
            string path = Path.Combine(root, preset.baseID);
            var loaded = (Character_SerializableBase)JsonConvert.DeserializeObject(File.ReadAllText(path),
                preset.GetType(), UtilityEX.SerializerSettings);
            Assert.IsTrue(loaded.playable);
            Assert.AreEqual(preset.baseID, loaded.baseID);
            Assert.AreEqual(preset.firstName, loaded.firstName);
            Assert.AreEqual(preset.middleName, loaded.middleName);
            Assert.AreEqual(preset.lastName, loaded.lastName);
            return loaded.baseID;
        }

        try
        {
            Assert.AreEqual("Jane_Doe.json", RoundTrip(new Character_SerializableSafe()));
            Assert.AreEqual("林_雨_明!.json", RoundTrip(new Character_SerializableTrainable
                { firstName = "林", middleName = "雨", lastName = "明!" }));
            var reported = new Character_SerializableTrainable { firstName = @"\*!", lastName = "*" };
            string id = RoundTrip(reported);
            Assert.AreEqual(id, RoundTrip(reported));
            Assert.AreNotEqual(id, RoundTrip(new Character_SerializableSafe { firstName = @"\?!", lastName = "*" }));
            RoundTrip(new Character_SerializableSafe { middleName = "../a\\b:<>\"|\u0001" });
            RoundTrip(new Character_SerializableSafe { firstName = "CON.txt" });
            Assert.AreEqual(6, Directory.GetFiles(root, "*.json").Length);
            StringAssert.StartsWith("Preset-", RoundTrip(new Character_SerializableSafe { firstName = new string('x', 251) }));
            if (Path.DirectorySeparatorChar == '\\')
            {
                string longName = new string('林', 90);
                Assert.AreEqual(longName + "_Doe.json", RoundTrip(new Character_SerializableSafe { firstName = longName }));
                StringAssert.StartsWith("Preset-", RoundTrip(new Character_SerializableSafe { firstName = new string('x', 240) }));
            }
            Assert.IsFalse(Save(Path.Combine(root, id), new Character_SerializableSafe()));
            Assert.AreEqual(id, RoundTrip(reported));
            Assert.IsEmpty(Directory.GetFiles(root, "*.tmp"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
