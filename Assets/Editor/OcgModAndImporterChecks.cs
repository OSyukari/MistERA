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
        CollectionAssert.AreEqual(new[] { ArtImporter.KindMdpro3, ArtImporter.KindMdpro4, ArtImporter.KindMasterDuel }, ocgAbout.GetArtImporters());
        Assert.IsTrue(ocgAbout.OptionalInSave, "OcgScripts must be OptionalInSave");
        Assert.AreEqual("mist.ocg.scripts.era", eraAbout.ModID);
        Assert.AreEqual(ArtImporter.KindEraOcg, eraAbout.ArtImporter);
        CollectionAssert.AreEqual(new[] { ArtImporter.KindEraOcg }, eraAbout.GetArtImporters());
        Assert.IsTrue(eraAbout.OptionalInSave, "OcgScriptsEra must be OptionalInSave");

        string cidMapPath = Path.Combine(ProjectRoot, "Data", "OcgCards", "cid_map.json");
        Assert.IsTrue(File.Exists(cidMapPath), "Data/OcgCards/cid_map.json");
        var cidMap = ArtImporter.LoadPasscodeToCidMap(cidMapPath);
        Assert.IsTrue(cidMap.TryGetValue(89631139, out int bewdOrigCid) && bewdOrigCid == 3801, "Blue-Eyes 89631139 should map to CID 3801");
        Assert.IsTrue(cidMap.TryGetValue(89631141, out int bewdAltCid) && bewdAltCid == 4007, "Blue-Eyes 89631141 should map to CID 4007");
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
    public static void DuelArtImporterMultiSourceAndMasterDuel()
    {
        var installed = JsonConvert.DeserializeObject<ModAbout>(File.ReadAllText(
            Path.Combine(ProjectRoot, "Mods", "OcgScripts", "About", "About.json")));
        CollectionAssert.AreEqual(new[] { ArtImporter.KindMdpro3, ArtImporter.KindMdpro4, ArtImporter.KindMasterDuel },
            installed.GetArtImporters());
        Assert.IsTrue(ArtImporter.IsSupportedKind(ArtImporter.KindMdpro4));
        Assert.AreEqual(ArtImporter.FolderMdpro3, ArtImporter.TargetFolderName(ArtImporter.KindMdpro4));
        LinkedArtUsesSelectedInstallationOnly();
        var about = JsonConvert.DeserializeObject<ModAbout>(@"{""ModID"":""test"",""ArtImporter"":""mdpro3"",""ArtImporters"":[""mdpro3"",""masterduel""]}");
        CollectionAssert.AreEqual(new[] { ArtImporter.KindMdpro3, ArtImporter.KindMasterDuel }, about.GetArtImporters());

        string cidMapPath = Path.Combine(ProjectRoot, "Data", "OcgCards", "cid_map.json");
        Assert.IsTrue(File.Exists(cidMapPath), "Data/OcgCards/cid_map.json");
        var cidMap = ArtImporter.LoadPasscodeToCidMap(cidMapPath);
        Assert.IsTrue(cidMap.TryGetValue(89631139, out int bewdOrigCid) && bewdOrigCid == 3801, "Blue-Eyes 89631139 should map to CID 3801");
        Assert.IsTrue(cidMap.TryGetValue(89631141, out int bewdAltCid) && bewdAltCid == 4007, "Blue-Eyes 89631141 should map to CID 4007");
        Assert.IsTrue(cidMap.TryGetValue(30328508, out int squamataCid) && squamataCid > 0, "Shaddoll Squamata passcode should map to a valid CID");

        ImportMdpro3CopiesOnlyCatalogFilesAndSkipsExistingOnReimport();
        PlanMasterDuelResolvesCrc32AndSkipsExistingCardArt();
    }

    [Test]
    public static void LinkedArtUsesSelectedInstallationOnly()
    {
        string previous = ArtImporter.LinkedArtRoot;
        string tmp = Path.Combine(Path.GetTempPath(), "mistera-link-" + Guid.NewGuid().ToString("N"));
        try
        {
            var type = typeof(scr_Menu_DuelCanvas).Assembly.GetType("MistEra.Duels.DuelArtwork", true);
            using var resolver = (IDisposable)Activator.CreateInstance(type);
            string Resolve(string method) => (string)type.GetMethod(method, System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(resolver, new object[] { 1900000011 });
            foreach (string name in new[] { "MDPro3", "MDPro4" })
            {
                string root = Path.Combine(tmp, name);
                string image = Path.Combine(root, "Picture", "Art", "1900000011.jpg");
                string video = Path.Combine(root, "Video", "Art", "1900000011.mp4");
                Directory.CreateDirectory(Path.GetDirectoryName(image));
                Directory.CreateDirectory(Path.GetDirectoryName(video));
                File.WriteAllBytes(image, new byte[] { 1 });
                File.WriteAllBytes(video, new byte[] { 2 });
                File.WriteAllBytes(Path.Combine(root, "Picture", "Art", "1900000012.jpg"), new byte[] { 3 });
                Assert.IsTrue(ArtImporter.TryLinkArtFolder(root));
                Assert.IsFalse(ArtImporter.TryLinkArtFolder(tmp));
                Assert.AreEqual(root, ArtImporter.LinkedArtRoot);
                Assert.AreEqual(image, Resolve("PrintImage"));
                Assert.AreEqual(video, Resolve("PrintVideo"));
            }
            var card = new CardsDB.CardInfo { id = 1900000011, alternateArt = new[] { 1900000011, 1900000012 } };
            string ChosenPath()
            {
                object choice = type.GetMethod("Resolve").Invoke(resolver, new object[] { card, "ocg:1900000011" });
                return (string)choice.GetType().GetField("path").GetValue(choice);
            }
            string first = Path.Combine(tmp, "MDPro4", "Picture", "Art", "1900000011.jpg");
            Assert.AreEqual(first, ChosenPath());
            File.Move(first, first + ".offline");
            Assert.AreEqual(Path.Combine(tmp, "MDPro4", "Picture", "Art", "1900000012.jpg"), ChosenPath());
            File.Move(first + ".offline", first);
            Directory.Move(Path.Combine(tmp, "MDPro4"), Path.Combine(tmp, "Moved"));
            Assert.IsNull(Resolve("PrintImage"));
            Assert.IsNull(Resolve("PrintVideo"));
            Directory.Move(Path.Combine(tmp, "Moved"), Path.Combine(tmp, "MDPro4"));
            ArtImporter.UnlinkArtFolder();
            Assert.IsNull(ArtImporter.LinkedArtRoot);
            Assert.IsNull(Resolve("PrintImage"));
            Assert.IsNull(Resolve("PrintVideo"));
            Assert.AreEqual(6, Directory.GetFiles(tmp, "*", SearchOption.AllDirectories).Length);
        }
        finally
        {
            ArtImporter.UnlinkArtFolder();
            if (previous != null)
            {
                PlayerPrefs.SetString(ArtImporter.LinkedArtKey, previous);
                PlayerPrefs.Save();
            }
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Test]
    public static void ImportMdpro3CopiesOnlyCatalogFilesAndSkipsExistingOnReimport()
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
            File.WriteAllBytes(Path.Combine(art, "99999999.jpg"), new byte[] { 4, 5, 6 }); // non-catalog id -> excluded when catalogCardIds is passed
            File.WriteAllBytes(Path.Combine(art, "not_a_card.jpg"), new byte[] { 6, 7 });  // non-numeric -> ignored
            File.WriteAllBytes(Path.Combine(art, "89631139.exe"), new byte[] { 7, 8, 9 }); // disallowed extension -> ignored
            File.WriteAllBytes(Path.Combine(vid, "89631139.mp4"), new byte[] { 10, 11 });
            File.WriteAllBytes(Path.Combine(frm, "card_frame00.png"), new byte[] { 12, 13 });
            File.WriteAllBytes(Path.Combine(frm, "evil.bat"), new byte[] { 14, 15 });

            // Before import, only an Editor preview with an explicit source can see these files.
            var artwork = typeof(scr_Menu_DuelCanvas).Assembly.GetType("MistEra.Duels.DuelArtwork", true);
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            foreach (string preview in new string[] { null, src })
            {
                using var resolver = (IDisposable)Activator.CreateInstance(artwork, flags, null, new object[] { preview }, null);
                object[] print = { 89631139 };
                Assert.AreEqual(preview == null ? null : Path.Combine(art, "89631139.jpg"),
                    artwork.GetMethod("PrintImage", flags).Invoke(resolver, print));
                Assert.AreEqual(preview == null ? null : Path.Combine(vid, "89631139.mp4"),
                    artwork.GetMethod("PrintVideo", flags).Invoke(resolver, print));
            }

            var catalogIds = new[] { 89631139 };
            var res = ArtImporter.ImportMdpro3(src, packs, catalogIds);
            Assert.IsTrue(res.Success, res.Error);
            Assert.AreEqual(3, res.ImportedCount);
            Assert.AreEqual(3, res.TotalFilesInDestination);

            string dest = Path.Combine(packs, ArtImporter.FolderMdpro3);
            Assert.IsTrue(File.Exists(Path.Combine(dest, "Cards", "89631139.jpg")));
            Assert.IsFalse(File.Exists(Path.Combine(dest, "Cards", "99999999.jpg")), "non-catalog card must be excluded");
            Assert.IsTrue(File.Exists(Path.Combine(dest, "Cards", "89631139.mp4")));
            Assert.IsTrue(File.Exists(Path.Combine(dest, "Cards", "Frames", "Normal.png")));
            Assert.IsFalse(File.Exists(Path.Combine(dest, "Cards", "not_a_card.jpg")));
            Assert.IsFalse(File.Exists(Path.Combine(dest, "Cards", "89631139.exe")));
            Assert.IsFalse(File.Exists(Path.Combine(dest, "Cards", "Frames", "evil.bat")));

            // Re-import skips existing card art even if source bytes differ (shared-destination skip policy) and preserves unrelated user files
            File.WriteAllBytes(Path.Combine(dest, "user_note.txt"), new byte[] { 99 });
            File.WriteAllBytes(Path.Combine(art, "89631139.jpg"), new byte[] { 42, 43, 44, 45 });
            var res2 = ArtImporter.ImportMdpro3(src, packs, catalogIds);
            Assert.IsTrue(res2.Success, res2.Error);
            Assert.AreEqual(0, res2.ImportedCount, "existing card art, video and frame should all be skipped");
            Assert.AreEqual(3, res2.SkippedCount);
            Assert.AreEqual(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(dest, "Cards", "89631139.jpg")));
            Assert.IsTrue(File.Exists(Path.Combine(dest, "user_note.txt")));
            Assert.AreEqual(4, ArtImporter.CountImportedFiles(dest));

            // Empty/wrong folder fails cleanly
            string emptySrc = Path.Combine(tmp, "Empty");
            Directory.CreateDirectory(emptySrc);
            var bad = ArtImporter.ImportMdpro3(emptySrc, packs, catalogIds);
            Assert.IsFalse(bad.Success);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Test]
    public static void PlanMasterDuelResolvesCrc32AndSkipsExistingCardArt()
    {
        Assert.AreEqual("c7d4ad2a", ArtImporter.MasterDuelIllustHash("tcg", 4007));
        Assert.AreEqual("000c16e8", ArtImporter.MasterDuelIllustHash("tcg", 18448));
        Assert.AreEqual("b5ad7058", ArtImporter.MasterDuelProtectorHash("tcg", 2));
        Assert.AreEqual(ArtImporter.FolderMdpro3, ArtImporter.TargetFolderName(ArtImporter.KindMasterDuel));

        string tmp = Path.Combine(Path.GetTempPath(), "mistera-md-imp-" + Guid.NewGuid().ToString("N"));
        try
        {
            string mdRoot = Path.Combine(tmp, "MasterDuel");
            string local0000 = Path.Combine(mdRoot, "LocalData", "acc12345", "0000");
            string saBundles = Path.Combine(mdRoot, "masterduel_Data", "StreamingAssets", "AssetBundle");
            string packs = Path.Combine(tmp, "Mods", "Assetpacks");
            string destCards = Path.Combine(packs, ArtImporter.FolderMdpro3, "Cards");
            string destFrames = Path.Combine(destCards, "Frames");
            Directory.CreateDirectory(destCards);

            // Put 4007 (tcg) in StreamingAssets and 4698 (ocg) in LocalData/0000
            string h4007 = ArtImporter.MasterDuelIllustHash("tcg", 4007);
            string h4698 = ArtImporter.MasterDuelIllustHash("ocg", 4698);
            string p4007 = Path.Combine(saBundles, h4007.Substring(0, 2), h4007);
            string p4698 = Path.Combine(local0000, h4698.Substring(0, 2), h4698);
            Directory.CreateDirectory(Path.GetDirectoryName(p4007));
            Directory.CreateDirectory(Path.GetDirectoryName(p4698));
            File.WriteAllBytes(p4007, new byte[] { 1, 2, 3, 4 });
            File.WriteAllBytes(p4698, new byte[] { 5, 6, 7, 8 });

            string cidMapPath = Path.Combine(tmp, "cid_map.json");
            File.WriteAllText(cidMapPath, @"{""passcodeToCid"":{""89631139"":4007,""46986414"":4698}}");

            // Pre-populate 89631139.png (e.g. from MDPro3) -> Master Duel must skip it without queuing its bundle
            File.WriteAllBytes(Path.Combine(destCards, "89631139.png"), new byte[] { 9, 9 });

            var plan = ArtImporter.PlanMasterDuelImport(mdRoot, packs, new[] { 89631139, 46986414 }, cidMapPath);
            Assert.IsTrue(plan.Success, plan.Error);
            Assert.AreEqual(1, plan.SkippedCount, "card already present in _DuelArt/Cards should be skipped");
            Assert.AreEqual(1, plan.Items.Count, "only missing catalog card should be queued");
            Assert.AreEqual(46986414, plan.Items[0].Passcode);
            Assert.AreEqual(4698, plan.Items[0].Cid);
            Assert.AreEqual(p4698, plan.Items[0].BundlePath);
            Assert.AreEqual(Path.Combine(destCards, "46986414.jpg"), plan.Items[0].DestinationPath);
            Assert.AreEqual(ArtImporter.MasterDuelItemKind.CardIllust, plan.Items[0].Kind);

            // Once 46986414.jpg exists too, planning succeeds with 0 items and 2 skipped
            File.WriteAllBytes(Path.Combine(destCards, "46986414.jpg"), new byte[] { 8, 8 });
            var plan2 = ArtImporter.PlanMasterDuelImport(mdRoot, packs, new[] { 89631139, 46986414 }, cidMapPath);
            Assert.IsTrue(plan2.Success, plan2.Error);
            Assert.AreEqual(0, plan2.Items.Count);
            Assert.AreEqual(2, plan2.SkippedCount);

            // Fallback protector AssetBundle (ProtectorIcon1070002) is queued when Back.* is missing
            string hBack2 = ArtImporter.MasterDuelProtectorHash("tcg", 2);
            string pBack2 = Path.Combine(local0000, hBack2.Substring(0, 2), hBack2);
            Directory.CreateDirectory(Path.GetDirectoryName(pBack2));
            File.WriteAllBytes(pBack2, new byte[] { 10, 11, 12 });

            var plan3 = ArtImporter.PlanMasterDuelImport(mdRoot, packs, new[] { 89631139, 46986414 }, cidMapPath);
            Assert.IsTrue(plan3.Success, plan3.Error);
            Assert.AreEqual(1, plan3.Items.Count, "missing card back should be queued even when all card art exists");
            Assert.AreEqual(2, plan3.SkippedCount);
            Assert.AreEqual(ArtImporter.MasterDuelItemKind.CardBackAssetBundle, plan3.Items[0].Kind);
            Assert.AreEqual(pBack2, plan3.Items[0].BundlePath);
            Assert.AreEqual(Path.Combine(destFrames, "Back.png"), plan3.Items[0].DestinationPath);

            // Primary data.unity3d takes precedence with ProtectorIcon1070002 retained as fallback
            string dataUnity3d = Path.Combine(mdRoot, "masterduel_Data", "data.unity3d");
            File.WriteAllBytes(dataUnity3d, new byte[] { 20, 21, 22 });

            var plan4 = ArtImporter.PlanMasterDuelImport(mdRoot, packs, new[] { 89631139, 46986414 }, cidMapPath);
            Assert.IsTrue(plan4.Success, plan4.Error);
            Assert.AreEqual(1, plan4.Items.Count);
            Assert.AreEqual(ArtImporter.MasterDuelItemKind.CardBackDataUnity3d, plan4.Items[0].Kind);
            Assert.AreEqual(dataUnity3d, plan4.Items[0].BundlePath);
            Assert.AreEqual(pBack2, plan4.Items[0].FallbackBundlePath);
            Assert.AreEqual(Path.Combine(destFrames, "Back.png"), plan4.Items[0].DestinationPath);

            // Existing Cards/Frames/Back.png skips card back extraction
            Directory.CreateDirectory(destFrames);
            File.WriteAllBytes(Path.Combine(destFrames, "Back.png"), new byte[] { 30, 31 });
            var plan5 = ArtImporter.PlanMasterDuelImport(mdRoot, packs, new[] { 89631139, 46986414 }, cidMapPath);
            Assert.IsTrue(plan5.Success, plan5.Error);
            Assert.AreEqual(0, plan5.Items.Count);
            Assert.AreEqual(3, plan5.SkippedCount, "existing Back.png should be counted as skipped");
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
            File.WriteAllBytes(Path.Combine(duel, "59725_DUEL.webp"), new byte[] { 13, 14 });
            File.WriteAllBytes(Path.Combine(duel, "59725_DUEL_1881.webp"), new byte[] { 15, 16 }); // character-bound variant
            string duelSub = Path.Combine(duel, "59725");
            Directory.CreateDirectory(duelSub);
            File.WriteAllBytes(Path.Combine(duelSub, "59725_DUEL_1000.webp"), new byte[] { 17, 18 }); // subfolder char variant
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
            Assert.IsTrue(File.Exists(Path.Combine(dest, "EraCards", "59725.webp")));
            Assert.IsTrue(File.Exists(Path.Combine(dest, "EraCards", "59725_char_1881.webp")), "character-bound variant should map to <id>_char_<charId>");
            Assert.IsTrue(File.Exists(Path.Combine(dest, "EraCards", "59725_char_1000.webp")), "subfolder character-bound variant should map to <id>_char_<charId>");
            Assert.IsFalse(File.Exists(Path.Combine(dest, "EraCards", "59725_1.webp")), "character-bound variants must not pollute sequential variants");
            Assert.IsTrue(File.Exists(Path.Combine(dest, "eraocg_100", "eraocg_100_icon.webp")));
            Assert.IsTrue(File.Exists(Path.Combine(dest, "eraocg_100", "eraocg_100_portrait", "100_body_1.png")));
            Assert.IsFalse(Directory.Exists(Path.Combine(tmp, "escaped")), "path traversal must be blocked");
#if UNITY_EDITOR_WIN
            NativeFolderPickerInitializesModernFileOpenDialog();
#endif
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

#if UNITY_EDITOR_WIN
    [Test]
    public static void NativeFolderPickerInitializesModernFileOpenDialog()
    {
        bool ok = NativeFolderPicker.VerifyModernDialogSetup("Select Folder", ProjectRoot, out string error);
        Assert.IsTrue(ok, error ?? "VerifyModernDialogSetup failed");
    }
#endif
}
