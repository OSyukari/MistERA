using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MistEra.Duels
{
    // Keep polymorphic effects opaque until the card serializer has its restricted binder.
    // Modules are merged before resolving cross-file filters, recipes and effect references.
    [Serializable]
    public sealed class DuelCardIndex : I_IndexMergeable, I_IndexHasID
    {
        public Dictionary<string, JObject> modules;
        [JsonIgnore] public DeckCatalog Catalog { get; private set; }

        public void MergeWith(I_IndexMergeable other)
        {
            if (!(other is DuelCardIndex index) || index.modules == null) return;
            modules ??= new Dictionary<string, JObject>(StringComparer.Ordinal);
            foreach (var entry in index.modules) modules[entry.Key] = entry.Value;
            Catalog = null;
        }

        public void RegisterAllID(List<string> messages)
        {
            Catalog = null;
            if (modules == null || modules.Count == 0) return;
            try
            {
                Catalog = DeckCatalog.FromModules(modules);
                messages.Add("Registered " + Catalog.AllCards.Count + " duel cards.");
                messages.AddRange(Catalog.Fields.Diagnostics);
            }
            catch (JsonException ex)
            {
                Debug.LogError("Cannot initialize duel cards: " + ex.Message);
            }
        }
    }

    public static class DuelCatalog
    {
        public static string PresetRoot => Path.Combine(scr_System_Serializer.current != null
            ? scr_System_Serializer.PresetPath
            : Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Presets"), "Decks");

        public static DeckCatalog Current
        {
            get
            {
#if UNITY_EDITOR
                if (!Application.isPlaying)
                    return DeckCatalog.Load(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Data", "Cards"));
#endif
                return scr_System_Serializer.current?.MasterList?.Cards?.Catalog;
            }
        }
    }
}
