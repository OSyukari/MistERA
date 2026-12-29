using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public static class PortraitGlobalChecks
{
    const string Id = "PortraitGlobalFixture";
    const string Dress = "portraitChecks/dress";
    const string Basic = "portraitChecks/basic";
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    // Use the actual rules parser but keep its inputs independent of installed asset packs.
    static string BuildTemplate()
    {
        var config = JObject.Parse(@"{
          'files_category':[{'id':'pair'}],
          'portrait_global':{
            'categories':[{'id':'pair','targetKeys':['partner']}],
            'roleBlocks':[
              {'role':'doer','selfKeys':['sex','doer']},
              {'role':'receiver','selfKeys':['sex','receiver']}
            ],
            'variants':{
              'doer':{
                'standing':{'tagsMatch':['standing'],'tagsExclude':['seated'],'assetPrefix_perform':['standing']},
                'seated':{'tagsMatch':['seated'],'assetPrefix_perform':['seated']},
                'general':{'assetPrefix_perform':['general']}
              },
              'receiver':{'standing':{'tagsMatch':['standing'],'assetPrefix':['standing']}}
            }
          }
        }");
        var rules = (JObject)config["portrait_global"];
        rules.Property("variants").Replace(new JProperty(GlobalPortraitTemplate.SexVariantKey, rules["variants"]));
        var build = typeof(GlobalPortraitTemplate).GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic);
        var handlers = build.Invoke(null, new object[] { config, null });
        return JsonConvert.SerializeObject(handlers, UtilityEX.SerializerSettings);
    }

    sealed class Probe : PortraitManager
    {
        public Probe(Character_Trainable actor) : base(actor) { InitFromTemplate(Id); }

        public void Expect(string expected, List<string> self, params string[] target)
        {
            // Each matching pool has exactly one key. No metadata or image files are needed.
            GetValidPortraitInner(self, new List<string>(target), out var handler, out var path,
                out var icon, anyBox: true);
            Assert.AreEqual(expected, path, $"self [{string.Join(",", self)}] target [{string.Join(",", target)}]");
            Assert.AreEqual(expected != "original.png", handler.isGenerated, expected);
            Assert.AreEqual("icon.png", icon, expected);
        }
    }

    static void Set(object target, string field, object value) =>
        target.GetType().GetField(field, Hidden).SetValue(target, value);

    static Dictionary<string, int> SetupTorso(Character_Trainable actor, scr_System_CampaignManager campaign)
    {
        Set(actor, "referenceID", 100);
        actor.Body = new Character_Body();
        var torso = new BodyPart_Instance();
        Set(torso, "basePointer", new BodyPart_Base { AvailableSlots = new List<BodyPartEquipSlot> { BodyPartEquipSlot.Torso } });
        Set(actor.Body, "body", new List<BodyPart_Instance> { torso });
        var slots = new Dictionary<string, int>();
        Set(torso, "contentsIndex", slots);
        var dress = new Item_Instance();
        dress.RegisterItem(101);
        Set(dress, "_tagsCache", new List<string> { "dress" });
        Set(campaign, "Index_ItemReferenceID", new Dictionary<int, Item_Instance> { [101] = dress });
        return slots;
    }

    public static void Run()
    {
        var oldSerializer = scr_System_Serializer.current;
        var oldControl = scr_System_CentralControl.current;
        var oldCampaign = scr_System_CampaignManager.current;
        var merged = (System.Collections.IDictionary)typeof(GlobalPortraitTemplate)
            .GetField("mergedByPair", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        const string pair = Dress + "|" + Basic;
        Assert.IsFalse(merged.Contains(pair), "Fixture folder pair already cached");
        var root = new GameObject("Global portrait checks");
        root.SetActive(false);
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var serializer = scr_System_Serializer.current = root.AddComponent<scr_System_Serializer>();
            scr_System_CentralControl.current = root.AddComponent<scr_System_CentralControl>();
            var campaign = scr_System_CampaignManager.current = root.AddComponent<scr_System_CampaignManager>();
            serializer.MasterList = new MasterList();
            serializer.GlobalPortraitTemplateJson = BuildTemplate();
            const string standing = "basic/pair_perform/standing_1.png";
            const string seated = "basic/pair_perform/seated_1.png";
            const string receiving = "basic/pair/standing_1.png";
            const string dressed = "dress/pair_perform/standing_1.png";
            const string general = "dress/pair_perform/general_1.png";
            foreach (var key in new[] { standing, seated, receiving, dressed, general })
                serializer.ShortFileAddress[key] = "/assets/portraitChecks/" + key;
            var template = new PortraitManager
            {
                useGlobalHandler = new List<PortraitManager.GlobalHandlerEntry>
                {
                    new()
                    {
                        path = Dress, fallback = Basic, targetKeys = { "specificPartner" },
                        equip = new List<ImageSpriteEquipSelector>
                        {
                            new() { itemTags = new List<string> { "dress" }, layers = new List<BodyEquipLayer> { BodyEquipLayer.Inner } }
                        }
                    },
                    new() { path = Basic }
                }
            };
            template.portraitPriorityList.Add(new PortraitManager.CharaPortrait_Image("original.png", "icon.png"));
            serializer.MasterList.Character_Bases.SetChara(new Character_SerializableTrainable { baseID = Id, Portrait = template });
            var slots = SetupTorso(actor, campaign);
            var probe = new Probe(actor);
            var self = new List<string> { "sex", "doer", "standing" };
            var target = new[] { "partner", "specificPartner" };
            probe.Expect(standing, self, target);
            probe.Expect(receiving, new() { "sex", "receiver", "standing" }, target);
            probe.Expect("original.png", new() { "doer", "standing" }, target);
            probe.Expect("original.png", new() { "sex", "standing" }, target);
            probe.Expect("original.png", new() { "sex", "doer", "standing", "partner" }, "specificPartner");
            slots["Outer||Torso"] = 101;
            probe.Expect(standing, self, target);
            slots.Clear();
            slots["Inner||Torso"] = 101;
            probe.Expect(dressed, self, target);
            probe.Expect(standing, self, "partner");
            probe.Expect(general, new() { "sex", "doer" }, target);
            // A specific fallback pose outranks a generic image in the primary folder.
            probe.Expect(seated, new() { "sex", "doer", "standing", "seated" }, target);
            var snapshot = new List<string>(self);
            typeof(PortraitManager).GetMethod("AddGlobalEquipmentTags", Hidden, null,
                new[] { typeof(List<string>) }, null).Invoke(probe, new object[] { snapshot });
            slots.Clear();
            probe.Expect(dressed, snapshot, target);
            probe.Expect(standing, self, target);
            CollectionAssert.AreEqual(new[] { "sex", "doer", "standing" }, self);

            // Reuse the generated folder but select it by outfit identity, as Hikari does.
            var entry = template.useGlobalHandler[0];
            entry.equip = null;
            entry.outfitTags = new List<string> { "clothing_yukata" };
            Set(actor, "Portrait", probe);
            Set(actor.Body, "owner", actor);
            var torso = actor.Body.Body[0];
            Set(torso, "owner", actor);
            var garment = campaign.FindItemInstanceByID(101);
            Set(garment, "_tagsCache", new List<string> { "clothing_yukata" });
            Set(garment, "_equippable", new ItemComponent_Equippable
            {
                CompTemplate = new ItemComponentTemplate
                {
                    comp_Equippable = new ItemComponentTemplate_Equippable
                    {
                        equipLayer = BodyEquipLayer.Inner,
                        equipSlot = new List<BodyPartEquipSlot> { BodyPartEquipSlot.Torso, BodyPartEquipSlot.Lower }
                    }
                }
            });
            void RefreshSlots() => typeof(BodyPart_Instance).GetMethod("ClearEquipCache", Hidden).Invoke(torso, null);
            RefreshSlots();
            probe.Expect(standing, self, target);
            slots["Inner||Torso"] = slots["Inner||Lower"] = 101;
            RefreshSlots();
            probe.Expect(dressed, self, target);
            slots.Clear();
            RefreshSlots();
            probe.Expect(standing, self, target);
        }
        finally
        {
            merged.Remove(pair);
            scr_System_Serializer.current = oldSerializer;
            scr_System_CentralControl.current = oldControl;
            scr_System_CampaignManager.current = oldCampaign;
            Object.DestroyImmediate(actor);
            Object.DestroyImmediate(root);
        }
    }
}
