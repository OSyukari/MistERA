using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

public static class PhoneHomeChecks
{
    [Test]
    public static void SceneTilesSurviveNavigation()
    {
        var control = scr_System_CentralControl.current;
        var language = typeof(LocalizeDictionary).GetProperty("Instance");
        var previous = LocalizeDictionary.Instance;
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic);
        var oldCache = cache.GetValue(null);
        var host = new GameObject("Phone test");
        host.SetActive(false);
        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            var dictionary = host.AddComponent<LocalizeDictionary>();
            dictionary.Index.cachedLang = "en-us";
            language.SetValue(null, dictionary);
            cache.SetValue(null, new Dictionary<string, string> {
                ["phone_app_contacts"] = "People", ["phone_app_calendar"] = "Events"
            });
            foreach (bool active in new[] { false, true })
            {
                var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/GameLoop/Menu_Game.unity");
                try
                {
                    CheckPhone(scene.GetRootGameObjects().SelectMany(root =>
                        root.GetComponentsInChildren<scr_panel_Cellphone>(true)).Single(), active);
                }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
        }
        finally
        {
            scr_System_CentralControl.current = control;
            language.SetValue(null, previous);
            cache.SetValue(null, oldCache);
            Object.DestroyImmediate(host);
        }
    }

    static void CheckPhone(scr_panel_Cellphone phone, bool active)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var tiles = new[] { phone.appContacts, phone.appCalendar, phone.appOnlineDuels,
            phone.appDeckEditor, phone.appPracticeDuels };
        var labels = new[] { "Contacts", "Calendar", "Online Duels", "Deck Editor", "Practice Duels" };
        phone.screen_Home.SetActive(active);
        phone.screen_Contacts.SetActive(active);
        foreach (var group in new[] { phone.content_HomeApps, phone.standardApps, phone.duelApps })
            group.gameObject.SetActive(active);
        for (int i = 0; i < tiles.Length; ++i)
        {
            var tile = tiles[i];
            Assert.AreSame(i < 2 ? phone.standardApps : phone.duelApps, tile.transform.parent);
            Assert.AreEqual("Assets/Scenes/GameLoop/Cellphone/prefab_phone_appicon.prefab",
                PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(tile));
            Assert.IsNotNull(tile.icon.sprite);
            Assert.AreEqual(labels[i], tile.appname.GetComponent<TMPro.TMP_Text>().text);
            tile.gameObject.SetActive(active);
            tile.icon.gameObject.SetActive(active);
            tile.appname.gameObject.SetActive(active);
        }

        typeof(scr_panel_Cellphone).GetMethod("Awake", flags).Invoke(phone, null);
        phone.RefreshPhone();
        Assert.IsTrue(phone.screen_Home.activeSelf && !phone.screen_Contacts.activeSelf);
        Assert.AreEqual(MistEra.Duels.DuelCatalog.Available, phone.duelApps.gameObject.activeSelf);
        var refresh = typeof(scr_panel_Cellphone).GetMethod("RefreshHomeApps", flags);
        foreach (bool show in new[] { true, false, true })
        {
            refresh.Invoke(phone, new object[] { show });
            Assert.AreEqual(show, phone.duelApps.gameObject.activeSelf);
            Assert.IsTrue(phone.content_HomeApps.gameObject.activeSelf && phone.standardApps.gameObject.activeSelf);
            foreach (var tile in tiles)
                Assert.IsTrue(tile.gameObject.activeSelf && tile.icon.gameObject.activeSelf && tile.appname.gameObject.activeSelf);
        }

        var click = new PointerEventData(null) { pointerId = -1, button = PointerEventData.InputButton.Left };
        var back = new PointerEventData(null) { pointerId = -2, button = PointerEventData.InputButton.Right };
        foreach (var tile in new[] { phone.appContacts, phone.appCalendar })
        {
            tile.selfRect.GetComponent<IPointerClickHandler>().OnPointerClick(click);
            Assert.IsTrue(!phone.screen_Home.activeSelf && phone.screen_Contacts.activeSelf);
            Assert.AreEqual(tile == phone.appContacts ? "People" : "Events", phone.headerTitleText.text);
            phone.OnPointerClick(back);
            Assert.IsTrue(phone.screen_Home.activeSelf && !phone.screen_Contacts.activeSelf);
            Assert.IsFalse(phone.HasPreviousScreen);
            phone.gameObject.SetActive(false);
            phone.gameObject.SetActive(true);
            phone.RefreshPhone();
            CollectionAssert.AreEquivalent(tiles, phone.content_HomeApps.GetComponentsInChildren<scr_phone_appicon>(true));
        }
    }
}
