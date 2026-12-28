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
    public void CommandBoxUsesAuthoredGridAndSerializedControls()
    {
        var menu = Source.CommandsPrefab;
        Assert.NotNull(menu);
        Assert.AreSame(menu.Header, menu.Exit.transform.parent);
        Assert.AreSame(menu.Header, menu.Text.transform.parent);
        Assert.AreSame(menu.Navigation, menu.Direction.transform.parent);
        Assert.NotNull(menu.CommandGrid);
        Assert.AreNotSame(menu.Grid, menu.CommandGrid);
        Assert.IsNull(menu.CommandGrid.GetComponent<ScrollRect>());
        Assert.IsNull(menu.CommandGrid.GetComponent<RectMask2D>());
        Assert.AreEqual(new Vector2(250, 26), menu.CommandGrid.cellSize);
        Assert.AreEqual(GridLayoutGroup.Constraint.Flexible, menu.CommandGrid.constraint);
        Assert.NotNull(menu.Preparation);
        Assert.NotNull(menu.ExtraOptions);
        Assert.NotNull(menu.Grid);
        Assert.NotNull(menu.SelfGroup);
        Assert.NotNull(menu.SelfImage);
        Assert.AreEqual(2, menu.GetComponentsInChildren<scr_SelectableText>(true).Length);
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
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/GameLoop/Menu_Game.unity");
        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
            scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            var manager = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<scr_panel_COMmanager>(true)).Single();
            scr_System_CampaignManager.current.COMmanager = manager;
            var popup = manager.childCOMPanel;
            popup.Active = false;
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
                        new Choice { isCommand = true, commandName = "Variant B", commandFolder = "Group" },
                        new Choice { isCommand = true, commandName = "Reverse", commandReverse = true },
                        new Choice { isCommand = true, commandName = "Prepare", commandPreparation = true }
                    }
                };
                // The initial display snapshot and the definition diverge before the first swap.
                // Reusing the original rows would leave the obsolete label and tooltip visible.
                block.options.AddRange(block.resolvedOptions);
                block.options[3] = new Choice { isCommand = true, commandName = "Reverse refreshed", commandReverse = true, tooltip = "Updated hint" };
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
                Assert.AreEqual(2, left.CommandGrid.transform.childCount);
                var folder = left.CommandGrid.transform.GetChild(1).GetComponent<scr_SelectableText>();
                popup.gameObject.SetActive(savedActive);
                popup.verticalAlignment.gameObject.SetActive(savedActive);
                popup.comList.gameObject.SetActive(savedActive);
                popup.title.gameObject.SetActive(savedActive);
                // The preview scene has no Game view to size its stretched overlay.
                var panel = popup.verticalAlignment;
                var overlay = (RectTransform)panel.parent;
                overlay.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, panel.rect.width * 2);
                var bounds = overlay.rect;
                folder.transform.position = overlay.TransformPoint(new Vector3(
                    savedActive ? bounds.xMin - panel.rect.width : bounds.xMax + panel.rect.width, 0));
                left.Notify(folder.optionID);
                Assert.True(popup.Active);
                Assert.True(popup.gameObject.activeSelf && popup.verticalAlignment.gameObject.activeSelf);
                Assert.True(popup.comList.gameObject.activeSelf && popup.title.gameObject.activeSelf);
                Assert.Greater(bounds.width, panel.rect.width);
                Assert.GreaterOrEqual(panel.localPosition.x + panel.rect.xMin, bounds.xMin - 0.01f);
                Assert.LessOrEqual(panel.localPosition.x + panel.rect.xMax, bounds.xMax + 0.01f);
                Assert.AreEqual(2, left.CommandGrid.transform.childCount);
                Assert.IsTrue(right.Preparation.gameObject.activeSelf);
                Assert.AreEqual(3, popup.comList.childCount);
                var item = popup.comList.GetChild(1).GetComponent<scr_SelectableText>();
                StringAssert.Contains("Variant", item.Text.text);
                Assert.IsInstanceOf<scr_menu_question.Button_OptionBtn>(item.Validator);
                Assert.IsEmpty(popup.trackedIDs);
                item.OnPointerClick(new UnityEngine.EventSystems.PointerEventData(null)
                {
                    button = UnityEngine.EventSystems.PointerEventData.InputButton.Right,
                    pointerId = -2
                });
                Assert.False(popup.Active);
                Assert.AreEqual(1, popup.comList.childCount);
                Assert.False(message.answered);
                left.Notify(folder.optionID);
                var sandboxAP = new ActionPackage_Sex();
                typeof(scr_panel_COMmanager).GetMethod("ResetChildCOMPanel", Private).Invoke(manager, new object[] { sandboxAP });
                Assert.AreSame(sandboxAP, popup.ap);
                Assert.AreEqual(1, popup.comList.childCount);
                Assert.False(message.answered);
                left.Notify(folder.optionID);
                Assert.True(popup.Active);
                Assert.IsNull(popup.ap);
                right.Notify(right.Direction.optionID);
                Assert.False(popup.Active);
                Assert.AreEqual(1, popup.comList.childCount);
                foreach (var box in new[] { left, right })
                {
                    Assert.AreEqual(1, box.CommandGrid.transform.childCount);
                    var button = box.CommandGrid.transform.GetChild(0).GetComponent<scr_SelectableText>();
                    StringAssert.Contains("Reverse refreshed", button.Text.text);
                    StringAssert.Contains("Updated hint", button.Validator.Tooltip);
                }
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
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
            Object.DestroyImmediate(host);
        }
    }
}
