using System;
using System.IO;
using MistEra.Duels;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class NamedSaveTests
{
    [Test]
    public void PromptAndDeckNamesProtectExistingFiles()
    {
        if (!UnityEngine.Application.isBatchMode || UnityEngine.Application.companyName != "MistEraAutomation")
            Assert.Ignore("Requires isolated preset storage.");
        foreach (string invalid in new[] { "", " ", "..", "A.", @"\*!", "../bad", "a:b", "NUL.json",
            "CON", "com2", "LPT¹", "CONOUT$", "a\u0001", new string('x', 251) })
        {
            Assert.IsFalse(PromptPresetStore.ValidId(invalid), invalid);
            Assert.IsFalse(DuelDecks.ValidName(invalid), invalid);
            Assert.IsTrue(DuelDecks.ValidName(DuelDecks.DeriveFileName(invalid)), invalid);
        }
        Assert.IsFalse(PromptPresetStore.ValidId("llm_preset"));
        Assert.AreEqual("!", DuelDecks.DeriveFileName(@"\*!"));
        Assert.AreEqual("练习 1", DuelDecks.DeriveFileName("练习 1"));
        CheckPromptFiles();
        CheckDeckFiles();
    }

    static void CheckPromptFiles()
    {
        string root = Path.Combine(UnityEngine.Application.temporaryCachePath, "PromptTest-" + Guid.NewGuid().ToString("N"));
        var draft = new LLMPresetTemplateData { max_tokens = 123 };
        string Read(string id) => File.ReadAllText(Path.Combine(root, id + ".json"));
        void Save(string oldId, string id) => PromptPresetStore.Save(root, oldId, id, draft);
        try
        {
            Save(null, "练习");
            string before = Read("练习");
            Save(null, "First");
            draft.max_tokens = 345;
            Assert.Throws<ArgumentException>(() => Save("First", @"\*!"));
            Assert.Throws<ArgumentException>(() => PromptPresetStore.Delete(root, "../bad"));
            Assert.Throws<ArgumentException>(() => PromptPresetStore.Delete(root, "LLM_Preset"));
            Assert.Throws<IOException>(() => Save(null, "FIRST"));
            Assert.Throws<IOException>(() => Save("First", "练习"));
            if (Path.DirectorySeparatorChar == '\\')
                Assert.Throws<PathTooLongException>(() => Save("First", new string('x', 250)));
            Assert.AreEqual(before, Read("练习"));
            Assert.AreEqual(before, Read("First"));
            Save("First", "FIRST");
            CollectionAssert.Contains(Array.ConvertAll(Directory.GetFiles(root), p => Path.GetFileName(p)), "FIRST.json");
            Assert.AreEqual(345, PromptPresetStore.Read(Path.Combine(root, "FIRST.json")).max_tokens);
            Save("FIRST", "Second");
            draft.max_tokens = 678;
            Save("Second", "Second");
            Assert.AreEqual(678, PromptPresetStore.Read(Path.Combine(root, "Second.json")).max_tokens);
            Directory.CreateDirectory(Path.Combine(root, "Blocked.json"));
            Assert.IsTrue(PlayerFileName.IsFileError(Assert.Catch(() => Save("Second", "Blocked"))));
            Assert.AreEqual(678, PromptPresetStore.Read(Path.Combine(root, "Second.json")).max_tokens);
            PromptPresetStore.Delete(root, "Second");
            Assert.AreEqual(1, Directory.GetFiles(root).Length);
            Assert.AreEqual(before, Read("练习"));
            string broken = Path.Combine(root, "Broken.json");
            foreach (string text in new[] { "", "null", "{" })
            {
                File.WriteAllText(broken, text);
                Assert.IsNull(PromptPresetStore.Read(broken));
                Assert.Throws<IOException>(() => Save(null, "Broken"));
                Assert.AreEqual(text, Read("Broken"));
            }
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static void CheckDeckFiles()
    {
        string project = Environment.GetEnvironmentVariable("MISTERA_PROJECT");
        Assert.AreEqual(Path.GetFullPath(Path.Combine(project, "Presets", "Decks")), Path.GetFullPath(DuelCatalog.PresetRoot));
        string id = Guid.NewGuid().ToString("N").PadRight(215, 'x');
        var draft = new DuelDecks.Draft { Name = id + @"\*!" };
        string stem = DuelDecks.DeriveFileName(draft.Name);
        var entry = DuelDecks.Save(stem, draft);
        try
        {
            string path = Path.Combine(DuelCatalog.PresetRoot, "Custom", stem + ".json");
            string before = File.ReadAllText(path);
            Assert.AreEqual(draft.Name, (string)JObject.Parse(before)["name"]);
            Assert.AreEqual(stem + " 2", DuelDecks.DeriveFileName(id + "?!", new[] { entry }));
            draft.Name = "Other";
            Assert.Throws<IOException>(() => DuelDecks.Save(stem, draft));
            Assert.AreEqual(before, File.ReadAllText(path));
        }
        finally { DuelDecks.Delete(entry); }
    }
}
