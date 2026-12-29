using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Layered = PortraitManager.CharaPortrait_ImageSprite;

public sealed class PortraitHandlerTests
{
    [Test] public void GlobalVariants() => PortraitGlobalChecks.Run();
    [Test] public void LayeredComposites() => PortraitLayerChecks.Run();

    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static FieldInfo Field(object obj, string name) => obj.GetType().GetField(name, Private);

    sealed class Line : I_hasPortrait
    {
        public List<string> SelfPortraitTag { get; } = new();
        public List<string> TargetPortraitTag { get; } = new();
    }

    GameObject root;
    scr_System_CentralControl oldControl;
    scr_System_CampaignManager oldCampaign;
    scr_System_Serializer oldSerializer;
    scr_CharPortraitBox box;

    void CreateRoom()
    {
        oldControl = scr_System_CentralControl.current;
        oldCampaign = scr_System_CampaignManager.current;
        oldSerializer = scr_System_Serializer.current;
        root = new GameObject("Portrait test room");
        root.SetActive(false);
        scr_System_CentralControl.current = root.AddComponent<scr_System_CentralControl>();
        scr_System_Serializer.current = root.AddComponent<scr_System_Serializer>();
        var campaign = scr_System_CampaignManager.current = root.AddComponent<scr_System_CampaignManager>();
        Field(campaign, "viewMode").SetValue(campaign, ViewMode.View_Room);
        var panel = new GameObject("Target", typeof(RectTransform));
        panel.transform.SetParent(root.transform);
        box = panel.AddComponent<scr_CharPortraitBox>();
        box.isCurrentTargetBox = true;
        var widgets = new GameObject("Widgets", typeof(RectTransform));
        widgets.transform.SetParent(panel.transform);
        box.box_lust = box.box_Xray = box.box_ovum = (RectTransform)widgets.transform;
        Field(box, "campaignManager").SetValue(box, campaign);
        campaign.CurrentTarget_Box = box;
    }

    [TearDown]
    public void Cleanup()
    {
        if (root == null) return;
        Object.DestroyImmediate(box.gameObject);
        Object.DestroyImmediate(root);
        scr_System_Serializer.current = oldSerializer;
        scr_System_CampaignManager.current = oldCampaign;
        scr_System_CentralControl.current = oldControl;
    }

    // Exercise the manager and box lifecycle without starting file I/O. LayeredComposites
    // separately drives the real renderer with in-memory textures.
    sealed class RecordingLayer : Layered
    {
        public override System.Collections.IEnumerator DrawPortrait(scr_CharPortraitBox target, string pathOverride, bool lowPriority = false)
        {
            target.currentPortrait = pathOverride;
            yield break;
        }
    }

    static Layered AddLayer(PortraitManager manager, string image)
    {
        var layer = new RecordingLayer();
        layer.layers.Add(new Layered.SpriteLayer
        {
            variants = { new Layered.SpriteLayerVariant { image = image } }
        });
        manager.portraitPriorityList.Add(layer);
        return layer;
    }

    [Test]
    public void MessageSwitchAndReopen()
    {
        CreateRoom();
        var first = new PortraitManager();
        var pose = AddLayer(first, "pose.png");
        pose.RequireSelfContextKeys.Add("pose");
        pose.RequireTargetContextKeys.Add("partner");
        var plain = AddLayer(first, "plain.png");
        var second = new PortraitManager();
        var other = AddLayer(second, "other.png");
        var line = new Line { SelfPortraitTag = { "pose" }, TargetPortraitTag = { "partner" } };
        box.InitializePreview(first);
        Assert.AreSame(plain, box.currentHandler);
        first.DrawPortrait(box, line);
        Assert.AreSame(pose, box.currentHandler);
        first.DrawPortrait(box, new Line { SelfPortraitTag = { "pose" } });
        Assert.AreSame(plain, box.currentHandler, "Previous partner must not leak into next line");
        first.DrawPortrait(box, line);
        box.InitializePreview(second);
        Assert.AreSame(other, box.currentHandler);
        box.InitializePreview(first);
        Assert.AreSame(pose, box.currentHandler);
        Assert.IsTrue((bool)Field(box, "_pendingRedraw").GetValue(box));
        box.currentHandler = null;
        box.transform.SetParent(null);
        // EditMode does not dispatch MonoBehaviour enable callbacks.
        typeof(scr_CharPortraitBox).GetMethod("OnEnable", Private).Invoke(box, null);
        Assert.AreSame(pose, box.currentHandler);
        Assert.IsFalse((bool)Field(box, "_pendingRedraw").GetValue(box));
        Assert.IsNotEmpty(box.currentPortrait);
        CollectionAssert.AreEqual(new[] { "partner" }, first.tags_active_target);
    }

    enum RefreshCase { ReturnFromLogs, Visible, Hidden, Interrupted }

    [Test]
    public void RoomAfterEquipmentSnapshot() => CheckRoomRefresh(RefreshCase.ReturnFromLogs);

    [Test]
    public void EquipmentWhileVisible() => CheckRoomRefresh(RefreshCase.Visible);

    [Test]
    public void EquipmentWhileHidden() => CheckRoomRefresh(RefreshCase.Hidden);

    [Test]
    public void EquipmentRefreshInterrupted() => CheckRoomRefresh(RefreshCase.Interrupted);

    void CheckRoomRefresh(RefreshCase scenario)
    {
        CreateRoom();
        box.transform.SetParent(null);
        var manager = new PortraitManager();
        var old = AddLayer(manager, "previous.png");
        old.RequireSelfContextKeys.Add("previous");
        var live = AddLayer(manager, "live.png");
        var line = new Line { SelfPortraitTag = { "portrait_equipment_snapshot", "previous" } };
        var campaign = scr_System_CampaignManager.current;
        var mode = Field(campaign, "viewMode");
        mode.SetValue(campaign, ViewMode.View_Logs);
        Field(box, "portrait").SetValue(box, manager);
        manager.DrawPortrait(box, line);
        Assert.AreSame(old, box.currentHandler);
        var previousPath = box.currentPortrait;
        Assert.IsNotEmpty(previousPath);
        // EditMode has run the recording layer but has not resumed its wrapper.
        // Complete the draw just as the image renderer does after assigning its sprite.
        box.NotifyEndDraw();
        Assert.IsNull(box.currentlyRunning);
        mode.SetValue(campaign, ViewMode.View_Room);
        // EditMode does not dispatch enable/disable callbacks. Model a completed
        // previous draw, then hide before invalidation or before the next frame.
        void Hide()
        {
            box.gameObject.SetActive(false);
            typeof(scr_CharPortraitBox).GetMethod("OnDisable", Private).Invoke(box, null);
        }
        if (scenario == RefreshCase.Hidden) Hide();
        if (scenario != RefreshCase.ReturnFromLogs)
        {
            typeof(PortraitManager).GetMethod("InvalidateEquipmentPortraits", Private).Invoke(manager, null);
            Assert.IsEmpty(manager.tags_active);
            if (scenario == RefreshCase.Visible)
            {
                Assert.AreSame(manager, Field(box, "equipmentRefreshPortrait").GetValue(box));
                var refresh = (System.Collections.IEnumerator)typeof(scr_CharPortraitBox)
                    .GetMethod("RefreshEquipmentAfterChanges", Private).Invoke(box, null);
                Assert.IsTrue(refresh.MoveNext());
                Assert.AreSame(old, box.currentHandler);
                Assert.IsFalse(refresh.MoveNext());
            }
            else
            {
                if (scenario == RefreshCase.Interrupted)
                {
                    Assert.AreSame(manager, Field(box, "equipmentRefreshPortrait").GetValue(box));
                    Hide();
                }
                box.gameObject.SetActive(true);
                typeof(scr_CharPortraitBox).GetMethod("OnEnable", Private).Invoke(box, null);
            }
        }
        else manager.DrawPortrait(box);
        Assert.AreSame(live, box.currentHandler, "Room retained the old message handler");
        Assert.AreNotEqual(previousPath, box.currentPortrait);
        CollectionAssert.Contains(line.SelfPortraitTag, "previous");
    }

    [Test]
    public void HiddenTargetChangeSupersedesEquipmentRefresh()
    {
        CreateRoom();
        var first = new PortraitManager();
        AddLayer(first, "first.png");
        box.transform.SetParent(null);
        box.InitializePreview(first);
        box.NotifyEndDraw();
        box.gameObject.SetActive(false);
        typeof(scr_CharPortraitBox).GetMethod("OnDisable", Private).Invoke(box, null);
        typeof(PortraitManager).GetMethod("InvalidateEquipmentPortraits", Private).Invoke(first, null);
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var next = new PortraitManager();
            var expected = AddLayer(next, "next.png");
            Field(actor, "Portrait").SetValue(actor, next);
            var campaign = scr_System_CampaignManager.current;
            Field(campaign, "Index_referenceID").SetValue(campaign, new Dictionary<int, Character_Trainable> { [7] = actor });
            typeof(scr_CharPortraitBox).GetMethod("ReadCurrentChar", Private).Invoke(box, new object[] { 7, true });
            box.gameObject.SetActive(true);
            typeof(scr_CharPortraitBox).GetMethod("OnEnable", Private).Invoke(box, null);
            Assert.AreSame(expected, box.currentHandler);
            Assert.IsNull(Field(box, "equipmentRefreshPortrait").GetValue(box));
        }
        finally { Object.DestroyImmediate(actor); }
    }

    [Test]
    public void EquipmentQueuesLayerRefresh()
    {
        CreateRoom();
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            actor.Body = new Character_Body();
            Field(actor.Body, "owner").SetValue(actor.Body, actor);
            var manager = new PortraitManager(actor);
            Field(actor, "Portrait").SetValue(actor, manager);
            var sprite = AddLayer(manager, "outfit.png");
            // Bind without a global handler. The layer resolver has its own equipment rules.
            Field(box, "portrait").SetValue(box, manager);
            box.transform.SetParent(null);
            var line = new Line { SelfPortraitTag = { "previous" }, TargetPortraitTag = { "partner" } };
            manager.DrawPortrait(box, line);
            Assert.AreSame(sprite, box.currentHandler);
            Assert.IsEmpty(manager.GlobalHandlerEntries);
            actor.Body.ClearEquipCaches();
            Assert.AreSame(manager, Field(box, "equipmentRefreshPortrait").GetValue(box),
                "Changing equipment must queue the visible ImageSprite without another message");
            Assert.IsNull(Field(manager, "_cache_ActivityPortrait").GetValue(manager));
            Assert.IsEmpty(manager.tags_active);
            Assert.IsEmpty(manager.tags_active_target);
            CollectionAssert.AreEqual(new[] { "previous" }, line.SelfPortraitTag);
            CollectionAssert.AreEqual(new[] { "partner" }, line.TargetPortraitTag);
            var refresh = (System.Collections.IEnumerator)typeof(scr_CharPortraitBox)
                .GetMethod("RefreshEquipmentAfterChanges", Private).Invoke(box, null);
            Assert.IsTrue(refresh.MoveNext());
            var next = new PortraitManager();
            var other = AddLayer(next, "other.png");
            box.InitializePreview(next);
            Assert.IsFalse(refresh.MoveNext());
            Assert.AreSame(other, box.currentHandler, "Queued refresh must not restore the previous character");
            Assert.IsNull(Field(box, "equipmentRefreshPortrait").GetValue(box));
        }
        finally { Object.DestroyImmediate(actor); }
    }
}
