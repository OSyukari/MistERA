using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using ArtImporter = MistEra.Duels.DuelArtImporter;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;

public static class OcgModAndImporterChecks
{
    static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;

    [Test]
    public static void OcgScriptModsHaveValidManifestsAndLuaFiles()
    {
        string ocgAboutPath = Path.Combine(ProjectRoot, "Mods", "OcgScripts", "About", "About.json");
        string eraAboutPath = Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "About", "About.json");
        string eraRulesPath = Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "About", "EraOCGArtRules.json");

        Assert.IsTrue(File.Exists(ocgAboutPath), "Mods/OcgScripts/About/About.json");
        Assert.IsTrue(File.Exists(eraAboutPath), "Mods/OcgScriptsEra/About/About.json");
        Assert.IsTrue(File.Exists(eraRulesPath), "Mods/OcgScriptsEra/About/EraOCGArtRules.json");

        var ocgAbout = JsonConvert.DeserializeObject<ModAbout>(File.ReadAllText(ocgAboutPath));
        var eraAbout = JsonConvert.DeserializeObject<ModAbout>(File.ReadAllText(eraAboutPath));

        Assert.AreEqual("mist.ocg.scripts", ocgAbout.ModID);
        Assert.AreEqual(ArtImporter.KindMdpro3, ocgAbout.ArtImporter);
        Assert.IsTrue(ocgAbout.OptionalInSave, "OcgScripts must be OptionalInSave");
        Assert.AreEqual("mist.ocg.scripts.era", eraAbout.ModID);
        Assert.AreEqual(ArtImporter.KindEraOcg, eraAbout.ArtImporter);
        Assert.IsTrue(eraAbout.OptionalInSave, "OcgScriptsEra must be OptionalInSave");
        Assert.IsNotNull(eraAbout.dependency);
        Assert.Contains("mist.ocg.scripts", eraAbout.dependency);

        Assert.IsTrue(new ModInfo { id = ocgAbout.ModID, about = ocgAbout, assetOnly = false }.IsSaveOptional);
        Assert.IsTrue(new ModInfo { id = eraAbout.ModID, about = eraAbout, assetOnly = false }.IsSaveOptional);

        Assert.IsTrue(File.Exists(Path.Combine(ProjectRoot, "Mods", "OcgScripts", "OcgScripts", "utility.lua")));
        Assert.IsTrue(File.Exists(Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Cards", "OCG", "Generic.json")));
        Assert.IsTrue(File.Exists(Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Presets", "Decks", "OCG", "Branded.json")));
        Assert.IsTrue(File.Exists(Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "OcgScriptsEra", "era.lua")));
        Assert.IsTrue(File.Exists(Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw", "EraGoblin.json")));
        Assert.IsTrue(File.Exists(Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_original", "EraOriginalBranded.json")));
        Assert.IsTrue(File.Exists(Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "Presets", "Decks", "ERAOCG", "EraGoblin.json")));
        Assert.IsTrue(Directory.Exists(Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw")));

        string foundOcgPreset = DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "Branded.json");
        string foundEraPreset = DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EraGoblin.json");
        Assert.IsNotNull(foundOcgPreset, "Branded.json preset should be found in Mods/OcgScripts");
        Assert.IsNotNull(foundEraPreset, "EraGoblin.json preset should be found in Mods/OcgScriptsEra");
        var ocgModInfo = new ModInfo
        {
            aboutPath = Path.Combine(ProjectRoot, "Mods", "OcgScripts", "About"),
            patchesPath = Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Patches"),
            presetsPath = Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Presets")
        };
        Assert.IsFalse(ocgModInfo.IsDataFile(new FileInfo(foundOcgPreset)), "Mod Presets/Decks files must not be treated as MasterList defs");
        Assert.IsFalse(File.Exists(Path.Combine(ProjectRoot, "Data", "OcgScripts", "utility.lua")), "Data/OcgScripts should be moved out of core");
        Assert.IsFalse(File.Exists(Path.Combine(ProjectRoot, "Data", "OcgScriptsEra", "era.lua")), "Data/OcgScriptsEra should be moved out of core");
        Assert.IsFalse(File.Exists(Path.Combine(ProjectRoot, "Data", "Cards", "OCG", "Generic.json")), "Data/Cards should be moved out of core");
        Assert.IsFalse(Directory.Exists(Path.Combine(ProjectRoot, "Data", "Events", "Sex", "EraDuel_nsfw")) &&
            Directory.GetFiles(Path.Combine(ProjectRoot, "Data", "Events", "Sex", "EraDuel_nsfw"), "*.json").Length > 0,
            "EraDuel_nsfw should be moved out of core");
    }

    [Test]
    public static void ResolveOcgScriptDirectoriesRespectsEnabledModsAndPriority()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "mistera-ocg-dirs-" + Guid.NewGuid().ToString("N"));
        try
        {
            string modOcg = Path.Combine(tmp, "Mods", "OcgScripts");
            string modEra = Path.Combine(tmp, "Mods", "OcgScriptsEra");
            string modDisabled = Path.Combine(tmp, "Mods", "DisabledOcg");
            Directory.CreateDirectory(Path.Combine(modOcg, "OcgScripts"));
            Directory.CreateDirectory(Path.Combine(modEra, "OcgScriptsEra"));
            Directory.CreateDirectory(Path.Combine(modDisabled, "OcgScripts"));

            var mods = new List<ModInfo>
            {
                new ModInfo { id = "mist.ocg.scripts", folderPath = modOcg, enabled = true },
                new ModInfo { id = "mist.ocg.scripts.era", folderPath = modEra, enabled = true },
                new ModInfo { id = "disabled", folderPath = modDisabled, enabled = false }
            };

            string[] resolved = scr_Menu_DuelCanvas.ResolveOcgScriptDirectories(Path.Combine(tmp, "Data"), mods);
            Assert.AreEqual(2, resolved.Length);
            Assert.AreEqual(Path.Combine(modEra, "OcgScriptsEra"), resolved[0]);
            Assert.AreEqual(Path.Combine(modOcg, "OcgScripts"), resolved[1]);

            string[] empty = scr_Menu_DuelCanvas.ResolveOcgScriptDirectories(Path.Combine(tmp, "Data"), new List<ModInfo>());
            Assert.AreEqual(0, empty.Length);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Test]
    public static void ImportMdpro3CopiesOnlyTargetedFilesAndOverwritesOnReimport()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "mistera-mdpro3-imp-" + Guid.NewGuid().ToString("N"));
        try
        {
            string src = Path.Combine(tmp, "MDPro3");
            string art = Path.Combine(src, "Picture", "Art");
            string vid = Path.Combine(src, "Video", "Art");
            string frm = Path.Combine(src, "Frames");
            string packs = Path.Combine(tmp, "Mods", "Assetpacks");
            Directory.CreateDirectory(art);
            Directory.CreateDirectory(vid);
            Directory.CreateDirectory(frm);
            Directory.CreateDirectory(packs);

            File.WriteAllBytes(Path.Combine(art, "89631139.jpg"), new byte[] { 1, 2, 3 });
            File.WriteAllBytes(Path.Combine(art, "99999999.jpg"), new byte[] { 4, 5, 6 }); // another numeric card id -> imported when importing all
            File.WriteAllBytes(Path.Combine(art, "not_a_card.jpg"), new byte[] { 6, 7 });  // non-numeric -> ignored
            File.WriteAllBytes(Path.Combine(art, "89631139.exe"), new byte[] { 7, 8, 9 }); // disallowed extension -> ignored
            File.WriteAllBytes(Path.Combine(vid, "89631139.mp4"), new byte[] { 10, 11 });
            File.WriteAllBytes(Path.Combine(frm, "card_frame00.png"), new byte[] { 12, 13 });
            File.WriteAllBytes(Path.Combine(frm, "evil.bat"), new byte[] { 14, 15 });

            var res = ArtImporter.ImportMdpro3(src, packs);
            Assert.IsTrue(res.Success, res.Error);
            Assert.AreEqual(4, res.ImportedCount);
            Assert.AreEqual(4, res.TotalFilesInDestination);

            string dest = Path.Combine(packs, ArtImporter.FolderMdpro3);
            Assert.IsTrue(File.Exists(Path.Combine(dest, "Cards", "89631139.jpg")));
            Assert.IsTrue(File.Exists(Path.Combine(dest, "Cards", "99999999.jpg")));
            Assert.IsTrue(File.Exists(Path.Combine(dest, "Cards", "89631139.mp4")));
            Assert.IsTrue(File.Exists(Path.Combine(dest, "Cards", "Frames", "Normal.png")));
            Assert.IsFalse(File.Exists(Path.Combine(dest, "Cards", "not_a_card.jpg")));
            Assert.IsFalse(File.Exists(Path.Combine(dest, "Cards", "89631139.exe")));
            Assert.IsFalse(File.Exists(Path.Combine(dest, "Cards", "Frames", "evil.bat")));

            // Re-import skips unchanged files (same name & size), overwrites changed files, and preserves unrelated user files
            File.WriteAllBytes(Path.Combine(dest, "user_note.txt"), new byte[] { 99 });
            File.WriteAllBytes(Path.Combine(art, "89631139.jpg"), new byte[] { 42, 43, 44, 45 });
            var res2 = ArtImporter.ImportMdpro3(src, packs);
            Assert.IsTrue(res2.Success, res2.Error);
            Assert.AreEqual(1, res2.ImportedCount, "only the changed file should be copied");
            Assert.AreEqual(3, res2.SkippedCount, "unchanged files should be skipped");
            Assert.AreEqual(new byte[] { 42, 43, 44, 45 }, File.ReadAllBytes(Path.Combine(dest, "Cards", "89631139.jpg")));
            Assert.IsTrue(File.Exists(Path.Combine(dest, "user_note.txt")));
            Assert.AreEqual(5, ArtImporter.CountImportedFiles(dest));

            // Empty/wrong folder fails cleanly
            string emptySrc = Path.Combine(tmp, "Empty");
            Directory.CreateDirectory(emptySrc);
            var bad = ArtImporter.ImportMdpro3(emptySrc, packs);
            Assert.IsFalse(bad.Success);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Test]
    public static void ImportEraOcgDeduplicatesAndBlocksPathTraversal()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "mistera-era-imp-" + Guid.NewGuid().ToString("N"));
        try
        {
            string src = Path.Combine(tmp, "eraOCG2");
            string duel = Path.Combine(src, "resources", "DUEL");
            string ufufu = Path.Combine(src, "resources", "UFUFU", "100");
            string chara = Path.Combine(src, "resources", "CHARA");
            string packs = Path.Combine(tmp, "Mods", "Assetpacks");
            Directory.CreateDirectory(duel);
            Directory.CreateDirectory(ufufu);
            Directory.CreateDirectory(chara);
            Directory.CreateDirectory(packs);

            File.WriteAllBytes(Path.Combine(duel, "100_DUEL.png"), new byte[] { 1, 2, 3 });
            File.WriteAllBytes(Path.Combine(duel, "100_DUEL (1).png"), new byte[] { 1, 2, 3 }); // duplicate -> skipped
            File.WriteAllBytes(Path.Combine(duel, "100_DUEL_2.png"), new byte[] { 4, 5, 6 });   // distinct variant
            File.WriteAllBytes(Path.Combine(duel, "readme.txt"), new byte[] { 9 });             // ignored
            File.WriteAllBytes(Path.Combine(chara, "100_FACE.webp"), new byte[] { 7, 8 });
            File.WriteAllBytes(Path.Combine(ufufu, "100_BODY.png"), new byte[] { 9, 10 });
            File.WriteAllBytes(Path.Combine(ufufu, "100_EVIL.png"), new byte[] { 11, 12 });

            string rulesPath = Path.Combine(tmp, "rules.json");
            File.WriteAllText(rulesPath, @"{
                ""defaultFrom"": [""UFUFU/{n}""],
                ""unhandledTo"": ""eraocg_{n}/source"",
                ""icon"": { ""from"": [""CHARA""], ""code"": ""FACE"", ""to"": ""eraocg_{n}/eraocg_{n}_icon"" },
                ""rules"": [
                    { ""code"": ""BODY"", ""to"": ""eraocg_{n}/eraocg_{n}_portrait/{n}_body"" },
                    { ""code"": ""EVIL"", ""to"": ""../../escaped/{n}_evil"" }
                ]
            }");

            var res = ArtImporter.ImportEraOcg(src, packs, rulesPath);
            Assert.IsTrue(res.Success, res.Error);
            string dest = Path.Combine(packs, ArtImporter.FolderEraOcg);
            Assert.IsTrue(File.Exists(Path.Combine(dest, "EraCards", "100.png")));
            Assert.IsTrue(File.Exists(Path.Combine(dest, "EraCards", "100_1.png")));
            Assert.IsFalse(File.Exists(Path.Combine(dest, "EraCards", "100_2.png")), "duplicate copy should be skipped");
            Assert.IsTrue(File.Exists(Path.Combine(dest, "eraocg_100", "eraocg_100_icon.webp")));
            Assert.IsTrue(File.Exists(Path.Combine(dest, "eraocg_100", "eraocg_100_portrait", "100_body_1.png")));
            Assert.IsFalse(Directory.Exists(Path.Combine(tmp, "escaped")), "path traversal must be blocked");
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Test]
    public static void ModPackagerIncludesScriptModsAndExcludesImportedArtFolders()
    {
        var discovered = ModPackager.Discover();
        Assert.IsTrue(discovered.Any(p => p.id == "OcgScripts" && p.kind == ModPackageKind.Mod), "OcgScripts mod should be discovered");
        Assert.IsTrue(discovered.Any(p => p.id == "OcgScriptsEra" && p.kind == ModPackageKind.Mod), "OcgScriptsEra mod should be discovered");
        Assert.IsFalse(discovered.Any(p => p.id == ArtImporter.FolderMdpro3 || p.id == ArtImporter.FolderEraOcg),
            "Imported art folders under Mods/Assetpacks must be excluded from ModPackager");
    }

    [Test]
    public static void DisabledCardModFlagsMissingDeckAndDiscardsSavedDuel()
    {
        var eraSave = new OcgDuelSave
        {
            mains = new[] { new uint[] { 59645 }, new uint[] { 59645 } },
            extras = new[] { new uint[0], new uint[0] }
        };
        // Both mods disabled -> Catalog is null -> saved duel must be discarded
        Assert.IsFalse(scr_System_CampaignManager.OcgDuelSaveCardsAvailable(eraSave, null),
            "Saved duel must be discarded when no card catalog is loaded");

        // Only OcgScripts enabled (OcgScriptsEra disabled) -> ERA card missing from catalog
        var ocgOnlyCatalog = DeckCatalog.Load(Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Cards"));
        Assert.IsFalse(scr_System_CampaignManager.OcgDuelSaveCardsAvailable(eraSave, ocgOnlyCatalog),
            "Saved ERA duel must be discarded when OcgScriptsEra is disabled");

        Assert.Throws<JsonSerializationException>(() => ocgOnlyCatalog.Preview(@"{""main"":[{""id"":59645,""copies"":1}],""extra"":[]}"),
            "Deck referencing missing ERA card IDs must throw JsonSerializationException so DuelDecks flags it with loadError");
    }
}
