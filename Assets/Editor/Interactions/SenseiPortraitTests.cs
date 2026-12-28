using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class SenseiPortraitTests
{
    static void CheckCampaignPortraits()
    {
        var root = Path.Combine(Application.dataPath, "..", "Data/FactionDefs");
        var japan = JObject.Parse(File.ReadAllText(Path.Combine(root, "JP_World/ErAV/campaign.json")));
        var sandbox = japan["CampaignSettings"]["list"].Single(c => (string)c["ID"] == "campaign_erav");
        foreach (var id in new[] { "campaign_jp_sandbox_free", "campaign_jp_sandbox_erav" })
        {
            var start = sandbox["extraOptions"].Single(o => (string)o["ID"] == id);
            Assert.IsFalse(start["initializers"].Any(i => (string)i["initClass"] == "campaign_init_playerPortrait_fromBaseID"
                || (string)i["initClass"] == "campaign_init_playerPortrait"), id);
        }

        var archive = JObject.Parse(File.ReadAllText(Path.Combine(root, "BA_Utnapishtim/Faction.json")));
        var crew = archive["CampaignSettings"]["list"].Single(c => (string)c["ID"] == "campaign_starfarers");
        foreach (var id in new[] { "campaign1_start_default", "campaign1_start_debug" })
        {
            var start = crew["extraOptions"].Single(o => (string)o["ID"] == id);
            var portrait = start["initializers"].Single(i => (string)i["initClass"] == "campaign_init_playerPortrait_fromBaseID");
            Assert.AreEqual("Campaign1_Sensei_Template", (string)portrait["initArguments"][0], id);
        }
    }

    [Test]
    public void PresetUsesAppearanceAndPortraitFallback()
    {
        CheckCampaignPortraits();
        var oldControl = scr_System_CentralControl.current;
        var oldSerializer = scr_System_Serializer.current;
        var host = new GameObject("Sensei portrait test");
        host.SetActive(false);
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var control = scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            control._SafeMode = false;
            var serializer = scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            serializer.MasterList = new MasterList();
            var races = serializer.MasterList.humanoid_Races = JsonConvert.DeserializeObject<Humanoid_Race_Index>(
                @"{'list':[{'ID':'humanRace_human','RaceType':['humanRace'],'bodyPartRoot':'core'}]}");
            races.RegisterAllID(new List<string>());

            var path = Path.Combine(Application.dataPath, "..", "Data/FactionDefs/BA_Utnapishtim/Sensei/Sensei.json");
            var portrait = JObject.Parse(File.ReadAllText(path))["Portrait"].ToObject<PortraitManager>(
                JsonSerializer.Create(UtilityEX.SerializerSettings));
            var handlers = portrait.portraitPriorityList;
            var parts = serializer.MasterList.BodyPartBases = JsonConvert.DeserializeObject<Index_BodyPartBase>(
                @"{'BodyPart_Base':[{'id':'core','tags':[]}]}");
            parts.RegisterAllID(new List<string>());
            actor.Body = JsonConvert.DeserializeObject<Character_Body>(@"{'body':[{'baseID':'core'}]}");
            bool Matches(CharaReq req)
            {
                List<string> tooltip = null;
                return CharaReqUtility.Validate(req, ref tooltip, actor, out _);
            }

            var male = new CharaReq { requireAction = false, requireConscious = false, requireMale = true };
            var female = new CharaReq { requireAction = false, requireConscious = false, requireFemale = true };
            var settings = control.ContentSetting;
            settings.male_appearance.enumValue = settings.female_appearance.enumValue = (int)Gender_App_Condition.dont_care;
            foreach (bool classifyMale in new[] { true, false })
            {
                // The core has neither tag. Force one gender regardless of appearance.
                settings.male_penis.enumValue = (int)(classifyMale ? Gender_Condition.dont_care : Gender_Condition.require);
                settings.female_vagina.enumValue = (int)(classifyMale ? Gender_Condition.require : Gender_Condition.dont_care);
                foreach (Humanoid_GenderAppearance appearance in System.Enum.GetValues(typeof(Humanoid_GenderAppearance)))
                {
                    actor.Appearance = appearance;
                    Assert.AreEqual(classifyMale, Matches(male));
                    Assert.AreEqual(!classifyMale, Matches(female));
                    var image = handlers.Find(h => h.charaReq == null || Matches(h.charaReq)) as PortraitManager.CharaPortrait_Image;
                    Assert.NotNull(image);
                    if (appearance == Humanoid_GenderAppearance.Male)
                        Assert.AreEqual("Sensei_Anime", image.random_portrait_folder);
                    else if (appearance == Humanoid_GenderAppearance.Female)
                        Assert.AreEqual("Sensei_Xipa", image.random_portrait_folder);
                    else
                    {
                        Assert.AreEqual("SchoolIcon/School_Icon_ETC.png", image.portrait_path);
                        Assert.AreEqual(image.portrait_path, image.icon_path);
                        Assert.AreEqual(PortraitManager.ImageOrientation.portrait, image.image_orientation);
                    }
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(actor);
            Object.DestroyImmediate(host);
            scr_System_Serializer.current = oldSerializer;
            scr_System_CentralControl.current = oldControl;
        }
    }
}
