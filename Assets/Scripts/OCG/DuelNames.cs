using System.Collections.Generic;
using System.Globalization;

namespace MistEra.Duels
{
    public sealed class DuelEffectText
    {
        readonly Dictionary_Index dictionary;

        public DuelEffectText(Dictionary_Index dictionary = null) => this.dictionary = dictionary;

        // Format the same activation that the engine offers. Several branches can share a use limit.
        public string EffectLabel(CardsDB.CardInfo card, int index)
        {
            var a = card.abilities[index];
            var outcomes = new List<string>();
            foreach (var step in a.steps)
            {
                if (step is RuleAction rule && rule.kind == RuleKind.Restrict && a.steps.Count > 1) continue;
                outcomes.Add(Outcome(step));
                if (outcomes.Count == 2) break;
            }
            string summary = string.Join(" → ", outcomes);
            if (a.payAs == MoveReason.Discard && a.cost?.zone == CardZone.Hand)
                summary = EffectText("discardThen", summary);
            int number = DuelAbility.DisplayNumber(card, index);
            return number == 0 ? summary : EffectText("label", number, summary);
        }

        public string EffectTooltip(CardsDB.CardInfo card, int index)
        {
            var a = card.abilities[index];
            var lines = new List<string> { DuelNames.Card(card) + " · " + EffectLabel(card, index) };
            var timing = new List<string> { Zone(a.from) + (a.alternateFrom == CardZone.None ? "" : " / " + Zone(a.alternateFrom)),
                EffectText("timing" + a.timing) };
            if (a.ownTurn) timing.Add(EffectText("ownTurn"));
            if (a.opponentTurn) timing.Add(EffectText("opponentTurn"));
            if (a.phase != Phase.Any) timing.Add(EffectText("phase" + a.phase));
            if (a.on != DuelEvent.None && a.on != DuelEvent.PhaseStart)
                timing.Add((a.eventSelf ? EffectText("self") : EffectText("side" + a.eventSide)) + " · " + EffectText("event" + a.on));
            if (a.response != ResponseKind.Any) timing.Add(EffectText("response" + a.response));
            if (a.responseGender != null) timing.Add(Value(a.responseGender));
            if (a.requireAroused) timing.Add(EffectText("aroused"));
            if (a.limit != Limit.None) timing.Add(EffectText("limit" + a.limit));
            lines.Add(string.Join(" · ", timing));
            if (a.limit != Limit.None)
            {
                var shared = new List<int>();
                for (int i = 0; i < card.abilities.Count; i++)
                {
                    var other = card.abilities[i];
                    if (i != index && other.limit == a.limit && (other.sharedLimit ?? other.id) == (a.sharedLimit ?? a.id))
                    {
                        int otherNumber = DuelAbility.DisplayNumber(card, i);
                        if (otherNumber > 0) shared.Add(otherNumber);
                    }
                }
                if (shared.Count > 0) lines.Add(EffectText("shared", string.Join(", ", shared)));
            }
            if (a.requireEquip) lines.Add(EffectText("equipped"));
            if (a.requireFaceUp) lines.Add(EffectText("faceUp"));
            if (a.opponentSummons > 0) lines.Add(EffectText("summons", a.opponentSummons));
            if (a.requires != null) lines.Add(EffectText("requires", a.minimum, Query(a.requires)));
            if (a.requiresAlso != null) lines.Add(EffectText("requires", 1, Query(a.requiresAlso)));
            if (a.absent != null) lines.Add(EffectText("absent", Query(a.absent)));
            var costs = new List<string>();
            if (a.selfTribute) costs.Add(EffectText("tributeSelf"));
            if (a.selfBanish) costs.Add(EffectText("banishSelf"));
            if (a.payHalf) costs.Add(EffectText("half"));
            if (a.payLife > 0) costs.Add(EffectText("pay", a.payLife));
            if (a.banishDeckCost > 0) costs.Add(EffectText("banishDeck", a.banishDeckCost));
            if (a.detach > 0) costs.Add(EffectText("detach", a.detach) +
                (a.cost.attachedToSelf ? "" : " · " + Query(a.cost)));
            else if (a.cost != null)
                costs.Add(Query(a.cost) + " → " + Movement(a.payAs, a.payTo));
            if (costs.Count > 0) lines.Add(EffectText("cost", string.Join(" + ", costs)));
            if (a.target != null) lines.Add(EffectText("target", Query(a.target)));
            if (a.secondTarget != null) lines.Add(EffectText("second", Query(a.secondTarget)));
            foreach (var step in a.steps)
            {
                var parts = new List<string>();
                if (step.optional) parts.Add(EffectText("optional"));
                if (step.ifSuccess) parts.Add(EffectText("success"));
                if (step.activatedFrom != CardZone.None) parts.Add(EffectText("from", Zone(step.activatedFrom)));
                if (step.requiresField != null) parts.Add(EffectText("requires", 1, Query(step.requiresField)));
                if (step.minGraveSpells.HasValue) parts.Add(EffectText("minSpells", step.minGraveSpells));
                if (step.maxGraveSpells.HasValue) parts.Add(EffectText("maxSpells", step.maxGraveSpells));
                if (step is CardAction action && step is not ExchangeAction)
                {
                    if (action.choice != null)
                        parts.Add(EffectText(action.use == Use.All ? "all" : "choose", Query(action.choice)));
                    else if (action.use != Use.Source || step is ZoneAction or TemporaryAction or ModifyAction)
                        parts.Add(EffectText("use" + action.use));
                }
                parts.Add(Outcome(step));
                lines.Add(string.Join(" · ", parts));
            }
            return string.Join("\n", lines);
        }

        string EffectText(string key, params object[] values)
        {
            string id = "duel_effect_" + key;
            string template = dictionary != null ? dictionary.QueryThenParse(id) :
                LocalizeDictionary.HasKey(id) ? LocalizeDictionary.QueryThenParse(id) : id;
            if (template == id) return id + " " + string.Join(" ", values);
            return values.Length == 0 ? template : string.Format(template, values);
        }

        string Zone(CardZone zone) => EffectText("zone" + zone);

        string Value(string name) => dictionary != null ? dictionary.QueryThenParse("deck_value_" + name, name) :
                LocalizeDictionary.HasKey("deck_value_" + name)
                ? LocalizeDictionary.QueryThenParse("deck_value_" + name) : name;

        string Query(CardQuery q)
        {
            string Name(int id) => DuelNames.Card(id, "#" + id);
            var zones = new List<string> { Zone(q.zone) };
            if (q.also != null) foreach (var z in q.also) zones.Add(Zone(z));
            var parts = new List<string> { EffectText("side" + q.side), string.Join(" / ", zones) };
            if (q.self) parts.Add(EffectText("self"));
            if (q.excludeSelf) parts.Add(EffectText("other"));
            if (q.faceUp || q.faceUpOnField) parts.Add(EffectText("faceUp"));
            if (q.revivable) parts.Add(EffectText("revivable"));
            if (q.equipped) parts.Add(EffectText("equipped"));
            if (q.maxAttack.HasValue) parts.Add(EffectText("maxAtk", q.maxAttack));
            if (q.minAttack.HasValue) parts.Add(EffectText("minAtk", q.minAttack));
            if (q.filter != null) parts.Add(Filter(q.filter));
            if (q.alternativeFilter != null) parts.Add("/ " + Filter(q.alternativeFilter));
            return string.Join(" · ", parts);

            string Filter(CardFilter f)
            {
                var words = new List<string>();
                if (f.cardId.HasValue) words.Add(Name(f.cardId.Value));
                if (f.exceptId.HasValue) words.Add(EffectText("except", Name(f.exceptId.Value)));
                if (f.tag != null) words.Add(Value(f.tag));
                if (f.anyTag != null) words.Add(string.Join("/", f.anyTag.ConvertAll(Value)));
                if (f.archetype != null) words.Add(Value(f.archetype));
                if (f.attribute.HasValue) words.Add(Value(f.attribute.ToString()) +
                    (f.alternateAttribute.HasValue ? "/" + Value(f.alternateAttribute.ToString()) : ""));
                if (f.race != null) words.Add(Value(f.race));
                if (f.anyRace != null) words.Add(string.Join("/", f.anyRace.ConvertAll(Value)));
                if (f.nonLink) words.Add(EffectText("nonLink"));
                if (f.type != null) words.Add(Value(f.type));
                else if (f.spellTrap) words.Add(EffectText("spellTrap"));
                else if (f.effectMonster) words.Add(Value("Effect Monster"));
                else if (f.monster) words.Add(EffectText("monster"));
                if (f.tuner) words.Add(EffectText("tuner"));
                if (f.minLevel.HasValue) words.Add(EffectText("minLevel", f.minLevel));
                if (f.maxLevel.HasValue) words.Add(EffectText("maxLevel", f.maxLevel));
                if (f.eraGender != null) words.Add(Value(f.eraGender));
                if (f.aroused.HasValue) words.Add(EffectText(f.aroused.Value ? "aroused" : "notAroused"));
                return string.Join(" ", words);
            }
        }

        string Movement(MoveReason reason, CardZone to) =>
            reason == MoveReason.Move ? EffectText("to" + to) : EffectText("move" + reason);

        string Outcome(DuelAction step)
        {
            switch (step)
            {
                case ZoneAction z:
                    if (z.arousedRefund) return EffectText("arousedRefund");
                    if (z.takeControl && z.reason == MoveReason.Summon && z.choice?.Includes(CardZone.Banished) == true)
                        return EffectText("summonToYourField");
                    if (z.takeControl) return EffectText("control");
                    if (z.summonAsSynchro) return EffectText("synchro");
                    if (z.reason == MoveReason.Destroy && z.choice?.zone == CardZone.Monster &&
                        z.choice.also?.Count == 1 && z.choice.Includes(CardZone.BackRow) &&
                        z.choice.side == Side.Either && z.choice.filter == null)
                        return EffectText("destroyField");
                    if (z.reason == MoveReason.Summon && z.choice?.zone == CardZone.Graveyard)
                        return EffectText("revive");
                    if (z.to == CardZone.Hand && z.choice?.zone == CardZone.Deck) return EffectText("search");
                    return Movement(z.reason, z.to);
                case DrawAction draw: return draw.ifOpponentTarget ? EffectText("opponentDrawBonus") : EffectText("draw", draw.count);
                case LifeAction life:
                    if (life.amount == 0 && !life.targetOriginalAttack) return EffectText("openContinuous");
                    if (life.useHigherOriginalStat || life.targetOriginalAttack) return EffectText("statDamage");
                    return EffectText(life.opponent ? "theirLife" : "life", life.amount.ToString("+0;-0"));
                case ModifyAction m:
                    if (m.addMaterials != 0) return EffectText("arouseMaterials");
                    return m.change is Change.Attack or Change.Defense or Change.Level
                        ? EffectText("change" + m.change, m.amount.ToString("+0;-0")) : EffectText("change" + m.change);
                case NegateAction negate:
                    if (negate.recoverDestroyedAttack) return EffectText("recoverDestroyedAttack");
                    return EffectText(negate.activation ? "negateActivation" : "negate") +
                        (negate.destroy ? " → " + EffectText("moveDestroy") : "");
                case FusionAction fusion:
                    return EffectText(fusion.synchro ? "synchro" : fusion.recycleGrave ? "graveFusion" : "fusion");
                case TemporaryAction temp:
                    return EffectText(temp.pair ? "temporaryPair" : temp.use == Use.Source ? "temporarySelf" : "temporary");
                case EquipAction: return EffectText("equip");
                case RevealAction: return EffectText("reveal");
                case ColumnAction: return EffectText("column");
                case SilenceGroupAction: return EffectText("silenceGroup");
                case ExchangeAction: return EffectText("exchange");
                case LinkWithTargetAction: return EffectText("link");
                case TributeTokenAction: return EffectText("tributeToken");
                case PositionAction: return EffectText("position");
                case ScheduleAction schedule when schedule.steps?.Count > 0: return Outcome(schedule.steps[0]);
                case ZoneEffectAction zone when zone.kind == ZoneEffectKind.Blast:
                    return EffectText("blast", zone.second == 0 ? zone.column.ToString() : zone.column + " / " + zone.second);
                case ElfnoteAction note when note.kind == ElfnoteKind.Declare:
                    return EffectText("declare", note.level);
                case ZoneEffectAction action: return EffectText("ZoneEffect_" + action.kind);
                case BrandedAction action: return EffectText("Branded_" + action.kind);
                case RuleAction action: return EffectText("Rule_" + action.kind);
                case StrikerAction action: return EffectText("Striker_" + action.kind);
                case DogmaAction action: return EffectText("Dogma_" + action.kind);
                case DracotailAction action: return EffectText("Dracotail_" + action.kind);
                case ElfnoteAction action: return EffectText("Elfnote_" + action.kind);
                case WatchAction action: return EffectText("Watch_" + action.when);
                case TacticsAction action: return EffectText("Tactics_" + action.kind);
                case OverlayAction action: return EffectText("Overlay_" + action.kind);
                case EraBrandedAction action: return EffectText("EraBranded_" + action.kind);
                case DogmarraAction action: return EffectText("Dogmarra_" + action.kind);
                case GenericEraAction action:
                    string suffix = action.effect is GenericEraEffect.EdgeRaceAction or GenericEraEffect.GirlsSlotSummon
                        or GenericEraEffect.PornToonGenerate or GenericEraEffect.DnaSurgeryApply ? "_" + action.param : "";
                    return EffectText("GenericEra_" + action.effect + suffix);
                case EraAction action: return EffectText("Era_" + action.kind);
                case MachineAction action: return EffectText("Machine_" + action.effect);
                default: return EffectText("otherStep", step.GetType().Name);
            }
        }
    }

    // Card identities, filters and deck lists always use the original definitions.
    public static class DuelNames
    {
        // Keep authored section boundaries independent of translated wording and card type.
        static readonly System.Text.RegularExpressions.Regex Header = new(
            @"<style=""(?:Pendulum|Monster|Hyperdimension)"">([^<>\r\n]+)</style>");

        public static string FormatHeaders(string text, bool plain = false)
        {
            if (string.IsNullOrEmpty(text) || !text.Contains("<style=")) return text;
            return Header.Replace(text, match =>
            {
                int end = match.Index + match.Length;
                string before = match.Index > 0 && text[match.Index - 1] != '\n' ? "\n" : "";
                string after = end < text.Length && text[end] != '\r' && text[end] != '\n'
                    && !(text[end] == '<' && match.NextMatch().Index == end) ? "\n" : "";
                return before + (plain ? match.Groups[1].Value : match.Value) + after;
            });
        }

        static readonly DuelEffectText effects = new();
        public static string EffectLabel(CardsDB.CardInfo card, int index) => effects.EffectLabel(card, index);
        public static string EffectTooltip(CardsDB.CardInfo card, int index) => effects.EffectTooltip(card, index);

        public static string Description(CardsDB.CardInfo card)
        {
            if (card == null || card.id == DuelState.MaterialTokenId) return string.Empty;
            if (CustomCards.TryGetInstance(card.id, out var merged) && merged.merge != null)
                return MonsterMerge.Description(merged);
            string key = "duel_card_desc_" + CustomCards.BaseId(card.id).ToString(CultureInfo.InvariantCulture);
            // Only the curated dictionary supplies Simplified Chinese card text.
            // An untranslated card or a token without its own effect stays blank.
            string text;
            if (LocalizeDictionary.Instance != null && LocalizeDictionary.HasKey(key))
                text = LocalizeDictionary.QueryThenParse(key);
            else if (LocalizeDictionary.Instance?.Index?.cachedLang == "zh-cn")
                return string.Empty;
            else
                text = !string.IsNullOrEmpty(card.desc) ? card.desc : LocalCardText.Get(card.id);
            // The campaign font lacks the circled digits used by both source catalogs.
            for (int n = 0; n < 20; n++)
            {
                char marker = (char)('①' + n);
                if (text.IndexOf(marker) >= 0)
                    text = text.Replace(marker.ToString(), "(" + (n + 1).ToString(CultureInfo.InvariantCulture) + ")");
            }
            return FormatHeaders(text);
        }

        public static string Card(CardsDB.CardInfo card) =>
            card == null ? string.Empty : card.id == DeckCatalog.PlayerCardId ? card.name : Card(card.id, card.name);

        public static string Card(int id, string fallback)
        {
            if (CustomCards.TryGetInstance(id, out var merged) && merged.merge != null)
            {
                string first = Card(merged.baseCardId, null);
                string second = Card(merged.merge.secondaryId, null);
                if (!string.IsNullOrEmpty(first) && !string.IsNullOrEmpty(second)) return first + " / " + second;
                return fallback;
            }
            id = CustomCards.BaseId(id);
            if (id == DuelState.MaterialTokenId && LocalizeDictionary.Instance != null &&
                LocalizeDictionary.HasKey("duel_MaterialToken")) return LocalizeDictionary.QueryThenParse("duel_MaterialToken");
            if (id <= 0 || LocalizeDictionary.Instance == null) return fallback;
            string key = "duel_card_" + id.ToString(CultureInfo.InvariantCulture);
            return LocalizeDictionary.HasKey(key) ? LocalizeDictionary.QueryThenParse(key) : fallback;
        }

        public static string AlternateName(CardsDB.CardInfo card) =>
            card == null ? string.Empty : AlternateName(card.id);

        public static string AlternateName(int id)
        {
            id = CustomCards.BaseId(id);
            if (id <= 0 || LocalizeDictionary.Instance == null) return string.Empty;
            string key = "duel_card_alt_" + id.ToString(CultureInfo.InvariantCulture);
            return LocalizeDictionary.HasKey(key) ? LocalizeDictionary.QueryThenParse(key) : string.Empty;
        }
    }
}
