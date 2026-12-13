using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

/// <summary>Run the shared ImageClassifier matcher on imported prompt evidence and the original scene name.</summary>
static class SDStudioClassifier
{
    public static void AddSuggestions(JsonObject import, string rulesPath)
    {
        ImageClassifierEngine engine;
        try { engine = new ImageClassifierEngine(ImageRulesJsonLoader.Load(rulesPath)); }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidDataException)
        {
            import["warnings"].AsArray().Add("Classifier suggestions unavailable: " + error.Message);
            return;
        }

        var slots = import["template"]["slots"].AsArray();
        var reviews = import["review"].AsArray();
        for (int i = 0; i < slots.Count; i++)
        {
            string label = (string)reviews[i]["sceneName"];
            var record = new ImageTagRecord { originalName = label.Replace('/', ' ').Replace('\\', ' ') + ".png" };
            foreach (var cue in reviews[i]["matchTags"].AsArray())
            {
                string tag = Regex.Replace(((string)cue).Trim().ToLowerInvariant(), @"\s+", "_");
                if (tag.StartsWith(ImageRules.RatingPrefix, StringComparison.Ordinal))
                    record.rating[tag[ImageRules.RatingPrefix.Length..]] = 1f;
                else record.general[tag] = 1f;
            }

            var match = engine.Classify(record, useFilenameHints: true);
            string category = match.category?.hold == true ? null : match.CategoryId;
            if (category != null && match.category.nameSet == ImageRules.DefaultNameSet && match.nameRule?.isperform == true)
                category += "_perform";
            var suggestion = JsonSerializer.SerializeToNode(new
            {
                category,
                name = match.name,
                status = match.status.ToString(),
                filenameHint = match.filenameHint ?? match.categoryFilenameHint,
                reasons = match.reasons.Concat(match.notes).ToArray()
            });
            reviews[i]["suggestion"] = suggestion;
            if (category != null) slots[i]["classifierSuggestion"] = suggestion.DeepClone();
        }
    }
}
