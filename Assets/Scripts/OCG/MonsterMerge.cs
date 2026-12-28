using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MistEra.Duels
{
    [Serializable]
    public sealed class MergeRecipe
    {
        public int secondaryId, primaryMask, secondaryMask;
        public bool secondaryAtk, secondaryDef, secondaryRace, secondaryAttribute;
        public string version;
        [NonSerialized, JsonIgnore] internal byte[] Script;
        [JsonIgnore] public string Key => FormattableString.Invariant(
            $"{secondaryId}/{primaryMask}/{secondaryMask}/{secondaryAtk}/{secondaryDef}/{secondaryRace}/{secondaryAttribute}/{version}");

        internal MergeRecipe Copy() => (MergeRecipe)MemberwiseClone();

        internal static MergeRecipe Parse(JObject recipe)
        {
            foreach (var field in recipe.Properties())
            {
                var type = field.Name switch
                {
                    nameof(secondaryId) or nameof(primaryMask) or nameof(secondaryMask) => JTokenType.Integer,
                    nameof(secondaryAtk) or nameof(secondaryDef) or nameof(secondaryRace) or nameof(secondaryAttribute) => JTokenType.Boolean,
                    nameof(version) => JTokenType.String,
                    _ => throw new JsonSerializationException("Unknown merge field " + field.Path)
                };
                if (field.Value.Type != type) throw new JsonSerializationException("Invalid merge field " + field.Path);
            }
            if (recipe.Count != 8) throw new JsonSerializationException("Incomplete monster merge.");
            return recipe.ToObject<MergeRecipe>();
        }
    }

    public static class MonsterMerge
    {
        // Each digit marks the first local eN of one reviewed printed effect.
        // Following clones, flag registrations and helpers stay with their effect.
        // Prefixes (materials, summon procedures, revive limits) come from the primary.
        // Never split arbitrary Lua using registration counts or translated text.
        sealed class Mapping
        {
            public readonly string hash, starts;
            public readonly string[] en, zh;
            public Mapping(string hash, string starts, string english, string chinese)
            {
                this.hash = hash;
                this.starts = starts;
                en = english.Split('|');
                zh = chinese.Split('|');
            }
            public int All => (1 << starts.Length) - 1;
        }

        static readonly Dictionary<int, Mapping> mappings = new()
        {
            [34541940] = new("81dc2e63d5073638b5943264", "123", "Special Summon and draw|Targeting protection|Negate and halve ATK", "特殊召唤并抽卡|取对象保护|效果无效并使攻击力减半"), // Artmage Finmel
            [60946049] = new("b6d24716ccabf910c564d1a5", "123", "Special Summon and Set|Battle protection|Destroy Spell or Trap", "特殊召唤并盖放|战斗保护|破坏魔法或陷阱"), // Artmage Graflare
            [97434754] = new("6ee1c588cd4353154a683fbe", "123", "Special Summon and recover|Prevent battle damage|Summon Artmage and return", "特殊召唤并回收|战斗伤害变成0|特殊召唤神艺并返回手卡"), // Artmage Litera
            [68468459] = new("a64a32bc46bdaf094b9d0d9a", "1", "Fusion Summon", "融合召唤"), // Fallen of Albaz
            [62962630] = new("14432383c12ce67c8b171ff9", "13", "Search Branded|Revive and negate", "检索烙印|苏生并无效"), // Aluber the Jester of Despia
            [36577931] = new("78ec803a8f68489703ae86b8", "13", "Search Despia|Set Branded", "检索死狱乡|盖放烙印"), // Despian Tragedy
            [45484331] = new("bc640b894d182fff3491d788", "12", "Special Summon|Recover Branded", "特殊召唤|回收烙印"), // Springans Kitt
            [33854624] = new("5340530b83aeeb5ca459144b", "13", "Banish and Special Summon|End Phase Dragon search", "除外并特殊召唤|结束阶段检索龙族"), // Bystial Magnamhut
            [13694209] = new("ddbb2e3d7f511e9ec88d7023", "123", "Special Summon|Recover Dogmatika|Raise ATK", "特殊召唤|回收教导|攻击力上升"), // Dogmatika Ashiyan
            [30394645] = new("ed6d014b51b8cad2fb4a5846", "123", "Special Summon|Send from Extra Decks|Recover Dogmatika", "特殊召唤|从额外卡组送墓|回收教导"), // Dogmatika Lawbringer
            [33296432] = new("033d8093a1a81cba197a37b8", "123", "Special Summon|Battle protection|Summon Dogmatika", "特殊召唤|战斗保护|特殊召唤教导"), // Dogmatika Adin, the Enlightened
            [73355772] = new("b018e7a59e16b96527929c52", "12", "Special Summon|Set Trap", "特殊召唤|盖放陷阱"), // Dogmatika Fleurdelis, the Thunderbolt
            [96891787] = new("cc62b98ce8f4b9dfe8b5be1e", "123", "Special Summon|Battle protection|Adjust ATK", "特殊召唤|战斗保护|攻击力变化"), // Dogmatika Theo, the Iron Punch
            [60303688] = new("d5384dc2e7093b66c3ca179d", "124", "Special Summon|Search Dogmatika|Battle protection", "特殊召唤|检索教导|战斗保护"), // Dogmatika Ecclesia, the Virtuous
            [69680031] = new("ae17e7fab1e4674f3d578fee", "12", "Special Summon and negate|Raise ATK", "特殊召唤并无效|攻击力上升"), // Dogmatika Fleurdelis, the Knighted
            [95679145] = new("d68e0f865af6a0486a3dc65b", "12", "Special Summon|Send from Extra Decks", "特殊召唤|从额外卡组送墓"), // Dogmatika Maximus
            [12163590] = new("60e14e6ab7dbea2cc10e1480", "123", "Revive Dragonmaid|Protect Fusion Dragons|Battle Phase swap", "苏生半龙女仆|保护龙族融合怪兽|战斗阶段交换"), // Dragonmaid Cehrmba
            [13171876] = new("5dd135f37e6b0b74d87935c0", "13", "Mill three|Battle Phase swap", "卡组上方三张送墓|战斗阶段交换"), // Laundry Dragonmaid
            [15848542] = new("fefe24312b72552723f5d549", "123", "Prevent activation|Destruction protection|Battle Phase swap", "禁止发动|破坏保护|战斗阶段交换"), // Dragonmaid Lorpar
            [16960120] = new("7945f6aae1b845b039288778", "13", "Search and discard|Battle Phase swap", "检索并丢弃|战斗阶段交换"), // Kitchen Dragonmaid
            [32600024] = new("d0a0ee9b13991eef0730f8ad", "13", "Search Spell or Trap|Battle Phase swap", "检索魔法或陷阱|战斗阶段交换"), // Chamber Dragonmaid
            [23434538] = new("997212b26aa01d52096a7bbc", "1", "Draw on Special Summon", "对方特殊召唤时抽卡"), // Maxx "C"
            [14558127] = new("0afff1fadd6be7e6301e4d72", "1", "Negate effect", "效果无效"), // Ash Blossom & Joyous Spring
            [24079759] = new("4a64f161db63a11cadc72805", "12", "Special Summon|Search Goblin Biker", "特殊召唤|检索百鬼罗刹"), // Goblin Biker Dugg Charger
            [51473858] = new("a1286f2a8259c720068d90e0", "13", "Revive Goblin|Revive self", "苏生哥布林|自身苏生"), // Goblin Biker Clatter Sploder
            [64257161] = new("67bd54d6f7e412bd4e301a0b", "13", "Summon Goblin|Revive self", "特殊召唤哥布林|自身苏生"), // Goblin Biker Mean Merciless
            [97268402] = new("d283f6744376f17e4a71c645", "1", "Negate monster effects", "怪兽效果无效"), // Effect Veiler
            [59438930] = new("b254cacbb6e6793269e29f59", "1", "Destroy activating card", "破坏发动效果的卡"), // Ghost Ogre & Snow Rabbit
            [26077387] = new("e3265c0490ac261176ad042d", "12", "Tribute and summon|Revive self", "解放并特殊召唤|自身苏生"), // Sky Striker Ace - Raye
            [37351133] = new("6c9490775747d11bd419327a", "13", "Special Summon|Revive and negate", "特殊召唤|苏生并无效"), // Sky Striker Ace - Roze
            [63288573] = new("4fb04f94bb40d1a87280ccca", "13", "Raise ATK|Recover Spell", "攻击力上升|回收魔法"), // Sky Striker Ace - Kagari
            [90673288] = new("d3d68447edec0ab9bdca394c", "13", "Reduce ATK and DEF|End Phase search", "攻击力和守备力下降|结束阶段检索"), // Sky Striker Ace - Shizuku
            [8491308] = new("6a2d4e81a7bec1677a09df5a", "12", "Direct attack|Send to GY", "直接攻击|送去墓地"), // Sky Striker Ace - Hayate
            [12421694] = new("0159f4d27dcab9eb3b794b40", "12", "Prevent attack|Recover LP", "禁止攻击|回复基本分"), // Sky Striker Ace - Kaina
            [34001672] = new("b1ddcec5b267f4fd873085eb", "123", "Search Goblin|Attach monster|Attach from Deck", "检索哥布林|吸收怪兽为素材|从卡组补充素材"), // Goblin Biker Big Gabonga
            [44241999] = new("5db1c8d3fab32cfa2e1b7132", "124", "Direct attack|Change position|Negate attack", "直接攻击|变更表示形式|攻击无效"), // Goblin Biker Troika Griare
            [24799107] = new("1211e64de1780626667702ea", "12", "Summon Dragonmaid|Negate and transform", "特殊召唤半龙女仆|无效并变身"), // Dragonmaid Sheou
            [27184601] = new("ae328095bb6b116b1c7d8878", "123", "Change position|Negate and destroy|Summon Medius", "变更表示形式|无效并破坏|特殊召唤米底乌斯"), // Artmage Diactorus
            [31385077] = new("0e0be4e4b13998ba7f462ead", "1", "Revive DARK monster", "苏生暗属性怪兽"), // Chaos Goddess
            [87837090] = new("a570bc93fca8436fcc58d427", "12", "Destroy a card|Prevent attack", "破坏卡|禁止攻击"), // Kuibelt the Blade Dragon
            [73580471] = new("f23e5710bfbf8a8f13cd0662", "12", "Destroy field|Switch to Attack Position", "破坏全场|变更为攻击表示"), // Black Rose Dragon
        };

        static bool Chinese => LocalizeDictionary.Instance?.Index?.cachedLang == "zh-cn";
        public static string[] Effects(int id) => mappings.TryGetValue(id, out var mapping)
            ? (Chinese ? mapping.zh : mapping.en) : Array.Empty<string>();

        public static bool Supported(int id) => mappings.ContainsKey(id);

        static string Unsupported(int id) => Chinese
            ? $"卡片 {id} 的效果组合尚未验证。" : $"Card {id} has no verified effect mapping.";
        static string Changed => Chinese ? "卡片定义已变更，请重新合并。" : "Card definitions changed. Recreate this merge.";

        public static bool TryCreate(CardsDB.CardInfo primary, CardsDB.CardInfo secondary,
            out CardInstance instance, out string reason)
        {
            instance = null;
            reason = InvalidPair(primary, secondary);
            if (reason != null) return false;
            try
            {
                Read(primary.id);
                Read(secondary.id);
            }
            catch (JsonSerializationException e) { reason = e.Message; return false; }
            instance = new CardInstance(primary.id)
            {
                uuid = Guid.NewGuid(),
                merge = new MergeRecipe
                {
                    secondaryId = secondary.id, primaryMask = mappings[primary.id].All,
                    secondaryMask = mappings[secondary.id].All, version = Version(primary, secondary)
                }
            };
            return true;
        }

        static string InvalidPair(CardsDB.CardInfo primary, CardsDB.CardInfo secondary)
        {
            if (primary != null && primary.id == secondary?.id)
                return Chinese ? "请选择两种不同的怪兽。" : "Choose two different monsters.";
            if (primary == null || secondary == null || !DuelDecks.Deckable(primary) || !DuelDecks.Deckable(secondary) ||
                primary.type == null || !primary.type.EndsWith("Monster", StringComparison.Ordinal) ||
                primary.type != secondary.type || primary.alias != 0 || secondary.alias != 0)
                return Chinese ? "请选择相同召唤种类的原始怪兽卡。" : "Choose original monsters of the same summoning category.";
            if (!Supported(primary.id)) return Unsupported(primary.id);
            return Supported(secondary.id) ? null : Unsupported(secondary.id);
        }

        static string Version(CardsDB.CardInfo a, CardsDB.CardInfo b) =>
            "1/" + Stamp(a) + "/" + Stamp(b);

        static string Stamp(CardsDB.CardInfo card) => FormattableString.Invariant(
            $"{card.id}:{card.type}:{card.race}:{card.attribute}:{card.atk}:{card.def}:{card.level}:{card.linkRating}:{card.linkMarkers}:{card.tuner}:{card.archetype}:{string.Join(",", card.tags ?? new List<string>())}:{mappings[card.id].hash}:{mappings[card.id].starts}");

        internal static void Apply(CardInstance instance, CardsDB.CardInfo primary,
            CardsDB.CardInfo secondary, CardsDB.CardInfo view)
        {
            var recipe = instance.merge;
            string reason = InvalidPair(primary, secondary);
            if (reason != null) throw new JsonSerializationException(reason);
            if (recipe.version != Version(primary, secondary)) throw new JsonSerializationException(Changed);
            if (instance.overrides.Key != (null, null, null, null, null, null) || recipe.secondaryDef && !CardOverrides.HasDefense(primary) ||
                (recipe.primaryMask & ~mappings[primary.id].All) != 0 ||
                (recipe.secondaryMask & ~mappings[secondary.id].All) != 0)
                throw new JsonSerializationException("Invalid merge choices.");
            if (recipe.secondaryRace) view.race = secondary.race;
            if (recipe.secondaryAttribute) view.attribute = secondary.attribute;
            if (recipe.secondaryAtk) view.atk = secondary.atk;
            if (recipe.secondaryDef) view.def = secondary.def;
            view.tags = (primary.tags ?? new List<string>()).Union(secondary.tags ?? new List<string>()).ToList();
            view.category = primary.category | secondary.category;
            view.name = primary.name + " / " + secondary.name;
        }

        internal static string Description(CardInstance card)
        {
            var recipe = card.merge;
            var lines = new List<string>();
            Add(card.baseCardId, recipe.primaryMask);
            Add(recipe.secondaryId, recipe.secondaryMask);
            return string.Join("\n", lines);

            void Add(int id, int mask)
            {
                if (mask == 0) return;
                var labels = Effects(id);
                var selected = new List<string>();
                for (int i = 0; i < labels.Length; ++i)
                    if ((mask & (1 << i)) != 0) selected.Add(labels[i]);
                lines.Add(DuelNames.Card(id, id.ToString(CultureInfo.InvariantCulture)) + " — " + string.Join(", ", selected));
            }
        }

        // A portable recipe cannot supply source text. Load the same installed script
        // that a normal duel would use, requiring the reviewed revision after EOL normalization.
        static string Read(int id)
        {
            if (!mappings.TryGetValue(id, out var mapping)) throw new JsonSerializationException(Unsupported(id));
            string[] roots;
            if (scr_System_Serializer.current != null)
                roots = scr_Menu_DuelCanvas.ResolveOcgScriptDirectories(scr_System_Serializer.DataPath, scr_System_Serializer.current.Mods);
            else
            {
                var root = Directory.GetParent(Application.dataPath).FullName;
                roots = new[] { Path.Combine(root, "Data", "OcgScriptsEra"), Path.Combine(root, "Mods", "OcgScriptsEra", "OcgScriptsEra"),
                    Path.Combine(root, "Data", "OcgScripts"), Path.Combine(root, "Mods", "OcgScripts", "OcgScripts") };
            }
            string file = "c" + id.ToString(CultureInfo.InvariantCulture) + ".lua";
            foreach (string root in roots)
            {
                string path = Path.Combine(root, file);
                if (!File.Exists(path)) continue;
                string text;
                try { text = File.ReadAllText(path).Replace("\r\n", "\n"); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    throw new JsonSerializationException(Changed, ex);
                }
                using var sha = SHA256.Create();
                string hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text)), 0, 12)
                    .Replace("-", "").ToLowerInvariant();
                if (hash != mapping.hash) throw new JsonSerializationException(Changed);
                return text;
            }
            throw new JsonSerializationException(Changed);
        }

        internal static CardInstance RegisterScript(int code, CardInstance instance)
        {
            var recipe = instance.merge.Copy();
            var script = new StringBuilder();
            AppendParent(script, instance.baseCardId, recipe.primaryMask, true);
            AppendParent(script, recipe.secondaryId, recipe.secondaryMask, false);
            script.Append("function c").Append(code.ToString(CultureInfo.InvariantCulture)).AppendLine(".initial_effect(c)")
                .AppendLine(" local e=Effect.CreateEffect(c)")
                .AppendLine(" e:SetType(EFFECT_TYPE_SINGLE)")
                .AppendLine(" e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE+EFFECT_FLAG_SET_AVAILABLE)")
                .AppendLine(" e:SetCode(EFFECT_ADD_CODE)")
                .Append(" e:SetValue(").Append(recipe.secondaryId.ToString(CultureInfo.InvariantCulture)).AppendLine(")")
                .AppendLine(" c:RegisterEffect(e)")
                .AppendLine(" primary(c)")
                .AppendLine(" secondary(c)")
                .AppendLine("end");
            recipe.Script = Encoding.UTF8.GetBytes(script.ToString());
            return new CardInstance(instance.baseCardId) { uuid = instance.uuid, merge = recipe };
        }

        static void AppendParent(StringBuilder output, int id, int mask, bool primary)
        {
            string source = Read(id);
            string name = primary ? "primary" : "secondary";
            string number = id.ToString(CultureInfo.InvariantCulture);
            string starts = mappings[id].starts;
            int start = source.IndexOf(".initial_effect(c)", StringComparison.Ordinal);
            int body = source.IndexOf('\n', start) + 1;
            int end = source.IndexOf("\nend", body, StringComparison.Ordinal);
            // Isolated locals keep references to the original parent ID and helper
            // table, including named once-per-turn costs shared with unmerged copies.
            output.Append("local ").AppendLine(name).AppendLine("do")
                .Append("local c").Append(number).AppendLine("={}")
                .Append("local function GetID() return c").Append(number).Append(',').Append(number).AppendLine(",1 end")
                .Append(source, 0, body);
            int position = body;
            for (int i = 0; i <= starts.Length; ++i)
            {
                int next = i == starts.Length ? end
                    : source.IndexOf("local e" + starts[i] + "=Effect.CreateEffect(c)", position, StringComparison.Ordinal);
                if (next < position || next > end) throw new JsonSerializationException(Changed);
                if (i == 0 ? primary : (mask & (1 << (i - 1))) != 0)
                    output.Append(source, position, next - position);
                else if (i == 0 && id == 34001672)
                    output.AppendLine("Duel.EnableGlobalFlag(GLOBALFLAG_DETACH_EVENT)");
                position = next;
            }
            output.AppendLine(source.Substring(end)).Append(name).Append("=c").Append(number).AppendLine(".initial_effect")
                .AppendLine("end");
        }
    }
}
