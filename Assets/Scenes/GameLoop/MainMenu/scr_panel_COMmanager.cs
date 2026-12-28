using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

public class scr_panel_COMmanager : scr_Menu
{

    public TMP_Text title_interaction, title_touch, title_sex, title_inventory;
    public scr_HoverableText title_furnitures;
    public TMP_Text ongoingCOMs;
    public enum COMFilter

    {
        Debug,
        DeterministicRolls,
        LLM,
        ShorterLogs,
        Sex_Touch,
        Sex_Undress,
        Sex_Oral,
        Sex_Breast,
        Sex_Vaginal,
        Sex_Anal,
        Sex_Service,
        Inv_Ingest,
        Inv_Equip,
        Act_Room,
        Act_Work
    }

    public enum COMTabs
    {
        Interaction,
        Sex,
        Inventory,
        Combat
    }

    public Dictionary<string, int> indexCOM;

    

    List<int> trackedJobRefs = new List<int>();
    /// <summary>The phase each tracked Job_Activity's entry button was made for: the wait exists only while gathering.</summary>
    readonly Dictionary<int, ActivityPhase> trackedActivityPhases = new Dictionary<int, ActivityPhase>();
    /// <summary>The room activity context (Room_Instance.ActivityContextStamp) each tracked furniture's buttons were made for: covered commands swap for the activity's bound copies.</summary>
    readonly Dictionary<int, int> trackedFurnitureActivityStamps = new Dictionary<int, int>();
    /// <summary> Job_Furniture.OccupancyRevision a bed / sofa box was built at - its buttons carry the sleepers (sleep with) and owners </summary>
    readonly Dictionary<int, int> trackedFurnitureOccupancyStamps = new Dictionary<int, int>();

    public void notifyActorsChange()
    {
        ValidateAll();
    }

    public Dictionary<COMFilter, bool> filterState;
    protected void ChangeCOMFilter(COMFilter filter, bool value)
    {
        if (!filterState.ContainsKey(filter)) filterState.Add(filter, value);
        else filterState[filter] = value;
    }
    protected bool GetCOMFilter(COMFilter filter)
    {
        if (!filterState.ContainsKey(filter)) filterState.Add(filter, true);
        return filterState[filter];
    }

    private void OnPlayerJobChange(int i, Job j)
    {
        if (j is Job_Sex_Group && currentTab != COMTabs.Sex) ChangeCurrentTab(COMTabs.Sex);
        if (scr_System_CampaignManager.current.CurrentViewMode == ViewMode.View_Room && this.gameObject.activeInHierarchy) ValidateAll();
    }

    public List<string> SexComDoersNames
    {
        get
        {
            List<string> names = new List<string>();
            foreach (int i in SexComDoers) names.Add(scr_System_CampaignManager.current.FindInstanceByID(i).FirstName);
            return names;
        }
    }
    public List<string> SexComReceiversNames
    {
        get
        {
            List<string> names = new List<string>();
            foreach (int i in SexComReceivers) names.Add(scr_System_CampaignManager.current.FindInstanceByID(i).FirstName);
            return names;
        }
    }


    private void OnCurrentRoomChange(Room_Instance r)
    {
        if (!this.gameObject.activeInHierarchy) return;
        ValidateAll();
    }

    private void OnCurrentTargetChange(int refID, bool forceUpdate = false)
    {
        if (!this.gameObject.activeInHierarchy) return;
        RefreshEquips(refID);
        //if (refID == 0) ChangeCurrentTab(COMTabs.Interaction);
        ValidateAll();
    }

    public scr_HoverableText roomCleanliness, roomActivityState;

    private void RefreshTitle(int refID = -1)
    {
        if (refID == -1) refID = scr_System_CampaignManager.current.CurrentTargetRef;
        List<int> members = new List<int>() { refID };
        members.AddRange(scr_System_CampaignManager.current.PlayerPartyMembers);
        members = members.Distinct().ToList();
        members.Remove(0);

        List<string> names = new List<string>();
        foreach (var mb in members) names.Add(scr_System_CampaignManager.current.FindInstanceByID(mb).FirstName);
        string name = String.Join(",", names);

        panel_InteractionCOMs.gameObject.SetActive(currentTab == COMTabs.Interaction);
        panel_SexCOMs.gameObject.SetActive(currentTab == COMTabs.Sex);
        Box_UndressCOMs.gameObject.SetActive(currentTab == COMTabs.Sex);
        panel_InventoryCOMs.gameObject.SetActive(currentTab == COMTabs.Inventory);
        panel_CombatCOMs.gameObject.SetActive(currentTab == COMTabs.Combat);

        switch (currentTab)
        {
            case COMTabs.Interaction:
                if (members.Count > 0) title_interaction.text = LocalizeDictionary.QueryThenParse("comManager_title_interact_target").Replace("$name$", name);
                else title_interaction.text = LocalizeDictionary.QueryThenParse("comManager_title_interact_self");
                List<string> aps = new List<string>();
                var curr = scr_System_CampaignManager.current.CurrentRoom;
                foreach (var ap in scr_System_CampaignManager.current.GetRegisteredAPByRoom(curr.RefID, false))
                {
                    if (ap.job.isPlayerRelatedJob) continue;
                    if (ap.isTemporaryAP) continue;
                    aps.Add(ap.DescriptionText());
                }
                title_furnitures.SetText(curr.DisplayableFurnitureNames_withLink);

                roomCleanliness.SetText(LocalizeDictionary.QueryThenParse($"room_CleaningStatus_{curr.RoomCleanliness()}"));
                roomCleanliness.SetExternalTooltip(curr.Inventory.Contents.Count > 0 ? curr.Inventory.PrintContent() : "");

                roomActivityState.SetText(curr.ActivityStateString);

                ongoingCOMs.text = aps.Count > 0 ? String.Join(", ", aps) : "no action";
                break;
            case COMTabs.Sex:
                if (scr_System_CampaignManager.current.displaySex)
                {
                    Box_SexCOMs_Full.gameObject.SetActive(true);

                    Box_SexCOMs_unlabeled.gameObject.SetActive(true);
                    foreach(var i in Box_SexCOMs) i.gameObject.SetActive(true);
                    

                    Box_MassageCOMs.gameObject.SetActive(false);
                    Box_TouchCOMs.gameObject.SetActive(false);
                    Box_ServiceCOMs.gameObject.SetActive(false);
                    string doers, receivers, body;
                    if (SexComDoers.Count > 0) doers = String.Join(", ", SexComDoersNames);
                    else doers = " - ";

                    if (SexComReceivers.Count > 0) receivers = String.Join(", ", SexComReceiversNames);
                    else receivers = " - ";

                    if (!SexComDoers.Contains(0))
                    {
                        body = LocalizeDictionary.QueryThenParse("comManager_title_sex_observer");
                        //body = body.Replace("$player$", scr_System_CampaignManager.current.FindInstanceByID(0).FirstName);
                    }
                    else
                    {
                        body = LocalizeDictionary.QueryThenParse("comManager_title_sex_participant");
                    }

                    title_sex.text = body.Replace("$doer$", doers).Replace("$receiver$", receivers);
                
                }
                else if (refID == 0)
                {
                    Box_SexCOMs_unlabeled.gameObject.SetActive(false);
                    foreach (var i in Box_SexCOMs) i.gameObject.SetActive(false);
                    Box_MassageCOMs.gameObject.SetActive(false);
                    Box_TouchCOMs.gameObject.SetActive(false);
                    Box_ServiceCOMs.gameObject.SetActive(false);
                    Box_SexCOMs_Full.gameObject.SetActive(false);
                }
                else
                {
                    Box_SexCOMs_unlabeled.gameObject.SetActive(false);
                    foreach (var i in Box_SexCOMs) i.gameObject.SetActive(false);
                    Box_MassageCOMs.gameObject.SetActive(true);
                    Box_TouchCOMs.gameObject.SetActive(true);
                    Box_ServiceCOMs.gameObject.SetActive(true);
                    Box_SexCOMs_Full.gameObject.SetActive(false);
                }
                List<string> team = new List<string>();
                foreach (var c in scr_System_CampaignManager.current.party.Members)
                {
                    if (c == scr_System_CampaignManager.current.CurrentTarget) continue;
                    team.Add(c.FirstName);
                }
                                
                if (refID > 0)
                {
                    title_touch.text = $"{LocalizeDictionary.QueryThenParse("comManager_title_skinship_target").Replace("$name$", scr_System_CampaignManager.current.FindInstanceByID(refID).FirstName)}{(team.Count > 0 ? LocalizeDictionary.QueryThenParse("comManager_title_skinship_teammate").Replace("$teammates$", String.Join(" ", team)): "")}\n{String.Join("\n", scr_System_CampaignManager.current.CurrentTarget.Body.BodyDescription)}";
                }
                else title_touch.text = $"{LocalizeDictionary.QueryThenParse("comManager_title_skinship_self")}{(team.Count > 0 ? LocalizeDictionary.QueryThenParse("comManager_title_skinship_teammate").Replace("$teammates$", String.Join(" ", team)) : "")}";



                break;
            case COMTabs.Inventory:
                if (refID > 0) title_inventory.text = LocalizeDictionary.QueryThenParse("comManager_title_inventory_target").Replace("$name$", name);
                else title_inventory.text = LocalizeDictionary.QueryThenParse("comManager_title_inventory_self");
                break;
        }
        RefreshEquips(scr_System_CampaignManager.current.CurrentTargetRef);


    }

    public scr_HoverableText self_internal_descriptor, target_internal_descriptor;
    protected void RefreshEquips(int targetRef)
    {
        bool playerbox = false, targetbox = false;
        if (!scr_System_CentralControl.current.isSafeMode)
        {
            playerbox = true;
            targetbox = targetRef > 0;
        }
        player_UndressBox.gameObject.SetActive(playerbox);
        RefreshEquips(ref managedPlayerEquipRefs, playerbox ? scr_System_CampaignManager.current.Player : null, player_UndressEquipList);
        if (playerbox)
        {
            // exposed-label rect disabled in the prefab
            //self_internal_descriptor.SetText(String.Join(", ", scr_System_CampaignManager.current.Player.Body.BodyRevealingDesriptors));
            undress_player_name.SetText(scr_System_CampaignManager.current.Player.FirstName);
            List<string> gear = new List<string>();
            foreach(var c in scr_System_CampaignManager.current.Player.Inventory.Contents)
            {
                if (!c.Equippable && c.Displayable) gear.Add(c.Print());
            }
            undress_player_name.SetExternalTooltip($"Inventory: {String.Join("|", gear)}");
        }

        target_UndressBox.gameObject.SetActive(targetbox);
        RefreshEquips(ref managedTargetEquipRefs, targetbox ? scr_System_CampaignManager.current.CurrentTarget : null, target_UndressEquipList);
        if (targetbox)
        {
            // exposed-label rect disabled in the prefab
            //target_internal_descriptor.SetText(String.Join(", ", scr_System_CampaignManager.current.CurrentTarget.Body.BodyRevealingDesriptors));
            undress_target_name.SetText(scr_System_CampaignManager.current.CurrentTarget.FirstName);
            List<string> gear = new List<string>();
            foreach (var c in scr_System_CampaignManager.current.CurrentTarget.Inventory.Contents)
            {
                if (!c.Equippable && c.Displayable) gear.Add(c.Print());
            }
            undress_target_name.SetExternalTooltip($"Inventory: {String.Join("|", gear)}");

        }
        RefreshToySelection();
    }

    private void OnNotifyUpdate(bool value)
    {
        if (!this.gameObject.activeInHierarchy) return;
        RefreshToySelection(onlyIfChanged: true);
        ValidateAll();   
    }
    public RectTransform prefab_equippedItem;
    public RectTransform toySelectBox, toySelectList;
    List<int> managedPlayerEquipRefs = new List<int>();
    List<int> managedTargetEquipRefs = new List<int>();
    List<int> managedToySelectButtons = new List<int>();
    List<int> lastToyItemRefs = new List<int>();
    readonly Dictionary<string, int> selectedToyByBaseID = new Dictionary<string, int>();

    public bool HasToySelectionUI => false;
    bool HasActiveToyRowUI => toySelectList != null && prefab_equippedItem != null;

    public int GetSelectedToyRef(string baseID) => -1;

    public void ToggleSelectedToy(string baseID, int itemRefID) { }

    struct ActiveEquippedToyEntry
    {
        public int wearerRef;
        public int itemRef;
        public string label;
    }

    List<ActiveEquippedToyEntry> lastActiveToys = new List<ActiveEquippedToyEntry>();

    static bool IsActiveToyItem(Item_Instance item)
    {
        if (item == null || item.RefID < 0) return false;
        if (item.Comp_Vibrator != null) return true;
        if (item.Tags == null) return false;
        return item.Tags.Contains("adult_toy") || item.Tags.Contains("bottle_insertable");
    }

    static string FormatActiveToyLabel(Character_Trainable wearer, Item_Instance item)
    {
        string slotLabel = "";
        if (item.boundEquipSlot != BodyPartEquipSlot.None)
        {
            slotLabel = LocalizeDictionary.QueryThenParse("equip_slot_" + item.boundEquipSlot, "");
        }
        else
        {
            var organ = wearer?.Body?.GetInternalByEquipRef(item.RefID);
            if (organ != null) slotLabel = organ.DisplayName;
        }
        string itemName = item.DisplayName;
        if (!string.IsNullOrEmpty(slotLabel) && itemName.Contains(slotLabel)) slotLabel = "";
        return $"{wearer.FirstName}{slotLabel}{itemName}";
    }

    void CollectActiveEquippedToys(List<ActiveEquippedToyEntry> result)
    {
        result.Clear();
        var campaign = scr_System_CampaignManager.current;
        var player = campaign?.Player;
        if (player == null) return;

        var actors = new List<Character_Trainable>();
        void AddActor(Character_Trainable c) { if (c != null && !actors.Contains(c)) actors.Add(c); }

        if (campaign.displaySex && currentSexJob != null)
        {
            AddActor(player);
            foreach (int id in currentSexJob.actorRefID)
                AddActor(campaign.FindInstanceByID(id));
        }
        else
        {
            AddActor(player);
            if (campaign.CurrentTarget != null && campaign.CurrentTarget != player)
                AddActor(campaign.CurrentTarget);
        }

        var equippedSeen = new HashSet<int>();
        for (int a = 0; a < actors.Count; a++)
        {
            var wearer = actors[a];
            if (wearer?.Body?.EquippedItemRefs == null) continue;
            var seen = new HashSet<int>();
            var refs = wearer.Body.EquippedItemRefs;
            for (int i = 0; i < refs.Count; i++)
            {
                int refID = refs[i];
                if (refID < 0 || !seen.Add(refID)) continue;
                var item = wearer.Body.ResolveEquip(refID);
                if (!IsActiveToyItem(item)) continue;
                equippedSeen.Add(refID);
                result.Add(new ActiveEquippedToyEntry
                {
                    wearerRef = wearer.RefID,
                    itemRef = refID,
                    label = FormatActiveToyLabel(wearer, item)
                });
            }
        }

        // Also list any in-hand / pulled-out active sex toys in the current sex scene so they can be re-inserted into another slot
        if (campaign.displaySex && currentSexJob != null)
        {
            var activeRefs = currentSexJob.GetActiveSexToyRefs();
            for (int i = 0; i < activeRefs.Count; i++)
            {
                int refID = activeRefs[i];
                if (equippedSeen.Contains(refID)) continue;
                var item = campaign.FindItemInstanceByID(refID);
                if (!IsActiveToyItem(item)) continue;
                result.Add(new ActiveEquippedToyEntry
                {
                    wearerRef = -1,
                    itemRef = refID,
                    label = item.DisplayName
                });
            }
        }
    }

    void RefreshToySelection(bool onlyIfChanged = false)
    {
        if (!HasActiveToyRowUI) return;
        if (scr_System_CentralControl.current.isSafeMode)
        {
            if (toySelectBox != null) toySelectBox.gameObject.SetActive(false);
            return;
        }

        var entries = new List<ActiveEquippedToyEntry>();
        CollectActiveEquippedToys(entries);

        if (onlyIfChanged && entries.Count == lastActiveToys.Count)
        {
            bool same = true;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].wearerRef != lastActiveToys[i].wearerRef
                    || entries[i].itemRef != lastActiveToys[i].itemRef
                    || entries[i].label != lastActiveToys[i].label)
                {
                    same = false;
                    break;
                }
            }
            if (same)
            {
                if (toySelectBox != null) toySelectBox.gameObject.SetActive(entries.Count > 0);
                return;
            }
        }

        foreach (var btnID in managedToySelectButtons) DestroyUndressButton(btnID);
        managedToySelectButtons.Clear();
        lastActiveToys.Clear();

        if (toySelectBox != null) toySelectBox.gameObject.SetActive(entries.Count > 0);
        if (entries.Count == 0) return;

        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            lastActiveToys.Add(e);
            managedToySelectButtons.Add(MakeActiveToyButton(toySelectList, prefab_equippedItem, e.wearerRef, e.itemRef, e.label));
        }
    }

    int MakeActiveToyButton(RectTransform parentRect, RectTransform prefab, int wearerRef, int itemRefID, string label)
    {
        RectTransform r = Instantiate(prefab);
        r.SetParent(parentRect, false);
        scr_SelectableText comp = r.GetComponent<scr_SelectableText>();
        comp.Initialize(this, new ButtonValidator_activeToy(this, wearerRef, itemRefID, label, comp));
        comp.optionID = AssertUniqueHash(comp.GetHashCode());
        buttonsByID.Add(comp.optionID, comp);
        validatorsByID.Add(comp.optionID, comp.Validator);
        comp.Validate();
        return comp.optionID;
    }

    internal void LoadActiveToyPanel(int wearerRef, int itemRefID, string title)
    {
        var campaign = scr_System_CampaignManager.current;
        var player = campaign?.Player;
        if (player == null) return;

        void AddChildButton(ButtonValidator validator)
        {
            RectTransform r = Instantiate(buttonPrefab_COM);
            r.SetParent(childCOMPanel.comList, false);
            scr_SelectableText comp = r.GetComponent<scr_SelectableText>();
            comp.Initialize(this, validator);
            comp.optionID = AssertUniqueHash(comp.GetHashCode());
            buttonsByID.Add(comp.optionID, comp);
            validatorsByID.Add(comp.optionID, comp.Validator);
            comp.Validate();
            if (!childCOMPanel.trackedIDs.Contains(comp.optionID))
                childCOMPanel.trackedIDs.Add(comp.optionID);
        }

        // In-hand / unequipped active sex toy: show reconfiguration options (lube / oral / vagina / anus / put back)
        if (wearerRef < 0)
        {
            var inHandItem = campaign.FindItemInstanceByID(itemRefID);
            if (inHandItem == null || currentSexJob == null) return;

            ResetChildCOMPanel(null);
            childCOMPanel.title.SetText(title);
            childCOMPanel.Active = true;

            var doers = SexComDoers != null && SexComDoers.Count > 0 ? new List<int>(SexComDoers) : new List<int> { player.RefID };
            var receivers = SexComReceivers != null ? new List<int>(SexComReceivers) : new List<int>();
            var folder = scr_System_Serializer.current.GetByNameOrID_COM(Index_COM.ItemFolderTemplateID + "_" + inHandItem.BaseID) as COM_ItemFolder;
            if (folder != null)
            {
                for (int i = 0; i < folder.childCOMs.Count; i++)
                {
                    var childCOM = folder.childCOMs[i];
                    if (!ValidateCOMByTags(childCOM, out _)) continue;
                    var childAP = childCOM.MakePackage(currentSexJob, new List<int>(doers), new List<int>(receivers), player.RefID);
                    if (childAP == null) continue;
                    if (childCOM is COM_SexToy && childAP.ListEP != null)
                    {
                        for (int e = 0; e < childAP.ListEP.Count; e++)
                            childAP.ListEP[e].sexToyItemRef = itemRefID;
                    }
                    AddChildButton(new ButtonValidator_activeToyAction(this, childAP.DisplayName, childAP, null));
                }
            }

            if (inHandItem.Comp_Vibrator != null)
            {
                string cfgLabel = LocalizeDictionary.QueryThenParse("ui_activeToy_config", "调节震动");
                AddChildButton(new ButtonValidator_activeToyAction(this, cfgLabel, null, () =>
                {
                    if (EquipmentEventUtility.RequestDeviceConfig(player, player, inHandItem))
                    {
                        scr_System_CampaignManager.current.ChangeCurrentViewMode(ViewMode.View_Logs);
                        scr_UpdateHandler.current.EventHandler.Run();
                        scr_System_CampaignManager.current.NotifyUpdate(false);
                    }
                }));
            }

            if (!currentSexJob.IsParticipantOwnedToy(itemRefID))
            {
                string putBackLabel = LocalizeDictionary.QueryThenParse("ui_activeToy_putBack", "放回");
                AddChildButton(new ButtonValidator_activeToyAction(this, putBackLabel, null, () =>
                {
                    currentSexJob?.PutBackActiveSexToy(itemRefID);
                    RefreshToySelection();
                    ValidateAll();
                }));
            }
            return;
        }

        var wearer = campaign.FindInstanceByID(wearerRef);
        var item = wearer?.Body?.ResolveEquip(itemRefID);
        if (wearer == null || item == null) return;

        ResetChildCOMPanel(null);
        childCOMPanel.title.SetText(title);
        childCOMPanel.Active = true;

        // 1. Remove / pull out
        {
            var layer = item.Comp_Equippable != null ? item.Comp_Equippable.equipLayer : BodyEquipLayer.Skin;
            var removeAP = MakeWardrobePackage(wearer, false, layer, false, itemRefID, -1);
            if (removeAP != null)
            {
                string removeLabel = LocalizeDictionary.QueryThenParse("ui_activeToy_remove", "拔出");
                AddChildButton(new ButtonValidator_activeToyAction(this, removeLabel, removeAP, null));
            }
        }

        // 2. Matching equipped-toy acts (masturbate / thrust / anal beads, etc.)
        var organ = wearer.Body.GetInternalByEquipRef(itemRefID);
        if (organ != null && item.Comp_BodyInternal != null && item.Tags != null)
        {
            bool inSex = campaign.displaySex && currentSexJob != null && currentSexJob.actorRefID.Contains(wearer.RefID);
            var doers = inSex && SexComDoers != null && SexComDoers.Count > 0
                ? new List<int>(SexComDoers)
                : new List<int> { player.RefID };
            var receivers = (doers.Count == 1 && doers[0] == wearer.RefID)
                ? new List<int>()
                : new List<int> { wearer.RefID };
            Job targetJob = inSex
                ? (Job)currentSexJob
                : (wearer == player
                    ? campaign.FindJobInstanceByID(campaign.jobRef_playerCOM)
                    : wearer.InteractionJob);

            if (targetJob != null)
            {
                var coms = scr_System_Serializer.current.index_COM.LIST;
                for (int i = 0; i < coms.Count; i++)
                {
                    if (!(coms[i] is COM_EquippedToy eqToy) || eqToy.isEquippedFolder) continue;
                    bool tagMatch = false;
                    for (int t = 0; t < eqToy.equippedItemTags.Count; t++)
                        if (item.Tags.Contains(eqToy.equippedItemTags[t])) { tagMatch = true; break; }
                    if (!tagMatch) continue;
                    if (eqToy.targetOrganTags != null && eqToy.targetOrganTags.Count > 0 && !organ.hasAnyTag(eqToy.targetOrganTags)) continue;

                    var actAP = new ActionPackage_ItemSex(targetJob, eqToy, new List<int>(doers), new List<int>(receivers), player.RefID);
                    actAP.itemSexSourceRef = itemRefID;
                    actAP.itemSexSourceItem = item;
                    actAP.itemSexTargetOrgan = organ;
                    actAP.allowSelfOccupiedOrgan = true;
                    actAP.requireSourceEquipped = true;
                    actAP.RefreshDisplayKeys();
                    AddChildButton(new ButtonValidator_activeToyAction(this, actAP.DisplayName, actAP, null));
                }
            }
        }

        // 3. Vibration config (trigger event and switch to Logs view, same as dialogue button)
        if (item.Comp_Vibrator != null)
        {
            string cfgLabel = LocalizeDictionary.QueryThenParse("ui_activeToy_config", "调节震动");
            AddChildButton(new ButtonValidator_activeToyAction(this, cfgLabel, null, () =>
            {
                if (EquipmentEventUtility.RequestDeviceConfig(wearer, player, item))
                {
                    scr_System_CampaignManager.current.ChangeCurrentViewMode(ViewMode.View_Logs);
                    scr_UpdateHandler.current.EventHandler.Run();
                    scr_System_CampaignManager.current.NotifyUpdate(false);
                }
            }));
        }
    }

    internal void SubmitActiveToyPackage(ActionPackage ap, string label)
    {
        if (ap == null || ap.job == null) return;
        if (ap is ActionPackage_Wardrobe wp)
        {
            SubmitWardrobePackage(wp, label);
            return;
        }
        scr_System_CentralControl.current.AutoSave();
        scr_System_CampaignManager.current.LogPlayerPackage(ap.Copy());
        if (!(ap.job is Job_Sex_Group))
        {
            foreach (var actor in ap.actorRefs)
                scr_System_CampaignManager.current.FindInstanceByID(actor)?.ChangeCurrentJob(ap.job, ap.targetCOM.ID);
        }
        ap.job.AddPackage(new List<ActionPackage>() { ap }, true);
        scr_System_CampaignManager.current.FreeUpdate(-1, label);
    }
    private void RefreshEquips(ref List<int> managedList, Character_Trainable chara, RectTransform gridList)
    {
        // player
        foreach (var i in managedList) DestroyUndressButton(i);
        managedList.Clear();

        if (chara == null) return;

        var sexJob = currentSexJob ?? (chara.CurrentJob as Job_Sex_Group);
        foreach (var eqRef in chara.EquippedItemRefs)
        {
            if (sexJob != null && sexJob.IsTemporaryOnWearer(chara.RefID, eqRef)) continue;
            if (eqRef >= 0 && Job_Sex_Group.IsTrackableSexToy(chara.Body?.ResolveEquip(eqRef))
                && (chara.Inventory == null || !chara.Inventory.Contents.Exists(x => x.RefID == eqRef)))
                continue;
            managedList.Add(eqRef);
        }
        foreach(var i in chara.Inventory.Contents)
        {
            if (i.Equippable) managedList.Add(i.RefID);
        }
        // active outfit pieces taken off (virtual, not in the inventory)
        if (chara.Wardrobe != null) foreach (var piece in chara.Wardrobe.ActivePieceItems) managedList.Add(piece.RefID);
        //managedList.AddRange(chara.Inventory.ContentRefs);

        managedList = managedList.Distinct().ToList();
        managedList.Sort();

        var newList = new List<int>();
        foreach(var i in managedList)
        {
            newList.Add(MakeUndressButton(gridList, prefab_equippedItem, chara.RefID, i));
        }
        managedList = newList;
    }

    private void DestroyUndressButton(int buttonRef)
    {

        scr_SelectableText text = buttonsByID[buttonRef];
        buttonsByID.Remove(buttonRef);
        ButtonValidator validator = validatorsByID[buttonRef];
        validatorsByID.Remove(buttonRef);

        validator.Destroy();
        text.gameObject.SetActive(false);
        Destroy(text.gameObject);

    }
    private int MakeUndressButton(RectTransform parent, RectTransform prefab, int charaRef, int equipRef)
    {
        RectTransform r = Instantiate(prefab);
        r.SetParent(parent, false);
        scr_SelectableText comp = r.GetComponent<scr_SelectableText>();

        comp.Initialize(this, new ButtonValidator_equipSingle(this, charaRef, equipRef, comp));
        comp.optionID = AssertUniqueHash(comp.GetHashCode());

        //Debug.Log("Making Undress button with CompID " + comp.optionID);

        buttonsByID.Add(comp.optionID, comp);
        validatorsByID.Add(comp.optionID, comp.Validator);

        comp.Validate();

        return comp.optionID;
    }

    
    List<scr_SelectableText> filters_sextouch;


    protected override void Awake()
    {
        base.Awake();

        scr_System_CampaignManager.current.COMmanager = this;
        scr_System_CampaignManager.current.Observer_PlayerJob += OnPlayerJobChange;
        scr_System_CampaignManager.current.Observer_CurrentTarget += OnCurrentTargetChange;
        scr_System_CampaignManager.current.Observer_UpdateNotice += OnNotifyUpdate;
        scr_System_CampaignManager.current.Observer_GameReload += OnSaveReload;

        scr_System_CampaignManager.current.Observer_LoadComplete += OnLoadComplete;

        currentTab = COMTabs.Interaction;

        filters_sextouch = new List<scr_SelectableText>();
        filters_sextouch.AddRange(filters_Sex);
        filters_sextouch.AddRange(filters_Touch);

        filterState = new Dictionary<COMFilter, bool>();
        filterState.Add(COMFilter.Debug, false);
        this.buttonsByID = new Dictionary<int, scr_SelectableText>();
        validatorsByID = new Dictionary<int, ButtonValidator>();
        indexCOM = new Dictionary<string, int>();

        SexComReceivers = new List<int>();
        SexComDoers = new List<int>();

        managedTargetEquipRefs = new List<int>();
        managedPlayerEquipRefs = new List<int>();

        foreach (var i in Box_SexCOMs)
        {
            if (i.gridLabel == "") continue;
            labelGrids.Add(i.gridLabel, i);
            i.Clear();
        }

    }

    RectTransform GetGrid(List<string> label)
    {
        foreach (var l in label)
        {
            if (labelGrids.ContainsKey(l))
            {
                labelGrids[l].NotifyInsert();
                return labelGrids[l].selfRect;
            }
        }
        Box_SexCOMs_unlabeled.NotifyInsert();
        return Box_SexCOMs_unlabeled.selfRect;
    }
    Dictionary<string, labelGrid> labelGrids = new Dictionary<string, labelGrid>();


    COMTabs currentTab = COMTabs.Interaction;
    public override void Initialize()
    {
        base.Initialize();
        bool safeMode = scr_System_CentralControl.current.isSafeMode;
        //scr_System_CampaignManager.current.Observer_CurrentRoom += OnCurrentRoomChange;
        foreach (scr_SelectableText button in GetComponentsInChildren<scr_SelectableText>(true))
        {

            switch (button.optionID)
            {

                case -1: break;
                //case 1: button.Initialize(this, new ButtonValidator_InspectChara(this, button)); break;
                //case -2: button.Initialize(this, new ButtonValidator_PartyInvite(this, button)); break;

                //case 106: button.Initialize(this, new ButtonValidator_FixClothes(this, button)); break;



                case -6400: button.Initialize(this, new ButtonValidator_ChangeCOMTab(this, button, COMTabs.Interaction, filters_Interact)); break;

                case -6401:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_ChangeCOMTab(this, button, COMTabs.Sex, filters_sextouch)); 
                    break;
                case -6402:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_ChangeCOMTab(this, button, COMTabs.Inventory, filters_Inventory)); 
                    break;
                case -6403:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_ChangeCOMTab(this, button, COMTabs.Combat, filters_Combat)); 
                    break;
                case -6500: button.Initialize(this, new ButtonValidator_ChangeDebugFilter(this, COMFilter.Debug, button)); break;
                case -6511: button.Initialize(this, new ButtonValidator_ChangeDeterministicRollsFilter(this, COMFilter.DeterministicRolls, button)); break;
                case -6513: button.Initialize(this, new Button_ToggleLLM(this, button)); break;
                case -6514: button.Initialize(this, new ButtonValidator_ToggleAgentMode(this, button)); break;
                case -6515: button.Initialize(this, new ButtonValidator_CycleOutcomeMode(this, button)); break;

            case -6509:
                if (safeMode) button.gameObject.SetActive(false);
                else button.Initialize(this, new ButtonValidator_ChangeCOMFilter(this, COMFilter.Sex_Touch, button)); 
                break;
                case -6510:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_ChangeCOMFilter(this, COMFilter.Sex_Service, button)); 
                    break;
                case -6501:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_ChangeCOMFilter(this, COMFilter.Sex_Oral, button)); 
                    break;
                case -6502:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_ChangeCOMFilter(this, COMFilter.Sex_Breast, button));
                    break;
                case -6503:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_ChangeCOMFilter(this, COMFilter.Sex_Vaginal, button));
                    break;
                case -6504:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_ChangeCOMFilter(this, COMFilter.Sex_Anal, button));
                    break;
                case -6505:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_ChangeCOMFilter(this, COMFilter.Inv_Ingest, button));
                    break;
                case -6506:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_ChangeCOMFilter(this, COMFilter.Inv_Equip, button)); 
                    break;
                case -6507: button.Initialize(this, new ButtonValidator_ChangeCOMFilter(this, COMFilter.Act_Room, button)); break;
                case -6508: button.Initialize(this, new ButtonValidator_ChangeCOMFilter(this, COMFilter.Act_Work, button)); break;

                case -6600:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_FixClothes(this, button, true)); 
                    break;
                case -6601:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_RedressLayers(this, button, true, 1)); 
                    break;
                case -6602:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_UndressLayers(this, button, true, 1)); 
                    break;
                case -6603:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_UndressAll(this, button, true, 1));
                    break;
                case -6700:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_FixClothes(this, button, false));
                    break;
                case -6701:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_RedressLayers(this, button, false, 1)); 
                    break;
                case -6702:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_UndressLayers(this, button, false, 1)); 
                    break;
                case -6703:
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_UndressAll(this, button, false, 1)); 
                    break;

                case -6800:
                    button.Initialize(this, new Button_LLM_Submit(this, button));
                    break;

                case -6900:
                    button.Initialize(this, new Button_RecentCOM(this, button, 0));
                    break;

                case -6901:
                    button.Initialize(this, new Button_RecentCOM(this, button, 1));
                    break;

                case -6902:
                    button.Initialize(this, new Button_RecentCOM(this, button, 2));
                    break;

                case -6903:
                    button.Initialize(this, new Button_RecentCOM(this, button, 3));
                    break;

                case -6904:
                    button.Initialize(this, new Button_RecentCOM(this, button, 4));
                    break;

                //case -7400: button.Initialize(this, new ButtonValidator_InitSexDebug(this, button)); break;
                //case 7401: //hypnos;
                //   button.Initialize(this, new ButtonValidator_AddStatusDebug(this, button, Character_Status_Keyword.hypno)); break;
                //case -7408://skip day
                //   button.Initialize(this, new ButtonValidator_AlwaysTrue(this)); break;
                case -7402: //timestop
                    if (safeMode) button.gameObject.SetActive(false);
                    else button.Initialize(this, new ButtonValidator_DebugTimeStop(this, button)); 
                    break;
                case -7403: //xray
#if UNITY_EDITOR
                    button.Initialize(this, new ButtonValidator_ToggleXrayDebug(this, button));
#else
                    button.gameObject.SetActive(false);
#endif
                    break;
                case -7404://rapedrug
#if UNITY_EDITOR
                    button.Initialize(this, new ButtonValidator_IngestItemDebug(this, button, "consumable_drug_rapedrug","stomach"));
#else
                    button.gameObject.SetActive(false);
#endif
                    break;
                case -7405://sleeping stomach
#if UNITY_EDITOR
                    button.Initialize(this, new ButtonValidator_IngestItemDebug(this, button, "consumable_drug_sleepingpill", "stomach"));
#else
                    button.gameObject.SetActive(false);
#endif
                    break;
                case -7406://ovulate
#if UNITY_EDITOR
                    button.Initialize(this, new ButtonValidator_IngestItemDebug(this, button, "consumable_drug_ovulationpill", "stomach"));
#else
                    button.gameObject.SetActive(false);
#endif
                    break;
                case -7407://alcohol stomach
#if UNITY_EDITOR
                    button.Initialize(this, new ButtonValidator_IngestItemDebug(this, button, "consumable_alcohol_wine", "stomach"));
#else
                    button.gameObject.SetActive(false);
#endif
                    break;
                case -7409:  //sterile egg stomach
#if UNITY_EDITOR
                    button.Initialize(this, new ButtonValidator_IngestItemDebug(this, button, "consumable_tlic_sterileeggs", "stomach"));
#else
                    button.gameObject.SetActive(false);
#endif
                    break;
                case -7410:  //sterile egg anal
#if UNITY_EDITOR
                    button.Initialize(this, new ButtonValidator_IngestItemDebug(this, button, "consumable_tlic_sterileeggs", "anus"));
#else
                   button.gameObject.SetActive(false); 
#endif
                    break;
                case -7413:  //analgesic
#if UNITY_EDITOR
                    button.Initialize(this, new ButtonValidator_IngestItemDebug(this, button, "consumable_medicine_analgesic", "stomach"));
#else
                   button.gameObject.SetActive(false); 
#endif
                    break;
                case -7411:  //add trash in room
#if UNITY_EDITOR
                    button.Initialize(this, new ButtonValidator_DebugAddItemToRoom(this, button, "item_trash"));
#else
                    button.gameObject.SetActive(false);
#endif
                    break;
                case -7412: // talk to
                    if (scr_System_CentralControl.current.isSafeMode)
                    {
                        button.gameObject.SetActive(false);
                    }
                    else
                    {
                        // button.Initialize(this, new ButtonValidator_ChangeRelationship(this, button));
                        button.Initialize(this, new ButtonValidator_TalkToChara(this, button));
                    }
                    break;
                default:
                    //button.Initialize(this, button_alwaysValid);
                    break;
            }
            if (button.optionID != -1)
            {
                buttonsByID.Add(button.optionID, button);
                validatorsByID.Add(button.optionID, button.Validator);
            }

        }

        RefreshTitle();
        COMRepeat_Reset();
        UpdateJobCOM();
        ValidateAll();
    }

    protected override void OnEnable()
    {
        if (!initialized) Initialize();

        RefreshTitle();
        COMRepeat_Reset();
        UpdateJobCOM();
        ValidateAll();
    }

    public scr_resize_inputfield llm_resizer;
    protected void ValidateLLMs()
    {
        llm_resizer.OnContentChange();
        GetButtonByID(-6800).Validate();
    }
    public override void Notify(int optionID)
    {
        //Debug.Log("Parent Notified ! [" + optionID + "]");
        ButtonValidator validator = validatorsByID[optionID];
        I_ButtonClickable button = validator as I_ButtonClickable;
        if (button != null)
        {
            button.OnClickButton();
        }
        else
        {
            switch (optionID)
            {
                default: break;
            }
        }
        if (validator != null && !validator.noValidate) ValidateAll();
    }

    public RectTransform panel_InteractionCOMs, panel_SexCOMs, panel_InventoryCOMs, panel_CombatCOMs;
    public RectTransform Box_InteractionCOMs, Box_UndressCOMs, Box_FurnitureCOMs, Box_FurnitureCOMsList, Box_TouchCOMs, Box_SpecialCOMs, Box_MassageCOMs, Box_ServiceCOMs, buttonPrefab_COM, Box_InitiateSex;
    /// <summary>
    /// Grid for the boxes of room dividers (stalls, prison cells) the player is not inside, made from
    /// prefab_DividerCOMBox. The divider the player is in is drawn like any furniture box (prefab_IndividualCOMBox in
    /// Box_FurnitureCOMsList). Either unset (not wired): every box as before.
    /// </summary>
    public RectTransform Box_DividerCOMsList;
    public scr_IndividualCOMBox prefab_DividerCOMBox;

    /// <summary> jf's box is an outside-divider box: a divider the player is not inside, with the divider grid wired </summary>
    bool IsOutsideDividerBox(Job_Furniture jf)
    {
        if (Box_DividerCOMsList == null || prefab_DividerCOMBox == null || jf == null || !jf.IsDivider) return false;
        return scr_System_CampaignManager.current.Player.ScopeRef != jf.RefID;
    }

    /// <summary> furniture box ref -> made as an outside-divider box (IsOutsideDividerBox): rebuilt when that changes </summary>
    readonly Dictionary<int, bool> furnitureBoxOutsideDivider = new Dictionary<int, bool>();
    public RectTransform Box_SexCOMs_Full;
    public RectTransform Box_Filters;

    public labelGrid Box_SexCOMs_unlabeled;
    public List<labelGrid> Box_SexCOMs;
    public List<scr_SelectableText> filters_Sex, filters_Touch, filters_Interact, filters_Inventory, filters_Combat;

    public scr_IndividualCOMBox prefab_IndividualCOMBox;

    protected List<scr_SelectableText> currentTab_Filters { get
        {
            switch (currentTab)
            {
                case COMTabs.Interaction: return filters_Interact;
                case COMTabs.Sex: 
                    if (scr_System_CampaignManager.current.displaySex) return filters_Sex;
                    else return filters_Touch;
                case COMTabs.Inventory: return filters_Inventory;
                case COMTabs.Combat: return filters_Combat;
                default: return null;
            }
        } }

    bool displayInventory
    {
        get
        {
            return true;
        }
    }

    bool displayCombat
    {
        get
        {
            return true;
        }
    }

    private List<int> tempList = new List<int>();
    private readonly List<int> staleFurnitureBoxRefs = new List<int>();
    private readonly List<int> sortedFurnitureBoxRefs = new List<int>();

    public override void ValidateAll()
    {
       // Debug.Log("validateall");
        RefreshTitle();
        COMRepeat_Reset();
        UpdateJobCOM();
        //scr_System_CampaignManager.current.NotifyUpdate();
        base.ValidateAll();
    }

    Job_Sex_Group currentSexJob;
    /*
     UndressCOMs
    - undress outer
    - undress inner
    - undress skin

    - foreach inner that can be lifted, addcom lift
    - foreach skin that can be lifted, addcom lift
     */

    Dictionary<int, scr_IndividualCOMBox> furnitureRectList = new Dictionary<int, scr_IndividualCOMBox>();

    public scr_HoverableText undress_player_name, undress_target_name;
    public RectTransform player_UndressBox, player_UndressEquipList, target_UndressBox, target_UndressEquipList;


    protected void OnSaveReload(bool value)
    {
        Debug.Log("OnSaveReload, clearing tracked jobs");
        selectedToyByBaseID.Clear();
        lastToyItemRefs.Clear();

        for (int i = joinableAPTracker.Count - 1; i >= 0; i--)
        {
            var validator = joinableAPTracker[i];
            DestroyCOMButtonByOptionID(validator.text.optionID);
        }
        joinableAPTracker.Clear();

        for (int i = trackedJobRefs.Count - 1; i >= 0; i--)
        {
            DestroyCOMButton(trackedJobRefs[i]);
            if (furnitureRectList.ContainsKey(trackedJobRefs[i])) DestroyCOMBox(trackedJobRefs[i]);

            foreach (KeyValuePair<string, Dictionary<int, bool>> kvp in forbidCOMRepeatList)
            {
                if (kvp.Value.ContainsKey(trackedJobRefs[i])) kvp.Value.Remove(trackedJobRefs[i]);
            }
        }
        trackedJobRefs.Clear();
        trackedFurnitureActivityStamps.Clear();
        trackedFurnitureOccupancyStamps.Clear();
    }

    protected void OnLoadComplete()
    {
        if (this.gameObject.activeInHierarchy) ValidateAll();
    }

    private void UpdateJobCOM()
    {
        // if current thing not active then skip

        var campaign = scr_System_CampaignManager.current;
        // the scene where the player is: the room's open area or the divider (stall) the player is inside
        var roomSexJob = campaign.FindSexJobForViewer(campaign.Player);
        var playerSexJob = roomSexJob != null && roomSexJob.actorRefID.Contains(campaign.Player.RefID) ? roomSexJob : null;
        if (currentSexJob != playerSexJob)
        {
            currentSexJob = playerSexJob;
            SexComDoers.Clear();
            SexComReceivers.Clear();
            if (currentSexJob != null)
            {
                if (currentSexJob.actorRefID.Count > 0) SexComDoers.Add(currentSexJob.actorRefID[0]);
                if (currentSexJob.actorRefID.Count > 1) SexComReceivers.Add(currentSexJob.actorRefID[1]);
            }
        }

        // a furniture removed since its box was made (packed in room edit): its job is unregistered - drop the box
        staleFurnitureBoxRefs.Clear();
        foreach(var kvpair in furnitureRectList)
        {
            Job_Furniture jf = (scr_System_CampaignManager.current.FindJobInstanceByID(kvpair.Key) as Job_Furniture);
            if (jf == null) { staleFurnitureBoxRefs.Add(kvpair.Key); continue; }
            kvpair.Value.title.text = jf.DisplayName;
            kvpair.Value.tooltip.text = jf.ContainerTooltip;
        }
        for (int i = 0; i < staleFurnitureBoxRefs.Count; i++)
        {
            int staleRef = staleFurnitureBoxRefs[i];
            DestroyCOMButton(staleRef);
            DestroyCOMBox(staleRef);
            trackedActivityPhases.Remove(staleRef);
            trackedFurnitureActivityStamps.Remove(staleRef);
            trackedFurnitureOccupancyStamps.Remove(staleRef);
            foreach (KeyValuePair<string, Dictionary<int, bool>> kvp in forbidCOMRepeatList)
                if (kvp.Value.ContainsKey(staleRef)) kvp.Value.Remove(staleRef);
            trackedJobRefs.Remove(staleRef);
        }
        staleFurnitureBoxRefs.Clear();


        tempList.Clear();
        tempList.Add(scr_System_CampaignManager.current.jobRef_playerCOM);
        string s3 = "Tracking player interactionjob " + scr_System_CampaignManager.current.jobRef_playerCOM;
        /**/
        var curr = scr_System_CampaignManager.current.Player.CurrentJob;
        if (curr != null && !curr.CanBeInterrupted && (!(curr is Job_Sex_Group) || curr == currentSexJob))
        {
            s3 += "\nTracking player current job " + scr_System_CampaignManager.current.Player.CurrentJob.RefID;
            tempList.Add(scr_System_CampaignManager.current.Player.CurrentJob.RefID);
        }
        if (currentSexJob != null && !tempList.Contains(currentSexJob.RefID)) tempList.Add(currentSexJob.RefID);

        // jobs offering the player to join one of their packages without the player being their actor
        // (e.g. a C-section waiting for the player patient) - their joinable APs are shown below
        var joiningPlayer = scr_System_CampaignManager.current.Player;
        foreach (var pj in scr_System_CampaignManager.current.GetSpecialTrackedJobs(joiningPlayer, j => j is I_PlayerJoinableJob pjj && pjj.OffersJoinTo(joiningPlayer)))
        {
            if (tempList.Contains(pj.RefID)) continue;
            s3 += "\nTracking player joinable job " + pj.RefID;
            tempList.Add(pj.RefID);
        }


        var currentTarget = scr_System_CampaignManager.current.CurrentTarget;
        if (currentTarget != null && currentTarget.InteractionJob != null)
        {   
            tempList.Add(currentTarget.InteractionJob.RefID);
            s3 += "\nTracking CurrentTarget interact job " + currentTarget.InteractionJob.RefID;
        }


        //Debug.Log("UPDATEJOBCOM currentRoom ["+ scr_System_CampaignManager.current.CurrentRoom .DisplayName+ "] isJobsnull? ["+(scr_System_CampaignManager.current.CurrentRoom.Jobs == null) +"]");
        // inside a room divider (stall): only that divider's box - the rest of the room is out of reach (and 离开 stands out)
        int playerScope = scr_System_CampaignManager.current.Player.ScopeRef;
        foreach (var job in scr_System_CampaignManager.current.CurrentRoom.Jobs)
        {
            if (job is Job_Sex_Group && job != currentSexJob) continue;
            if (playerScope != -1 && job is Job_Furniture && job.RefID != playerScope) continue;
            //Debug.LogError("UPDATEJOBCOM JOB " + job.DisplayName);
            tempList.Add(job.RefID);
            s3 += "\nTracking Roomjobref " + job.RefID;
        }

        //if (scr_System_CentralControl.current.LogPrefs.DLog_Jobs) Debug.Log("All tracked job : [" + String.Join("] [", trackedJobRefs) + "]\n"+s3);

        bool furnitureBoxAdded = false;
        foreach(int jobRef in tempList)
        {

            Job j = scr_System_CampaignManager.current.FindJobInstanceByID(jobRef);

            // an activity whose phase changed since its button was made (gathering -> launched): rebuild its one entry button
            if (j is Job_Activity phased && trackedJobRefs.Contains(jobRef)
                && trackedActivityPhases.TryGetValue(jobRef, out var madePhase) && madePhase != phased.Phase)
            {
                DestroyCOMButton(jobRef);
                trackedJobRefs.Remove(jobRef);
            }

            // a furniture whose room activity context changed since its buttons were made (an activity launched here, the
            // player now takes part...): rebuild them - covered commands swap for the activity's bound copies
            if (j is Job_Furniture stamped && trackedJobRefs.Contains(jobRef) && stamped.ParentRoom != null
                && trackedFurnitureActivityStamps.TryGetValue(jobRef, out var madeStamp)
                && madeStamp != stamped.ParentRoom.ActivityContextStamp(scr_System_CampaignManager.current.Player)
                || j is Job_Furniture occupied && trackedJobRefs.Contains(jobRef)
                && trackedFurnitureOccupancyStamps.TryGetValue(jobRef, out var madeOccupancy) && madeOccupancy != occupied.OccupancyRevision
                // the player entered / left this divider: its box switches between the divider box and the furniture box
                || j is Job_Furniture divider && trackedJobRefs.Contains(jobRef)
                && furnitureBoxOutsideDivider.TryGetValue(jobRef, out var madeOutside) && madeOutside != IsOutsideDividerBox(divider))
            {
                DestroyCOMButton(jobRef);
                if (furnitureRectList.ContainsKey(jobRef)) DestroyCOMBox(jobRef);
                foreach (KeyValuePair<string, Dictionary<int, bool>> kvp in forbidCOMRepeatList)
                    if (kvp.Value.ContainsKey(jobRef)) kvp.Value.Remove(jobRef);
                trackedJobRefs.Remove(jobRef);
            }

            if (!trackedJobRefs.Contains(jobRef) && scr_System_CampaignManager.current.FindJobInstanceByID(jobRef) != null)
            {

                //Debug.Log("tracking jobRef " + jobRef);
                trackedJobRefs.Add(jobRef);

                if (j is Job_CharaCOM)
                {
                    Job_CharaCOM jobChara = j as Job_CharaCOM;
                    /*
                    if (currentTarget == null || jobChara.targetActorRef != currentTarget.RefID)
                    {
                        trackedJobRefs.Remove(jobRef);
                        continue;
                    }*/

                    // Debug.Log("Making Chara Job ");
                    foreach (COM c in jobChara.allusableCOMs)
                    {
                        if (c.isHiddenParent || c.isHiddenChild) continue;
                        if (c.hidden) continue;
                        if (c.IsUpgrade) continue;

                        //Debug.Log("Making Chara COM " + c.ID);
                        var targetRect = GetManagedCOMRect(c.comTags);
                        if (targetRect != null)
                        {
                            MakeCOMButton(targetRect, buttonPrefab_COM, jobChara, c, true, !c.comTags.Contains("touch"));
                        }
                        else
                        {
                            Debug.Log("Aborting Chara COM " + c.ID);
                        }
                    }

                }
                else if (j is Job_Activity jActivity)
                {
                    // the activity's one entry button: the wait while gathering, at the meeting room. A launched activity
                    // is joined through its bound packages on the furniture (walk-in join - Job_Activity.RequestWalkIn).
                    var player = scr_System_CampaignManager.current.Player;
                    trackedActivityPhases[jobRef] = jActivity.Phase;
                    if (jActivity.Phase == ActivityPhase.Gathering)
                    {
                        var waitAP = jActivity.MakePlayerWaitPackage(player);
                        if (waitAP != null && waitAP.targetCOM != null) MakeCOMButton(Box_FurnitureCOMs, buttonPrefab_COM, j, waitAP.targetCOM, true, jActivity.PlayerMayJoin, waitAP);
                    }
                }
                // a running movie / game session (Job_MediaSession) gets no button of its own: a participant starts a round from
                // the furniture (the activity's bound copy - Job_Activity.AppendParticipantCommandOffers), anyone joins a running
                // round through its join button (I_PlayerJoinableJob below - a walk-in through the confirm)
                else if (j is Job_PlayerCOM)
                {
                    Job_PlayerCOM jPlayer = j as Job_PlayerCOM;

                    //Debug.Log("Making Player Job ");

                    foreach (COM c in jPlayer.allusableCOMs)
                    {
                        // if (c.ParentCOM != null) continue;

                        if (c.hidden) continue;
                        if (c.comTags.Contains("dialogueOnly")) continue;
                        if (c.comTags.Contains("interaction") || c.comTags.Contains("action"))
                        {
                           // Debug.Log("Making Player COM " + c.ID);
                            MakeCOMButton(playerCOMRect.selfRect, buttonPrefab_COM, jPlayer, c, true, true);
                        }
                        else
                        {
                            Debug.Log("Aborting Player COM " + c.ID);
                        }
                    }
                }
                else if (j is Job_Sex_Group)
                {

                    Job_Sex_Group jdebug = j as Job_Sex_Group;
                    Debug.Log("Making Sex Job " + jdebug.RefID+" registeredactors "+String.Join("|", jdebug.actorRefID));
                    foreach (COM c in jdebug.allusableCOMs)
                    {
                        if (c.hidden) continue;
                        if (c.isHiddenParent || c.isHiddenChild) continue;
                        // upgrades are offered in their parent's "+" panel only (LoadUpgradeCOMPanel)
                        if (c.IsUpgrade) continue;

                        var getrect = GetGrid(c.CategoryLabel);
                        MakeCOMButton(getrect, buttonPrefab_COM, jdebug, c);
                    }

                }
                else if (j is Job_Furniture)
                {

                    // Debug.Log("Making Furniture Job ");
                    Job_Furniture jfurn = j as Job_Furniture;
                    if (jfurn.ParentRoom != null) trackedFurnitureActivityStamps[jobRef] = jfurn.ParentRoom.ActivityContextStamp(scr_System_CampaignManager.current.Player);
                    bool ownBox = jfurn.DrawsOwnBox;
                    if (ownBox) trackedFurnitureOccupancyStamps[jobRef] = jfurn.OccupancyRevision;

                    if ((j as Job_Furniture).allusableCOMs.Count > 0)
                    {
                        // a bed (owners / sleepers) or a room divider is one box per furniture, never merged (Job_Furniture.DrawsOwnBox)
                        if (jfurn.Container != null || jfurn.isContainer || ownBox)
                        {
                            // a divider the player is not inside: the divider box in the divider grid (when wired)
                            bool outsideDivider = IsOutsideDividerBox(jfurn);
                            furnitureBoxOutsideDivider[jobRef] = outsideDivider;
                            scr_IndividualCOMBox newScript = Instantiate(outsideDivider ? prefab_DividerCOMBox : prefab_IndividualCOMBox);
                            newScript.title.text = jfurn.DisplayName;


                            RectTransform newRect = newScript.GetComponent<RectTransform>();
                            newRect.SetParent(outsideDivider ? Box_DividerCOMsList : Box_FurnitureCOMsList, false);
                            List<string> debugLogger = null;
                            List<string> coms = new List<string>();
                            foreach (var ap in j.MakePackages(scr_System_CampaignManager.current.Player, true, false, true, null, debugLogger))
                            {
                                coms.Add(ap.targetCOM.DisplayName());
                                MakeCOMButton(newScript.list, buttonPrefab_COM, j, ap.targetCOM, true, false, ap);
                            }
                            //Debug.Log($"Log AvailablePackages [{String.Join("|",coms)}]\n{String.Join("\n",debugLogger)}");
                            furnitureRectList.Add(jfurn.RefID, newScript);
                            furnitureBoxAdded = true;
                        }
                        else
                        {
                            bool debug = false;
                            List<string> ss = new List<string>();
                            List<string> ss2 = new List<string>();

                            foreach (var ap in j.MakePackages(scr_System_CampaignManager.current.Player,true, false, true, null, debug ? ss : null))
                            {
                                var refid = MakeCOMButton(Box_FurnitureCOMs, buttonPrefab_COM, j, ap.targetCOM, ap.targetCOM.COMRepeat, false, ap);
                                if (debug) ss2.Add($"{ap.targetCOM.ID} --> {refid}");
                            }
                            if (debug) Debug.Log($"debug for furniture {jfurn.ParentInstance.DisplayName}:\n{String.Join("\n", ss)}\nRefs:\n{String.Join("\n", ss2)}");
                        }
                    }

                    /// use a different method
                    /*
                    foreach (var ap in j.JoinablePackages(0))
                    {
                        MakeCOMButton(Box_FurnitureCOMs, buttonPrefab_COM, ap,false, false);
                    }*/
                }
            }
            /*
            else
            {
                //Debug.Log(jobRef+" already tracked");
                if(j is Job_Furniture)
                {
                    foreach (var ap in j.JoinablePackages(0))
                    {
                        MakeCOMButton(Box_FurnitureCOMs, buttonPrefab_COM, ap, true, false);
                    }
                }
           
            } */
        }

        //unload all joinable
        for(int i = joinableAPTracker.Count -1; i >= 0; i--)
        {
            var validator = joinableAPTracker[i];
            DestroyCOMButtonByOptionID(validator.text.optionID);
            //Debug.Log("Destroy button!");
        }
        joinableAPTracker.Clear();

        for (int i = trackedJobRefs.Count - 1; i >= 0; i--)
        {
            if (!tempList.Contains(trackedJobRefs[i]))
            {
                DestroyCOMButton(trackedJobRefs[i]);
                trackedActivityPhases.Remove(trackedJobRefs[i]);
                trackedFurnitureActivityStamps.Remove(trackedJobRefs[i]);
                trackedFurnitureOccupancyStamps.Remove(trackedJobRefs[i]);
                if (furnitureRectList.ContainsKey(trackedJobRefs[i])) DestroyCOMBox(trackedJobRefs[i]);

                foreach (KeyValuePair<string, Dictionary<int, bool>> kvp in forbidCOMRepeatList)
                {
                    if (kvp.Value.ContainsKey(trackedJobRefs[i])) kvp.Value.Remove(trackedJobRefs[i]);
                }
                trackedJobRefs.RemoveAt(i);
            }
            else
            {
                var j = scr_System_CampaignManager.current.FindJobInstanceByID(trackedJobRefs[i]);
                if (j is Job_Furniture)
                {
                    Job_Furniture jfurn = j as Job_Furniture;
                    if (jfurn != null && jfurn.allusableCOMs.Count > 0 && !jfurn.isContainer && jfurn.Container == null)
                    {
                        foreach (var ap in j.JoinablePackages(0))
                        {
                            if (scr_System_CentralControl.current.LogPrefs.DLog_CurrentRoomJob) Debug.Log($"package comID {ap.targetCOM.ID} actors {String.Join("|", ap.actorRefs)} remaining {ap.Duration} jobref {ap.job.RefID}");
                            TrackJoinableAP(ap);
                        }
                        /*
                        var packages = (j as Job_Furniture).MakePackagesJoinable(scr_System_CampaignManager.current.Player);
                        if (packages.Count > 1) Debug.Log($"Adding {packages.Count} button!");
                        foreach (var ap in packages)
                        {
                            joinableAPTracker.Add( MakeCOMButton(Box_FurnitureCOMs, buttonPrefab_COM, ap, true, true));

                        }*/
                    }
                }
                else if (j is I_PlayerJoinableJob)
                {
                    foreach (var ap in j.JoinablePackages(0))
                    {
                        TrackJoinableAP(ap);
                    }
                }
            }
        }


        if (furnitureBoxAdded) SortFurnitureBoxesByJobID();

        if (scr_System_CentralControl.current.LogPrefs.DLog_CurrentRoomJob)
        {
            string s2 = "Current Jobs in room: \n";
            foreach (var job in scr_System_CampaignManager.current.CurrentRoom.Jobs)
            {
                if (job is Job_Furniture) continue;
                s2 += "[" + job.RefID + "]:";
                foreach (COM c in job.allusableCOMs)
                {
                    s2 += c.ID + " ";
                }
                s2 += "]\n";
            }

            string s = "Current furniture in room: \n";
            foreach (var furniture in scr_System_CampaignManager.current.CurrentRoom.Furnitures)
            {
                s += "[" + furniture.DisplayName +"|"+furniture.JobGiver.RefID+ "]:";
                if (furniture.JobGiver != null)
                {
                    foreach (COM c in furniture.JobGiver.allusableCOMs) s += c.ID + " ";
                }
                s += "]\n";
            }
            Debug.Log(s2 +"\n"+s);


        }
    }

    private void SortFurnitureBoxesByJobID()
    {
        if (furnitureRectList.Count <= 1) return;

        sortedFurnitureBoxRefs.Clear();
        foreach (var jobRef in furnitureRectList.Keys) sortedFurnitureBoxRefs.Add(jobRef);
        sortedFurnitureBoxRefs.Sort();

        for (int i = 0; i < sortedFurnitureBoxRefs.Count; i++)
        {
            var box = furnitureRectList[sortedFurnitureBoxRefs[i]];
            if (box != null) box.transform.SetAsLastSibling();
        }
        sortedFurnitureBoxRefs.Clear();
    }

    public List<ButtonValidator_validateAP> joinableAPTracker = new List<ButtonValidator_validateAP>();
    private void DestroyCOMBox(int jobRef)
    {
        RectTransform rect = furnitureRectList[jobRef].GetComponent<RectTransform>();
        furnitureRectList.Remove(jobRef);
        furnitureBoxOutsideDivider.Remove(jobRef);
        DestroyImmediate(rect.gameObject);
    }

    Dictionary<string, Dictionary<int, bool>> forbidCOMRepeatList = new Dictionary<string, Dictionary<int, bool>>();
    public bool COMRepeat_Get(string comID, int jobID, bool value)
    {
        if (!forbidCOMRepeatList.ContainsKey(comID)) return true;
        if (!forbidCOMRepeatList[comID].ContainsKey(jobID)) return true;

        bool returnValue = false;

        List<int> keysList = forbidCOMRepeatList[comID].Keys.ToList();
        for (int i = 0; i < keysList.Count; i++)
        {
            if (returnValue) break;
            if (forbidCOMRepeatList[comID][keysList[i]]) returnValue = (keysList[i] == jobID);
        }

        forbidCOMRepeatList[comID][jobID] = value;

        if (returnValue) return returnValue;
        else return keysList[keysList.Count - 1] == jobID;
    }
    public void COMRepeat_Register(string comID, int jobID)
    {
        if (!forbidCOMRepeatList.ContainsKey(comID)) forbidCOMRepeatList.Add(comID, new Dictionary<int, bool>());
        if (!forbidCOMRepeatList[comID].ContainsKey(jobID)) forbidCOMRepeatList[comID].Add(jobID, false);
        //Debug.Log("COMREPEAT registering COM[" + comID + "] from job[" + jobID + "]"+forbidCOMRepeatListContent);
    }

    public string forbidCOMRepeatListContent { get
        {
            string s = "";
            foreach(KeyValuePair<string, Dictionary<int, bool>> kvp in forbidCOMRepeatList)
            {
                s += "\n[" + kvp.Key + "] -";
                foreach (KeyValuePair<int, bool> kkvp in kvp.Value) s += " " + kkvp.Key + "|" + kkvp.Value;
            }
            return s; 
        } }
    public void COMRepeat_Reset()
    {
        foreach (var kvp in forbidCOMRepeatList.Keys.ToList())
        {
            foreach(var kkvp in forbidCOMRepeatList[kvp].Keys.ToList())
            {
                forbidCOMRepeatList[kvp][kkvp] = false;
            }
        }
    }

    private void ChangeCurrentTab(COMTabs tab)
    {
        if (scr_System_CampaignManager.current.displaySex)
        {
            currentTab = COMTabs.Sex;
        }
        else
        {
            currentTab = tab;
        }
        RefreshTitle();
    }

    protected bool ValidateCOMByTags(COM com, out int index)
    {
        if (com.comTags.Contains("debugOnly") && !scr_System_CampaignManager.current.DebugMode)
        {
            index = 11;
            return false;
        }
        if (com.comTags.Contains("initSex") || com.comTags.Contains("endSex"))
        {
            index = 1;
            return scr_System_CampaignManager.current.displaySex || GetCOMFilter(COMFilter.Sex_Touch);
        }
        if ((com.comTags.Contains("sex") || com.comTags.Contains("sexOnly")) && !scr_System_CampaignManager.current.displaySex) 
        {
            index = 2;
            return false;
        }
        // Use [toy] folder leaves (toy acts, lube, fitting a carried sex toy) only listed during sex, like sexOnly insertion routes
        if (!scr_System_CampaignManager.current.displaySex
            && (com is COM_SexToy || com is COM_LubeToy
                || (com is COM_UseBodyEquipment eqCOM && OutfitUtility.IsSexToy(eqCOM.InnerItem))))
        {
            index = 2;
            return false;
        }
        if (com.comTags.Contains("service") && !GetCOMFilter(COMFilter.Sex_Service))
        {
            index = 3;
            return false;
        }
        if (com.comTags.Contains("vagina") && !GetCOMFilter(COMFilter.Sex_Vaginal))
        {
            index = 4;
            return false;
        }
        if (com.comTags.Contains("anus") && !GetCOMFilter(COMFilter.Sex_Anal))
        {
            index = 5;
            return false;
        }
        if (com.comTags.Contains("oral") && !GetCOMFilter(COMFilter.Sex_Oral))
        {
            index = 6;
            return false;
        }
        if (com.comTags.Contains("breast") && !GetCOMFilter(COMFilter.Sex_Breast))
        {
            index = 7;
            return false;
        }
        if (com.comTags.Contains("furniture") && !GetCOMFilter(COMFilter.Act_Room))
        {
            index = 8;
            return false;
        }

        if (com.comTags.Contains("touch") && !GetCOMFilter(COMFilter.Sex_Touch))
        {
            index = 9;
            return false;
        }
        if ((com.comTags.Contains("touch") || com.comTags.Contains("massage") || com.comTags.Contains("service")
            || com.comTags.Contains("interaction") || com.comTags.Contains("ingestItem"))
            && scr_System_CampaignManager.current.displaySex && !com.AllowDuringSex)
        {
            index = 10;
            return false;
        }
        if (com is COM_Folder && com.childCOMs.Count > 0)
        {
            bool anyChildVisible = false;
            for (int c = 0; c < com.childCOMs.Count; c++)
            {
                if (ValidateCOMByTags(com.childCOMs[c], out _)) { anyChildVisible = true; break; }
            }
            if (!anyChildVisible)
            {
                index = 12;
                return false;
            }
        }
        index = 0;
        return true ;
    }

    /// <summary>
    /// returns optionID
    /// </summary>
    /// <param name="parent"></param>
    /// <param name="prefab"></param>
    /// <param name="job"></param>
    /// <param name="com"></param>
    /// <param name="comRepeat"></param>
    /// <param name="hidingOverride"></param>
    /// <param name="ap"></param>
    /// <returns></returns>
    private int MakeCOMButton(RectTransform parent, RectTransform prefab, Job job, COM com, bool comRepeat = false, bool hidingOverride = false, ActionPackage ap = null, string suffix = "", bool allowChildPanel = true)
    {
        var key = $"|jobRef|{(job == null ? "" : job.RefID)}|comID|{(com == null ? "" : com.ID)}|doers|{(ap == null ? "" : ap.DoerRefs.Sum().ToString())}|suffix|{suffix}";
        if (!indexCOM.ContainsKey(key))
        {
            int hash = AssertUniqueHash( job.RefID + com.GetHashCode() + (ap != null ? ap.DoerRefs.Sum() : 0));
            if (!comRepeat)
            {
                //Debug.Log("registering comRepeat button for " + com.ID);
                COMRepeat_Register(com.ID, job.RefID);
            }

            if (buttonsByID.ContainsKey(hash))
            {
                int previousJob = (validatorsByID[hash] as ButtonValidator_validateCOM).ChangeValidatorReference(job, job.RefID);
                var tempList = indexCOM.Keys.ToList();
                var removeList = tempList.FindAll(x => x.Contains("|jobRef|" + previousJob + "|comID|" + com.ID));
                foreach (var i in removeList) indexCOM.Remove(i);
               // indexCOM.Remove(previousJob + "|" + com.ID + "|" + ap.DoerRefs.Sum().ToString());
                indexCOM.Add(key, buttonsByID[hash].optionID);
                return buttonsByID[hash].optionID;
            }
            else
            {
                RectTransform r = Instantiate(prefab);
                r.SetParent(parent, false);
                scr_SelectableText comp = r.GetComponent<scr_SelectableText>();

                if (ap != null) comp.Initialize(this, new ButtonValidator_validateCOM(this, ap, comp, comRepeat, hidingOverride, allowChildPanel));
                else comp.Initialize(this, new ButtonValidator_validateCOM(this, job.RefID, com.ID, comp, comRepeat, hidingOverride, allowChildPanel));
                comp.linkText = com.tooltipID;
                comp.SetText(com.displayName);

                comp.optionID = hash;
                comp.showBrackets = true;

                buttonsByID.Add(comp.optionID, comp);
                validatorsByID.Add(comp.optionID, comp.Validator);

                comp.Validate();

                indexCOM.Add(key, comp.optionID);
                return comp.optionID;
            }
        }
        else
        {
            Debug.LogError($"indexCOM contains key {key}, skipped");
        }
        return -1;
    }

    /// <summary>
    /// Hover-tooltip link of a command button: the command's tooltip key, or - when the command fills placeholders in it
    /// (generated item commands: $name$ = the item) - the filled text itself, which the hover shows as is.
    /// </summary>
    static string ResolveTargetTokens(string text, ActionPackage package)
    {
        if (package == null || string.IsNullOrEmpty(text) || (!text.Contains("$target$") && !text.Contains("$targetname$")))
            return text;
        var t = (package.receiver != null && package.receiver.Count > 0) ? package.receiver[0]
            : (package.doer != null && package.doer.Count > 0 ? package.doer[0] : null);
        return t != null ? text.Replace("$target$", t.FirstName).Replace("$targetname$", t.FirstName) : text;
    }

    static string ResolvedTooltipLink(COM com, string current, ActionPackage package = null)
    {
        if (com == null) return current;
        string key = com.tooltipID;
        string text = LocalizeDictionary.QueryThenParse(key);
        string resolved = ResolveTargetTokens(com.Replace(text), package);
        return resolved != text ? resolved : key;
    }

    private ButtonValidator_validateAP MakeCOMButton(RectTransform parent, RectTransform prefab, ActionPackage ap, bool comRepeat = false, bool hidingOverride = false)
    {
        /*
        take in AP by reference. 
        during validation, make copy of said AP and revalidate
        during execution, modify original AP and send request
        -> above 2 made inside buttonvalidator
        */
        var com = ap.targetCOM;
        var job = ap.job;
        if (job == null || com == null) 
        {
           // Debug.Log("AP " + ap.DisplayName + " makeCOMButton Error, exiting");
            return null;
        }
        ButtonValidator_validateAP validator = null;
        var key = "|jobRef|"+ (job == null ? "": job.RefID) + "|comID|" + (com == null? "": com.ID) + "|doers|" + ap.DoerRefs.Sum().ToString();
        if (!indexCOM.ContainsKey(key))
        {
            //Debug.Log("AP validator making AP with key ["+key+"]");
            int hash = AssertUniqueHash(job.RefID + com.GetHashCode() + ap.DoerRefs.Sum());
            if (!comRepeat) COMRepeat_Register(com.ID, job.RefID);
            
            RectTransform r = Instantiate(prefab);
            r.SetParent(parent, false);
            scr_SelectableText comp = r.GetComponent<scr_SelectableText>();

            comp.Initialize(this, new ButtonValidator_validateAP(this, ap, comp, comRepeat, hidingOverride));
            comp.linkText = com.tooltipID;
            comp.SetText(com.displayName);

            comp.optionID = hash;
            comp.showBrackets = true;

            buttonsByID.Add(comp.optionID, comp);
            validatorsByID.Add(comp.optionID, comp.Validator);
            validator = comp.Validator as ButtonValidator_validateAP;
            comp.Validate();

            indexCOM.Add(key, comp.optionID);
        
        }
        else if (validatorsByID.ContainsKey(indexCOM[key]) && (validatorsByID[indexCOM[key]] as ButtonValidator_validateAP) != null)
        {
            //Debug.Log("AP validator remaking AP validator by injection");
            validator = validatorsByID[indexCOM[key]] as ButtonValidator_validateAP;
            validator.RemakePackage(ap);
        }
        else Debug.LogError("AP validator remaking AP non unique key ["+key+"], failed validator injection");

        return validator;
    }

    private void DestroyCOMButton(int jobRef)
    {
        List<string> removeList = new List<string>();

        foreach(string key in indexCOM.Keys)
        {
            if (key.Contains("|jobRef|" + jobRef + "|")) removeList.Add(key);
        }
        foreach (var kvp in removeList)
        {
            scr_SelectableText text = buttonsByID[indexCOM[kvp]];
            buttonsByID.Remove(indexCOM[kvp]);
            ButtonValidator validator = validatorsByID[indexCOM[kvp]];
            validatorsByID.Remove(indexCOM[kvp]);

            UntrackJoinableAP(validator);
            validator.Destroy();
            text.gameObject.SetActive(false);
            Destroy(text.gameObject);
            indexCOM.Remove(kvp);
        }
    }

    /// <summary>Makes ap's join button and tracks it (joinableAPTracker); no button made is an error, logged - never a null entry.</summary>
    void TrackJoinableAP(ActionPackage ap)
    {
        var validator = MakeCOMButton(Box_FurnitureCOMs, buttonPrefab_COM, ap, true, true);
        if (validator == null)
        {
            Debug.LogError($"join button not made for package {ap?.DisplayName} (job {ap?.job?.RefID.ToString() ?? "null"}, COM {ap?.targetCOM?.ID ?? "null"})");
            return;
        }
        joinableAPTracker.Add(validator);
    }

    /// <summary>A destroyed join button leaves joinableAPTracker with it - the job's buttons share its key (DestroyCOMButton), so a furniture rebuild destroys its join buttons too.</summary>
    void UntrackJoinableAP(ButtonValidator validator)
    {
        if (validator is ButtonValidator_validateAP joinable) joinableAPTracker.Remove(joinable);
    }

    private void DestroyCOMButtonByOptionID(int optionID)
    {
        string matchKey = null;
        foreach (var kvp in indexCOM)
        {
            if (kvp.Value == optionID) { matchKey = kvp.Key; break; }
        }
        if (matchKey == null || !buttonsByID.ContainsKey(optionID)) return;

        scr_SelectableText text = buttonsByID[optionID];
        buttonsByID.Remove(optionID);
        ButtonValidator validator = validatorsByID[optionID];
        validatorsByID.Remove(optionID);

        UntrackJoinableAP(validator);
        validator.Destroy();
        text.gameObject.SetActive(false);
        Destroy(text.gameObject);
        indexCOM.Remove(matchKey);
    }


    public class ButtonValidator_validateAP : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        int jobRefID;
        string comID;

        public scr_SelectableText text;

        COM com 
        { 
            get { 
                if (job == null) return null;
                return scr_System_Serializer.current.MasterList.COMs.GetByID(comID);
            } 
        }
        Job job { get { return scr_System_CampaignManager.current.FindJobInstanceByID(jobRefID); } }

        ActionPackage package_cache = null;
        ActionPackage package
        {
            get
            {
                if (package_cache == null) RemakePackage();
                return package_cache;
            }
        }



        public ActionPackage cachedAP = null;
        bool hidingOverride = false;

        bool COMRepeat;

        public ButtonValidator_validateAP(scr_Menu parent, ActionPackage AP, scr_SelectableText text, bool COMRepeat = false, bool hidingOverride = false):base(parent)
        {
            this.parent = parent as scr_panel_COMmanager;
            this.jobRefID = AP.job.RefID;
            this.comID = AP.targetCOM.ID;
            this.text = text;
            this.COMRepeat = COMRepeat;
            this.hidingOverride = hidingOverride;
            RemakePackage(AP);

            this.noValidate = true;
        }
        
        public void RemakePackage(ActionPackage injectAP = null)
        {
            if (injectAP != null) this.cachedAP = injectAP;
            if (cachedAP == null) this.package_cache = null;
            else this.package_cache = cachedAP.Copy();

        }

        public override bool IsButtonValid()
        {
            bool returnVal = true;
            bool display = true;
            
            package_cache = null;

            if (package == null || package.Duration < 1)
            {
                text.gameObject.SetActive(false);
                return false;
            }
            else if (!job.ExecutingPackages.Contains(cachedAP))
            {
                tooltip = "AP no longer exist in job";
                text.gameObject.SetActive(false);
                return false;

            }

            if (scr_System_CampaignManager.current.DebugMode) tooltip = $"parentJob {this.job.DisplayName} refID {this.job.RefID}\ntags: {String.Join(" ", package.ComTags)}{(package.targetCOM == null?"\n":$"\ncommand AC {package.targetCOM.baseAcceptanceValue}\n")}";
            else tooltip = "";
            
            if (!parent.ValidateCOMByTags(com, out var index))
            {
                returnVal = false;
                tooltip += $"package did not pass external validation {index}";
                //this.text.gameObject.SetActive(false);
                display = false;
            }
            else
            {
                if (!com.ValidateJob(job, out var msg))
                {
                    returnVal = false;
                    tooltip += package.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_comInvalid"))
                        .Replace("$tooltips$", String.Join("\n", msg));
                }
                else
                {
                    if (package is ActionPackage_Sex)
                    {
                        //Debug.Log("package apsex");
                        if (scr_System_CampaignManager.current.displaySex) package.ResetRequest(parent.SexComDoers, parent.SexComReceivers, 0);// (package as ActionPackage_Sex).ReInitializeCOM(job, com, parent.SexComDoers, parent.SexComReceivers, 0, false);
                        else package.ResetRequest(new List<int>() { scr_System_CampaignManager.current.Player.RefID }, scr_System_CampaignManager.current.CurrentTargetRef > 0 ? new List<int>() { job.targetActorRef } : new List<int>(), 0);//(package as ActionPackage_Sex).ReInitializeCOM(job, com, new List<int>() { scr_System_CampaignManager.current.Player.RefID },
                                                                                                                                                                                                                                              //scr_System_CampaignManager.current.CurrentTargetRef > 0 ? new List<int>() { job.targetActorRef } : new List<int>() { }, 0, false);
                    }
                    else if (package is ActionPackage_Interaction || package is ActionPackage_ProductionOrder || package is ActionPackage_ItemUse)
                    {
                        // an activity package: rebuilt from the running package each time - the player plus the companions it
                        // can take as well (Job_Activity.CompanionsFor), each answering for themselves once joined
                        bool activityPackage = package.IsBoundActivityPackage;
                        var doers = new List<int>(activityPackage ? cachedAP.DoerRefs : package.DoerRefs);
                        var receivers = new List<int>(activityPackage ? cachedAP.ReceiverRefs : package.ReceiverRefs);
                        List<int> targets = new List<int>();
                        // joinAlone: the player joins by themselves (see OnClickButton)
                        bool joinAlone = (package.targetCOM != null && package.targetCOM.requirements.requirement.joinAlone) || activityPackage;
                        var currentref = scr_System_CampaignManager.current.CurrentTargetRef;
                        if (!joinAlone && currentref > 0 && !doers.Contains(currentref) && !receivers.Contains(currentref)) targets.Add(currentref);
                        if (!joinAlone && (package.targetCOM == null || !package.targetCOM.requirements.requirement.forbidTeammateJoin)) targets.AddRange(scr_System_CampaignManager.current.PlayerPartyMembers);
                        targets = targets.Distinct().ToList();
                        targets.Remove(0);
                        targets.RemoveAll(x => doers.Contains(x) || receivers.Contains(x));

                        if (doers.Count < 1) doers.Add(0);
                        else if (!doers.Contains(0) && !receivers.Contains(0)) receivers.Add(0);
                        if (activityPackage)
                        {
                            package.ResetRequest(new List<int>(doers), new List<int>(receivers), cachedAP.masterRef);
                            targets.AddRange(Job_Activity.CompanionsFor(package));
                        }
                        receivers.AddRange(targets);

                        package.ResetRequest(doers, receivers, cachedAP.masterRef);
                        //package.ReInitializeCOM(job, com, doers, receivers, 0, false);
                    }
                    else
                    {
                        Debug.LogError($"COMMANAGER package typecheck failed {package.DisplayName}");
                    }


                    //    tooltip += "doer[" + String.Join("|", package.DoerRefs) + "] receiver [" + String.Join("|", package.ReceiverRefs) + "]\n";
                    //text.SetText(package.DisplayName);


                    // not part of the bound activity yet: the join validates like any join (ValidateActivityCommandPolicy
                    // admits the would-be walk-in - Job_Activity.AdmitsWalkIn); clicking asks first (OnClickButton)
                    var walkIn = WalkInActivity();
                    if (!package.Validate())
                    {
                        returnVal = false;
                        package.tooltip.RemoveAll(x => x == "" || x.Length < 1);
                        if (walkIn != null && !walkIn.CanWalkIn(scr_System_CampaignManager.current.Player, cachedAP, out var walkInReason))
                            package.tooltip.Add(LocalizeDictionary.QueryThenParse(walkInReason));
                        tooltip += package.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_comInvalid"))
                            .Replace("$tooltips$", String.Join("\n", package.tooltip));
                    }
                    else if (package.ComTags.Contains("sleep") && !scr_System_CampaignManager.current.Player.canChooseSleep && !parent.GetCOMFilter(COMFilter.Debug))
                    {
                        returnVal = false;
                        tooltip += package.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_comInvalid"))
                            .Replace("$tooltips$", scr_System_CampaignManager.current.Player.GetCannotSleepTooltip());
                    }
                    else
                    {
                        tooltip += package.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip"));
                        if (walkIn != null) tooltip += "\n" + walkIn.WalkInTooltip();
                    }

                    if (job.targetActorRef != scr_System_CampaignManager.current.CurrentTargetRef)
                    {
                        returnVal = false;
                    }
                }
            }

            // the variant the player would join as a receiver may name the join from the joiner's side (COM_Variant.joinDisplayName)
            string joinName = "";
            if (!package.DoerRefs.Contains(0) && package.ReceiverRefs.Contains(0) && package.targetCOM != null
                && package.COMVariantID >= 0 && package.COMVariantID < package.targetCOM.variants.Count)
                joinName = package.targetCOM.variants[package.COMVariantID].joinDisplayName;

            text.linkText = ResolvedTooltipLink(package.targetCOM, text.linkText, package);
            if (package.DoerRefs.Contains(0)) text.SetText(package.ButtonDisplayName);
            else if (!string.IsNullOrEmpty(joinName) && package.doer.Count > 0)
                text.SetText(LocalizeDictionary.QueryThenParse(joinName).Replace("$target$", package.doer[0].FirstName));
            else
            {
                var tempList = new List<string>();
                foreach (var i in package.doer) tempList.Add(i.FirstName);
                if (tempList.Count > 1)
                {
                    text.SetText(LocalizeDictionary.QueryThenParse(package.JoinAPDescriptorKeyEX).Replace("$apName$", package.ButtonDisplayName).Replace("$target$", $"...({tempList.Count})"));
                    //tooltip += $"\nParticipating actors: {String.Join(" ", tempList)}";
                }
                else
                {
                    text.SetText(LocalizeDictionary.QueryThenParse(package.JoinAPDescriptorKey).Replace("$apName$", package.ButtonDisplayName).Replace("$target$", String.Join(" ", tempList)));
                }
            }

            if (!COMRepeat)
            {
                // tooltip += "inside comrepeat loop\n";
                bool comRepeatGet = parent.COMRepeat_Get(this.comID, job.RefID, returnVal);

                //Debug.Log("COMREPEAT Get COM[" + comID + "] from job[" + job.RefID + "] with value [" + returnVal + "] and in list [" + parent.forbidCOMRepeatList[comID][job.RefID] + "] returnValue ["+ comRepeatGet + "]" + parent.forbidCOMRepeatListContent);
                
                if (comRepeatGet) display = display && true;

                //else if (!com.HideWhenInvalid) this.text.gameObject.SetActive(true);
                else display = display && false;

            }


            if (returnVal) display = display && true;
            else if (!(com.HideWhenInvalid || hidingOverride)) display = display && true;
            else if (com.comTags.Contains("player")) display = display && true;
            else if (com.comTags.Contains("initSex") || com.comTags.Contains("endSex")) display = display && true;
            else display = display && false;

            //display = true;

            if (display) text.gameObject.SetActive(true);
            else text.gameObject.SetActive(false);


            if (display && returnVal)
            {
                //tooltip = $"{text.Text.text}\n{tooltip}";

                if (package.RequestRate * package.ResponseRate == 0)
                {
                    tooltip += $"\n{LocalizeDictionary.QueryThenParse("ui_com_disabled_autofailure_tooltip")}";
                    return false;
                }
                else if (scr_System_CampaignManager.current.DeterministicRolls
                    && package.SuccessRate < scr_System_CampaignManager.current.DeterministicThreshold
                    && !(package.IsBoundActivityPackage && package.TreatReceiverAsDoer))
                {
                    tooltip += $"\n{LocalizeDictionary.QueryThenParse("ui_com_disabled_autofailure_deterministicRolls_tooltip")}";
                    return false;
                }
            }

            return returnVal;
        }

        public override void Destroy()
        {
            this.text = null;
            this.parent = null;
        }

        /// <summary>The activity cachedAP is bound to, when the player is not part of it yet - the button is a walk-in offer (Job_Activity.RequestWalkIn).</summary>
        Job_Activity WalkInActivity()
        {
            if (cachedAP == null || cachedAP.ActivityExecutionRef < 0 || cachedAP.job is Job_Activity) return null;
            var activity = scr_System_CampaignManager.current.FindJobInstanceByID(cachedAP.ActivityExecutionRef, false) as Job_Activity;
            return activity != null && activity.IsWalkInOffer(cachedAP, scr_System_CampaignManager.current.Player) ? activity : null;
        }

        public void OnClickButton()
        {
            var txt = this.text.Text.text;
            scr_System_CentralControl.current.AutoSave();

            // not part of the activity yet: ask first - agreeing registers the player and joins this package
            var walkIn = WalkInActivity();
            if (walkIn != null)
            {
                if (walkIn.RequestWalkIn(scr_System_CampaignManager.current.Player, cachedAP)) scr_System_CampaignManager.current.FreeUpdate();
                return;
            }

            List<Character_Trainable> actors = new List<Character_Trainable>();
            actors.Add(scr_System_CampaignManager.current.Player);
            // an activity package: the player joins, then the companions it can take join too, each answering for themselves
            // (Job_Activity.JoinCompanions)
            bool activityPackage = cachedAP.IsBoundActivityPackage;
            if (!activityPackage && (cachedAP.targetCOM == null || !cachedAP.targetCOM.requirements.requirement.joinAlone))
            {
                actors.AddRange(scr_System_CampaignManager.current.party.Members);
                actors.Add(scr_System_CampaignManager.current.CurrentTarget);
            }
            actors.Remove(null);
            actors = actors.Distinct().ToList();

            //Debug.Log("Adding package to job [" + job.GetJobDescription(0) + "] with actors [" + String.Join(" ", package.actorRefs)+"], doers["+ String.Join(" ", package.DoerRefs)+"] receivers["+ String.Join(" ", package.ReceiverRefs) + "]");
            //
            /*
            cachedAP.ResetRequest(package.DoerRefs, package.ReceiverRefs, package.masterRef);
            foreach (var actor in cachedAP.actorRefs)
            {
                scr_System_CampaignManager.current.FindInstanceByID(actor).ChangeCurrentJob(job, cachedAP.targetCOM.ID);
            }
            */
            // modify cachedAP doers and receivers


            // need to reset EP. Re-request should trigger EP rebuild on next update
            if (cachedAP.JoinAP(actors) && activityPackage) Job_Activity.JoinCompanions(cachedAP);
            if (cachedAP.isPaused) scr_System_CampaignManager.current.Register(cachedAP, false);
            cachedAP.LoggedBegin = false;
            scr_System_CampaignManager.current.FreeUpdate(-1, txt);
        }
    }

    public List<comRect> managedCOMRect = new List<comRect>();

    public comRect playerCOMRect;
    /// <summary>
    /// Data-driven replacement for the old per-comTag if/else chain routing a COM's button into one of
    /// several fixed RectTransform fields (Box_TouchCOMs/Box_MassageCOMs/etc). Returns the selfRect of
    /// the first managedCOMRect whose Match(comtags) accepts this COM's tags, or null if none do (in
    /// which case, same as before, no button is created for it). Sex COMs never reach this - Job_Sex_Group
    /// still routes via GetGrid/labelGrid, untouched.
    /// </summary>
    RectTransform GetManagedCOMRect(List<string> comtags)
    {
        foreach (var r in managedCOMRect)
        {
            if (r != null && r.Match(comtags)) return r.selfRect;
        }
        return null;
    }

    public class ButtonValidator_validateCOM : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        int jobRefID;
        int jobRefIDOverride = -1;
        string comID;

        scr_SelectableText text;

        COM com
        {
            get {
                if (job == null) return null;
                return scr_System_Serializer.current.MasterList.COMs.GetByID(comID);
            }
        }
        /// <summary>
        /// jobRefID is the button's permanent original job (e.g. the target's Job_CharaCOM), never
        /// overwritten. jobRefIDOverride is a transient redirect (e.g. an active sex job) applied on top
        /// via ChangeValidatorOverrideReference - tried first, but if that job no longer exists (sex job
        /// ended/disposed) it's cleared and jobRefID is used instead. If jobRefID is also gone, this
        /// returns null and callers treat the button as invalid.
        /// </summary>
        Job job
        {
            get
            {
                if (jobRefIDOverride != -1)
                {
                    var overrideJob = scr_System_CampaignManager.current.FindJobInstanceByID(jobRefIDOverride, false);
                    if (overrideJob != null) return overrideJob;
                    jobRefIDOverride = -1;
                }
                return scr_System_CampaignManager.current.FindJobInstanceByID(jobRefID);
            }
        }

        ActionPackage package_cache = null;
        ActionPackage package
        {
            get
            {
                if (package_cache == null) package_cache = RemakePackage();
                return package_cache;
            }
        }

        List<int> cachedDoers = new List<int>(), cachedReceivers = new List<int>();
        bool hidingOverride = false;

        bool COMRepeat;

        ActionPackage innerAP = null;
        bool allowChildPanel = true;

        public ButtonValidator_validateCOM(scr_Menu parent, ActionPackage AP, scr_SelectableText text, bool COMRepeat = false, bool hidingOverride = false, bool allowChildPanel = true) :base(parent)
        {
            innerAP = AP;
            this.parent = parent as scr_panel_COMmanager;
            this.package_cache = RemakePackage();
            this.jobRefID = AP.job.RefID;
            this.comID = AP.targetCOM.ID;
            this.text = text;
            this.COMRepeat = COMRepeat;
            this.hidingOverride = hidingOverride;
            this.allowChildPanel = allowChildPanel;

            this.noValidate = true;
        }
        public ButtonValidator_validateCOM(scr_Menu parent, int jobRefID, string comID, scr_SelectableText text, bool COMRepeat = false, bool hidingOverride = false, bool allowChildPanel = true) : base(parent)
        {
            this.parent = parent as scr_panel_COMmanager;
            this.jobRefID = jobRefID;
            this.comID = comID;
            this.text = text;
            this.COMRepeat = COMRepeat;
            this.hidingOverride = hidingOverride;
            this.allowChildPanel = allowChildPanel;

            this.noValidate = true;
        }


        private ActionPackage RemakePackage()
        {
            // if (com == null) return null;

            var injectAP = innerAP;
            if (innerAP is ActionPackage_ActivityWait && innerAP.job is Job_Activity activity)
            {
                // The same tracked visit can move between rooms without recreating its button.
                injectAP = activity.MakePlayerWaitPackage(scr_System_CampaignManager.current.Player);
            }
            // a package made by the job (e.g. a media session round) remakes as a plain copy: the copy keeps the activity
            // binding (Copy) the bound furniture offer carries
            else if (innerAP != null)
            {
                injectAP = innerAP.Copy();
            }
            else if (com != null)
            {
                if ((com.ActionPackageClass == "ActionPackage_Sex" || com.ActionPackageClass == "ActionPackage_ItemSex") && com is COM_Sex)
                {
                    injectAP = com.MakePackage(job, parent.SexComDoers, parent.SexComReceivers, 0);
                }
                else if (!com.comTags.Contains("furniture"))
                {
                    List<int> targets = new List<int>() { job.targetActorRef };
                    targets = targets.Distinct().ToList();
                    injectAP = com.MakePackage(job, new List<int>() { scr_System_CampaignManager.current.Player.RefID }, targets, 0);
                }
                else
                {
                    Debug.LogError($"remake package called on invalid AP on com {com.ID}");
                }
            }

            if (injectAP != null)
            {
                cachedDoers = new List<int>(injectAP.DoerRefs);
                cachedReceivers = new List<int>(injectAP.ReceiverRefs);
            }
            else
            {
                cachedDoers.Clear();
                cachedReceivers.Clear();
            }

            return injectAP;
        }

        /// <summary>
        /// return previous jobRefID
        /// </summary>
        /// <param name="job"></param>
        /// <param name="jobRef"></param>
        public int ChangeValidatorReference(Job job, int jobRef)
        {
            int previous = jobRefID;
            this.jobRefID = jobRef;
            return previous;
        }
        public void ChangeValidatorOverrideReference(Job job, int jobRef)
        {
            this.jobRefIDOverride = jobRef;
        }

        bool returnVal = true;
        bool display = true;
        public override bool IsButtonValid()
        {
            returnVal = true;
            //returnVal = returnVal && (com != null) && (com.IsActorValid(0, scr_System_CampaignManager.current.CurrentTarget));
            display = true;
            //if (com.comTags.Contains("sex") && )
            if (!parent.gameObject.activeInHierarchy) return false;
            if (package == null)
            {
                Debug.LogError("COMVALIDATOR ISBUTTON VALID ERROR PACKAGE NULL");
                return false;
            }

            if (job == null)
            {
                // both jobRefIDOverride (e.g. a sex job) and the original jobRefID are gone - nothing
                // left to fall back to, so this button is invalid.
                returnVal = false;
                tooltip = "job null";
                return false;
            }

            if (package.IsSexSceneEntry)
            {
                var campaign = scr_System_CampaignManager.current;
                var player = campaign.Player;
                var target = campaign.CurrentTarget;
                var room = campaign.Map.FindRoomByChara(player.RefID);
                bool occupied = campaign.FindSexJobForViewer(player) != null;
                var receivers = new List<int>();
                if (target != null && target.RefID != player.RefID) receivers.Add(target.RefID);
                // Only free-room starts retain the legacy party defaults; joins always use the selected pair.
                if (!occupied && !com.requirements.requirement.joinAlone
                    && !com.requirements.requirement.forbidTeammateJoin)
                    receivers.AddRange(campaign.PlayerPartyMembers);
                if (!occupied && com.requirements.requirement.joinAlone) receivers.Clear();
                receivers = receivers.Where(actor => actor != player.RefID).Distinct().ToList();
                package.ResetRequest(new List<int> { player.RefID }, receivers, player.RefID);
                package.SetRoom(room);
            }

            tooltip = "";

            if (!package.IsSexSceneEntry && package is ActionPackage_Sex)
            {
                if (scr_System_CampaignManager.current.displaySex) package.ResetRequest(parent.SexComDoers, parent.SexComReceivers, 0);
                else package.ResetRequest(new List<int>() { scr_System_CampaignManager.current.Player.RefID }, scr_System_CampaignManager.current.CurrentTargetRef > 0 ? new List<int>() { job.targetActorRef } : new List<int>() { }, 0);
            }

            if (!com.isValid)
            {
                // Generator COM with zero currently-generated children (e.g. no item in the game
                // matches its itemTag/route) - unconditionally hidden via the existing hidingOverride
                // mechanism, regardless of this COM's own HideWhenInvalid setting.
                returnVal = false;
                display = false;
                tooltip += "command has GenerateCOM but no currently generated children";
            }
            else if (!parent.ValidateCOMByTags(com, out var index))
            {
                returnVal = false;
                tooltip += $"package did not pass external validation {index}";
                //this.text.gameObject.SetActive(false);
                display = false;
            }
            else if ((com.GenerateCOM != null || com is COM_Folder) && !job.AnyComPassesFactionOrInventoryCheck(com.childCOMs, package))
            {
                // Children exist structurally, but none currently pass faction/inventory check (e.g. no
                // item in a reachable faction right now) - invalid, but respects this COM's own
                // HideWhenInvalid setting (no hidingOverride) rather than forcing a hide.
                returnVal = false;
                tooltip += "command has children but none currently pass faction/inventory check";
                if (com is COM_Folder && !scr_System_CampaignManager.current.displaySex && com.childCOMs.Count > 0
                    && com.childCOMs.TrueForAll(c => c.comTags.Contains("sexOnly") || (c is COM_UseBodyEquipment eq && eq.sexOnlyWhenBorrowed)))
                {
                    display = false;
                }
            }
            else
            {
                if (!com.ValidateJob(job, out var msg))
                {
                    returnVal = false;
                    tooltip += package.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_comInvalid")).Replace("$tooltips$", String.Join("\n", msg));
                }
                else
                {
                    if (!package.IsSexSceneEntry && package is ActionPackage_Sex && !(job is Job_Sex_Group)
                        && parent.TryOverrideForActiveSex(package, scr_System_CampaignManager.current.FindInstanceByID(job.targetActorRef)))
                    {
                        // a sex act from an item folder (Use [toy]) opened on the interaction job: validated in the player's
                        // sex scene like the folder's other allowedDuringSex leaves, so the scene rules (auto-undress) apply
                        if (com.childCOMs.Count < 1) ChangeValidatorOverrideReference(parent.currentSexJob, parent.currentSexJob.RefID);
                    }
                    else if (!package.IsSexSceneEntry && package is ActionPackage_Sex)
                    {
                        //Debug.Log("package apsex");
                        // the override's sex job ended: back on the button's own job
                        if (package.job != job && !(job is Job_Sex_Group)) package.ReEstablishParent(job);
                        if (scr_System_CampaignManager.current.displaySex) package.ResetRequest(parent.SexComDoers, parent.SexComReceivers, 0);// (package as ActionPackage_Sex).ReInitializeCOM(job, com, parent.SexComDoers, parent.SexComReceivers, 0, false);
                        else
                        {
                            package.ResetRequest(new List<int>() { scr_System_CampaignManager.current.Player.RefID }, scr_System_CampaignManager.current.CurrentTargetRef > 0 ? new List<int>() { job.targetActorRef } : new List<int>() { }, 0);
                        }
                    }
                    else if (!package.IsSexSceneEntry && parent.TryOverrideForActiveSex(package, scr_System_CampaignManager.current.FindInstanceByID(job.targetActorRef)))
                    {
                        // Generator folder buttons keep their own jobRefID pointed at the original
                        // Job_CharaCOM regardless - OnClickButton() passes this.job into
                        // LoadChildCOMPanel to enumerate children, and Job_Sex_Group.allusableCOMs
                        // deliberately excludes these commands (see UpdateAllUsableCOMs). Only leaf/
                        // executable commands need their own jobRefID redirected too, so Execute() adds
                        // the package to the sex job instead of the original Job_CharaCOM.
                        if (com.childCOMs.Count < 1) ChangeValidatorOverrideReference(parent.currentSexJob, parent.currentSexJob.RefID);
                    }
                    else if (!package.IsSexSceneEntry)
                    {
                        // Resync package.job with the button's own (possibly just-fallen-back) job -
                        // ReEstablishParent is cheap/idempotent, and without this a package that was
                        // previously redirected to a sex job would keep pointing at it internally even
                        // after this.job has already fallen back to the original job.
                        if (package.job != job) package.ReEstablishParent(job);

                        var doers = new List<int>();
                        var receivers = new List<int>(cachedReceivers);
                        bool forbidInjectTarget = false;
                        List<int> targets = new List<int>();
                        if (package.targetCOM is COM_Character_Remove && job is Job_Furniture && (job as Job_Furniture).Container != null)
                        {
                            var container = (job as Job_Furniture).Container as Job_Furniture.JobContainer_Chara;
                            if (container != null)
                            {
                                targets.AddRange(container.CharaRefs);
                                forbidInjectTarget = true;
                            }
                        }
                        if (package is ActionPackage_Interaction && job is Job_CharaCOM && !package.ComTags.Contains("endSex") && !package.ComTags.Contains("initSex")) forbidInjectTarget = true;
                        // joinAlone: the player takes it by themselves - no current target / teammates added (e.g. waiting for an activity)
                        if (package.targetCOM != null && package.targetCOM.requirements.requirement.joinAlone) forbidInjectTarget = true;
                        // an activity package: the player plus the companions it can take as well (Job_Activity.CompanionsFor -
                        // each answers for themselves when it starts; the ones it can't take are released on Execute)
                        if (package.IsBoundActivityPackage)
                        {
                            forbidInjectTarget = true;
                            package.ResetRequest(new List<int>() { 0 }, new List<int>(cachedReceivers), 0);
                            targets.AddRange(Job_Activity.CompanionsFor(package));
                        }

                        var currentref = scr_System_CampaignManager.current.CurrentTargetRef;
                        if (!forbidInjectTarget && currentref > 0 && !doers.Contains(currentref) && !receivers.Contains(currentref)) targets.Add(currentref);
                        if (!forbidInjectTarget && (package.targetCOM == null || !package.targetCOM.requirements.requirement.forbidTeammateJoin)) targets.AddRange(scr_System_CampaignManager.current.PlayerPartyMembers);
                        targets = targets.Distinct().ToList();
                        targets.Remove(0);
                        targets.RemoveAll(x => doers.Contains(x) || receivers.Contains(x));

                        if (doers.Count < 1) doers.Add(0);
                        else if (!doers.Contains(0) && !receivers.Contains(0)) receivers.Add(0);
                        receivers.AddRange(targets);

                        package.ResetRequest(doers, receivers, 0);
                        // package.ReInitializeCOM(job, com, doers, receivers, 0, false);
                    }


                    if (!package.Validate())
                    {
                        returnVal = false;
                        package.tooltip.RemoveAll(x => x == "" || x.Length < 1);
                        tooltip += ResolveTargetTokens(
                            package.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_comInvalid")).Replace("$tooltips$", String.Join("\n", package.tooltip)),
                            package);
                    }
                    else if (com.GenerateAP != null && allowChildPanel && !HasValidGeneratedPackage())
                    {
                        // GenerateAP folder (e.g. getmeal) that is valid itself (its own requirements - meal hour - passed above)
                        // but none of whose packages would be valid in the child panel - each package's own reason shows there
                        returnVal = false;
                        tooltip += package.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_comInvalid")).Replace("$tooltips$", LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_noValidChild"));
                    }/*
                    else if (job is Job_Furniture && job.ExecutingPackages.FindAll(x=>!x.isTemporaryAP).Count >= 0)
                    {
                        returnVal = false;
                        tooltip += "target furniture cannot accept new packages\n";
                    }*/
                    else if (package.ComTags.Contains("sleep") && !scr_System_CampaignManager.current.Player.canChooseSleep && !parent.GetCOMFilter(COMFilter.Debug))
                    {
                        returnVal = false;
                        tooltip += package.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_comInvalid"))
                            .Replace("$tooltips$", scr_System_CampaignManager.current.Player.GetCannotSleepTooltip());
                    }
                    else
                    {
                        returnVal = returnVal && true;
                        tooltip += package.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip"));
                        // sex scene: what the act takes off first (Plan_SexAutoUndress.md)
                        var autoUndress = package.AutoUndressPreview;
                        if (autoUndress.Length > 0) tooltip += "\n" + autoUndress;

                        var conflicts = job.GetConflictPackages(package);

                        if (conflicts.Count > 0)
                        {
                            var names = new List<string>();
                            foreach (var cf in conflicts)
                            {
                                names.Add(cf.DisplayName);
                            }
                            tooltip += $"\n\n{LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_conflictAP").Replace("$names$", String.Join(" ", names))}";
                        }
                    }

                    if (job.targetActorRef != scr_System_CampaignManager.current.CurrentTargetRef) returnVal = false;
                }
            }

            // written after the validation: the job the package was validated in (a sex-scene redirect happens above)
            if (scr_System_CampaignManager.current.DebugMode)
            {
                var pj = package.job ?? job;
                tooltip = $"parentJob {pj.DisplayName} refID {pj.RefID}{(this.jobRefID != pj.RefID ? " (button job " + this.jobRefID + ")" : "")}"
                    + $"{(package.AutoUndressPass ? " autoUndress" : "")}\ntags: {String.Join(" ", package.ComTags)}"
                    + $"{(package.targetCOM == null ? "\n" : $"\ncommand AC {package.targetCOM.baseAcceptanceValue}\n")}" + tooltip;
            }

            if (package.IsSexSceneEntry)
            {
                var campaign = scr_System_CampaignManager.current;
                var room = campaign.Map.FindRoomByChara(campaign.Player.RefID);
                bool occupied = campaign.FindSexJobForViewer(campaign.Player) != null;
                tooltip += "\n" + LocalizeDictionary.QueryThenParse(occupied || package.JoinsExistingSexScene
                    ? "ui_sexEntry_joinTooltip" : "ui_sexEntry_startTooltip");
                if (!COM.TryResolveSexSceneEntry(room,
                    package.DoerRefs.Select(actor => campaign.FindInstanceByID(actor)).ToList(),
                    package.ReceiverRefs.Select(actor => campaign.FindInstanceByID(actor)).ToList(),
                    occupied || package.JoinsExistingSexScene, out _, out _, out var reason))
                {
                    returnVal = false;
                    tooltip += "\n" + LocalizeDictionary.QueryThenParse(reason);
                }
            }

            bool upgradeMenu = OpensUpgradePanel();
            text.linkText = package is ActionPackage_ItemSex ? package.ButtonDisplayName : ResolvedTooltipLink(package.targetCOM, text.linkText, package);
            // "+" marks every button opening a panel: an ongoing act's upgrades, or a folder (OnClickButton's child panel)
            text.SetText(upgradeMenu || OpensChildPanel() ? package.ButtonDisplayName + "+" : package.ButtonDisplayName);

            if (!COMRepeat)
            {
                // tooltip += "inside comrepeat loop\n";
                bool comRepeatGet = parent.COMRepeat_Get(this.comID, job.RefID, returnVal);

                //Debug.Log("COMREPEAT Get COM[" + comID + "] from job[" + job.RefID + "] with value [" + returnVal + "] and in list [" + parent.forbidCOMRepeatList[comID][job.RefID] + "] returnValue ["+ comRepeatGet + "]" + parent.forbidCOMRepeatListContent);

                if (comRepeatGet) display = display && true;

                //else if (!com.HideWhenInvalid) this.text.gameObject.SetActive(true);
                else display = display && false;

            }

            if (returnVal) display = display && true;
            else if (!(com.HideWhenInvalid || hidingOverride)) display = display && true;
            else if (com.comTags.Contains("player")) display = display && true;
            else if (com.comTags.Contains("initSex") || com.comTags.Contains("endSex")) display = display && true;
            else display = display && false;

            if (display) text.gameObject.SetActive(true);
            else text.gameObject.SetActive(false);

            if (display && returnVal)
            {
                //tooltip = $"{text.Text.text}\n{tooltip}";
                // an ongoing act continues without a new roll, so its
                // acceptance never disables it - otherwise a no-longer-accepted act would leave nothing to click
                if (ContinuesWithoutRoll())
                {
                    tooltip += $"\n{LocalizeDictionary.QueryThenParse(upgradeMenu ? "ui_com_upgradePanel_tooltip" : "ui_com_continueNoRoll_tooltip")}";
                }
                else if (package.RequestRate * package.ResponseRate == 0)
                {
                    tooltip += $"\n{LocalizeDictionary.QueryThenParse("ui_com_disabled_autofailure_tooltip")}";
                    return false;
                }
                else if (scr_System_CampaignManager.current.DeterministicRolls
                    && package.SuccessRate < scr_System_CampaignManager.current.DeterministicThreshold
                    && !(package.IsBoundActivityPackage && package.TreatReceiverAsDoer))
                {
                    tooltip += $"\n{LocalizeDictionary.QueryThenParse("ui_com_disabled_autofailure_deterministicRolls_tooltip")}";
                    return false;
                }
            }

            if (returnVal && display && package.targetCOM != null && (package.targetCOM.childCOMs.Count > 0 || upgradeMenu))
            {
                this.text.isButtonToggle = true;
                if (parent.childCOMPanel.Active && parent.childCOMPanel.ap != null)
                {
                    this.text.Toggle(true, parent.childCOMPanel.ap.job == package.job && parent.childCOMPanel.ap.targetCOM == package.targetCOM);
                }
                else
                {
                    this.text.Toggle(true, false);
                }
                return returnVal;
            }
            else
            {
                this.text.isButtonToggle = false;
                return returnVal;
            }
        }

        /// <summary> This button's sex act continues without a new acceptance roll (Job_Sex_Group.ContinuesWithoutRoll). </summary>
        bool ContinuesWithoutRoll()
        {
            return package is ActionPackage_Sex && !package.IsSexSceneEntry && job is Job_Sex_Group scene && scene.ContinuesWithoutRoll(package);
        }

        /// <summary>
        /// The "+" button: a command with upgrades whose act is ongoing for this pair - clicking opens the choice between
        /// continuing it and its upgrades (LoadUpgradeCOMPanel). Never inside that panel itself (allowChildPanel false).
        /// </summary>
        bool OpensUpgradePanel()
        {
            return allowChildPanel && package is ActionPackage_Sex && package.targetCOM != null && package.targetCOM.HasUpgrades
                && job is Job_Sex_Group scene && scene.FindOngoingAct(package.targetCOM, package.DoerRefs, package.ReceiverRefs) != null;
        }

        /// <summary>
        /// Whether a GenerateAP folder would show at least one valid package in its child panel - built the same way
        /// LoadChildCOMPanel builds them (the player as doer, this folder's receivers re-injected).
        /// </summary>
        bool HasValidGeneratedPackage()
        {
            foreach (var ap in job.MakePackages(scr_System_CampaignManager.current.Player, false, true, true, com))
            {
                if (package.ReceiverRefs.Count > 0) ap.ResetRequest(new List<int>(ap.DoerRefs), new List<int>(package.ReceiverRefs), 0);
                if (ap.Validate()) return true;
            }
            return false;
        }

        public override void Destroy()
        {
            this.text = null;
            this.parent = null;
        }

        /// <summary> Clicking opens the child panel: a folder (children, listed members or generated packages). </summary>
        bool OpensChildPanel()
        {
            return allowChildPanel && package.targetCOM != null && (package.targetCOM.childCOMs.Count > 0 || package.targetCOM.GenerateAP != null);
        }

        public void OnClickButton()
        {

            if (package.IsSexSceneEntry && !IsButtonValid()) return;
            if (OpensChildPanel())
            {
                // create panel
                parent.LoadChildCOMPanel(job, package);
            }
            else if (allowChildPanel && package.targetCOM != null && package.targetCOM.comTags.Contains(FurnitureOccupancyUtility.Tag_PutDownFolder))
            {
                // 安放: the furniture in reach the carried character can be put down on
                parent.LoadPutDownPanel(package);
            }
            else if (OpensUpgradePanel())
            {
                parent.LoadUpgradeCOMPanel(job, package);
            }
            else
            {
                var ppp = package.Copy();
                // a package launching another one on another job (e.g. ActionPackage_Work starting a work command on its furniture)
                Job launchJob = null;
                if (ppp is I_RedirectedLaunch redirect && redirect.TryGetLaunch(out launchJob, out var launchPackage))
                {
                    if (launchJob == null || launchPackage == null) return;
                    ppp = launchPackage;
                }
                // Entry must not offer callbacks that stop an incumbent's ongoing actions.
                var ops = ppp.IsSexSceneEntry ? null : ppp.LaunchOptions();
                if (ops != null && ops.Count > 0)
                {
                   // Debug.LogError($"loading options {ops.Count}");
                    parent.LoadCOMOptionsPanel(ppp, ops, new Action(() => Execute(ppp, launchJob)));
                }
                else Execute(ppp, launchJob);
            }
        }

        /// <summary>Adds ppp to launchJob (a redirected launch - see I_RedirectedLaunch), else to this button's job.</summary>
        void Execute(ActionPackage ppp, Job launchJob = null)
        {
            var job = launchJob ?? this.job;
            bool keepsSexMembership = false;
            // ActionPackage_Sex too: non-sex-tagged acts opted in to scenes (condom commands)
            if ((ppp is ActionPackage_Interaction || ppp is ActionPackage_Sex) && !ppp.IsSexSceneEntry && ppp.targetCOM.comTags.Contains("allowedDuringSex"))
            {
                var scene = scr_System_CampaignManager.current.FindSexJobInScope(ppp.PackageRoom, MapUtility.PackageScope(ppp));
                if (scene != null && ppp.actorRefs.Count > 0 && ppp.actorRefs.All(scene.actorRefID.Contains))
                {
                    job = scene;
                    ppp.ReEstablishParent(scene);
                    if (!ppp.Validate()) { tooltip = String.Join("\n", ppp.tooltip); return; }
                    keepsSexMembership = true;
                }
            }
            if (ppp.IsSexSceneEntry)
            {
                var campaign = scr_System_CampaignManager.current;
                job = (ppp.ReceiverRefs.Count == 0 ? campaign.Player : campaign.CurrentTarget ?? campaign.Player).InteractionJob;
                if (job == null) return;
                ppp.ReEstablishParent(job);
                if (!ppp.Validate())
                {
                    tooltip = String.Join("\n", ppp.tooltip);
                    return;
                }
                if (!ppp.PrepareSexSceneEntry(out var reason))
                {
                    tooltip = LocalizeDictionary.QueryThenParse(reason);
                    return;
                }
                ppp.LaunchOptionsChecked = true;
            }
            parent.childCOMPanel.Active = false;
            parent.COMOptionsPanel.Active = false;
            scr_System_CentralControl.current.AutoSave();

            // a room divider move settles its 同行 invite and its followers now, before the minute runs - a refused target
            // keeps doing what it did (ActionPackage_DividerMove)
            if (ppp is ActionPackage_DividerMove dividerMove && !dividerMove.ResolveOnLaunch())
            {
                tooltip = String.Join("\n", ppp.tooltip);
                return;
            }

            if (launchJob != null || ppp.IsSexSceneEntry || keepsSexMembership)
            {
                // a redirected launch records the package actually launched (e.g. the work command ActionPackage_Work
                // picked, on its furniture) - not the launcher - so the recent commands replay it directly
                if (!ppp.isTemporaryAP) scr_System_CampaignManager.current.LogPlayerPackage(ppp.Copy());
            }
            else if (!package.isTemporaryAP)
            {
                scr_System_CampaignManager.current.LogPlayerPackage(package.Copy());
            }

            //Debug.Log("Adding package to job [" + job.GetJobDescription(0) + "] with actors [" + String.Join(" ", package.actorRefs)+"], doers["+ String.Join(" ", package.DoerRefs)+"] receivers["+ String.Join(" ", package.ReceiverRefs) + "]");
            //scr_System_CampaignManager.current.Player.ChangeCurrentJob(job);
            if (!ppp.IsSexSceneEntry && !keepsSexMembership)
            {
                foreach (var actor in ppp.actorRefs)
                {
                    scr_System_CampaignManager.current.FindInstanceByID(actor).ChangeCurrentJob(job, ppp.targetCOM.ID);
                }
            }

            job.AddPackage(new List<ActionPackage>() { ppp }, true);
            // an activity package: the companions it couldn't take are released (logged; a follower stops following)
            if (ppp.IsBoundActivityPackage)
            {
                var leftOut = new List<int>();
                Job_Activity.CompanionsFor(ppp, leftOut);
                Job_Activity.ReleaseLeftOut(ppp, leftOut);
            }
            scr_System_CampaignManager.current.FreeUpdate(-1, this.text.Text.text);
        }
    }

    public scr_childCOMs childCOMPanel;
    public scr_childCOMs COMOptionsPanel;

    void PositionPopupPanel(scr_childCOMs popup)
    {
        if (popup == null || popup.verticalAlignment == null) return;
        var panel = popup.verticalAlignment;
        var parent = panel.parent as RectTransform;
        if (parent == null) return;
        var rootCanvas = parent.GetComponentInParent<Canvas>()?.rootCanvas;
        Camera cam = (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) ? rootCanvas.worldCamera : null;
        Vector2 screenPos = Input.mousePosition;
        if (screenPos == Vector2.zero)
        {
            screenPos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        }
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPos, cam, out Vector2 localPoint);
        float desiredX = localPoint.x - panel.rect.width;
        float minX = parent.rect.xMin - panel.rect.xMin;
        float maxX = parent.rect.xMax - panel.rect.xMax;
        var pos = panel.localPosition;
        pos.x = minX <= maxX ? Mathf.Clamp(desiredX, minX, maxX) : minX;
        panel.localPosition = pos;
    }

    public void LoadCOMOptionsPanel(ActionPackage sourceAP, List<ActionPackageOptions> options, Action Callback)
    {
        if (options == null || options.Count < 1)
        {
            COMOptionsPanel.Active = false;
            return;
        }
        PositionPopupPanel(COMOptionsPanel);
        Utility.DestroyAllChildrenFrom(COMOptionsPanel.comList, 1);
        // destroy button id — GameObjects already destroyed above, so only clean up dictionaries
        foreach (var id in COMOptionsPanel.trackedIDs)
        {
            if (!buttonsByID.ContainsKey(id)) continue;

            string matchKey = null;
            foreach (var kvp in indexCOM)
            {
                if (kvp.Value == id) { matchKey = kvp.Key; break; }
            }

            ButtonValidator validator = validatorsByID[id];
            buttonsByID.Remove(id);
            validatorsByID.Remove(id);
            validator.Destroy();

            if (matchKey != null) indexCOM.Remove(matchKey);
        }
        COMOptionsPanel.trackedIDs.Clear();

        COMOptionsPanel.title.SetText($"Options for {sourceAP.targetCOM.DisplayName(sourceAP.COMVariantID)}");
        COMOptionsPanel.Active = true;

        foreach (var op in options)
        {
            var index = MakeCOMOptionsButton(COMOptionsPanel.comList, buttonPrefab_COM, op, Callback);
            if (index != -1 && !COMOptionsPanel.trackedIDs.Contains(index)) COMOptionsPanel.trackedIDs.Add(index);
        }

    }

    int MakeCOMOptionsButton(RectTransform parent, RectTransform prefab, ActionPackageOptions op, Action Callback)
    {
        int hash = AssertUniqueHash(op.GetHashCode());

        RectTransform r = Instantiate(prefab);
        r.SetParent(parent, false);
        scr_SelectableText comp = r.GetComponent<scr_SelectableText>();

        comp.Initialize(this, new ButtonValidator_COMOptions(this, comp, op, Callback));
        comp.SetText(op.optionName);

        comp.optionID = hash;
        comp.showBrackets = true;

        buttonsByID.Add(comp.optionID, comp);
        validatorsByID.Add(comp.optionID, comp.Validator);

        comp.Validate();
        return comp.optionID;
        
    }

    /// <summary> Opens childCOMPanel at the mouse for sourceAP, its previous buttons removed. </summary>
    void ResetChildCOMPanel(ActionPackage sourceAP)
    {
        if (childCOMPanel.questionOwner != null) childCOMPanel.Active = false;
        childCOMPanel.ap = sourceAP;
        PositionPopupPanel(childCOMPanel);
        Utility.DestroyAllChildrenFrom(childCOMPanel.comList, 1);
        // destroy button id — GameObjects already destroyed above, so only clean up dictionaries
        foreach(var id in childCOMPanel.trackedIDs)
        {
            if (!buttonsByID.ContainsKey(id)) continue;

            string matchKey = null;
            foreach (var kvp in indexCOM)
            {
                if (kvp.Value == id) { matchKey = kvp.Key; break; }
            }

            ButtonValidator validator = validatorsByID[id];
            buttonsByID.Remove(id);
            validatorsByID.Remove(id);
            validator.Destroy();

            if (matchKey != null) indexCOM.Remove(matchKey);
        }
        childCOMPanel.trackedIDs.Clear();
    }

    internal void OpenQuestionFolder(scr_QuestionCommands owner, string title, RectTransform anchor)
    {
        childCOMPanel.gameObject.SetActive(true);
        for (Transform node = childCOMPanel.comList; node != null && node != childCOMPanel.transform; node = node.parent)
            node.gameObject.SetActive(true);
        childCOMPanel.title.gameObject.SetActive(true);
        ResetChildCOMPanel(null);
        var panel = childCOMPanel.verticalAlignment;
        var parent = (RectTransform)panel.parent;
        float x = parent.InverseTransformPoint(anchor.TransformPoint(anchor.rect.center)).x;
        var position = panel.localPosition;
        position.x = Mathf.Clamp(x - panel.rect.xMax, parent.rect.xMin - panel.rect.xMin,
            parent.rect.xMax - panel.rect.xMax);
        panel.localPosition = position;
        childCOMPanel.title.SetText(title);
        childCOMPanel.questionOwner = owner;
        childCOMPanel.Active = true;
    }

    /// <summary>
    /// 安放 (put down): 'put down here' (standing, com_player_putDownHere - only for a carried who can stand), then one
    /// button per bed / sofa in the player's room - each the furniture's hidden com_furniture_putDown package (doer player,
    /// receiver the carried). Plan_FurnitureOccupancy.md §3
    /// </summary>
    public void LoadPutDownPanel(ActionPackage sourceAP)
    {
        ResetChildCOMPanel(sourceAP);
        childCOMPanel.title.SetText(sourceAP.DisplayName);
        childCOMPanel.Active = true;

        var campaign = scr_System_CampaignManager.current;

        // first: standing, where the player is (only valid for a carried who can stand - otherwise shown with the reason)
        var here = FurnitureOccupancyUtility.MakePutDownHerePackage(campaign.Player);
        if (here != null)
        {
            var hereJob = here.job;
            var hereIndex = MakeCOMButton(childCOMPanel.comList, buttonPrefab_COM, hereJob, here.targetCOM, true, false, here, here.DisplayName, false);
            if (hereIndex != -1 && !childCOMPanel.trackedIDs.Contains(hereIndex)) childCOMPanel.trackedIDs.Add(hereIndex);
        }

        var room = campaign.CurrentRoom;
        if (room == null) return;
        var jobs = room.Jobs;
        for (int i = 0; i < jobs.Count; i++)
        {
            var furniture = jobs[i] as Job_Furniture;
            if (furniture == null) continue;
            var ap = FurnitureOccupancyUtility.MakePutDownPackage(furniture, campaign.Player);
            if (ap == null) continue;
            var index = MakeCOMButton(childCOMPanel.comList, buttonPrefab_COM, furniture, ap.targetCOM, true, false, ap, ap.DisplayName, false);
            if (index != -1 && !childCOMPanel.trackedIDs.Contains(index)) childCOMPanel.trackedIDs.Add(index);
        }
    }

    /// <summary>
    /// The "+" panel of an ongoing act with upgrades (COM.upgradeFrom): continue the act itself (no new acceptance roll),
    /// or one of its upgrades for one round (its own acceptance, see Job_Sex_Group.AddPackage). Same pair as sourceAP.
    /// </summary>
    public void LoadUpgradeCOMPanel(Job sourceJob, ActionPackage sourceAP)
    {
        ResetChildCOMPanel(sourceAP);
        bool hideJobName = sourceJob is Job_Furniture jf && jf.ParentInstance != null && jf.ParentInstance.noDisplay;
        childCOMPanel.title.SetText(hideJobName ? $"{sourceAP.DisplayName}+" : $"{sourceJob.DisplayName}: {sourceAP.DisplayName}+");
        childCOMPanel.Active = true;

        AddChildCOMPanelButton(sourceJob, sourceAP.Copy(), "upgradeParent");
        foreach (var upgrade in sourceAP.targetCOM.upgrades)
        {
            if (upgrade == null || upgrade.hidden) continue;
            var ap = upgrade.MakePackage(sourceJob, new List<int>(sourceAP.DoerRefs), new List<int>(sourceAP.ReceiverRefs), 0);
            if (ap == null) continue;
            AddChildCOMPanelButton(sourceJob, ap, "upgrade");
        }
    }

    void AddChildCOMPanelButton(Job sourceJob, ActionPackage ap, string suffix)
    {
        var index = MakeCOMButton(childCOMPanel.comList, buttonPrefab_COM, sourceJob, ap.targetCOM, true, false, ap, suffix, false);
        if (index != -1 && !childCOMPanel.trackedIDs.Contains(index)) childCOMPanel.trackedIDs.Add(index);
        else Debug.LogError($"error creating {ap.targetCOM.ID} with index {index}");
    }

    public void LoadChildCOMPanel(Job sourceJob, ActionPackage sourceAP)
    {
        ResetChildCOMPanel(sourceAP);

        bool hideJobName = sourceJob is Job_Furniture jf && jf.ParentInstance != null && jf.ParentInstance.noDisplay;
        string comName = sourceAP.targetCOM.DisplayName(sourceAP.COMVariantID);
        childCOMPanel.title.SetText(hideJobName ? comName : $"{sourceJob.DisplayName}: {comName}");
        childCOMPanel.Active = true;

        bool debug = true;
        List<string> ss = new List<string>();
        foreach (var ap in sourceJob.MakePackages(scr_System_CampaignManager.current.Player, false, true, true, sourceAP.targetCOM, debug ? ss : null))
        {
            //if (ap.targetCOM.ParentCOM == null || ap.targetCOM.ParentCOM != sourceAP.targetCOM) continue;
            // Job.MakePackages always builds child packages with an empty receiver list (it has no
            // knowledge of who the parent folder button was opened against) - re-inject the parent's
            // already-resolved receiver(s) so each child's variant match (e.g. self vs administer-to-
            // target) reflects the same target the folder itself was opened with.
            // Deliberately NOT calling TryOverrideForActiveSex here: the AP-object constructor below
            // reads AP.job.RefID straight into jobRefID (the button's permanent "original" slot), so
            // pre-redirecting ap.job to the sex job here would bake the sex job in as the original and
            // break the ChangeValidatorOverrideReference fallback if that job later ends. Instead, leave
            // ap pointed at sourceJob (the real original) and let IsButtonValid()'s own generic
            // TryOverrideForActiveSex branch apply the override on the button's first validation tick,
            // exactly as it already does for plain (non-generator) leaf commands.
            if (sourceAP.ReceiverRefs.Count > 0)
            {
                ap.ResetRequest(new List<int>(ap.DoerRefs), new List<int>(sourceAP.ReceiverRefs), 0);
            }
            var index = MakeCOMButton(childCOMPanel.comList, buttonPrefab_COM, sourceJob, ap.targetCOM, true, false, ap, ap.DisplayName, false);
            if (index != -1 && !childCOMPanel.trackedIDs.Contains(index)) childCOMPanel.trackedIDs.Add(index);
            else
            {
                Debug.LogError($"error creating {ap.targetCOM.ID} with index {index}");
            }
        }
        if (debug) Debug.Log($"debug for furniture:\n{String.Join("\n", ss)}");
    }


    public class ButtonValidator_ToggleXrayDebug : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        public ButtonValidator_ToggleXrayDebug(scr_panel_COMmanager parent, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.text = text;

            text.toggleColor = text.baseColor;
            text.baseColor = text.disableColor;
        }

        public override bool IsButtonValid()
        {
            return false;
            if (parent.GetCOMFilter(COMFilter.Debug)) text.gameObject.SetActive(true);
            else text.gameObject.SetActive(false);

            return true;
        }

        public void OnClickButton()
        {
            if (scr_System_CampaignManager.current.debug_xray == true) scr_System_CampaignManager.current.debug_xray = false;
            else scr_System_CampaignManager.current.debug_xray = true;
        }
    }
    
    public List<int> SexComDoers;
    public List<int> SexComReceivers;

    /// <summary>
    /// If ap's COM is tagged "allowedDuringSex", redirect ap's parent job and doer/receiver/master to
    /// currentSexJob instead of the normal single-target flow, reusing the sex panel's own
    /// actor-selection state (SexComDoers/SexComReceivers) - lets these commands execute without
    /// evicting anyone from the sex job. Only applies when the player is actually a participant in
    /// currentSexJob (their CurrentJob) and relevantTarget is also one of its actors - otherwise this
    /// stale/unrelated sex job must not hijack an unrelated interaction's doer/receiver.
    /// joinAlone (e.g. com_interaction_waste_time): never carries the sex panel's selected receiver(s)
    /// along - it stays a solo act regardless of who is currently selected there.
    /// </summary>
    private bool TryOverrideForActiveSex(ActionPackage ap, Character_Trainable relevantTarget)
    {
        if (currentSexJob == null || ap == null || ap.IsSexSceneEntry || !ap.ComTags.Contains("allowedDuringSex")) return false;
        var player = scr_System_CampaignManager.current.Player;
        if (player.CurrentJob != currentSexJob) return false;
        if (!currentSexJob.actorRefID.Contains(player.RefID)) return false;
        if (relevantTarget == null || !currentSexJob.actorRefID.Contains(relevantTarget.RefID)) return false;
        bool joinAlone = ap.targetCOM != null && ap.targetCOM.requirements.requirement.joinAlone;
        ap.ResetRequest(new List<int>(SexComDoers), joinAlone ? new List<int>() : new List<int>(SexComReceivers), 0);
        ap.ReEstablishParent(currentSexJob);
        return true;
    }

    /// <summary>
    /// Package of a clothing button (COM_Wardrobe command of the layer / direction, whole layer or equipRef's item):
    /// the player on chara, or the player alone on themselves. Runs in the player's sex job when chara is in it with
    /// the player (allowedDuringSex), else in chara's interaction job / the player job. null = command missing from the data.
    /// </summary>
    ActionPackage_Wardrobe MakeWardrobePackage(Character_Trainable chara, bool isRedress, BodyEquipLayer layer, bool allLayers, int equipRef, int revealingFilter)
    {
        if (chara == null) return null;
        var item = equipRef != -1 ? chara.Body?.ResolveEquip(equipRef) : null;
        var com = COM_Wardrobe.Find(isRedress, layer, allLayers, item);
        if (com == null) return null;

        var player = scr_System_CampaignManager.current.Player;
        Job job;
        if (chara.CurrentJob is Job_Sex_Group sexJob && sexJob.actorRefID.Contains(player.RefID) && sexJob.actorRefID.Contains(chara.RefID)) job = sexJob;
        else if (chara == player) job = scr_System_CampaignManager.current.FindJobInstanceByID(scr_System_CampaignManager.current.jobRef_playerCOM);
        else job = chara.InteractionJob;
        if (job == null) return null;

        var receivers = chara == player ? new List<int>() : new List<int>() { chara.RefID };
        return new ActionPackage_Wardrobe(job, com, equipRef, revealingFilter, new List<int>() { player.RefID }, receivers, 0);
    }

    /// <summary> Validate(), with the acceptance / invalid-reason tooltip the command buttons show </summary>
    static bool ValidateWardrobePackage(ActionPackage_Wardrobe ap, out string tooltip)
    {
        if (ap == null)
        {
            tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_tooltip_noCommand");
            return false;
        }
        if (!ap.Validate())
        {
            ap.tooltip.RemoveAll(x => string.IsNullOrEmpty(x));
            tooltip = ap.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_comInvalid")).Replace("$tooltips$", String.Join("\n", ap.tooltip));
            return false;
        }
        tooltip = ap.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip"));
        return true;
    }

    /// <summary> Runs a clothing button's package like a command button (ButtonValidator_validateCOM.Execute) </summary>
    void SubmitWardrobePackage(ActionPackage_Wardrobe ap, string label)
    {
        if (ap == null || ap.job == null) return;
        scr_System_CentralControl.current.AutoSave();
        scr_System_CampaignManager.current.LogPlayerPackage(ap.Copy());

        // a sex job keeps its actors: the package runs inside it instead of moving them out
        if (!(ap.job is Job_Sex_Group))
        {
            foreach (var actor in ap.actorRefs) scr_System_CampaignManager.current.FindInstanceByID(actor).ChangeCurrentJob(ap.job, ap.targetCOM.ID);
        }
        ap.job.AddPackage(new List<ActionPackage>() { ap }, true);
        scr_System_CampaignManager.current.FreeUpdate(-1, label);
    }

    public RectTransform prefab_Canvas_charaDetail;
    public class ButtonValidator_InspectChara : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        public ButtonValidator_InspectChara(scr_Menu parent, scr_SelectableText text) : base(parent)
        {
            this.parent = parent as scr_panel_COMmanager;
            this.text = text;
        }

        public override bool IsButtonValid()
        {
            int charaRefID = scr_System_CampaignManager.current.CurrentTargetRef;
            //Debug.Log("isbuttonvalid " + charaRefID + " " + scr_System_CentralControl.current.CanHaveSex(0, charaRefID));
            if (charaRefID > -1) text.SetText("%%comManager_btn_inspect%%");

            return (charaRefID >= 0);
        }

        public void OnClickButton()
        {

            scr_Menu_CharaDetail detail = scr_System_SceneManager.current.LoadCanvasIntoScene(parent, parent.prefab_Canvas_charaDetail).GetComponent<scr_Menu_CharaDetail>();
            detail.InitializeWithArgument(scr_System_CampaignManager.current.CurrentTargetRef);

        }
    }

    protected override void Start()
    {
        base.Start();
        if (scr_System_CentralControl.current.isSafeMode)
        {
            Box_SpecialCOMs.gameObject.SetActive(false);
            Box_TouchCOMs.SetParent(panel_InteractionCOMs, false);
            Box_TouchCOMs.SetSiblingIndex(4);
            panel_SexCOMs.gameObject.SetActive(false);
            panel_InventoryCOMs.gameObject.SetActive(false);
            panel_CombatCOMs.gameObject.SetActive(false);
        }
    }

    public class ButtonValidator_InitSexDebug : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        public ButtonValidator_InitSexDebug(scr_panel_COMmanager parent, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.text = text;

            txt_on = LocalizeDictionary.QueryThenParse("com_special_initSex_start");
            txt_off = LocalizeDictionary.QueryThenParse("com_special_initSex_end");
            sleep_on = LocalizeDictionary.QueryThenParse("com_special_initSex_sleeping_start");
            sleep_off = LocalizeDictionary.QueryThenParse("com_special_initSex_sleeping_end");
            timestop_on = LocalizeDictionary.QueryThenParse("com_special_initSex_timestop_start");
            timestop_off = LocalizeDictionary.QueryThenParse("com_special_initSex_timestop_end");
        }

        string txt_tooltip, txt_on, txt_off, sleep_on, sleep_off, timestop_on, timestop_off;
        string endString;
        string endString_saved = "debugsexnotcalled";
        public override bool IsButtonValid()
        {
            if (!scr_System_CampaignManager.current.DebugMode)
            {
                text.gameObject.SetActive(false);
                return false;
            }

            if (parent.GetCOMFilter(COMFilter.Debug)) text.gameObject.SetActive(true);
            else text.gameObject.SetActive(false);

            
            int charaRefID = scr_System_CampaignManager.current.CurrentTargetRef;
            var campaign = scr_System_CampaignManager.current;
            var job = campaign.FindSexJobForViewer(campaign.Player);

            // current job is not sex
            if (job == null || !job.actorRefID.Contains(campaign.Player.RefID))
            {
                if (scr_System_Time.current.TimeStop)
                {
                    endString = timestop_off;
                    this.text.SetText(timestop_on, false);
                }
                else if (scr_System_CampaignManager.current.CurrentTarget != null && ( scr_System_CampaignManager.current.CurrentTarget.Stats.isConsciousnessUnconscious ))
                {
                    this.text.SetText(sleep_on, false);
                    endString = sleep_off;
                }
                else
                {
                    this.text.SetText(txt_on);
                    endString = txt_off;
                }
                if (charaRefID > 0 && scr_System_CentralControl.current.CanHaveSex(0, charaRefID))
                {
                    return true;
                }
                else
                {
                    return false;
                }


                // current job is sex
            }else{
                this.text.SetText(endString_saved);
                return true;
            }
            //Debug.Log("isbuttonvalid " + charaRefID + " " + scr_System_CentralControl.current.CanHaveSex(0, charaRefID));
           }

        public void OnClickButton()
        {
            //Debug.Log("can have sex : [" + scr_System_CampaignManager.current.FindInstanceByID(0).FirstName + "] and [" + scr_System_CampaignManager.current.FindInstanceByID(scr_System_CampaignManager.current.CurrentTarget).FirstName + "]");

            var txt = this.text.Text.text;

            var campaign = scr_System_CampaignManager.current;
            var room = campaign.Map.FindRoomByChara(campaign.Player.RefID);
            if (room == null)
            {
                tooltip = LocalizeDictionary.QueryThenParse("ui_sexEntry_invalidRoom");
                return;
            }
            // the player's scope: the room's open area or the divider (stall) the player is inside
            int scope = campaign.Player.ScopeRef;
            var job = campaign.FindSexJobInScope(room, scope);

            if (job == null || !job.actorRefID.Contains(campaign.Player.RefID))
            {
                endString_saved = endString;
                var actors = new List<int>();
                foreach (var actorRef in campaign.CharaRefsInRoom(room.RefID))
                {
                    var actor = campaign.FindInstanceByID(actorRef);
                    if (actor != null && actor.ScopeRef == scope) actors.Add(actorRef);
                }
                if (job != null)
                {
                    job.AddAuthoredParticipants(new List<int>(), actors);
                }
                else
                {
                    if (!campaign.CanStartSexJob(room, scope, out var reason))
                    {
                        tooltip = LocalizeDictionary.QueryThenParse(reason);
                        return;
                    }
                    if (campaign.Register(new Job_Sex_Group(actors, room)) < 0) return;
                }
            }
            else
            {

                parent.currentSexJob = null;
                job.EndJob();
            }

            scr_System_CampaignManager.current.FreeUpdate(-1, txt);

        }
    }


    

    public class ButtonValidator_IngestItemDebug : ButtonValidator, I_ButtonClickable
    {
        string itemBaseID;
        string ingestTag;
        Item_Base baseItem;
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        public ButtonValidator_IngestItemDebug(scr_panel_COMmanager parent, scr_SelectableText text, string itemBaseID, string ingestTag) : base(parent)
        {
            this.itemBaseID = itemBaseID;
            this.ingestTag = ingestTag;
            baseItem = scr_System_Serializer.current.GetByNameOrID_Item_Base(itemBaseID);

            this.parent = parent;
            this.text = text;
        }

        public override bool IsButtonValid()
        {
            if (!parent.GetCOMFilter(COMFilter.Debug)) text.gameObject.SetActive(false);
            else text.gameObject.SetActive(true);

            if (scr_System_CampaignManager.current.CurrentTargetRef < 0) return false;
            //Debug.Log("ButtonValidator_IngestItemDebug looking for bodytag [" + ingestTag + "] baseItem isnull ["+(baseItem == null)+"] hastag ["+ scr_System_CampaignManager.current.FindInstanceByID(scr_System_CampaignManager.current.CurrentTarget).Body.HasBodyTag(new List<string>() { ingestTag }) + "]");
            this.tooltip = $"baseItem {(baseItem == null ? "null" : baseItem.DisplayName)}, requiredtag {ingestTag} targethastag? {scr_System_CampaignManager.current.CurrentTarget.Body.HasBodyTag(new List<string>() { ingestTag })}";
            return baseItem != null && scr_System_CampaignManager.current.CurrentTarget.Body.HasBodyTag(new List<string>() { ingestTag });
        }

        public void OnClickButton()
        {
            Character_Trainable chara = scr_System_CampaignManager.current.CurrentTarget;

            Debug.Log("Debug Feeding Ingestible Item [" + baseItem.DisplayName + "] to [" + chara.FirstName + "]");

            
            Item_Instance i = WorldManager.Instantiate(baseItem.id, baseItem.DisplayName);

            if(!chara.Body.ConsumeIngestible(i, ingestTag))
            {
                scr_System_CampaignManager.current.Unregister(i);
            }
        }
    }

    public class ButtonValidator_ChangeCOMFilter:ButtonValidator, I_ButtonClickable
    {
        COMFilter filter;
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        public ButtonValidator_ChangeCOMFilter(scr_panel_COMmanager parent, COMFilter filter, scr_SelectableText text) :base(parent)
        {
            this.filter = filter;
            this.parent = parent;
            this.text = text;

            text.isButtonToggle = true;
            text.useDisabledColorWhenUntoggled = true;
        }

        bool currentval = false;

        public override bool IsButtonValid()
        {
            currentval = parent.GetCOMFilter(filter);
            if (currentval) text.Toggle(true, true);
            else text.Toggle(true, false);

            return true;
        }

        public void OnClickButton()
        {
            parent.ChangeCOMFilter(filter, !currentval);
        }
    }

    public TMP_InputField inputfield_llm;

    public void OnEdit_LLM(string s)
    {
        ValidateLLMs();
    }
    public void OnSubmit_LLM(string s)
    {
        Debug.Log($"OnEndEdit_LLM\nReceived Text: {s}\nInternalText:{inputfield_llm.text}");
        scr_UpdateHandler.current.SendLLMRequest(inputfield_llm.text, true);
        inputfield_llm.text = "";
    }

    public class ButtonValidator_ChangeDebugFilter : ButtonValidator, I_ButtonClickable
    {
        COMFilter filter;
        new scr_panel_COMmanager parent;
        scr_SelectableText text;

        public ButtonValidator_ChangeDebugFilter(scr_panel_COMmanager parent, COMFilter filter, scr_SelectableText text) : base(parent)
        {
            this.filter = filter;
            this.parent = parent;
            this.text = text;

            text.isButtonToggle = true;
            text.useDisabledColorWhenUntoggled = true;
        }

        public override bool IsButtonValid()
        {
            var currentVal = scr_System_CampaignManager.current.DebugMode;
            parent.ChangeCOMFilter(filter, currentVal);

            if (currentVal) text.Toggle(true, true);
            else text.Toggle(true, false);
            return true;
        }

        public void OnClickButton()
        {
            var resultValue = !parent.GetCOMFilter(filter);
            parent.ChangeCOMFilter(filter, resultValue);
            scr_System_CampaignManager.current.DebugMode = resultValue;
        }
    }

    public RectTransform LLMRect;

    public class Button_ToggleLLM : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        public Button_ToggleLLM(scr_panel_COMmanager parent, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.text = text;

            text.isButtonToggle = true;
            text.useDisabledColorWhenUntoggled = true;
        }
        public override bool IsButtonValid()
        { 

            bool setting = scr_System_CentralControl.current.LLMSetting.enabled;
            bool haspreset = scr_System_CentralControl.current.LLMSetting.currentPresetId != null;
            var currentVal = scr_System_CentralControl.current.LLMSetting.showCOMPanelInput && setting && haspreset;
            if (currentVal)
            {
                text.Toggle(true, true);
            }
            else
            {
                text.Toggle(true, false);
            }
            parent.LLMRect.gameObject.SetActive(currentVal);
            if (!setting)
            {
                this.tooltip = LocalizeDictionary.QueryThenParse("ui_prefs_llm_apisetting_disabled");
            }
            else if (!haspreset)
            {
                this.tooltip = LocalizeDictionary.QueryThenParse("ui_prefs_llm_apisetting_noPreset");
            }
            else
            {
                this.tooltip = LocalizeDictionary.QueryThenParse("ui_prefs_llm_apisetting_toggle");
            }
            // no preset: the input can't show, so a click would only flip the stored value unseen
            return setting && haspreset;
        }

        public void OnClickButton()
        {
            var llm = scr_System_CentralControl.current.LLMSetting;
            llm.showCOMPanelInput = !llm.showCOMPanelInput;
            scr_System_CentralControl.current.StoreLLMSetting();
        }
    }

    public class ButtonValidator_ToggleAgentMode : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        public ButtonValidator_ToggleAgentMode(scr_panel_COMmanager parent, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.text = text;
            text.isButtonToggle = true;
            text.useDisabledColorWhenUntoggled = true;
        }
        public override bool IsButtonValid()
        {
            bool value = scr_System_CentralControl.current.LLMSetting.useAgentMode;
            text.Toggle(true, value);
            //this.tooltip = LocalizeDictionary.QueryThenParse("ui_llm_agentmode_toggle_tooltip");
            return true;
        }
        public void OnClickButton()
        {
            scr_System_CentralControl.current.LLMSetting.useAgentMode = !scr_System_CentralControl.current.LLMSetting.useAgentMode;
            scr_System_CentralControl.current.StoreLLMSetting();
        }
    }

    public class Button_RecentCOM: ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        int selfIndex;
        public Button_RecentCOM(scr_panel_COMmanager parent, scr_SelectableText text, int recentIndex) : base(parent)
        {
            this.parent = parent;
            this.text = text;
            this.selfIndex = recentIndex;
        }
        ActionPackage ap;
        Job job;
        COM com;
        public override bool IsButtonValid()
        {
            tooltip = "";
            var playerlogs = scr_System_CampaignManager.current.playerAPLogs;
            if (playerlogs.Count < selfIndex + 1)
            {
                tooltip = $"fail 0, self index {selfIndex} logs count {playerlogs.Count}";
                //return false;
                return Deactivate();
            }
            ap = playerlogs[selfIndex];
            if (ap == null)
            {
                tooltip = "fail 1";
                //return false;
                return Deactivate();
            }
            job = ap.FindRegisteredJobForHistory();
            if (job == null)
            {
                tooltip = "fail 2";
                return Deactivate();
            }

            Activate();
            bool returnVal = true;
            text.SetText(ap.DisplayName);
            var room = scr_System_CampaignManager.current.Map.GetRoomByRef(ap.RoomKey);
            if (room == null || room != scr_System_CampaignManager.current.CurrentRoom)
            {
                tooltip += "not in same room";
                return false;
            }
            foreach(var actor in ap.Actors) 
            { 
                if (!room.RoomChara.Contains(actor))
                {
                    tooltip = $"{actor.FirstName} not in room";
                    return false;
                }
            }

            if (ap.targetCOM != null && !ap.targetCOM.ValidateJob(ap.job, out var msg))
            {
                returnVal = false;
                tooltip += ap.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_comInvalid")).Replace("$tooltips$", String.Join("\n", msg));
                return false;
            }

            if (ap.IsSexSceneEntry)
                tooltip += "\n" + LocalizeDictionary.QueryThenParse(ap.JoinsExistingSexScene
                    ? "ui_sexEntry_joinTooltip" : "ui_sexEntry_startTooltip");
            if (!ap.Validate())
            {
                returnVal = false;
                ap.tooltip.RemoveAll(x => x == "" || x.Length < 1);
                tooltip += ap.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_comInvalid")).Replace("$tooltips$", String.Join("\n", ap.tooltip));
                return false;
            }/*
            else if (job is Job_Furniture && job.ExecutingPackages.FindAll(x=>!x.isTemporaryAP).Count >= 0)
            {
                returnVal = false;
                tooltip += "target furniture cannot accept new packages\n";
            }*/
            if (ap.ComTags.Contains("sleep") && !scr_System_CampaignManager.current.Player.canChooseSleep && !parent.GetCOMFilter(COMFilter.Debug))
            {
                returnVal = false;
                tooltip += ap.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_comInvalid"))
                    .Replace("$tooltips$", scr_System_CampaignManager.current.Player.GetCannotSleepTooltip());
                return false;
            }

            tooltip += ap.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip"));

            // same as the command buttons: an ongoing act is never disabled by its acceptance
            if (ap is ActionPackage_Sex && !ap.IsSexSceneEntry && job is Job_Sex_Group scene && scene.ContinuesWithoutRoll(ap))
            {
                tooltip += $"\n{LocalizeDictionary.QueryThenParse("ui_com_continueNoRoll_tooltip")}";
            }
            else if (ap.RequestRate * ap.ResponseRate == 0)
            {
                tooltip += $"\n{LocalizeDictionary.QueryThenParse("ui_com_disabled_autofailure_tooltip")}";
                return false;
            }
            else if (scr_System_CampaignManager.current.DeterministicRolls && ap.SuccessRate < scr_System_CampaignManager.current.DeterministicThreshold)
            {
                tooltip += $"\n{LocalizeDictionary.QueryThenParse("ui_com_disabled_autofailure_deterministicRolls_tooltip")}";
                return false;
            }
            
            return returnVal;
        }

        void Activate()
        {
            text.gameObject.SetActive(true);
        }
        bool Deactivate()
        {
            ap = null;
            job = null;
            text.gameObject.SetActive(false);
            return false;
        }

        public void OnClickButton()
        {
            if (ap != null && ap.IsSexSceneEntry && !IsButtonValid()) return;
            parent.childCOMPanel.Active = false;

            scr_System_CentralControl.current.AutoSave();
            var ppp = ap.Copy();

            if (ppp.IsSexSceneEntry)
            {
                if (!ppp.Validate()) { tooltip = String.Join("\n", ppp.tooltip); return; }
                if (!ppp.PrepareSexSceneEntry(out var reason))
                {
                    tooltip = LocalizeDictionary.QueryThenParse(reason);
                    return;
                }
                ppp.LaunchOptionsChecked = true;
            }
            
            //Debug.Log("Adding package to job [" + job.GetJobDescription(0) + "] with actors [" + String.Join(" ", package.actorRefs)+"], doers["+ String.Join(" ", package.DoerRefs)+"] receivers["+ String.Join(" ", package.ReceiverRefs) + "]");
            //scr_System_CampaignManager.current.Player.ChangeCurrentJob(job);
            bool keepsSexMembership = false;
            // ActionPackage_Sex too: non-sex-tagged acts opted in to scenes (condom commands)
            if ((ppp is ActionPackage_Interaction || ppp is ActionPackage_Sex) && !ppp.IsSexSceneEntry && ppp.targetCOM.comTags.Contains("allowedDuringSex"))
            {
                var scene = scr_System_CampaignManager.current.FindSexJobInScope(ppp.PackageRoom, MapUtility.PackageScope(ppp));
                if (scene != null && ppp.actorRefs.Count > 0 && ppp.actorRefs.All(scene.actorRefID.Contains))
                {
                    job = scene;
                    ppp.ReEstablishParent(scene);
                    if (!ppp.Validate()) { tooltip = String.Join("\n", ppp.tooltip); return; }
                    keepsSexMembership = true;
                }
            }
            if (!ppp.IsSexSceneEntry && !keepsSexMembership) foreach (var actor in ppp.actorRefs)
            {
                scr_System_CampaignManager.current.FindInstanceByID(actor).ChangeCurrentJob(job, ppp.targetCOM.ID);
            }

            job.AddPackage(new List<ActionPackage>() { ppp }, true);
            scr_System_CampaignManager.current.FreeUpdate(-1, this.text.Text.text);
            
        }
    }

    public class Button_LLM_Submit: ButtonValidator, I_ButtonClickable
    {

        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        public Button_LLM_Submit(scr_panel_COMmanager parent, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.text = text;
        }
        public override bool IsButtonValid()
        {
            if (!text.gameObject.activeInHierarchy) return false;
            if (scr_UpdateHandler.current.CanInterruptLLMRoutine)
            {
                text.SetText(LocalizeDictionary.QueryThenParse("ui_comPanel_LLM_cancelRegen"));
                return true;
            }
            text.SetText(LocalizeDictionary.QueryThenParse("ui_comPanel_LLM_submit"));
            if (parent.inputfield_llm.text == "") return false;
            return true;
        }

        public void OnClickButton()
        {
            if (scr_UpdateHandler.current.CanInterruptLLMRoutine) scr_UpdateHandler.current.InterruptLLMRoutine(false, parent.ValidateAll);
            else parent.OnSubmit_LLM("s");
        }
    }

    public class ButtonValidator_ChangeDeterministicRollsFilter : ButtonValidator, I_ButtonClickable
    {
        COMFilter filter;
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        public ButtonValidator_ChangeDeterministicRollsFilter(scr_panel_COMmanager parent, COMFilter filter, scr_SelectableText text) : base(parent)
        {
            this.filter = filter;
            this.parent = parent;
            this.text = text;

            text.isButtonToggle = true;
            text.useDisabledColorWhenUntoggled = true;
        }

        public override bool IsButtonValid()
        {
            var currentVal = scr_System_CampaignManager.current.DeterministicRolls;
            parent.ChangeCOMFilter(filter, currentVal);
            if (currentVal) text.Toggle(true, true);
            else text.Toggle(true, false);
            return true;
        }

        public void OnClickButton()
        {
            var resultValue = !parent.GetCOMFilter(filter);
            parent.ChangeCOMFilter(filter, resultValue);
            scr_System_CampaignManager.current.DeterministicRolls = resultValue;
        }
    }

    public class ButtonValidator_PartyInvite : ButtonValidator, I_ButtonClickable
    {

        new scr_panel_COMmanager parent;
        scr_SelectableText text;

        public ButtonValidator_PartyInvite(scr_panel_COMmanager parent, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.text = text;
            invite = LocalizeDictionary.QueryThenParse("comManager_com_follow_request");
            invite_off = LocalizeDictionary.QueryThenParse("comManager_com_follow_stop");
            carry = LocalizeDictionary.QueryThenParse("comManager_com_followCarry_request");
            carry_off = LocalizeDictionary.QueryThenParse("comManager_com_followCarry_stop");
            isSafe = scr_System_CentralControl.current.isSafeMode;
        }

        bool isSafe = true;
        string invite, invite_off, carry, carry_off;

        public override bool IsButtonValid()
        {
            this.tooltip = "";
            int currentRef = scr_System_CampaignManager.current.CurrentTargetRef;
            var targ = scr_System_CampaignManager.current.CurrentTarget;
            if (currentRef > 0)
            {
                if (targ.isRestrained)
                {
                    this.tooltip = "target is being restrained";
                    return false;
                }
                else if (scr_System_CampaignManager.current.party.HasMember(currentRef))
                {
                    if (!targ.canAct) this.text.SetText(carry_off);
                    else this.text.SetText(invite_off);
                }
                else if (isSafe)
                {
                    this.text.SetText(invite);
                    if (!targ.canAct)
                    {
                        this.tooltip = "target cannot act";
                        return false;
                    }
                    return true;
                }
                else
                {
                    if (!targ.canAct) this.text.SetText(carry);
                    else this.text.SetText(invite);
                }
                return true;
            }
            return false;
        }

        public void OnClickButton()
        {
            int currentRef = scr_System_CampaignManager.current.CurrentTargetRef;
            if (currentRef > 0)
            {
                if (scr_System_CampaignManager.current.party.HasMember(currentRef))
                {
                    scr_System_CampaignManager.current.party.RemoveFromParty(currentRef);
                }
                else
                {
                    scr_System_CampaignManager.current.party.AddToParty(currentRef);
                }
            }
            scr_System_CampaignManager.current.NotifyUpdate();
        }
    }

    public class ButtonValidator_AddStatus : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        string statusString;
        public ButtonValidator_AddStatus(scr_panel_COMmanager parent, scr_SelectableText text, string StatusID, string buttonText) : base(parent)
        {
            this.parent = parent;
            this.text = text;
            this.statusString = StatusID;
            text.SetText(buttonText);
        }
        Character_Trainable chara;

        public override bool IsButtonValid()
        {
            if (scr_System_CampaignManager.current.CurrentTargetRef < 0) return false;
            chara = scr_System_CampaignManager.current.CurrentTarget;
            if (chara == null) return false;
            return !chara.Stats.HasStatusByStringMatch(statusString);
            // unique id = statusID + itemRefID
        }

        public void OnClickButton()
        {
            scr_System_CampaignManager.current.CurrentTarget.Stats.AddOrModStatus(statusString);
        }
    }

    
    
    public class ButtonValidator_ChangeCOMTab : ButtonValidator, I_ButtonClickable
    {
        COMTabs target;
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        List<scr_SelectableText> filters;

        bool permanentDeactivate = false;

        public ButtonValidator_ChangeCOMTab(scr_panel_COMmanager parent, scr_SelectableText text, COMTabs target, List<scr_SelectableText> filters) : base(parent)
        {
            this.target = target;
            this.parent = parent;
            this.text = text;
            this.filters = filters;
            //text.toggleColor = text.baseColor;
            //text.baseColor = text.disableColor;
            if (scr_System_CentralControl.current.isSafeMode && target != COMTabs.Interaction)
            {
                permanentDeactivate = true;
                this.text.Text.text = "";
            }
        }

        public override bool IsButtonValid()
        {
            if (permanentDeactivate)
            { 

            }
            else if (parent.currentTab == target) text.Toggle(true, true);
            else text.Toggle(true, false);

            foreach (scr_SelectableText s in filters)
            {
                if (!parent.currentTab_Filters.Contains(s)) s.gameObject.SetActive(false);
                else s.gameObject.SetActive(true);
            }

            if (permanentDeactivate) return false;

            switch (target)
            { 
                case COMTabs.Interaction:
                    text.SetText("%%comManager_tab_act%%");
                    break;
                case COMTabs.Sex:
                    if (scr_System_CampaignManager.current.displaySex) text.SetText("%%comManager_tab_sex%%");
                    else text.SetText("%%comManager_tab_interact%%");
                    break;
                //case COMTabs.Inventory:
                //    text.SetText("%%comManager_tab_inventory%%");
                //    break;
                default:
                    break;
            }

            if (target == COMTabs.Interaction && scr_System_CampaignManager.current.Player.CurrentJob is Job_Sex_Group) return false;
            return true;
        }

        public void OnClickButton()
        {
            parent.ChangeCurrentTab(target);
            //scr_System_CampaignManager.current.NotifyUpdate();
        }
    }

    public scr_menu_changeRel prefab_ChangeRel;
    public class ButtonValidator_TalkToChara : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;

        public ButtonValidator_TalkToChara(scr_panel_COMmanager parent, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.text = text;
        }

        public override bool IsButtonValid()
        {
            if (scr_System_CampaignManager.current.CurrentTarget == null || scr_System_CampaignManager.current.CurrentTarget == scr_System_CampaignManager.current.Player)
            {
                tooltip = LocalizeDictionary.QueryThenParse("com_special_changeRel_notarget");
                return false;

            }
            else
            {
                tooltip = "";
                return true;
            }
        }

        public void OnClickButton()
        {
            var player = scr_System_CampaignManager.current.Player;
            var target = scr_System_CampaignManager.current.CurrentTarget;

            DialogueGreetingUtility.TryStartFaceToFaceDialogue(parent, player, target);

            // fire OnDialogue globally: every OnDialogue-triggered Event checks CampaignManager.current.CurrentTarget
            // itself (via TargetScope.CurrentTarget) and only the single highest-priority match runs
            var started = scr_UpdateHandler.current.EventHandler.Trigger(player, EventTrigger.OnDialogue, true);

            if (started != null)
            {
                scr_System_CampaignManager.current.ChangeCurrentViewMode(ViewMode.View_Logs);
                scr_UpdateHandler.current.EventHandler.Run();
                scr_System_CampaignManager.current.NotifyUpdate(false);
            }
        }
    }
    public class ButtonValidator_DebugAddItemToRoom : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        string itemID;
        Item_Base item;

        public ButtonValidator_DebugAddItemToRoom(scr_panel_COMmanager parent, scr_SelectableText text, string itemID):base(parent)
        {
            this.parent = parent;
            this.text = text;
            this.itemID = itemID;
            item = scr_System_Serializer.current.GetByNameOrID_Item_Base(itemID);

        }

        public override bool IsButtonValid()
        {
            return (item != null);
        }

        public void OnClickButton()
        {
            scr_System_CampaignManager.current.CurrentRoom.AddItem(WorldManager.Instantiate(itemID));
            //scr_System_CampaignManager.current.NotifyUpdate();
        }
    }

    public class ButtonValidator_DebugTimeStop : ButtonValidator, I_ButtonClickable
    {

        scr_SelectableText text;

        public ButtonValidator_DebugTimeStop(scr_Menu parent, scr_SelectableText text) : base(parent)
        {
            this.text = text;
            on = LocalizeDictionary.QueryThenParse("com_special_timestop_begin");
            off = LocalizeDictionary.QueryThenParse("com_special_timestop_end");
        }

        string on, off;

        public override bool IsButtonValid()
        {
            if (scr_System_Time.current.TimeStop)
            {
                text.SetText(off);
                text.Toggle(true, true);
            }
            else
            {
                text.SetText(on);
                text.Toggle(true, false);
            }
            return true;
        }

        public void OnClickButton()
        {
            scr_System_CampaignManager.current.ToggleTimeStop();
            //scr_System_CampaignManager.current.NotifyUpdate();
        }
    }


    public class ButtonValidator_COMOptions: ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        ActionPackageOptions op;
        Action Callback;
        public ButtonValidator_COMOptions(scr_panel_COMmanager parent, scr_SelectableText text, ActionPackageOptions op, Action Callback) : base(parent)
        {
            this.parent = parent;
            this.text = text;
            this.op = op;
            this.Callback = Callback;
        }
        public override bool IsButtonValid()
        {
            if (text == null || !text.gameObject.activeInHierarchy) return false;
            return parent.COMOptionsPanel.Active;
        }

        public void OnClickButton()
        {
            op.callback.Invoke();
            Callback.Invoke();
            parent.COMOptionsPanel.Active = false;
        }
    }

    public class ButtonValidator_UndressAll : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        int revealingScoreFilter;
        bool isPlayer;
        bool safeMode = scr_System_CentralControl.current.isSafeMode;
        public ButtonValidator_UndressAll(scr_panel_COMmanager parent, scr_SelectableText text, bool isPlayer, int revealingScoreFilter) : base(parent)
        {
            this.parent = parent;
            this.text = text;
            this.revealingScoreFilter = revealingScoreFilter;
            this.isPlayer = isPlayer;
            this.noValidate = true;
        }
        Character_Trainable chara;
        ActionPackage_Wardrobe package;

        public override bool IsButtonValid()
        {
            package = null;
            if (!text.gameObject.activeInHierarchy) return false;

            //if (scr_System_CampaignManager.current.CurrentTargetRef < 0) return false;
            chara = ( isPlayer ? scr_System_CampaignManager.current.Player : scr_System_CampaignManager.current.CurrentTarget );
            if (chara == null) return false;

            // the undress-all command: acceptance checked by the receiver, applied once the package executes
            package = parent.MakeWardrobePackage(chara, false, BodyEquipLayer.None, true, -1, revealingScoreFilter);
            return ValidateWardrobePackage(package, out tooltip);
        }

        public void OnClickButton()
        {
            parent.SubmitWardrobePackage(package, text.Text.text);
        }
    }

    public class ButtonValidator_UndressLayers : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        BodyEquipLayer layer;
        int revealingScoreFilter;
        bool isPlayer;
        bool safeMode = scr_System_CentralControl.current.isSafeMode;
        public ButtonValidator_UndressLayers(scr_panel_COMmanager parent, scr_SelectableText text, bool isPlayer, int revealingScoreFilter) : base(parent)
        {
            this.parent = parent;
            this.text = text;
            this.revealingScoreFilter = revealingScoreFilter;

            this.isPlayer = isPlayer;
            this.noValidate = true;
        }
        Character_Trainable chara;
        ActionPackage_Wardrobe package;

        public override bool IsButtonValid()
        {
            package = null;
            if (!text.gameObject.activeInHierarchy) return false;

            chara = (isPlayer ? scr_System_CampaignManager.current.Player : scr_System_CampaignManager.current.CurrentTarget);
            if (chara == null) return false;

            // outermost layer with something to take off; its command (acceptance by layer) runs as a package
            for (int i = (int)BodyEquipLayer.Outer; i > (int)BodyEquipLayer.None; i--)
            {
                layer = (BodyEquipLayer)i;

                if (chara.NeedUndress((BodyEquipLayer)(i - 1), (Revealing)revealingScoreFilter))
                {
                    this.text.SetText("%%comManager_com_undress_" + layer.ToString() + "%%");
                    package = parent.MakeWardrobePackage(chara, false, layer, false, -1, revealingScoreFilter);
                    return ValidateWardrobePackage(package, out tooltip);
                }
            }

            if (safeMode) this.text.SetText(" - ");
            else this.text.SetText("%%comManager_com_undress_" + layer.ToString() + "%%");
            tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_tooltip_nothingToUndress");
            return false;
        }

        public void OnClickButton()
        {
            parent.SubmitWardrobePackage(package, text.Text.text);
        }
    }

    public class ButtonValidator_RedressLayers : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        BodyEquipLayer layer;
        int revealingScoreFilter;
        bool isPlayer;
        public ButtonValidator_RedressLayers(scr_panel_COMmanager parent, scr_SelectableText text, bool isPlayer, int revealingScoreFilter) : base(parent)
        {
            this.parent = parent;
            this.text = text;
            this.revealingScoreFilter = revealingScoreFilter;

            this.isPlayer = isPlayer;
            this.noValidate = true;
        }
        Character_Trainable chara;
        ActionPackage_Wardrobe package;

        public override bool IsButtonValid()
        {
            package = null;
            if (!text.gameObject.activeInHierarchy) return false;

            chara = (isPlayer ? scr_System_CampaignManager.current.Player : scr_System_CampaignManager.current.CurrentTarget);
            if (chara == null) return false;

            if (chara.CurrentJob is Job_Sex_Group)
            {
                this.tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_tooltip_noRedressDuringSex");
                return false;
            }

            // worn items stay in the inventory: the first layer (inner to outer) Redress would put something on
            for (int ii = (int)BodyEquipLayer.Skin; ii <= (int)BodyEquipLayer.Outer; ii++)
            {
                layer = (BodyEquipLayer)ii;
                if (chara.CanRedress(layer))
                {
                    this.text.SetText("%%comManager_com_redress_" + layer.ToString() + "%%");
                    package = parent.MakeWardrobePackage(chara, true, layer, false, -1, revealingScoreFilter);
                    return ValidateWardrobePackage(package, out tooltip);
                }
            }

            this.text.SetText("%%comManager_com_redress_" + layer.ToString() + "%%");
            tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_tooltip_nothingToRedress");
            return false;
        }

        public void OnClickButton()
        {
            parent.SubmitWardrobePackage(package, text.Text.text);
        }
    }

    public class ButtonValidator_FixClothes : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        bool isPlayer;
        public ButtonValidator_FixClothes(scr_panel_COMmanager parent, scr_SelectableText text, bool isPlayer) : base(parent)
        {
            this.parent = parent;
            this.text = text;

            this.isPlayer = isPlayer;
            this.noValidate = true;
        }
        Character_Trainable chara;
        ActionPackage_Wardrobe package;

        public override bool IsButtonValid()
        {
            package = null;
            if (!text.gameObject.activeInHierarchy) return false;

            chara = (isPlayer ? scr_System_CampaignManager.current.Player : scr_System_CampaignManager.current.CurrentTarget);
            if (chara == null) return false;


            if (chara.CurrentJob is Job_Sex_Group)
            {
                this.tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_tooltip_noRedressDuringSex");
                return false;
            }

            // worn items stay in the inventory: valid while Redress would put something on (checked by the package)
            package = parent.MakeWardrobePackage(chara, true, BodyEquipLayer.None, true, -1, (int)Revealing.ShapeReveal);
            return ValidateWardrobePackage(package, out tooltip);
        }

        public void OnClickButton()
        {
            parent.SubmitWardrobePackage(package, text.Text.text);
        }
    }

    public class ButtonValidator_equipSingle : ButtonValidator, I_ButtonClickable
    {

        int charaRef = -1;
        int equipRef = -1;
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        Character_Trainable chara;
        Item_Instance item = null;
        ItemComponent_Equippable eq = null;
        public ButtonValidator_equipSingle(scr_Menu parent, int charaRef, int equipRef, scr_SelectableText text) : base(parent)
        {
            this.parent = parent as scr_panel_COMmanager;
            this.charaRef = charaRef;
            this.chara = scr_System_CampaignManager.current.FindInstanceByID(charaRef);
            this.equipRef = equipRef;
            this.text = text;
            item = chara != null && chara.Body != null ? chara.Body.ResolveEquip(equipRef) : null;
            if (item != null) eq = item.Comp_Equippable;

            text.isButtonToggle = true;
            text.useDisabledColorWhenUntoggled = true;
            this.noValidate = true;
        }
        bool isEquipped, isVisible, allowDuringSex;
        public override bool IsButtonValid()
        {

            //if (!text.gameObject.activeInHierarchy) return false;
            if (eq == null || item == null) return false;
            //Debug.LogError("Chara " + chara.FullName + " inventory " + chara.inventory_ref.ToArray().ToString());
            //Debug.LogError("EquipRef " + equipRef +" displayName "+item.DisplayName);

            text.SetText(item.DisplayName);

            var equippedPart = chara.GetPartByEquipRef(equipRef);

            // worn items stay in the inventory: worn = found in a body slot
            isEquipped = equippedPart != null;
            // coverage of the item's own slots (or of the organ it sits on), not the whole part
            var equippedOrgan = isEquipped ? equippedPart.GetInternalByEquipRef(equipRef) : null;
            int coverScore = !isEquipped ? 0
                : equippedOrgan != null ? equippedOrgan.GetRevealingScore(eq.equipLayer)
                : equippedPart.GetRevealingScore(eq.equipLayer, eq.equipSlot);
            isVisible = scr_System_CampaignManager.current.DebugMode || coverScore <= 1;
            allowDuringSex = !(chara.CurrentJob is Job_Sex_Group) || (int)eq.revealing <= 0;
            package = null;

            bool returnVal = true;
            // unequip: the item layer's undress command (acceptance by layer)
            if (isEquipped) text.Toggle(true, true);
            else
            {   // only allow re-equip during sex if satisfy condition
                if (allowDuringSex) text.Toggle(true, false);
                else
                {
                    tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_tooltip_noRedressDuringSex");
                    returnVal = false;
                    text.Toggle(true, false);
                }
            }

            if (!isVisible) text.gameObject.SetActive(false);
            else text.gameObject.SetActive(true);

            if (returnVal && isVisible)
            {
                package = parent.MakeWardrobePackage(chara, !isEquipped, eq.equipLayer, false, equipRef, -1);
                returnVal = ValidateWardrobePackage(package, out tooltip);
            }

            // the item's own tooltip first (slots, effects), then the action's text
            string itemTooltip = item.Tooltip;
            if (!string.IsNullOrEmpty(itemTooltip))
                tooltip = string.IsNullOrEmpty(tooltip) ? itemTooltip : itemTooltip + "\n\n" + tooltip;

            return returnVal;
        }

        ActionPackage_Wardrobe package;


        public void OnClickButton()
        {
            parent.SubmitWardrobePackage(package, text.Text.text);
        }
    }

    public class ButtonValidator_activeToy : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        scr_SelectableText text;
        int wearerRef;
        int itemRefID;
        string label;

        public ButtonValidator_activeToy(scr_panel_COMmanager parent, int wearerRef, int itemRefID, string label, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.wearerRef = wearerRef;
            this.itemRefID = itemRefID;
            this.label = label ?? "";
            this.text = text;
            this.noValidate = true;
        }

        public override bool IsButtonValid()
        {
            if (wearerRef < 0)
            {
                var inHand = scr_System_CampaignManager.current?.FindItemInstanceByID(itemRefID);
                if (inHand == null || parent.currentSexJob == null || !parent.currentSexJob.HasActiveInHandToy(itemRefID))
                {
                    text.gameObject.SetActive(false);
                    return false;
                }
                text.gameObject.SetActive(true);
                text.SetText(label);
                tooltip = inHand.Tooltip;
                return true;
            }
            var wearer = scr_System_CampaignManager.current?.FindInstanceByID(wearerRef);
            var item = wearer?.Body?.ResolveEquip(itemRefID);
            if (wearer == null || item == null || !wearer.Body.IsEquipped(itemRefID))
            {
                text.gameObject.SetActive(false);
                return false;
            }
            text.gameObject.SetActive(true);
            text.SetText(label);
            tooltip = item.Tooltip;
            return true;
        }

        public void OnClickButton()
        {
            parent.LoadActiveToyPanel(wearerRef, itemRefID, label);
        }
    }

    public class ButtonValidator_activeToyAction : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_COMmanager parent;
        string label;
        ActionPackage ap;
        Action customAction;
        scr_SelectableText text;

        public ButtonValidator_activeToyAction(scr_panel_COMmanager parent, string label, ActionPackage ap, Action customAction) : base(parent)
        {
            this.parent = parent;
            this.label = label ?? "";
            this.ap = ap;
            this.customAction = customAction;
        }

        public override bool IsButtonValid()
        {
            if (text == null)
            {
                foreach (var kv in parent.validatorsByID)
                    if (kv.Value == this && parent.buttonsByID.TryGetValue(kv.Key, out var t)) { text = t; break; }
            }
            text?.SetText(label);
            if (text != null) text.linkText = label;
            if (customAction != null)
            {
                tooltip = label;
                return true;
            }
            if (ap == null) return false;
            bool ok = ap.Validate();
            if (ok)
            {
                tooltip = ap.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip"));
            }
            else
            {
                ap.tooltip.RemoveAll(x => string.IsNullOrEmpty(x));
                tooltip = ap.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_comInvalid"))
                    .Replace("$tooltips$", string.Join("\n", ap.tooltip));
            }
            return ok;
        }

        public void OnClickButton()
        {
            parent.childCOMPanel.Active = false;
            if (customAction != null)
            {
                customAction();
                return;
            }
            parent.SubmitActiveToyPackage(ap, label);
        }
    }

}
