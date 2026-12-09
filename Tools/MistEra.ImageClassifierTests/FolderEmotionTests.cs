using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

static class FolderEmotionTests
{
    public static void RunFolderFilenameHints(ImageRules rules, Assertions checks)
    {
        checks.Test("kissing is lovestruck only when the portrait folder decides", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "mistera_folder_hint_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var store = new ImageTagStore(folder);
                foreach (var path in new[] { "sample_kissing.webp", "portrait/sample_kissing.webp", "human/sample_kissing.webp" })
                {
                    var absolute = store.AbsolutePath(path);
                    Directory.CreateDirectory(Path.GetDirectoryName(absolute));
                    File.WriteAllText(absolute, "isolated dummy");
                    var info = new FileInfo(absolute);
                    var record = RegressionTests.Record(("1girl", 0.99f), ("solo", 0.99f));
                    record.path = path;
                    record.originalName = "sample_kissing.webp";
                    record.size = info.Length;
                    record.mtime = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero).ToUnixTimeMilliseconds();
                    store.Append(record);
                }

                foreach (var folderDecides in new[] { true, false })
                {
                    var analysis = ImageAnalysis.Run(folder, rules.sourcePath, rules.CollectTags(), folderDecides);
                    checks.Equal(3, analysis.results.Count, "All isolated records analyzed");
                    foreach (var row in analysis.results)
                    {
                        bool portrait = folderDecides && row.record.path.StartsWith("portrait/", StringComparison.Ordinal);
                        Named(checks, row, portrait ? "portrait" : "human", portrait ? "lovestruck" : "kissing_oral_tongue");
                        checks.Equal("human", row.byFolder ? row.rulesCategoryId : row.CategoryId, "Automatic routing still sees the action hint");
                        checks.Equal("kissing", row.filenameHint, "Matched alias");
                    }
                }
            }
            finally { Directory.Delete(folder, true); }
        });
    }

    public static void Run(ImageClassifierEngine engine, ImageRules rules, ImageTagStore store, Assertions checks)
    {
        var tentacle = rules.categories.Single(c => c.id == "tentacle");
        var portrait = rules.categories.Single(c => c.id == "portrait");
        var rulesBefore = JsonConvert.SerializeObject(rules);
        var storeBefore = JsonConvert.SerializeObject(store.Records);

        PerformFolderTests(rules, checks);
        RunFolderFilenameHints(rules, checks);

        // State sets are sorted by hand into their own work folder (user decision 2026-11-13): a detected state never selects a folder.
        foreach (var state in new[] { "sleeping", "pregnant", "mindcontrolled" })
            checks.Test("detected state does not select a destination folder: " + state, () =>
            {
                var folder = Path.GetFullPath("character");
                var result = new ImageClassification { category = rules.categories.Single(c => c.id == "human"),
                    nameRule = new NameRule { name = "handjob" }, variant = "cum", state = state, stateSource = "rules/tags" };
                result.ComposeName();
                checks.Equal("human", ImageClassifyMover.DestinationDirectory(folder, result), "category folder only");
                checks.Equal("handjob_cum", result.name, "state never enters action stem");
            });

        foreach (var path in new[] { "human/source.webp", "character_sleeping/human/source.webp", "sleeping/human/source.webp" })
            checks.Test("category folder is the top folder, state-looking folders included: " + path, () =>
                checks.Equal(path.Split('/')[0], ImageAnalysis.CategoryFolder(path), "top-level folder"));

        checks.Test("folder tentacle allowlist and vaginal fallback load", () =>
        {
            checks.Check(tentacle.allowedNames != null && tentacle.allowedNames.SetEquals(new[] {
                "triple_penetration", "double_penetration", "anal", "vaginal" }), "Unexpected tentacle allowedNames.");
            checks.Check(rules.nameSets[tentacle.nameSet].Any(n => n.name == "vaginal" && n.fallback
                && n.clauses.Count == 0 && n.onlyInCategories.Contains("tentacle")), "Missing tentacle vaginal fallback.");
        });

        foreach (var automatic in new[] { false, true })
        foreach (var hints in new[] { false, true })
        foreach (var position in new[] { "missionary", "doggystyle", "full_nelson", "spitroast", "handjob" })
            checks.Test($"tentacle rejects human name {position}, automatic={automatic}, hints={hints}", () =>
            {
                var record = RegressionTests.Record(("1boy", 1f), ("sex", 1f), (position, 1f));
                record.path = "tentacle/source." + position + ".webp";
                if (automatic) record.general["tentacles"] = 1f;
                var result = automatic ? engine.Classify(record, hints) : engine.ClassifyInCategory(record, tentacle, hints);
                Named(checks, result, "tentacle", "vaginal");
                checks.Equal<string>(null, result.filenameHint, "disallowed filename cannot supply provenance");
                checks.Check(result.tierCandidates.All(c => tentacle.allowedNames.Contains(c.rule.name)), "Disallowed tag candidate survived filter.");
            });

        foreach (var automatic in new[] { false, true })
        foreach (var fixture in new[] {
            (tags: new string[0], name: "vaginal"),
            (tags: new[] { "anal" }, name: "anal"),
            (tags: new[] { "vaginal" }, name: "vaginal"),
            (tags: new[] { "oral" }, name: "vaginal"),
            (tags: new[] { "oral", "vaginal" }, name: "double_penetration"),
            (tags: new[] { "anal", "vaginal" }, name: "double_penetration"),
            (tags: new[] { "oral", "anal" }, name: "double_penetration"),
            (tags: new[] { "oral", "anal", "vaginal" }, name: "triple_penetration"),
            (tags: new[] { "double_penetration" }, name: "double_penetration"),
            (tags: new[] { "triple_penetration" }, name: "triple_penetration"),
            (tags: new[] { "fellatio", "imminent_vaginal" }, name: "double_penetration"),
            (tags: new[] { "irrumatio", "imminent_anal", "imminent_vaginal" }, name: "triple_penetration") })
            checks.Test($"tentacle hole evidence [{string.Join(",", fixture.tags)}], automatic={automatic}", () =>
            {
                var record = RegressionTests.Record(fixture.tags.Select(t => (t, 0.99f)).ToArray());
                record.path = "tentacle/unidentified.webp";
                if (automatic) record.general["tentacles"] = 0.99f;
                foreach (var hints in new[] { false, true })
                {
                    var result = automatic ? engine.Classify(record, hints) : engine.ClassifyInCategory(record, tentacle, hints);
                    Named(checks, result, "tentacle", fixture.name);
                }
            });

        foreach (var missing in new[] { "oral", "anal", "vaginal" })
            checks.Test("tentacle triple requires above-threshold " + missing, () =>
            {
                var record = RegressionTests.Record(("oral", 0.99f), ("anal", 0.99f), ("vaginal", 0.99f));
                record.general[missing] = rules.settings.tagThreshold - 0.001f;
                Named(checks, engine.ClassifyInCategory(record, tentacle), "tentacle", "double_penetration");
            });

        foreach (var fixture in new[] {
            (tags: new string[0], name: "vaginal"),
            (tags: new[] { "anal" }, name: "anal"),
            (tags: new[] { "oral", "vaginal" }, name: "double_penetration"),
            (tags: new[] { "oral", "anal", "vaginal" }, name: "triple_penetration") })
        foreach (var hints in new[] { false, true })
            checks.Test($"tentacle cum outranks rape without compound for {fixture.name}, hints={hints}", () =>
            {
                var record = RegressionTests.Record(fixture.tags.Select(t => (t, 0.99f)).ToArray());
                record.path = "tentacle/source.missionary.webp";
                record.general["rape"] = record.general["cum"] = 0.99f;
                var result = engine.ClassifyInCategory(record, tentacle, hints);
                Named(checks, result, "tentacle", fixture.name);
                checks.Equal("cum", result.variant, "simple variant");
                checks.Equal(fixture.name + "_cum", result.name, "simple stem");
            });

        foreach (var position in new[] { "missionary", "doggystyle", "full_nelson" })
        foreach (var hints in new[] { false, true })
            checks.Test($"non-tentacle position unaffected: {position}, hints={hints}", () =>
            {
                var record = RegressionTests.Record(("1boy", 0.99f), ("sex", 0.99f), (position, 0.99f));
                record.path = "source." + position + ".webp";
                Named(checks, engine.Classify(record, hints), "human", position);
                Named(checks, engine.ClassifyInCategory(record, rules.categories.Single(c => c.id == "human"), hints), "human", position);
                checks.Equal(position + "_vaginal", engine.Classify(record, hints).name, "default penetration suffix");
            });

        checks.Test("portrait naming and no-low-confidence-movement policy load", () =>
        {
            checks.Check(portrait.rename && portrait.nameSet == "portrait_emotions" && portrait.filenameFirst, "Portrait must use filename-first emotion naming.");
            checks.Check(!portrait.moveLowConfidence, "Uncertain portraits must stay in place.");
            checks.Check(rules.emotionPass != null && rules.emotionPass.categories.Count == 0, "Optional emotion pass should remain disabled.");
        });

        foreach (var fixture in new[] {
            (text: "happy tears", name: "happy_tears"), (text: "HappyTears", name: "happy_tears"),
            (text: "forced smile", name: "forced_smile"), (text: "full-face blush", name: "full_face_blush"),
            (text: "anger smile", name: "anger_smile"), (text: "angry smile", name: "anger_smile"),
            (text: "fake smile", name: "forced_smile"), (text: "nervous smile", name: "nervous_smile"),
            (text: "smiling", name: "smile"), (text: "forced smiling", name: "forced_smile"),
            (text: "nervous smiling", name: "nervous_smile"), (text: "seductive smiling", name: "seductive_smile"),
            (text: "evil smiling", name: "evil_smile"), (text: "crazy smiling", name: "crazy_smile"),
            (text: "default", name: "neutral"), (text: "expressionless", name: "neutral"),
            (text: "shocked", name: "shocked"), (text: "blushing shyly", name: "shy"),
            (text: "fidgeting shyly", name: "shy"), (text: "looking away shyly", name: "shy"),
            (text: "acting coy", name: "shy") })
            checks.Test("portrait filename wins contradictory evidence: " + fixture.text, () =>
            {
                var record = RegressionTests.Record(("sleeping", 1f), ("angry", 1f), ("crying", 1f), ("smile", 1f));
                record.path = "portrait/source." + fixture.text + ".webp";
                record.faceTags = new Dictionary<string, float> { ["angry"] = 1f };
                record.vlm = "happy";
                Named(checks, engine.ClassifyInCategory(record, portrait, false), "portrait", "sleeping");
                var result = engine.ClassifyInCategory(record, portrait, true);
                Named(checks, result, "portrait", fixture.name);
                checks.Equal(fixture.name, result.name, "distinct emotion stem");
                checks.Equal(1f, result.score, "filename certainty");
                checks.Equal(ClassificationStatus.Confident, result.status, "filename status");
                checks.Check(result.filenameHint != null, "Missing filename provenance.");
            });

        foreach (var name in rules.nameSets[portrait.nameSet].Where(n => n.filenameOnly).Select(n => n.name).Distinct())
            checks.Test("filenameOnly emotion is explicit-only: " + name, () =>
            {
                var record = RegressionTests.Record();
                record.path = "portrait/source." + name + ".webp";
                checks.Equal(ClassificationStatus.Unmatched, engine.ClassifyInCategory(record, portrait, false).status, "hints disabled");
                Named(checks, engine.ClassifyInCategory(record, portrait, true), "portrait", name);
                record.path = "portrait/123456.webp";
                var empty = engine.ClassifyInCategory(record, portrait, true);
                checks.Equal(ClassificationStatus.Unmatched, empty.status, "empty clauses must not match unconditionally");
                checks.Equal<NameRule>(null, empty.nameRule, "no invented emotion");
                checks.Equal<string>(null, empty.name, "no rename");
            });

        foreach (var fixture in new[] {
            (tag: "angry", name: "angry"), (tag: "sad", name: "sad"), (tag: "crying", name: "crying"),
            (tag: "scared", name: "fear"), (tag: "disgust", name: "disgusted"),
            (tag: "surprised", name: "surprised"), (tag: "smile", name: "smile"),
            (tag: "expressionless", name: "neutral"), (tag: "sleeping", name: "sleeping") })
            checks.Test("unidentified portrait uses conservative WD14: " + fixture.tag, () =>
            {
                var record = RegressionTests.Record((fixture.tag, 0.99f));
                record.path = "portrait/123456.webp";
                var result = engine.ClassifyInCategory(record, portrait, true);
                Named(checks, result, "portrait", fixture.name);
                checks.Equal(ClassificationStatus.Confident, result.status, "strong tag status");
                checks.Equal<string>(null, result.filenameHint, "tag provenance");
            });

        foreach (var tag in new[] { "open_mouth", "closed_mouth", "blush", "frown", "standing", "happy_tears", "forced_smile" })
            checks.Test("generic or filename-only tags cannot invent portrait emotion: " + tag, () =>
            {
                var record = RegressionTests.Record((tag, 1f));
                record.path = "portrait/123456.webp";
                checks.Equal(ClassificationStatus.Unmatched, engine.ClassifyInCategory(record, portrait, true).status, tag);
            });

        foreach (var conflict in new[] { "angry", "sad", "crying", "tears", "happy_tears", "scared", "disgust", "nervous_smile", "evil_smile", "smirk", "grin" })
            checks.Test("portrait smile excludes conflicting " + conflict, () =>
            {
                var record = RegressionTests.Record(("smile", 1f), (conflict, 0.99f));
                record.path = "portrait/123456.webp";
                checks.Check(engine.ClassifyInCategory(record, portrait, true).nameRule?.name != "smile", "Conflicting evidence became a plain smile.");
            });

        checks.Test("unidentified portrait can reuse face evidence or VLM without running emotion pass", () =>
        {
            var record = RegressionTests.Record();
            record.path = "portrait/123456.webp";
            record.faceTags = new Dictionary<string, float> { ["angry"] = 0.99f };
            Named(checks, engine.ClassifyInCategory(record, portrait, true), "portrait", "angry");
            record.faceTags = null;
            record.vlm = "shy";
            Named(checks, engine.ClassifyInCategory(record, portrait, true), "portrait", "shy");
        });

        checks.Test("weak portrait emotion remains low confidence and immovable", () =>
        {
            var record = RegressionTests.Record(("angry", (rules.settings.tagThreshold + rules.settings.minScore) / 2f));
            record.path = "portrait/123456.webp";
            var result = engine.ClassifyInCategory(record, portrait, true);
            Named(checks, result, "portrait", "angry");
            checks.Equal(ClassificationStatus.LowConfidence, result.status, "weak emotion status");
            checks.Check(!result.MovableWhenLowConfidence, "Include-low-confidence must not move portraits.");
            checks.Check(result.reasons.Count > 0, "Missing weak evidence reason.");
        });

        foreach (var original in new[] { "source.happy tears.webp", "123456.webp" })
            checks.Test("portrait originalName is authoritative: " + original, () =>
            {
                var record = RegressionTests.Record(("angry", 0.99f));
                record.path = "portrait/forced_smile_pack_character_1.webp";
                record.originalName = original;
                var before = JsonConvert.SerializeObject(record);
                var result = engine.ClassifyInCategory(record, portrait, true);
                Named(checks, result, "portrait", original.StartsWith("source.", StringComparison.Ordinal) ? "happy_tears" : "angry");
                checks.Equal(original.StartsWith("source.", StringComparison.Ordinal), result.filenameHint != null, "original-only hint provenance");
                checks.Equal(before, JsonConvert.SerializeObject(record), "record unchanged");
            });

        checks.Test("loaded filename aliases resolve across all name sets without warnings", () =>
        {
            checks.Equal(0, rules.loadWarnings.Count, string.Join("; ", rules.loadWarnings));
            var configured = (JObject)JObject.Parse(File.ReadAllText(rules.sourcePath))["filename_hints"];
            foreach (var alias in configured.Properties().Where(p => !p.Name.StartsWith("_", StringComparison.Ordinal)))
            {
                checks.Check(rules.nameSets.Values.Any(set => set.Any(n => n.name == alias.Name)), "Unknown alias id: " + alias.Name);
                checks.Check(rules.filenameHints.TryGetValue(alias.Name, out var loaded), "Alias not loaded: " + alias.Name);
                checks.Check(((JArray)alias.Value).Values<string>().SequenceEqual(loaded), "Alias spellings changed: " + alias.Name);
                checks.Check(loaded.All(a => !string.IsNullOrWhiteSpace(a) && a.Any(char.IsLetterOrDigit)), "Empty alias: " + alias.Name);
            }
            checks.Check(rules.filenameHints.ContainsKey("neutral") && rules.filenameHints.ContainsKey("shy"), "Non-default name-set aliases missing.");
        });

        checks.Test("global emotion mappings reference known ids and represent extended filename ids", () =>
        {
            var mapping = (JObject)JObject.Parse(File.ReadAllText(rules.sourcePath))["portrait_global"]["emotions"];
            var ids = rules.nameSets[portrait.nameSet].Select(n => n.name).ToHashSet(StringComparer.Ordinal);
            var represented = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in mapping.Properties().Where(p => !p.Name.StartsWith("_", StringComparison.Ordinal)))
            {
                checks.Check(entry.Value is JArray && entry.Value.HasValues, "Invalid emotion mapping: " + entry.Name);
                foreach (var value in (JArray)entry.Value)
                {
                    checks.Check(value.Type == JTokenType.String && ids.Contains((string)value), "Unknown emotion id: " + value);
                    represented.Add((string)value);
                }
            }
            // The current config explicitly represents every extended id, so no builder-source inference is needed.
            foreach (var name in rules.nameSets[portrait.nameSet].Where(n => n.filenameOnly))
                checks.Check(represented.Contains(name.name), "Extended filename id is unreachable in global mapping: " + name.name);
            checks.Check(ids.Contains("neutral") && represented.Contains("neutral"), "Missing neutral baseline.");
        });

        if (store.Header?.root != null && store.Header.root.IndexOf("yerin_nude", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            foreach (var fixture in new[] {
                (text: "happy tears", name: "happy_tears"), (text: "forced smile", name: "forced_smile"),
                (text: "full-face blush", name: "full_face_blush"), (text: "default", name: "neutral"),
                (text: "anger smile", name: "anger_smile"), (text: "jealous", name: "jealous"),
                (text: "pouting", name: "pouting"), (text: "aroused", name: "aroused"),
                (text: "shocked", name: "shocked"), (text: "acting coy", name: "shy"),
                (text: "blushing shyly", name: "shy"), (text: "fidgeting shyly", name: "shy"),
                (text: "looking away shyly", name: "shy"), (text: "crying with eyes open", name: "crying_with_eyes_open"),
                (text: "crying with eyes closed", name: "crying_with_eyes_closed"), (text: "sleepy", name: "sleepy") })
                checks.Test("stored folder-authoritative Yerin portrait: " + fixture.text, () =>
                {
                    var path = "portrait/yerin.nude." + fixture.text + ".webp";
                    checks.Check(store.Records.TryGetValue(path, out var record), "Missing stored fixture: " + path);
                    var before = JsonConvert.SerializeObject(record);
                    var result = engine.ClassifyInCategory(record, portrait, true);
                    Named(checks, result, "portrait", fixture.name);
                    checks.Equal(fixture.name, result.name, "stored emotion stem");
                    checks.Check(result.filenameHint != null, "Missing stored filename provenance.");
                    checks.Equal(before, JsonConvert.SerializeObject(record), "stored fixture unchanged");
                });
        }
        else Console.WriteLine("SKIP folder emotion Yerin fixtures: selected store header.root is not yerin_nude.");

        checks.Test("folder emotion suite leaves shared rules and stored records unchanged", () =>
        {
            checks.Equal(rulesBefore, JsonConvert.SerializeObject(rules), "shared rules unchanged");
            checks.Equal(storeBefore, JsonConvert.SerializeObject(store.Records), "stored records unchanged");
        });
    }

    static void PerformFolderTests(ImageRules rules, Assertions checks)
    {
        checks.Test("isperform config opts in exactly the approved action definitions", () =>
        {
            checks.Check(!new NameRule().isperform, "New name rules default to ordinary folders.");
            var approved = new HashSet<string> { "cowgirl", "handjob", "oral", "paizuri", "rimjob",
                "reverse_cowgirl", "sitting_on_person", "footjob", "hairjob", "anal_kiss",
                "fellatio_goodnight", "fellatio_goodmorning" };
            var names = rules.nameSets[ImageRules.DefaultNameSet];
            checks.Check(approved.SetEquals(names.Where(n => n.isperform).Select(n => n.name)), "Exact opted-in action ids");
            foreach (var name in names)
            {
                bool tentacleOral = name.name == "oral" && name.onlyInCategories?.SetEquals(new[] { "tentacle" }) == true;
                checks.Equal(approved.Contains(name.name) && !tentacleOral, name.isperform,
                    name.name + " definition at index " + name.index);
            }
            checks.Check(names.Any(n => n.name == "oral" && n.onlyInCategories?.SetEquals(new[] { "tentacle" }) == true),
                "Dedicated tentacle oral receives tentacles and must remain unflagged.");
            var config = JObject.Parse(File.ReadAllText(rules.sourcePath));
            var missionary = ((JArray)config["file_names"]).OfType<JObject>().Single(n => n.Property("missionary") != null);
            checks.Equal(false, (bool?)missionary["isperform"], "Missionary explicitly opts out in config");
        });

        foreach (var flag in new bool?[] { null, false, true })
            checks.Test("classifier loader recognizes isperform metadata: " + flag, () =>
            {
                var root = Path.Combine(Path.GetTempPath(), "mistera_perform_loader_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(root);
                try
                {
                    var config = JObject.Parse(@"{'files_category':[{'id':'human'}],
                        'file_names':[{'runtimeName':['handjob'], 'tier':2}]} ");
                    if (flag.HasValue) config["file_names"][0]["isperform"] = flag.Value;
                    var path = Path.Combine(root, "rules.json");
                    File.WriteAllText(path, config.ToString());
                    var loaded = ImageRulesJsonLoader.Load(path);
                    checks.Equal(0, loaded.loadWarnings.Count, string.Join("; ", loaded.loadWarnings));
                    var name = loaded.nameSets[ImageRules.DefaultNameSet].Single();
                    checks.Equal("runtimeName", name.name, "Metadata cannot cause a skipped name entry");
                    checks.Equal(flag ?? false, name.isperform, "Parsed flag or default");
                    checks.Equal("handjob", name.clauses.Single().tags.Single().tag, "Action evidence preserved");
                }
                finally { Directory.Delete(root, true); }
            });

        foreach (var flag in new[] { false, true })
        foreach (var byFolder in new[] { false, true })
        foreach (var state in new[] { "sleeping", "pregnant", "mindcontrolled" })
        foreach (var includeLow in new[] { false, true })
        foreach (var step in new[] { ImageClassifyStep.Move, ImageClassifyStep.Rename, ImageClassifyStep.Both })
        foreach (var fixture in new[] {
            (path: "source.webp", category: "human", nameSet: ImageRules.DefaultNameSet),
            (path: "human/source.webp", category: "human", nameSet: ImageRules.DefaultNameSet),
            (path: "human/nested/source.webp", category: "human", nameSet: ImageRules.DefaultNameSet),
            (path: "human_perform/nested/source.webp", category: "human", nameSet: ImageRules.DefaultNameSet),
            (path: "human_female/source.webp", category: "human_female", nameSet: ImageRules.DefaultNameSet),
            (path: "human_female_perform/nested/source.webp", category: "human_female", nameSet: ImageRules.DefaultNameSet),
            (path: "portrait/source.webp", category: "portrait", nameSet: "portrait_emotions") })
            checks.Test($"perform plan flag={flag}, byFolder={byFolder}, {state}, low={includeLow}, {step}, {fixture.path}", () =>
            {
                var folder = Path.Combine(Path.GetTempPath(), "mistera_perform_plan_" + Guid.NewGuid().ToString("N"), "pack", "chara_" + state);
                var row = new ImageClassification {
                    record = new ImageTagRecord { path = fixture.path, originalName = "original.webp" },
                    category = new CategoryRule { id = fixture.category, nameSet = fixture.nameSet, manual = fixture.category == "human_female" },
                    nameRule = new NameRule { name = "action", isperform = flag }, variant = "rape",
                    state = state, stateSource = "rules/tags", byFolder = byFolder, status = ClassificationStatus.Confident
                };
                row.ComposeName();
                var before = JsonConvert.SerializeObject(row);
                var current = Path.GetDirectoryName(fixture.path)?.Replace('\\', '/') ?? "";
                bool protectedPerform = byFolder && fixture.path.StartsWith(fixture.category + "_perform/", StringComparison.Ordinal);
                string destination = protectedPerform ? current : fixture.category
                    + (!byFolder && flag && fixture.nameSet == ImageRules.DefaultNameSet ? "_perform" : "");
                checks.Equal(destination, ImageClassifyMover.DestinationDirectory(folder, row), "Computed relative directory");
                var analysis = new ImageAnalysisResult { folder = folder, rules = rules };
                analysis.results.Add(row);
                var plan = ImageClassifyMover.BuildPlan(analysis, includeLow, step);
                bool outside = current != destination;
                bool skip = step == ImageClassifyStep.Rename && outside;
                checks.Equal(skip ? 1 : 0, plan.notInCategoryFolder, "Rename only skips outside its computed folder");
                checks.Equal(skip || (step == ImageClassifyStep.Move && !outside) ? 0 : 1, plan.moves.Count, "Planned moves");
                if (plan.moves.Count > 0)
                {
                    var move = plan.moves.Single();
                    checks.Equal(destination + "/" + (step == ImageClassifyStep.Move ? "source.webp" : "action_rape_pack_chara_" + state + "_1.webp"),
                        move.to, "Only variant enters stem; work-root naming remains unchanged");
                    checks.Equal(fixture.path, move.from, "Source unchanged");
                    checks.Equal(fixture.category, move.category, "Base category has no perform suffix");
                    checks.Equal("action_rape", move.name, "Perform flag never enters action name");
                }
                checks.Equal(folder, plan.folder, "Detected state cannot change work root");
                checks.Equal(before, JsonConvert.SerializeObject(row), "Planning leaves classification and source immutable");
                checks.Check(!Directory.Exists(folder), "Planning must not create the work root");
            });

        foreach (var flag in new[] { false, true })
        foreach (var folderDecides in new[] { false, true })
            checks.Test($"perform analysis preserves manual authority: flag={flag}, folderDecides={folderDecides}", () =>
            {
                var root = Path.Combine(Path.GetTempPath(), "mistera_perform_authority_" + Guid.NewGuid().ToString("N"));
                var folder = Path.Combine(root, "pack", "chara_sleeping");
                Directory.CreateDirectory(folder);
                try
                {
                    var config = JObject.Parse(@"{'files_category':[
                        {'id':'human_female','manual':true}, {'id':'human','all':['1boy']}],
                        'file_names':[{'handjob':['handjob']}]} ");
                    config["file_names"][0]["isperform"] = flag;
                    var path = Path.Combine(root, "rules.json");
                    File.WriteAllText(path, config.ToString());
                    var fixtureRules = ImageRulesJsonLoader.Load(path);
                    var store = new ImageTagStore(folder);
                    foreach (var directory in new[] { "human", "human_female", "human_perform/nested", "human_female_perform/nested" })
                    {
                        var relative = directory + "/source.webp";
                        var absolute = Path.Combine(folder, relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(absolute));
                        File.WriteAllText(absolute, "isolated dummy");
                        var info = new FileInfo(absolute);
                        var record = RegressionTests.Record(("1boy", 0.99f), ("handjob", 0.99f));
                        record.path = relative;
                        record.originalName = "original.webp";
                        record.size = info.Length;
                        record.mtime = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero).ToUnixTimeMilliseconds();
                        store.Append(record);
                    }
                    var analysis = ImageAnalysis.Run(folder, path, fixtureRules.CollectTags(), folderDecides);
                    checks.Equal(4, analysis.results.Count, "All isolated records analyzed");
                    foreach (var row in analysis.results)
                    {
                        bool female = row.record.path.StartsWith("human_female", StringComparison.Ordinal);
                        bool perform = row.record.path.Contains("_perform/", StringComparison.Ordinal);
                        var category = female ? "human_female" : "human";
                        checks.Equal(category, row.CategoryId, "Manual category never becomes automatic human");
                        checks.Equal(folderDecides || female || perform, row.byFolder, "Manual actor/perform placement always authoritative");
                        var expected = perform ? Path.GetDirectoryName(row.record.path).Replace('\\', '/')
                            : category + (!row.byFolder && flag ? "_perform" : "");
                        checks.Equal(expected, ImageClassifyMover.DestinationDirectory(folder, row), "Only ordinary automatic reclassification opts into perform");
                        checks.Equal("handjob", row.name, "Flag does not enter filename");
                        checks.Equal("original.webp", row.record.originalName, "Original source preserved");
                    }
                    checks.Equal(folder, analysis.folder, "Hand-sorted state work root preserved");
                }
                finally { Directory.Delete(root, true); }
            });

        checks.Test("category folder ids include only valid action-category perform aliases", () =>
        {
            var synthetic = new ImageRules();
            synthetic.categories.AddRange(new[] {
                new CategoryRule { id = "human" },
                new CategoryRule { id = "human_female", manual = true },
                new CategoryRule { id = "portrait", nameSet = "portrait_emotions" },
                new CategoryRule { id = "activity", nameSet = "portrait_activities" },
                new CategoryRule { id = "_hold_actor", hold = true }
            });
            var ids = ImageAnalysis.CategoryIds(synthetic);
            checks.Check(ids.SetEquals(new[] { "human", "human_female", "portrait", "activity",
                "human_perform", "human_female_perform" }), "Only non-held default-name-set categories gain aliases.");
            checks.Check(ids.Contains("HUMAN_FEMALE_PERFORM"), "Folder recognition remains case-insensitive.");
            foreach (var invalid in new[] { "foo_perform", "portrait_perform", "activity_perform", "_hold_actor_perform", "human_perform_perform" })
                checks.Check(!ids.Contains(invalid), "Invalid perform alias: " + invalid);
        });

        // Run writes its cache only inside this isolated fixture, never beside the selected config or stored images.
        foreach (var folderDecides in new[] { false, true })
            checks.Test("perform folders remain authoritative during analysis, folderDecides=" + folderDecides, () =>
            {
                var root = Path.Combine(Path.GetTempPath(), "mistera_perform_" + Guid.NewGuid().ToString("N"));
                var folder = Path.Combine(root, "pack", "chara_mindcontrolled");
                Directory.CreateDirectory(folder);
                try
                {
                    var fixtureConfig = JObject.Parse(File.ReadAllText(rules.sourcePath));
                    ((JArray)fixtureConfig["files_category"]).Add(JObject.Parse(
                        "{'id':'human_refined','refines':'human','all':['handjob']}"));
                    var fixtureRulesPath = Path.Combine(root, "fixture-rules.json");
                    File.WriteAllText(fixtureRulesPath, fixtureConfig.ToString());
                    var fixtureRules = ImageRulesJsonLoader.Load(fixtureRulesPath);
                    checks.Check(new ImageClassifierEngine(fixtureRules).MatchesRefinement(
                        RegressionTests.Record(("handjob", 0.99f)), fixtureRules.categories.Single(c => c.id == "human_refined")),
                        "Fixture supplies matching refinement that must not remove perform role");
                    var fixtureStore = new ImageTagStore(folder);
                    foreach (var categoryFolder in new[] { "human_perform", "human_female_perform", "human_female", "foo_perform" })
                    foreach (var settled in new[] { false, true })
                    {
                        var path = categoryFolder + "/nested/" + (settled
                            ? "different_action_pack_chara_mindcontrolled_7.webp" : "source.webp");
                        var absolute = Path.Combine(folder, path);
                        Directory.CreateDirectory(Path.GetDirectoryName(absolute));
                        File.WriteAllText(absolute, "isolated dummy");
                        var info = new FileInfo(absolute);
                        var record = RegressionTests.Record(("1boy", 0.99f), ("handjob", 0.99f), ("mind_control", 0.99f));
                        record.path = path;
                        record.originalName = "first.webp";
                        record.manual = "out";
                        record.size = info.Length;
                        record.mtime = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero).ToUnixTimeMilliseconds();
                        fixtureStore.Append(record);
                    }
                    var files = fixtureStore.Records.Keys.Select(fixtureStore.AbsolutePath).ToArray();
                    var reconciled = fixtureStore.Reconcile(files, ImageAnalysis.CategoryIds(fixtureRules), null);
                    checks.Equal(0, reconciled.stale.Count, "Fixture records match dummy files");
                    checks.Check(reconciled.Changed, "Clearing stale out marks must trigger cache compaction");
                    checks.Equal(6, reconciled.clearedManualMarks, "Only the six recognized-folder marks are cleared");
                    foreach (var record in fixtureStore.Records.Values)
                    {
                        checks.Equal(record.path.StartsWith("foo_perform/", StringComparison.Ordinal) ? "out" : null,
                            record.manual, "Only recognized category folders clear stale out mark");
                        checks.Equal("first.webp", record.originalName, "Reconciliation preserves immutable original name");
                        checks.Equal(0.99f, record.general["handjob"], "Reconciliation preserves tag evidence");
                    }
                    // The persisted records still contain the stale out mark, exercising Run's own reconciliation too.
                    var result = ImageAnalysis.Run(folder, fixtureRulesPath, fixtureRules.CollectTags(), folderDecides);
                    checks.Equal(8, result.results.Count, "Every fixture record analyzed");
                    foreach (var row in result.results)
                    {
                        var top = ImageAnalysis.CategoryFolder(row.record.path);
                        if (top == "foo_perform")
                        {
                            checks.Check(row.keptOut && !row.byFolder, "Arbitrary perform-looking folder stays outside category folders.");
                            checks.Equal("out", row.record.manual, "Unrecognized folder preserves deliberate out mark");
                            continue;
                        }
                        var expected = top.EndsWith("_perform", StringComparison.Ordinal)
                            ? top.Substring(0, top.Length - "_perform".Length) : top;
                        checks.Equal(expected, row.CategoryId, "Base category retains female/perform-folder ownership");
                        checks.Check(row.byFolder && !row.keptOut, "Perform folder overrides tags even when folderDecides is false.");
                        checks.Equal("human", row.rulesCategoryId, "Conflicting automatic category remains diagnostic");
                        checks.Equal<string>(null, row.record.manual, "Analysis clears stale out mark");
                        checks.Equal("first.webp", row.record.originalName, "Analysis preserves original name");
                        checks.Equal("handjob", row.nameRule?.name, "Base rule supplies action naming");
                        checks.Equal("mindcontrolled", row.state, "Independent detected state retained");
                        checks.Equal(top.EndsWith("_perform", StringComparison.Ordinal)
                                ? Path.GetDirectoryName(row.record.path).Replace('\\', '/') : expected,
                            ImageClassifyMover.DestinationDirectory(folder, row), "Only perform folders preserve entire nested directory");
                    }
                }
                finally { Directory.Delete(root, true); }
            });
    }

    static void Named(Assertions checks, ImageClassification result, string category, string name)
    {
        checks.Equal(category, result.CategoryId, "category");
        checks.Equal(name, result.nameRule?.name, "base name");
        checks.Check(result.status != ClassificationStatus.Unmatched, "Expected a named classification.");
    }
}
