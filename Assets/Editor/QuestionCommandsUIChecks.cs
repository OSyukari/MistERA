using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Choice = Event.EventEntry.Options;
using CommandQuestion = Event.EventEntry.EventEntry_QuestionCommands;

public sealed class QuestionCommandsUIChecks
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static scr_menu_question Source => AssetDatabase.LoadAssetAtPath<GameObject>(
        "Assets/Scenes/GameLoop/Logs/Question.prefab").GetComponent<scr_menu_question>();

    [TestCase("Management/Canvas_Management.prefab")]
    [TestCase("MapView/canvas_FloorView.prefab")]
    public void MapsKeepPanAndWheelZoom(string file)
    {
        var canvas = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/" + file);
        var zoom = canvas.GetComponentsInChildren<scr_ScrollRect>(true).Single();
        Assert.True(zoom.enabled);
        Assert.True(zoom.horizontal && zoom.vertical);
        Assert.NotNull(zoom.content);
        Assert.NotNull(zoom.viewport);
        Assert.NotNull(zoom.horizontalScrollbar);
        Assert.NotNull(zoom.verticalScrollbar);
        var ordinary = zoom.GetComponent<ScrollRect>();
        Assert.False(ordinary.enabled, "The wheel must only zoom this map");
        Assert.AreSame(zoom.content, ordinary.content);
        Assert.AreSame(zoom.viewport, ordinary.viewport);
    }

    [Test]
    public void PortraitRetainsZoomAndChangeListener()
    {
        var canvas = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Scenes/GameLoop/CharaDetail/Canvas_CharaDetail.prefab");
        var portrait = canvas.GetComponent<scr_Menu_CharaDetail>().pictureRect;
        Assert.NotNull(portrait);
        Assert.NotNull(portrait.content);
        Assert.NotNull(portrait.viewport);
        var tracker = canvas.GetComponentsInChildren<ptDownTracker>(true).Single(t => t.parentScroll == portrait);
        Assert.AreSame(tracker, portrait.onValueChanged.GetPersistentTarget(0));
        Assert.AreEqual(nameof(ptDownTracker.NotifyScrollViewUpdate), portrait.onValueChanged.GetPersistentMethodName(0));
        Assert.AreNotEqual(typeof(ScrollRect).Assembly, typeof(scr_ScrollRect).Assembly);
    }

    [Test]
    public void CommandBoxHasIndependentColumnsAndSerializedControls()
    {
        var menu = Source.CommandsPrefab;
        Assert.NotNull(menu);
        Assert.AreSame(menu.Header, menu.Exit.transform.parent);
        Assert.AreSame(menu.Header, menu.Text.transform.parent);
        Assert.AreSame(menu.Navigation, menu.Direction.transform.parent);
        Assert.AreSame(menu.Navigation, menu.Back.transform.parent);
        Assert.IsInstanceOf<ScrollRect>(menu.CommandScroll);
        Assert.AreSame(menu.CommandScroll.content, menu.LeftColumn.parent);
        Assert.AreSame(menu.CommandScroll.content, menu.RightColumn.parent);
        Assert.AreNotSame(menu.LeftColumn, menu.RightColumn);
        Assert.AreSame(menu.CommandScroll.transform, menu.CommandScroll.viewport);
        Assert.NotNull(menu.CommandScroll.viewport.GetComponent<RectMask2D>());
        Assert.IsTrue(menu.CommandScroll.vertical);
        Assert.NotNull(menu.Preparation);
        Assert.NotNull(menu.ExtraOptions);
        Assert.NotNull(menu.Grid);
        Assert.NotNull(menu.SelfGroup);
        Assert.NotNull(menu.SelfImage);
        Assert.AreEqual(3, menu.GetComponentsInChildren<scr_SelectableText>(true).Length);
        Assert.NotNull(menu.prefab_text_linkbutton.GetComponent<scr_SelectableText>());
        foreach (var label in menu.GetComponentsInChildren<TMP_Text>(true)
            .Concat(menu.prefab_text_linkbutton.GetComponentsInChildren<TMP_Text>(true)))
            StringAssert.IsMatch("^[A-Za-z ]+$", label.text);
    }

    [Test]
    public void DirectionsAndFoldersDoNotAnswerOrInjectDefaultOptions()
    {
        var previousControl = scr_System_CentralControl.current;
        var previousClock = scr_System_Time.current;
        var previousHandler = scr_UpdateHandler.current;
        var previousCampaign = scr_System_CampaignManager.current;
        var oldLanguage = LocalizeDictionary.Instance;
        var language = typeof(LocalizeDictionary).GetProperty("Instance");
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var previousCache = cache.GetValue(null);
        var host = new GameObject("QuestionCommands UI checks");
        host.SetActive(false);
        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
            scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            var localize = host.AddComponent<LocalizeDictionary>();
            localize.Index.cachedLang = "en-us";
            language.SetValue(null, localize);
            cache.SetValue(null, new Dictionary<string, string> { ["qc_open_folder"] = "$folder$ +" });
            foreach (bool savedActive in new[] { true, false })
            {
                var block = new CommandQuestion
                {
                    label = "select", commandGroups = new List<QuestionCommandGroup> { new QuestionCommandGroup() },
                    resolvedOptions = new List<Choice>
                    {
                        new Choice { isCommand = true, commandName = "First" },
                        new Choice { isCommand = true, commandName = "Variant", commandFolder = "Group" },
                        new Choice { isCommand = true, commandName = "Reverse", commandReverse = true },
                        new Choice { isCommand = true, commandName = "Prepare", commandPreparation = true }
                    }
                };
                var owner = new EventInstance(null, "", "", immediateInit: false);
                typeof(EventInstance).GetField("currentEntry", Private).SetValue(owner, block);
                var message = new Message_Question((PortraitManager)null, block, owner, block, System.DateTime.Today);
                scr_QuestionCommands Open(string field)
                {
                    var menu = (scr_QuestionCommands)message.CreateBox(Source);
                    menu.transform.SetParent(host.transform, false);
                    foreach (var child in menu.GetComponentsInChildren<RectTransform>(true))
                        if (child != menu.transform) child.gameObject.SetActive(savedActive);
                    typeof(Message_Question).GetField(field, Private).SetValue(message, menu);
                    menu.InnerQuestion = message;
                    menu.evInstance = owner;
                    typeof(scr_menu_question).GetMethod("Awake", Private).Invoke(menu, null);
                    menu.Initialize();
                    typeof(scr_QuestionCommands).GetMethod("BuildOptions", Private).Invoke(menu, new object[] { owner, block });
                    return menu;
                }

                var left = Open("boxA");
                var right = Open("boxB");
                Assert.IsFalse(left.Exit.gameObject.activeSelf);
                Assert.IsFalse(left.ExtraOptions.gameObject.activeSelf);
                Assert.IsTrue(left.Preparation.gameObject.activeSelf);
                Assert.IsTrue(left.Direction.Validator.IsButtonValid());
                Assert.IsFalse(left.Back.gameObject.activeSelf);
                var folder = left.RightColumn.GetChild(0).GetComponent<scr_SelectableText>();
                left.Notify(folder.optionID);
                Assert.IsTrue(right.Back.gameObject.activeSelf);
                Assert.IsFalse(right.Preparation.gameObject.activeSelf);
                Assert.IsTrue(right.options.Any(o => o.button.gameObject.activeSelf && o.button.Text.text.Contains("Variant")));
                right.Notify(right.Back.optionID);
                Assert.IsFalse(left.Back.gameObject.activeSelf);
                right.Notify(right.Direction.optionID);
                Assert.IsFalse(left.Preparation.gameObject.activeSelf);
                Assert.IsTrue(left.options.Any(o => o.button.gameObject.activeSelf && o.button.Text.text.Contains("Reverse")));
                Assert.IsFalse(message.answered);
                int answers = 0;
                var reverse = block.resolvedOptions.Single(o => o.commandReverse);
                reverse.selectedCOM = new COM { ID = "reverse" };
                reverse.commandDoer = "self";
                reverse.commandReceiver = "none";
                reverse.commandStoreKey = "chosen";
                reverse.apPreviews.Add(new EventAPPreview());
                // Isolate the log click from the next event's simulation and UI dispatch.
                owner.silent = true;
                var next = new Event.EventEntry.EventEntry_Line { label = "done" };
                var definition = new Event { events = { block, next } };
                definition.OnAfterDeserialize();
                typeof(EventInstance).GetField("currentEvent", Private).SetValue(owner, definition);
                reverse.onSelect = ev => { answers++; ev.LoadNext(label: "done"); };
                int ReverseID(scr_QuestionCommands box) =>
                    box.options.Single(o => o.button.gameObject.activeSelf && o.button.Text.text.Contains("Reverse")).button.optionID;
                left.Notify(ReverseID(left));
                right.Notify(ReverseID(right));
                Assert.AreEqual(1, answers);
                Assert.IsTrue(message.answered);
                Assert.AreEqual("reverse", owner.AppendStrings["chosen_com"].Single());
                var captured = typeof(scr_menu_question).GetField("pendingAnsweredCollector", Private);
                var history = (QuestionBoxCollector)captured.GetValue(right);
                Assert.AreSame(history, captured.GetValue(left));
                StringAssert.Contains("Reverse", history.options.Single().message);
                Assert.IsTrue(history.options.Single().selected);
                left.Notify(left.Direction.optionID);
                Assert.IsFalse(right.Preparation.gameObject.activeSelf);
                Assert.IsFalse(right.Direction.Validator.IsButtonValid());

                block.resolvedOptions.RemoveAll(o => o.commandReverse);
                block.resolvedOptions.Add(new Choice { option = "Leave", isDefaultCancel = true });
                message = new Message_Question((PortraitManager)null, block, owner, block, System.DateTime.Today);
                var reopened = Open("boxA");
                Assert.IsFalse(reopened.Direction.Validator.IsButtonValid());
                Assert.IsTrue(reopened.Exit.gameObject.activeSelf);
                Assert.IsTrue(reopened.Exit.Validator.IsButtonValid());
                Assert.AreEqual(1, reopened.ExtraOptions.childCount);
                Assert.IsTrue(reopened.ExtraOptions.gameObject.activeSelf);
            }
        }
        finally
        {
            cache.SetValue(null, previousCache);
            language.SetValue(null, oldLanguage);
            scr_System_CentralControl.current = previousControl;
            scr_System_Time.current = previousClock;
            scr_UpdateHandler.current = previousHandler;
            scr_System_CampaignManager.current = previousCampaign;
            Object.DestroyImmediate(host);
        }
    }
}
