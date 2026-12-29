using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class scr_Canvas_Management : scr_Menu, IPointerClickHandler
{

    public List<Manageable> factions = new List<Manageable>();
    protected Manageable currentFaction = null;
    public Manageable CurrentFaction { get { return currentFaction; } set { currentFaction = value; } }

    public TMP_Text production_results;
   // public RectTransform inventoryList;
    public TMP_Text chara_warnings;

    public initScript_ManagementOverview overviewScript;

    public Image background;

    public RectTransform factionsRect;
    public scr_SelectableText prefab_factionBTN;

    public void InitializeWithArgument(Manageable targetFaction = null)
    {
        if (!initialized) Initialize();

        factions.Clear();
        if (targetFaction != null)
        {
            factions.Add(targetFaction);
        }

        var ms = scr_System_CampaignManager.current.Player.FactionManager.ManagerFactions;
        foreach (var m in ms)
        {
            if (m != null && !factions.Contains(m)) factions.Add(m);
        }

        foreach (var m in factions)
        {
            MakeButton_Faction(m);
        }


        LoadFactionData(GetDefaultFaction(targetFaction));
    }

    /// <summary>
    /// Picks which faction this canvas opens on. An explicit targetFaction always wins (unchanged
    /// behavior). Otherwise, prefers wherever the player physically is (their current room's faction)
    /// over wherever they're scheduled to work this hour, over their home faction - only ever picking
    /// something already in `factions` (targetFaction + the player's ManagerFactions), so the result is
    /// always loadable. Falls back to the first entry in `factions` (the old priority-order behavior)
    /// if none of those apply.
    /// </summary>
    private Manageable GetDefaultFaction(Manageable targetFaction)
    {
        if (targetFaction != null) return targetFaction;

        var player = scr_System_CampaignManager.current.Player;

        var roomFaction = player.CurrentRoom == null ? null : player.CurrentRoom.FactionOwner?.Faction;
        if (roomFaction != null && factions.Contains(roomFaction)) return roomFaction;

        var workFaction = player.FactionManager.CurrentJobScheduleFaction();
        if (workFaction != null && factions.Contains(workFaction)) return workFaction;

        foreach (var home in player.FactionManager.HomeFactions)
            if (home != null && factions.Contains(home)) return home;

        foreach (var f in factions)
            if (f != null) return f;

        return null;
    }

    public IEnumerator loadbg(string a)
    {
        if (scr_System_CentralControl.current.GetSprite(a, out var sprite))
        {
            background.sprite = sprite;
        }
        else
        {
            Texture2D loaded = null;
            yield return AssetsLoader.LoadTextureCoroutine(a, texture => loaded = texture);
            background.sprite = scr_System_CentralControl.current.MakeSprite(a, loaded);
        }
    }
    protected override void Awake()
    {
        base.Awake();
        homef = LocalizeDictionary.QueryThenParse("management_faction_home_nameplate");
        workf = LocalizeDictionary.QueryThenParse("management_faction_work_nameplate");
        otherf = LocalizeDictionary.QueryThenParse("management_faction_others_nameplate");
        this.m_Canvas.overrideSorting = true;
        factions = new List<Manageable>();
        button_alwaysValid = new ButtonValidator_AlwaysTrue(this);
    }

    string homef, workf, otherf;

    Coroutine co = null;

    public void LoadFactionData(Manageable m)
    {
        if (CurrentFaction != null && CurrentFaction == m) return;
        if (m == null) return;

        CurrentFaction = m;

        if (false && m.backgroundIMG != "")
        {
            if (co != null)
            {
                StopCoroutine(co);
                co = null;
            }
            co = StartCoroutine(loadbg(m.backgroundIMG));
        }

        currentTab = Tab_Overview;
        initialized_faction_overview = false;
        initialized_faction_productions = false;
        initialized_faction_charaList = false;

        foreach (var temp in m.printDebugInfo_RoomOwners())
        {
            writeLine(temp, list_PrivateRooms);
        }

        Tab_Overview.gameObject.SetActive(true);
        Initialize_FactionOverview();
        Initialize_FactionProduction();

        ValidateAll();
    }






    public RectTransform currentTab;


    /////// OVERVIEW TAB
    public RectTransform Tab_Overview;
    private bool initialized_faction_overview = false;
    private void Initialize_FactionOverview()
    {
        if (initialized_faction_overview) return;
        else initialized_faction_overview = true;

        overviewScript.Initialize(CurrentFaction);

    }

    /////// ROOM EDIT TAB
    public RectTransform Tab_RoomEdit;
    public initscript_roomEdit roomEditScript;
    private void Initialize_FactionRoomEdit()
    {
        roomEditScript.Initialize(CurrentFaction);
    }



    /////// PRODUCTION TAB
    public initscript_production initscript_production;
    private bool initialized_faction_productions = false;

    private void Initialize_FactionProduction()
    {
        if (initialized_faction_productions) return;
        else initialized_faction_productions = true;

        initscript_production.Initialize(CurrentFaction);

       // if (loadedOrders == null) loadedOrders = new List<Manageable.ProductionOrder>();
    }

    private void CalculateProductionWarning()
    {
        //production_results.text = currentFaction.printDebugInfo_Orders();
        currentFaction.RefreshProductionAlertMSG();
        foreach (var partner in currentFaction.InventoryPartners)
            partner.RefreshProductionAlertMSG();

        //CurrentFaction.Inventory.PrintContent(ref inventoryList, prefab_text_link);
        //inventoryListing.text = CurrentFaction.Inventory.PrintContent(true, true);
    }



    /// <summary>
    /// Allow calling on nonexisting values
    /// </summary>
    /// <param name="optionID"></param>
    public void DestroyCOMButton(int optionID)
    {
        if (validatorsByID.TryGetValue(optionID, out var validator))
        {
            validatorsByID.Remove(optionID);
            validator.Destroy();
        }

        if (buttonsByID.TryGetValue(optionID, out var text))
        {
            buttonsByID.Remove(optionID);

            text.gameObject.SetActive(false);
            Destroy(text.gameObject);
        }
    }

    public bool RegisterButton(int optionID, scr_SelectableText button, ButtonValidator validator)
    {
        if (!buttonsByID.ContainsKey(optionID))
        {
            button.Initialize(this, validator);
            button.optionID = optionID;
            buttonsByID.Add(button.optionID, button);
            validatorsByID.Add(button.optionID, button.Validator);
            button.Validate();
            return true;
        }
        else return false;
    }

    /////// EXPS TAB
    public RectTransform Tab_Expeditions;
    bool initialized_faction_expsList = false;
    public initScript_Expeditions Script_Expeditions;
    private void Initialize_FactionExpsList(bool forceRefresh)
    {
        if (initialized_faction_expsList && !forceRefresh) return;
        else initialized_faction_expsList = true;

        Script_Expeditions.Initialize(this, currentFaction, forceRefresh);

    }
    private void Initialize_FactionExpsList()
    {
        Initialize_FactionExpsList(false);
    }


    /////// CHARA TAB

    public RectTransform Tab_Jobs;




    public void RegisterButton(scr_SelectableText comp, int hash, ButtonValidator validator)
    {
        comp.optionID = AssertUniqueHash(hash);
        buttonsByID.Add(comp.optionID, comp);
        validatorsByID.Add(comp.optionID, comp.Validator);
    }


    public Character_Trainable currentChara;

    public moveOrderScriptBTN moveBoxScript = null;

    public delegate void Initializer();

    public initScript_ManageChara Script_ManageChara;

    private bool initialized_faction_charaList = false;
    private void Initialize_FactionCharaList()
    {
        if (initialized_faction_charaList) return;
        else initialized_faction_charaList = true;

        Script_ManageChara.Initialize();

    }

    protected override void OnEnable()
    {
        if (currentTab == Tab_Overview)  Initialize_FactionOverview(); 
        else if (currentTab == initscript_production.selfTab) Initialize_FactionProduction();
        else if (currentTab == Tab_Jobs) Initialize_FactionCharaList();
        else if (currentTab == Tab_Expeditions) Initialize_FactionExpsList(true);
        else if (currentTab == Tab_RoomEdit) Initialize_FactionRoomEdit();

        base.OnEnable();
    }



    public void SetCurrentChara(int charaRef)
    {
        Character_Trainable c = scr_System_CampaignManager.current.FindInstanceByID(charaRef);
        if (c != null) SetCurrentChara(c);
    }
    public void SetCurrentChara(Character_Trainable c)
    {
        currentChara = c;
        this.Script_ManageChara.SetCurrentChara(c);
    }

    I_ScheduleOption currentScheduleOption = null;
    public List<int> _currentHighlightHours = new List<int>();
    public List<int> CurrentHighlightHours { get
        {
            return _currentHighlightHours;
        } 
        set
        {
            _currentHighlightHours = value;
            ValidateAll();
        }
    }


    public I_ScheduleOption CurrentScheduleOption { get { return currentScheduleOption; } }

    string tooltip_playerOwnHours = null;
    /// <summary>
    /// True while the player is the selected character: their own hours come from the job posts they hold, so the
    /// tools editing the current faction's hours / status for them (single commands, Sandbox, use-default, job posts)
    /// are shown invalid with this tooltip - only the external job tab (button_ExternalMemberType) acts for the player.
    /// </summary>
    public bool IsPlayerOwnHoursLocked(out string tooltip)
    {
        tooltip = "";
        if (currentChara == null || currentChara.RefID != 0) return false;
        if (tooltip_playerOwnHours == null) tooltip_playerOwnHours = LocalizeDictionary.QueryThenParse("ui_management_jobs_schedule_tooltip_playerOwnHours");
        tooltip = tooltip_playerOwnHours;
        return true;
    }

    /// <summary>
    /// The action a click/drag gesture on the 24-hour grid resolves to - decided once by
    /// scr_ScheduleBox.OnPointerDown and replayed unchanged as the pointer drags over further boxes,
    /// then reset to None on release. Unlike CurrentScheduleOption, scr_ScheduleBox isn't a nested
    /// class here, so this needs a real public setter.
    /// </summary>
    ScheduleClickMode currentScheduleClickMode = ScheduleClickMode.None;
    public ScheduleClickMode CurrentScheduleClickMode { get { return currentScheduleClickMode; } set { currentScheduleClickMode = value; } }




    protected void RefreshCurrentChara()
    {
        if (!Script_ManageChara.chara_schedulebox.gameObject.activeInHierarchy) return;
        List<string> warnings = new List<string>();
        currentChara.FactionManager.ValidateSchedule(ref warnings);

        Manageable.Job_Schedule jbsch = currentFaction.GetSchedule(currentChara);
        if (Script_ManageChara.chara_schedulebox.transform.childCount >= 24 && jbsch != null)
        {

            for (int i = 0; i < 24; i++)
            {
                scr_ScheduleBox box = Script_ManageChara.chara_schedulebox.transform.GetChild(i).GetComponent<scr_ScheduleBox>();
                if (box != null)
                {
                    box.Refresh();
                }
            }
        }

        chara_warnings.text = String.Join("\n", warnings);
    }

    public RectTransform list_PrivateRooms;

    private void writeLine(string s, RectTransform parent)
    {
        RectTransform targetRect = Instantiate(prefab_text_standard);
        targetRect.GetComponent<TMP_Text>().text = s;

        targetRect.SetParent(parent, false);
    }

    public scr_menu_AddProductionOrder canvas_AddPO;
    public scr_Menu_AddTrade canvas_AddTR;
    public scr_AddTransfer canvas_AddTransfer;
    public scr_Menu_AddSalesOrder canvas_AddSO;



    public override void Initialize()
    {
        base.Initialize();

        foreach (scr_SelectableText button in GetComponentsInChildren<scr_SelectableText>(true))
        {
            // Debug.Log("Button " + button + " " + button.optionID);
            switch (button.optionID)
            {
                case 1: // overview tab
                    button.Initialize(this, new button_ChangeTab(this, button, Tab_Overview, Initialize_FactionOverview)); break;
                case 2: // productions tab
                    button.Initialize(this, new button_ChangeTab(this, button, initscript_production.selfTab, Initialize_FactionProduction)); break;
                case 3: // jobs tab
                    button.Initialize(this, new button_ChangeTab(this, button, Tab_Jobs, Initialize_FactionCharaList)); break;
                case 4: // expeditions tab
                    button.Initialize(this, new button_ChangeTab(this, button, Tab_Expeditions, Initialize_FactionExpsList, Script_Expeditions.GetExpeditionTabTooltip)); break;
                case 5: // room edit tab
                    button.Initialize(this, new button_ChangeTab(this, button, Tab_RoomEdit, Initialize_FactionRoomEdit)); break;
                case 12:
                    button.Initialize(this, new button_modifyLinkFaction(this)); break;
                case 20:    // add production order
                    button.Initialize(this, new initscript_production.Button_LoadCanvas_AddPO(this)); break;
                case 21:    // add trade order
                    button.Initialize(this, new initscript_production.Button_LoadCanvas_AddTR(this)); break;
                case 22:    // add transfer order
                    button.Initialize(this, new initscript_production.Button_LoadCanvas_AddTransfer(this)); break;
                case 23:   // add sales order
                    button.Initialize(this, new initscript_production.Button_LoadCanvas_AddSO(this)); break;
                case 31: // chara detail tab
                    button.Initialize(this, new button_CharaDetail(this)); break;
                case 32: // chara edit schedule
                    button.Initialize(this, new button_EditSchedule(this, button, Script_ManageChara.chara_schedulebox, Script_ManageChara.chara_scheduleBoxBG, Script_ManageChara.chara_scheduleCOMboxes)); break;
                case 40:  // add party 
                    button.Initialize(this, new ButtonValidator_partyCreate(this, button)); break;
                case 41:  // edit party members 
                    button.Initialize(this, new ButtonValidator_partyEditMembers(this, button)); break;
                case 42:  // edit party inventory 
                    button.Initialize(this, new ButtonValidator_AlwaysFalse(this)); break;
                case 43:
                    button.Initialize(this, new initScript_Expeditions.ButtonValidator_partyEditExpeditions(this, button, Script_Expeditions.SelextExpTooltip)); break;
                case 44:
                    button.Initialize(this, new initScript_Expeditions.ButtonValidator_StartExp(this, button)); break;
                case 45:
                    button.Initialize(this, new initScript_Expeditions.ButtonValidator_AllowPassNightToggle(this, button, Script_Expeditions.ExpeditionConfig.Duration)); break;
                case 46:
                    button.Initialize(this, new initScript_Expeditions.ButtonValidator_RecurringToggle(this, button, Script_Expeditions.ExpeditionConfig.CooldownTime, Script_Expeditions.OnEndEdit_Recurring)); break;
                case 47:
                    button.Initialize(this, new initScript_Expeditions.ButtonValidator_EditCamp(this, button)); break;
                case 48:
                    button.Initialize(this, new initScript_Expeditions.ButtonValidator_PrioritizeResting(this, button)); break;
                case 49:
                    button.Initialize(this, new initScript_Expeditions.ButtonValidator_AdjustStartHour(this, button, -1)); break;
                case 50: // edit room furniture
                    button.Initialize(this, new initscript_roomEdit.Button_EditFurniture(this)); break;
                case 51: // toggle room ownership edit mode on
                    button.Initialize(this, new initscript_roomEdit.Button_ToggleOwnerEditOn(this)); break;
                case 52: // toggle room ownership edit mode off
                    button.Initialize(this, new initscript_roomEdit.Button_ToggleOwnerEditOff(this)); break;
                case 53:
                    button.Initialize(this, new initScript_Expeditions.ButtonValidator_AdjustStartHour(this, button, 1)); break;
                case 54:
                    button.Initialize(this, new initScript_Expeditions.ButtonValidator_DepartNow(this, button)); break;
                case 9999: // exit
                    button.Initialize(this, button_alwaysValid); break;
                default:
                    button.Initialize(this, button_alwaysValid); break;
            }
            if (button.optionID != -1)
            {
                buttonsByID.Add(button.optionID, button);
                validatorsByID.Add(button.optionID, button.Validator);
            }

        }
        // Keep the inventory control in the transaction toolbar alongside Add Transfer.
        if (buttonsByID.TryGetValue(22, out var transfer))
        {
            var link = Instantiate(transfer, transfer.transform.parent, false);
            link.name = "faction_inventory_link";
            link.transform.SetSiblingIndex(transfer.transform.GetSiblingIndex() + 1);
            link.isButtonToggle = true;
            link.SetTextPreInit(LocalizeDictionary.QueryThenParse("faction_inventory_link"));
            RegisterButton(24, link, new InventoryLinkButton(this, link));

            // The prefab positions fixed-width children. Give the fourth
            // control its width and one spacing interval from the title.
            var toolbar = transfer.transform.parent;
            var title = (RectTransform)toolbar.GetChild(0);
            var spacing = toolbar.GetComponent<HorizontalLayoutGroup>()?.spacing ?? 10f;
            title.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                title.rect.width - ((RectTransform)link.transform).rect.width - spacing);
        }

    }

    sealed class InventoryLinkButton : ButtonValidator, I_ButtonClickable
    {
        readonly scr_Canvas_Management canvas;
        readonly scr_SelectableText button;

        public InventoryLinkButton(scr_Canvas_Management canvas, scr_SelectableText button) : base(canvas)
        {
            this.canvas = canvas;
            this.button = button;
            tooltip = LocalizeDictionary.QueryThenParse("faction_inventory_link_tooltip");
        }

        public override bool IsButtonValid()
        {
            var faction = canvas.CurrentFaction;
            button.Toggle(true, faction != null && faction.InventoryLinked);
            return faction != null && faction.isPlayerManagedFaction;
        }

        public void OnClickButton()
        {
            var faction = canvas.CurrentFaction;
            faction.SetInventoryLinked(!faction.InventoryLinked);
            canvas.initialized_faction_overview = false;
            canvas.initscript_production.Initialize(faction, true);
            var campaign = scr_System_CampaignManager.current;
            if (campaign.CurrentRoom != null) campaign.NotifyUpdate();
        }
    }

    public void UnloadButton(List<int> buttons)
    {
        foreach(var i in buttons)
        {
            this.buttonsByID.Remove(i);
            this.validatorsByID.Remove(i);
        }
    }

    public void MakeButton_PartyMembers(Character_Trainable c, scr_SelectableText button)
    {
        button.Initialize(this, new ButtonValidator_partyMemberSelect(this, button, c));
        button.SetText(c.FirstName);
        button.optionID = AssertUniqueHash(c.GetHashCode());

        buttonsByID.Add(button.optionID, button);
        validatorsByID.Add(button.optionID, button.Validator);

        button.Validate();
    }
    public void MakeButton_PartyMemberComp(Character_Trainable c, scr_SelectableText button, Manageable_Party.PartyComposition comp)
    {
        button.Initialize(this, new initScript_Expeditions.ButtonValidator_partyMemberTeamComp(this, button, c, comp));
        button.SetText(LocalizeDictionary.QueryThenParse($"PartyComposition_{comp}"));
        button.optionID = AssertUniqueHash(c.GetHashCode());

        buttonsByID.Add(button.optionID, button);
        validatorsByID.Add(button.optionID, button.Validator);

        button.Validate();
    }
    public void MakeButton_Party(Manageable_Party p, scr_partyBTN script, bool isKidnap = false)
    {
        var button = script.PartyButton;
        button.Initialize(this, new ButtonValidator_partySelect(this, script, p, isKidnap));
        button.SetText(p.FactionDisplayName);
        button.optionID = AssertUniqueHash(p.GetHashCode());

        buttonsByID.Add(button.optionID, button);
        validatorsByID.Add(button.optionID, button.Validator);

        button.Validate();
    }
    public scr_HoverableText SelectExpeditionExtraTooltip;
    public void MakeButton_Expedition(ExpeditionInstance exp, scr_SelectableText button, scr_partyBTN box)
    {
        button.Initialize(this, new initScript_Expeditions.ButtonValidator_selectExp(this, button, exp, box));
        button.SetText(exp.Base.DisplayName);
        button.optionID = AssertUniqueHash(exp.GetHashCode());

        buttonsByID.Add(button.optionID, button);
        validatorsByID.Add(button.optionID, button.Validator);

        button.Validate();
    }

    private void MakeButton_Faction(Manageable m)
    {
        var player = scr_System_CampaignManager.current.Player;

        scr_SelectableText button = Instantiate(prefab_factionBTN);
        button.SelfRect.SetParent(factionsRect, false);

        button.Initialize(this, new button_FactionSelect(this, button, m));
        button.SetText(m.FactionDisplayName);
        button.optionID = AssertUniqueHash(m.GetHashCode());

        buttonsByID.Add(button.optionID, button);
        validatorsByID.Add(button.optionID, button.Validator);

        button.Validate();
    }

    public Manageable_Party currentParty = null;
    public void LoadParty(Manageable_Party p, bool iskidnap = false, bool forceRefresh = false)
    {
        currentParty = p;
        Script_Expeditions.Draw(p, iskidnap, forceRefresh);
    }

    public void UpdatePartyNames()
    {
        foreach(var i in this.validatorsByID)
        {
            if (!(i.Value is ButtonValidator_partySelect)) continue;
            (i.Value as ButtonValidator_partySelect).OnClickButton();
        }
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
                case 9999: scr_System_SceneManager.current.UnloadLastCanvasFromScene(); break;
                default: break;
            }
        }
        ValidateAll();
    }

    public override void ValidateAll()
    {
        CalculateProductionWarning();
        base.ValidateAll();
        RefreshCurrentChara();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        // if click outside box
        if ((eventData.rawPointerPress.GetComponent<scr_Canvas_Management>() != null) || (eventData.button == PointerEventData.InputButton.Right && UtilityEX.isClickBelowDragThreshold(eventData)))
        {
            if (Script_ManageChara.chara_scheduleCOMboxes[0].gameObject.activeInHierarchy)
            {
                if (this.CurrentScheduleOption != null)
                {
                    this.currentScheduleOption = null;
                    ValidateAll();
                }
                else (validatorsByID[32] as I_ButtonClickable).OnClickButton();
            }
            else if (roomEditScript != null && roomEditScript.EditMode)
            {
                roomEditScript.EditMode = false;
                ValidateAll();
            }
            else scr_System_SceneManager.current.UnloadLastCanvasFromScene();
        }
    }


    public scr_SelectableText MakeEventResolveButton(ExpeditionMessageEntry m, out scr_resolveEv mb)
    {
        mb = Instantiate(this.Script_Expeditions.prefab_resolveEventBtn);
        var b = mb.button;
        b.Initialize(this, new initScript_Expeditions.ButtonValidator_ResolveEvent(this, b, m, m.unresolved == null ? m.resolveEventName : m.unresolved.DisplayName));
        b.optionID = AssertUniqueHash(m.GetHashCode());

        buttonsByID.Add(b.optionID, b);
        validatorsByID.Add(b.optionID, b.Validator);

        b.Validate();
        return b;
    }
    

    public class button_ChangeTab : ButtonValidator, I_ButtonClickable
    {
        RectTransform target;
        new scr_Canvas_Management parent;
        scr_SelectableText text;
        Initializer init;
        Func<Manageable, string> disableTooltip = null;
       // scr_PointerEnterNotifier pointerhandler;
        public button_ChangeTab(scr_Canvas_Management parent, scr_SelectableText text, RectTransform target, Initializer init = null, Func<Manageable, string> disableTooltip = null) : base(parent)
        {
            this.parent = parent;
            this.text = text;
            this.target = target;
            this.init = init;
            this.disableTooltip = disableTooltip;
           // pointerhandler = text.GetComponent<scr_PointerEnterNotifier>();
           // pointerhandler.Initialize(parent, text.optionID);
        }

        public override bool IsButtonValid()
        {
            
            if (disableTooltip != null) this.tooltip = disableTooltip(parent.CurrentFaction);
            else this.tooltip = "";
            if (parent.currentTab != target)
            {
                text.Toggle(true, false);
                target.gameObject.SetActive(false);
            }
            else
            {
                text.Toggle(true, true);
                target.gameObject.SetActive(true);
            }
            return this.tooltip == "";
        }

        public void OnClickButton()
        {
            parent.currentTab = target;
            target.gameObject.SetActive(true);
            if (init != null) init();
        }
    }

    public class button_FactionSelect : ButtonValidator, I_ButtonClickable
    {
        new scr_Canvas_Management parent;
        scr_SelectableText text;
        Manageable faction;

        string tooltip2 = "";
        string title = "";
        public button_FactionSelect(scr_Canvas_Management parent, scr_SelectableText text, Manageable m) : base(parent)
        {
            this.parent = parent;
            this.text = text;
            this.faction = m;
            this.text.isButtonToggle = true;

            var player = scr_System_CampaignManager.current.Player;

            if (player.FactionManager.HomeFactions.Contains(m))
            {
                title = parent.homef;
                tooltip2 += LocalizeDictionary.QueryThenParse("management_faction_home_tooltip");
            }
            else if (player.FactionManager.WorkFactions.Contains(m))
            {
                title = parent.workf;
                tooltip2 += LocalizeDictionary.QueryThenParse("management_faction_work_tooltip");
            }
            else
            {
                title = parent.otherf;
            }
            tooltip2 += (tooltip2.Length > 0 ? "\n" : "") + LocalizeDictionary.QueryThenParse(m.ID);
            if (scr_System_CampaignManager.current.DebugMode) tooltip2 += (tooltip2.Length > 0 ? "\n" : "") + m.ID;
        }

        public override bool IsButtonValid()
        {
            text.SetText(title.Replace("$name$", faction.FactionDisplayName));
            tooltip = tooltip2;
            text.Toggle(true, parent.CurrentFaction == faction);
            return true;
        }

        public void OnClickButton()
        {
            parent.LoadFactionData(faction);
        }
    }


    public scr_Menu_CharaDetail prefab_Canvas_CharaDetail;
    public class button_CharaDetail : ButtonValidator, I_ButtonClickable
    {
        new scr_Canvas_Management parent;
        public button_CharaDetail(scr_Canvas_Management parent) : base(parent)
        {
            this.parent = parent;
        }

        public override bool IsButtonValid()
        {
            return parent.currentChara != null && parent.currentChara.RefID >= 0;
        }

        public void OnClickButton()
        {
            //, parent.transform.parent.GetComponent<RectTransform>()
            //Debug.Log($"parent null? {(parent == null)} parent canvas null? {(parent == null || parent.prefab_Canvas_CharaDetail == null)}");
            scr_Menu_CharaDetail detail = scr_System_SceneManager.current.LoadCanvasIntoScene(parent, parent.prefab_Canvas_CharaDetail).GetComponent<scr_Menu_CharaDetail>();
            detail.InitializeWithArgument(parent.currentChara.RefID);

            //scr_System_SceneManager.current.UnloadLastCanvasFromScene(typeof(scr_Canvas_Management));
        }
    }
        

    public class button_ManageProductionOrder_Add :ButtonValidator, I_ButtonClickable
    {

        new scr_Canvas_Management parent;
        public button_ManageProductionOrder_Add(scr_Canvas_Management parent, scr_SelectableText text, TMP_Text count) : base(parent)
        {
            this.parent = parent;
        }

        public override bool IsButtonValid()
        {

            return true;
        }

        public void OnClickButton()
        {

        }
    }

    public class button_ManageProductionOrder_AddCount : ButtonValidator, I_ButtonClickable
    {

        readonly Manageable source;
        Manageable.ProductionOrder order;
        TMP_Text text;
        public button_ManageProductionOrder_AddCount(scr_Canvas_Management parent, Manageable source, TMP_Text text, Manageable.ProductionOrder order) : base(parent)
        {
            this.source = source;
            this.order = order;
            this.text = text;
        }

        public override bool IsButtonValid()
        {
            if (!source.HasProductionOrder(order))
            {
                tooltip = "This Production Order no longer exists.";
                return false;
            }
            text.text = order.CountABS.ToString();
            return true;
        }

        public void OnClickButton()
        {
            if (UtilityEX.SHIFT && UtilityEX.CTRL) order.AddCount(1000);
            else if (UtilityEX.SHIFT) order.AddCount(100);
            else if (UtilityEX.CTRL) order.AddCount(10);
            else order.AddCount(1);
            //text.text = order.Count.ToString();
            //expectedWork.text = ((int)Math.Ceiling(order.Count * order.Recipe.workAmount / 60f)).ToString();
        }
    }

    public class button_ManageProductionOrder_ChangeType : ButtonValidator, I_ButtonClickable
    {
        new scr_Canvas_Management parent;
        Manageable.ProductionOrder order;
        scr_SelectableText text;
        public button_ManageProductionOrder_ChangeType(scr_Canvas_Management parent, scr_SelectableText text, Manageable.ProductionOrder order) : base(parent)
        {
            this.parent = parent;
            this.order = order;
            this.text = text;
        }
        public override bool IsButtonValid()
        {
            this.text.SetText(LocalizeDictionary.QueryThenParse(order.orderType.ToString()));
            return true;
        }
        public void OnClickButton()
        {
            order.orderType = 1 - order.orderType;
        }
    }

    public class button_ManageProductionOrder_ReduceCount : ButtonValidator, I_ButtonClickable
    {

        readonly Manageable source;
        Manageable.ProductionOrder order;
        TMP_Text text;
        public button_ManageProductionOrder_ReduceCount(scr_Canvas_Management parent, Manageable source, TMP_Text text, Manageable.ProductionOrder order) : base(parent)
        {
            this.source = source;
            this.order = order;
            this.text = text;
        }

        public override bool IsButtonValid()
        {
            if (!source.HasProductionOrder(order))
            {
                tooltip = "This Production Order no longer exists.";
                return false;
            }
            text.text = order.CountABS.ToString();
            if (order.CountABS > 0) return true;
            else return false;
        }

        public void OnClickButton()
        {
            //parent.currentFaction.AddProductionOrder(order.Recipe, -1);
            if (UtilityEX.SHIFT && UtilityEX.CTRL) order.AddCount(-1000);
            else if (UtilityEX.SHIFT) order.AddCount(-100);
            else if (UtilityEX.CTRL) order.AddCount(-10);
            else order.AddCount(-1);

            //expectedWork.text = ((int) Math.Ceiling( order.Count * order.Recipe.workAmount / 60f)).ToString();
        }
    }

    public class button_EditSchedule : ButtonValidator, I_ButtonClickable
    {
        new scr_Canvas_Management parent;
        RectTransform scheduleRect;
        List<RectTransform> comRects;
        scr_SelectableText button;
        Image background;
        bool isActive = false;

        string notmanager, canteditmanager;
        public button_EditSchedule(scr_Canvas_Management parent, scr_SelectableText button, RectTransform scheduleRect, Image scheduleRectBG, List<RectTransform> comRects) : base(parent)
        {
            this.parent = parent;
            this.scheduleRect = scheduleRect;
            this.comRects = comRects;
            this.background = scheduleRectBG;
            isActive = false;
            this.button = button;
            foreach (var i in comRects) i.gameObject.SetActive(false);

            notmanager = LocalizeDictionary.QueryThenParse("ui_management_jobs_schedule_tooltip_notmanager");
            canteditmanager = LocalizeDictionary.QueryThenParse("ui_management_jobs_schedule_tooltip_canteditmanager");
        }

        /// <summary>
        /// The player may open their own schedule (to switch / pause / resume their job posts on the external job tab -
        /// see IsPlayerOwnHoursLocked for what stays locked); other managers stay locked.
        /// </summary>
        public override bool IsButtonValid()
        {
            tooltip = "";
            if (parent.currentChara == null) return false;
            else if (!parent.currentFaction.isCharaManager(0))
            {
                tooltip = notmanager.Replace("$name$", parent.currentFaction.FactionDisplayName);
                return false;
            }
            else if (parent.currentChara.RefID == 0)
            {
                return true;
            }
            else if (parent.currentFaction.isCharaManager(parent.currentChara))
            {
                tooltip = canteditmanager;
                return false;
            }
            return true;
        }

        public void OnClickButton()
        {
            if (isActive)
            {
                isActive = !isActive;
                //parent.RefreshCurrentChara();
                parent.currentScheduleOption = null;
                parent.SetCurrentChara(parent.currentChara);
               // parent.ValidateAll();
            }
            else
            {
                isActive = !isActive;
            }
            button.Toggle(true, isActive);
            button.Validate();
            foreach (var i in comRects) i.gameObject.SetActive(isActive);
            for (var i = 0; i < parent.Script_ManageChara.chara_schedulebox.childCount; i++)
            {
                parent.Script_ManageChara.chara_schedulebox.GetChild(i).GetComponent<scr_ScheduleBox>().SetActive(isActive);
            }
            background.gameObject.SetActive(isActive);
        }
    }

    /// <summary>
    /// The "use default behavior" toggle - flips Manageable.UseCustomOverride for the current
    /// faction+character (see Character_Factions.GetUseCustomOverride/SetUseCustomOverride). Shown
    /// "on"/blue whenever UseCustomOverride is currently off (i.e. the predefined workModule schedule
    /// is in effect). Toggling never touches the underlying per-hour data, only which source is
    /// currently read - injected alongside the Sandbox option under the same allowCustomOverride gate,
    /// see OnChildActive.
    /// </summary>
    public class button_UseDefaultBehavior : ButtonValidator, I_ButtonClickable
    {
        new scr_Canvas_Management parent;
        scr_SelectableText button;
        scr_button_setHighlightCOM box;

        public button_UseDefaultBehavior(scr_Canvas_Management parent, scr_button_setHighlightCOM box, scr_SelectableText button) : base(parent)
        {
            this.parent = parent;
            this.button = button;
            this.box = box;
            //"(add default's workhours per day and workday per week info here)";
            button.isButtonToggle = true;
            tooltip_none = LocalizeDictionary.QueryThenParse("management_schedule_box_usedefault_none");
            tooltip_desc = LocalizeDictionary.QueryThenParse("management_schedule_box_usedefault_tooltip");
        }

        string tooltip_desc, tooltip_none;// = LocalizeDictionary.QueryThenParse("management_schedule_box_usedefault_none");

        public override bool IsButtonValid()
        {
            bool usingDefault = parent.currentChara == null || parent.CurrentFaction == null
                || !parent.currentChara.FactionManager.GetUseCustomOverride(parent.CurrentFaction);

            bool canUseDefault = parent.CurrentFaction.GetMemberType(parent.currentChara).workModule != null
                && parent.CurrentFaction.GetMemberType(parent.currentChara).workModule.activeHours.Count > 0;

            box.description.text = parent.CurrentFaction == null || parent.currentChara == null ? ""
                : tooltip_desc
                .Replace("$dayCount$", parent.CurrentFaction.GetWorkDayCountString(parent.currentChara))
                .Replace("$workdays$", parent.CurrentFaction.GetWorkDaysPerWeekString(parent.currentChara))
                .Replace("$workhours$", parent.CurrentFaction.GetWorkHoursPerDayString(parent.currentChara));

            if (parent.IsPlayerOwnHoursLocked(out var lockedTooltip))
            {
                button.Toggle(true, false);
                tooltip = lockedTooltip;
                return false;
            }
            else if (!canUseDefault)
            {
                button.Toggle(true, false);
                tooltip = tooltip_none;
                return false;
            }
            else
            {
                tooltip = "";
                button.Toggle(true, usingDefault);
                return true;
            }

        }

        public void OnClickButton()
        {
            if (parent.currentChara == null || parent.CurrentFaction == null) return;
            bool useCustom = parent.currentChara.FactionManager.GetUseCustomOverride(parent.CurrentFaction);
            parent.currentChara.FactionManager.SetUseCustomOverride(parent.CurrentFaction, !useCustom);
            parent.NotifyScheduleChanged();
        }
    }

    /// <summary>
    /// Shared behavior for picker buttons that select an I_ScheduleOption as parent.CurrentScheduleOption
    /// (see button_ScheduleCommand/button_ScheduleSandbox) - selecting toggles the button and highlights
    /// it, clicking again deselects. No hour-specific hover highlight, since a single command/Sandbox
    /// pick doesn't correspond to a fixed set of hours the way a MemberType's workModule does.
    /// </summary>
    public abstract class button_ScheduleOption : ButtonValidator, I_ButtonClickable, I_ScheduleHoverNotifiable
    {
        protected new scr_Canvas_Management parent;
        protected scr_SelectableText button;
        protected TMP_Text description;
        protected I_ScheduleOption option;

        protected button_ScheduleOption(scr_Canvas_Management parent, scr_button_setHighlightCOM box, I_ScheduleOption option) : base(parent)
        {
            this.parent = parent;
            this.button = box.button;
            this.button.isButtonToggle = true;
            this.description = box.description;
            this.option = option;
            box.notifyTarget = this;
        }

        public override bool IsButtonValid()
        {
            tooltip = "";
            button.Toggle(true, parent.CurrentScheduleOption == option);
            return true;
        }

        public void OnClickButton()
        {
            parent.currentScheduleOption = parent.currentScheduleOption != option ? option : null;
        }

        public virtual void NotifyPointerEnter()
        {
            parent.CurrentHighlightHours = null;
            parent.ValidateAll();
        }
        public void NotifyPointerExit()
        {
            parent.CurrentHighlightHours = null;
            parent.ValidateAll();
        }
    }

    /// <summary>
    /// Picks a specific COM as the current schedule "paint tool" - clicking one of the 24 hour boxes
    /// while this is selected assigns/unassigns that command on the clicked hour.
    /// </summary>
    public class button_ScheduleCommand : button_ScheduleOption
    {
        readonly COM com;

        public button_ScheduleCommand(scr_Canvas_Management parent, scr_button_setHighlightCOM box, scr_SelectableText buttonText, COM com)
            : base(parent, box, com != null ? new ScheduleOption_COM(com) : null)
        {
            this.com = com;
            if (com == null) description.text = "";

            buttonText.linkText = com != null ? com.tooltipID : "";
            buttonText.SetTextPreInit(com != null ? com.DisplayName() : "None");
        }

        public override bool IsButtonValid()
        {
            if (com == null) return false;

            bool usingDefault = parent.currentChara == null || parent.CurrentFaction == null
                || !parent.currentChara.FactionManager.GetUseCustomOverride(parent.CurrentFaction);

            bool canUseDefault = parent.CurrentFaction.GetMemberType(parent.currentChara).workModule != null
                && parent.CurrentFaction.GetMemberType(parent.currentChara).workModule.activeHours.Count > 0;

            if (parent.IsPlayerOwnHoursLocked(out var lockedTooltip))
            {
                if (parent.CurrentScheduleOption == option) parent.currentScheduleOption = null;
                button.Toggle(true, false);
                tooltip = lockedTooltip;
                description.text = parent.CurrentFaction.GetJobCOMAlertInfo(com, true);
                return false;
            }
            else if (canUseDefault && usingDefault)
            {
                if (parent.CurrentScheduleOption == option) parent.currentScheduleOption = null;
                button.Toggle(true, false);
                tooltip = "cannot set individual com when using default job assignment";
                description.text = parent.CurrentFaction.GetJobCOMAlertInfo(com, true);
                return false;
            }
            else
            {
                button.Toggle(true, parent.CurrentScheduleOption == option);
                tooltip = "";
                description.text = parent.CurrentFaction.GetJobCOMAlertInfo(com, true);
                return true;
            }
        }
    }

    /// <summary>
    /// The customOverride "Sandbox" pseudo-command as the current schedule paint tool - only injected
    /// into the singleCOM tab's picker list when the currently-managed character's MemberType allows
    /// it, see OnChildActive.
    /// </summary>
    public class button_ScheduleSandbox : button_ScheduleOption
    {
        public button_ScheduleSandbox(scr_Canvas_Management parent, scr_button_setHighlightCOM box, scr_SelectableText buttonText)
            : base(parent, box, new ScheduleOption_Sandbox())
        {
            description.text = LocalizeDictionary.QueryThenParse("management_schedule_box_sandbox_tooltip");

            buttonText.linkText = "";
            buttonText.SetTextPreInit(LocalizeDictionary.QueryThenParse("management_schedule_box_sandbox"));
        }

        public override bool IsButtonValid()
        {
            if (parent.currentChara == null || parent.CurrentFaction == null) return false;

            bool usingDefault = !parent.currentChara.FactionManager.GetUseCustomOverride(parent.CurrentFaction);

            // no activeHours on the current MemberType's workModule means there's no default schedule
            // to speak of, so this character can never be "using default" - Sandbox stays available.
            bool canUseDefault = parent.CurrentFaction.GetMemberType(parent.currentChara).workModule != null
                && parent.CurrentFaction.GetMemberType(parent.currentChara).workModule.activeHours.Count > 0;

            if (parent.IsPlayerOwnHoursLocked(out var lockedTooltip))
            {
                if (parent.CurrentScheduleOption == option) parent.currentScheduleOption = null;
                button.Toggle(true, false);
                tooltip = lockedTooltip;
                return false;
            }
            else if (!canUseDefault)
            {
                button.Toggle(true, false);
                tooltip = "no default assignment available";
                return false;
            }
            else if (usingDefault)
            {
                if (parent.CurrentScheduleOption == option) parent.currentScheduleOption = null;
                button.Toggle(true, false);
                tooltip = "cannot set individual com when using default job assignment";
                return false;
            }
            else
            {
                button.Toggle(true, parent.CurrentScheduleOption == option);
                tooltip = "";
                return true;
            }
        }
    }

    /// <summary>
    /// Assigns a non-manager, paid-workModule MemberType (a faction's own player-assignable shift
    /// status, see Manageable.AssignableMemberTypes) to a character instead of a raw JobPostPreset -
    /// replaces the character's guestStatus in memberTypeOwnerFaction rather than editing loose
    /// schedule hours, since the workModule's hours are read live off the MemberType (see
    /// Manageable.GetMemberTypeSchedule) and aren't stored per-character. Not an I_ScheduleOption pick:
    /// this replaces the character's whole status in memberTypeOwnerFaction outright, with its own
    /// hour-range conflict checking, rather than acting on a single clicked hour.
    /// <br/> Every assignable post is shown; a member may be moved to any post of the same kind of status
    /// (MemberType.SwapRefusal) whose assignRequirements they meet - the tab is manager-only. A character not
    /// holding a type here can't be assigned (joining is dialogue-event only). At the character's home the home
    /// status is replaced (Manageable.AddToFaction), at a workplace the work post (AddWorkFaction).
    /// </summary>
    public class button_ScheduleMemberType : ButtonValidator, I_ButtonClickable, I_ScheduleHoverNotifiable
    {
        new scr_Canvas_Management parent;
        scr_SelectableText button;
        TMP_Text description;

        MemberType targetMemberType;
        Manageable memberTypeOwnerFaction;
        bool isCurrent = false;

        public button_ScheduleMemberType(scr_Canvas_Management parent, scr_button_setHighlightCOM box, scr_SelectableText buttonText, MemberType memberType, Manageable memberTypeOwnerFaction) : base(parent)
        {
            this.parent = parent;
            this.button = box.button;
            button.isButtonToggle = true;
            this.description = box.description;

            this.targetMemberType = memberType;
            this.memberTypeOwnerFaction = memberTypeOwnerFaction;
            box.notifyTarget = this;

            description.text = Utility.BuildMemberTypeDescription(memberType);

            buttonText.linkText = "";
            buttonText.SetTextPreInit($"{this.memberTypeOwnerFaction.FactionDisplayName} : {(memberType != null ? memberType.DisplayName : "")}");
        }

        public override bool IsButtonValid()
        {
            tooltip = "";
            // assigning a MemberType replaces this faction's own guestStatus for chara outright -
            // no per-hour wipe/overwrite bookkeeping needed, since a character only ever has one
            // status per faction (unlike the loose per-hour JobPostPreset schedule).
            var chara = parent.currentChara;
            var currentStatus = memberTypeOwnerFaction.GetMemberType(chara);

            if (parent.IsPlayerOwnHoursLocked(out var lockedTooltip))
            {
                isCurrent = true; // a click does nothing
                tooltip = lockedTooltip;
                button.Toggle(true, currentStatus == this.targetMemberType);
                return false;
            }

            if (currentStatus == this.targetMemberType)
            {
                // the held post: shown selected, clicking it does nothing (leaving a job is dialogue-event only)
                isCurrent = true;
                button.Toggle(true, true);
                return true;
            }

            isCurrent = false;

            // every post is listed; the tab is manager-only, so any member may move to any post they qualify for (user
            // 2026-10-30, replaces "siblings of the held post only"): same kind of status (MemberType.SwapRefusal - the
            // lock flags) and the post's own requirements (MemberType.assignRequirements)
            string refusal = currentStatus == null ? LocalizeDictionary.QueryThenParse("ui_assignMemberType_notMember")
                : MemberType.SwapRefusal(currentStatus, this.targetMemberType);
            // the post's requirements: always all listed in the tooltip, unmet ones in the error color
            string requirements = "";
            bool requirementsMet = targetMemberType.assignRequirements == null
                || targetMemberType.assignRequirements.Check(chara, memberTypeOwnerFaction, targetMemberType, out requirements);
            if (refusal != "" || !requirementsMet)
            {
                if (refusal != "") tooltip += refusal + "\n";
                if (requirements != "") tooltip += requirements + "\n";
                button.Toggle(true, false);
                return false;
            }
            if (requirements != "") tooltip += requirements + "\n";

            var returnVal = true;
            bool ttip_overwrite_home = false;

            foreach (var hour in targetMemberType.workModule?.activeHours ?? new List<int>())
            {
                var f = chara.CurrentJobScheduleFaction(hour);
                if (f == null || f == memberTypeOwnerFaction)
                {
                    // free hour, or already this faction's own schedule (about to be overwritten)
                }
                else if (chara.FactionManager.HomeFactions.Contains(f))
                {
                    ttip_overwrite_home = true;
                }
                else
                {
                    returnVal = false;
                    tooltip += $"member type conflict with existing schedule from [{f.FactionDisplayName}]";
                    break;
                }
            }

            if (returnVal) tooltip += "will change member status in this faction\n";
            if (ttip_overwrite_home) tooltip += "will overwrite home faction job setting\n";

            button.Toggle(true, false);
            return returnVal;
        }

        public void OnClickButton()
        {
            var chara = parent.currentChara;
            // mirrors SetSchedule(Manageable, JobPostPreset)'s AddWorkFaction/RemoveWorkFaction
            // pattern - assigning a role registers memberTypeOwnerFaction as a work faction;
            // unassigning removes chara from it entirely rather than just reverting status.
            if (isCurrent) return;
            // chara already holds a type in memberTypeOwnerFaction (IsButtonValid): at their home, the home status is
            // replaced in place (AddToFaction changes a member's status); at a workplace - no sourceFaction, so the
            // salary source is kept
            if (chara.FactionManager.HomeFactions.Contains(memberTypeOwnerFaction)) memberTypeOwnerFaction.AddToFaction(chara, targetMemberType, false);
            else chara.FactionManager.AddWorkFaction(memberTypeOwnerFaction.ID, targetMemberType, false);
            parent.NotifyScheduleChanged();
        }

        public void NotifyPointerEnter()
        {
            parent.CurrentHighlightHours = GetTodayShiftHours(this.targetMemberType, memberTypeOwnerFaction, parent.currentChara);
            parent.ValidateAll();
        }
        public void NotifyPointerExit()
        {
            parent.CurrentHighlightHours = null;
            parent.ValidateAll();
        }
    }

    /// <summary>
    /// The hours the 24h grid (today) should highlight for memberType's shift: its activeHours that actually work today -
    /// day of the week and days off (WorkModuleInit.IsActiveAt, overnight hours checked against the day they started),
    /// with faction's holiday calendar for chara. Null without a workModule.
    /// </summary>
    static List<int> GetTodayShiftHours(MemberType memberType, Manageable faction, Character_Trainable chara)
    {
        var module = memberType?.workModule;
        if (module == null) return null;
        var calendar = faction != null && chara != null ? faction.HolidayCalendarFor(chara) : null;
        return module.activeHours.FindAll(h => module.IsActiveAt(h, 0, calendar));
    }

    /// <summary>
    /// External job tab: one of the posts (the held MemberType or one of its siblings) at a work faction the character
    /// already belongs to. Never joins or leaves - joining/quitting is dialogue-event only. Usable only from the faction
    /// the job was arranged from (Character_Factions.GetWorkFactionSourceOrDefault); elsewhere shown invalid with that source. Clicking a sibling switches
    /// the character's MemberType there (salary source kept) and resumes attending; clicking the held, attended type
    /// pauses it (Character_Factions.SetWorkPaused) - still a member, paying fees, but its shift no longer schedules them.
    /// </summary>
    public class button_ExternalMemberType : ButtonValidator, I_ButtonClickable, I_ScheduleHoverNotifiable
    {
        new scr_Canvas_Management parent;
        scr_SelectableText button;

        MemberType targetMemberType;
        Manageable workFaction;
        bool pauseOnClick = false;

        public button_ExternalMemberType(scr_Canvas_Management parent, scr_button_setHighlightCOM box, scr_SelectableText buttonText, MemberType memberType, Manageable workFaction) : base(parent)
        {
            this.parent = parent;
            this.button = box.button;
            button.isButtonToggle = true;

            this.targetMemberType = memberType;
            this.workFaction = workFaction;
            box.notifyTarget = this;

            box.description.text = Utility.BuildMemberTypeDescription(memberType);

            buttonText.linkText = "";
            buttonText.SetTextPreInit($"{this.workFaction.FactionDisplayName} : {(memberType != null ? memberType.DisplayName : "")}");
        }

        public override bool IsButtonValid()
        {
            tooltip = "";
            pauseOnClick = false;
            var chara = parent.currentChara;
            if (chara == null || targetMemberType == null || !chara.FactionManager.WorkFactions.Contains(workFaction))
            {
                button.Toggle(true, false);
                return false;
            }

            bool held = workFaction.GetMemberType(chara) == targetMemberType;
            bool paused = chara.FactionManager.IsWorkPaused(workFaction);

            // only the faction this job was arranged from (its source - salary / fee payer) may change its shift
            var source = chara.FactionManager.GetWorkFactionSourceOrDefault(workFaction.ID);
            if (source != parent.CurrentFaction)
            {
                tooltip += LocalizeDictionary.QueryThenParse("ui_management_jobs_schedule_tooltip_otherSource")
                    .Replace("$source$", source != null ? source.FactionDisplayName : "-");
                button.Toggle(true, held && !paused);
                return false;
            }

            if (held && !paused)
            {
                pauseOnClick = true;
                tooltip += "will pause: chara stays a member (fees still due) but does not go to this shift\n";
                button.Toggle(true, true);
                return true;
            }

            var returnVal = true;
            bool ttip_overwrite_home = false;

            if (targetMemberType.workModule != null)
            {
                foreach (var hour in targetMemberType.workModule.activeHours)
                {
                    // bookings are left out: the recreation planner moves/cancels them around a new shift itself
                    var f = chara.FactionManager.CurrentJobScheduleFaction(hour, 0, false);
                    if (f == null || f == workFaction)
                    {
                        // free hour, or this faction's own schedule (about to be replaced)
                    }
                    else if (chara.FactionManager.HomeFactions.Contains(f))
                    {
                        ttip_overwrite_home = true;
                    }
                    else
                    {
                        returnVal = false;
                        tooltip += $"member type conflict with existing schedule from [{f.FactionDisplayName}]";
                        break;
                    }
                }
            }

            if (returnVal)
            {
                if (!held) tooltip += "will change member status in this faction\n";
                if (paused) tooltip += "will resume attending this faction's shift\n";
            }
            if (ttip_overwrite_home) tooltip += "will overwrite home faction job setting\n";

            button.Toggle(true, false);
            return returnVal;
        }

        public void OnClickButton()
        {
            var chara = parent.currentChara;
            if (pauseOnClick) chara.FactionManager.SetWorkPaused(workFaction, true);
            else
            {
                // already a work faction: only the MemberType changes - no sourceFaction, so the salary source is kept
                if (workFaction.GetMemberType(chara) != targetMemberType) chara.FactionManager.AddWorkFaction(workFaction.ID, targetMemberType, false);
                chara.FactionManager.SetWorkPaused(workFaction, false);
            }
            parent.NotifyScheduleChanged();
        }

        public void NotifyPointerEnter()
        {
            parent.CurrentHighlightHours = GetTodayShiftHours(targetMemberType, workFaction, parent.currentChara);
            parent.ValidateAll();
        }
        public void NotifyPointerExit()
        {
            parent.CurrentHighlightHours = null;
            parent.ValidateAll();
        }
    }

    /// <summary>
    /// Assigns a JobPostPreset (a faction-wide bundle of hours+commands) to a character. Not currently
    /// instantiated anywhere in the live UI - superseded by button_ScheduleMemberType's per-status
    /// assignment - but left as-is since it's undecided whether this path gets removed or reused.
    /// </summary>
    public class button_setHighlightCOM : ButtonValidator, I_ButtonClickable, I_ScheduleHoverNotifiable
    {
        new scr_Canvas_Management parent;
        scr_SelectableText button;

        TMP_Text description;
        scr_SelectableText buttonText;

        Manageable.JobPostPreset preset = null;
        Manageable presetOwnerFaction = null;
        bool unset = false;


        public button_setHighlightCOM(scr_Canvas_Management parent, scr_button_setHighlightCOM box, scr_SelectableText buttonText, Manageable.JobPostPreset preset, Manageable presetOwnerFaction) : base(parent)
        {
            this.buttonText = buttonText;
            this.parent = parent;
            this.button = box.button;
            button.isButtonToggle = true;
            this.description = box.description;

            this.preset = preset;
            this.presetOwnerFaction = presetOwnerFaction;


            // button.SetText(preset.jobPostID);
            var strs = new List<string>();
            if (preset != null)
            {
                foreach (var cid in preset.workCommands)
                {
                    //Debug.Log($"preset workcommand {cid}");
                    var c_com = scr_System_Serializer.current.GetByNameOrID_COM(cid);
                    if (c_com != null) strs.Add(c_com.DisplayName());
                    else Debug.LogError($"CANNOT FIND WORK PRESET COMMAND {cid}");
                }
                description.text = LocalizeDictionary.QueryThenParse("management_jobpost_description_desc")
                    .Replace("$description$", String.Join(",", strs))
                    .Replace("$hourCount$", preset.activeHours.Count.ToString())
                    .Replace("$hourRange$", preset.PrintHourRanges)
                    .Replace("$payout$", preset.PrintPayout)
                    .Replace("$paymentCadence$", PaymentCadenceUtility.DisplayName(preset.paymentCadence))
                    .Replace("$days$", preset.PrintActiveDays)
                    .Replace("$dayCount$", preset.ActiveDayCountText)
                    .Replace("$additionalDescription$", "");

            }
            else description.text = "error";
            box.notifyTarget = this;

            buttonText.linkText = "";
            buttonText.SetTextPreInit($"{this.presetOwnerFaction.FactionDisplayName} : {preset.Name}");
        }

        public override bool IsButtonValid()
        {
            tooltip = "";
            // check if preset hours are occupied by any other faction else than self and/or home
            // if occupied, false.
            // else, true

            // on click:
            // non home will register work faction and overwrite home
            // home will wipe all other home preset and write self (ensuring no 2 job)
            // one faction only one preset
            // different faction preset can coexist as long as schedule no conflict
            var returnVal = true;
            var chara = parent.currentChara;
            bool ttip_overwrite_home = false;

            // self = home | job
            // target = null | home | job

            // home -> null, job -> null, home -> home, job -> home, allow
            // home -> job, job -> job, DISALLOW
            // nothing happens

            // if this is currently set, flag toggled and allow click (to cancel it)
            // if this is not currently set and there is conflict, disallow clicking

            foreach (var hour in preset.activeHours)
            {
                var f = chara.CurrentJobScheduleFaction(hour);
                if (f == null)
                {
                    // allow set
                    unset = false;
                }
                else if (f == this.presetOwnerFaction)  // same faction overwrite ?
                {
                    // same faction
                    var existingJobID = this.presetOwnerFaction.GetSchedule(chara).Get(hour).jobID;
                    if (existingJobID == this.preset.jobPostID)
                    {
                        // chara has already assigned identical jobpost, allow unset
                        unset = true;
                        button.Toggle(true, true);
                        break;
                    }
                }
                else if (chara.FactionManager.HomeFactions.Contains(f)) // target is home and self is obviously not home
                {
                    // allow overwriting homefaction
                    unset = false;
                    ttip_overwrite_home = true;
                }
                else
                {
                    returnVal = false;
                    tooltip += $"job preset conflict with existing schedule from [{f.FactionDisplayName}]";
                    break;
                }
            }

            if (returnVal)
            {
                tooltip += "will overwrite previous job setting, if any\n";
                if (!chara.FactionManager.HomeFactions.Contains(presetOwnerFaction)) tooltip += "chara will be added to job faction\n";
                List<string> s = new List<string>();
                if (!unset) chara.FactionManager.ValidateSchedule(ref s, preset.activeHours);
                this.tooltip += String.Join("\n", s)+"\n";
            }
            if (ttip_overwrite_home) tooltip += "will overwrite home faction job setting\n";
            if (unset)
            {
                tooltip += "will unset\n";
                button.Toggle(true, true);
            }
            else if (returnVal) button.Toggle(true, false);

            return returnVal;
        }

        public void OnClickButton()
        {
            var chara = parent.currentChara;

            for(int i = 0; i < 24; i++)
            {   // first wipe. one faction can only assign a single job preset to a chara, so we first wipe existing
                chara.FactionManager.SetSchedule(presetOwnerFaction, i, null);//.SetWorkHours(chara, i, null);
            }

            if(!unset)
            {   // then, if not unset, set this preset
                chara.FactionManager.SetSchedule(presetOwnerFaction, this.preset);
            }
            else
            {
                chara.FactionManager.SetSchedule(presetOwnerFaction, null);
            }
            parent.NotifyScheduleChanged();
        }

        public void NotifyPointerEnter()
        {
            parent.CurrentHighlightHours = this.preset.activeHours;

            //Debug.Log("NOTIFY POINTER ENTER");

            parent.ValidateAll();
        }
        public void NotifyPointerExit()
        {
            //Debug.Log("NOTIFY POINTER EXIT");

            parent.CurrentHighlightHours = null;
            parent.ValidateAll();
        }
    }

    public scr_button_setHighlightCOM prefab_setHighlightCOM;

    public enum JobAssignmentTab
    {
        singleCOM,
        jobPost,
        externalJob
    }
    Dictionary<JobAssignmentTab, List<int>> scheduleButtonHashes = new Dictionary<JobAssignmentTab, List<int>>();

    public void OnChildActive(JobAssignmentTab tabID, RectTransform rectTransform)
    {
        if (tabID != JobAssignmentTab.externalJob) ClearScheduleList(rectTransform);
        if (!scheduleButtonHashes.TryGetValue(tabID, out var tempListHash))
        {
            tempListHash = new List<int>();
            scheduleButtonHashes.Add(tabID, tempListHash);
        }

        switch(tabID)
        {
            case JobAssignmentTab.singleCOM:

                // only allow sandbox option in non-homefactions
                if (currentChara != null && !currentChara.FactionManager.HomeFactions.Contains(CurrentFaction) &&
                    currentFaction.GetMemberType(currentChara).allowCustomOverride)
                {
                    // default toggle

                    int useDefaultHash = AssertUniqueHash("schedule_usedefault_toggle".GetHashCode());

                    scr_button_setHighlightCOM useDefaultScr = Instantiate(prefab_setHighlightCOM);
                    RectTransform useDefaultRect = useDefaultScr.GetComponent<RectTransform>();
                    useDefaultRect.SetParent(rectTransform, false);
                    scr_SelectableText useDefaultComp = useDefaultScr.button;

                    useDefaultScr.description.text = "";
                    useDefaultComp.linkText = "";
                    useDefaultComp.SetTextPreInit(LocalizeDictionary.QueryThenParse("management_schedule_box_usedefault"));
                    useDefaultComp.Initialize(this, new button_UseDefaultBehavior(this, useDefaultScr, useDefaultComp));
                    useDefaultComp.optionID = useDefaultHash;

                    buttonsByID.Add(useDefaultComp.optionID, useDefaultComp);
                    validatorsByID.Add(useDefaultComp.optionID, useDefaultComp.Validator);

                    useDefaultComp.Validate();

                    tempListHash.Add(useDefaultHash);

                    // sandbox command

                    int sandboxHash = AssertUniqueHash("schedule_sandbox_option".GetHashCode());

                    scr_button_setHighlightCOM sandboxScr = Instantiate(prefab_setHighlightCOM);
                    RectTransform sandboxRect = sandboxScr.GetComponent<RectTransform>();
                    sandboxRect.SetParent(rectTransform, false);
                    scr_SelectableText sandboxComp = sandboxScr.button;

                    sandboxComp.Initialize(this, new button_ScheduleSandbox(this, sandboxScr, sandboxComp));
                    sandboxComp.optionID = sandboxHash;

                    buttonsByID.Add(sandboxComp.optionID, sandboxComp);
                    validatorsByID.Add(sandboxComp.optionID, sandboxComp.Validator);

                    sandboxComp.Validate();

                    tempListHash.Add(sandboxHash);
                }

                List<COM> list = new List<COM>();
                list.AddRange(currentFaction.JobPosts);
                list.RemoveAll(x => x == null);


                foreach (COM c in list)
                {
                    int hash = AssertUniqueHash( c.ID.GetHashCode() );

                    scr_button_setHighlightCOM scr = Instantiate(prefab_setHighlightCOM);
                    RectTransform r = scr.GetComponent<RectTransform>();
                    r.SetParent(rectTransform, false);
                    scr_SelectableText comp = scr.button;

                    comp.Initialize(this, new button_ScheduleCommand(this, scr, comp, c));
                    comp.optionID = hash;

                    buttonsByID.Add(comp.optionID, comp);
                    validatorsByID.Add(comp.optionID, comp.Validator);

                    comp.Validate();

                    tempListHash.Add(hash);
                    
                }


                break;
            case JobAssignmentTab.jobPost:
                var list2 = currentFaction.AssignableMemberTypes;

                foreach (var c in list2)
                {
                    int hash = AssertUniqueHash(c.ID.GetHashCode());

                    scr_button_setHighlightCOM scr = Instantiate(prefab_setHighlightCOM);
                    RectTransform r = scr.GetComponent<RectTransform>();
                    r.SetParent(rectTransform, false);

                    scr_SelectableText comp = scr.button;
                    comp.Initialize(this, new button_ScheduleMemberType(this, scr, comp, c, currentFaction));
                    comp.optionID = hash;
                    buttonsByID.Add(comp.optionID, comp);
                    validatorsByID.Add(comp.optionID, comp.Validator);
                    comp.Validate();
                    tempListHash.Add(hash);
                }

                break;
            case JobAssignmentTab.externalJob:
                // depends on the current character, so rebuilt on every character change - see RebuildExternalJobTab
                externalJobRect = rectTransform;
                externalJobBuiltForChara = null;
                externalJobBuiltForFaction = null;
                RebuildExternalJobTab();
                break;
        }

    }

    RectTransform externalJobRect = null;
    Character_Trainable externalJobBuiltForChara = null;
    Manageable externalJobBuiltForFaction = null;
    List<int> externalJobHashes = new List<int>();

    /// <summary>
    /// (Re)builds the external job tab for currentChara, if the tab is open and was not already built for this
    /// character and faction: for each of the character's work factions other than the current one, a button for the
    /// held MemberType and each of its siblings (button_ExternalMemberType). Called when the tab opens and from
    /// initScript_ManageChara.SetCurrentChara.
    /// </summary>
    public void RebuildExternalJobTab()
    {
        if (externalJobRect == null || !externalJobRect.gameObject.activeInHierarchy) return;
        if (externalJobBuiltForChara == currentChara && externalJobBuiltForFaction == currentFaction) return;

        ClearExternalJobButtons();
        ClearScheduleList(externalJobRect);
        externalJobBuiltForChara = currentChara;
        externalJobBuiltForFaction = currentFaction;
        if (currentChara == null) return;

        foreach (var faction in currentChara.FactionManager.WorkFactions)
        {
            if (faction == null || faction == currentFaction) continue;
            var held = faction.GetMemberType(currentChara);
            if (held == null) continue;

            foreach (var type in held.GetSiblings(true))
            {
                int hash = AssertUniqueHash((faction.ID + ":" + type.ID).GetHashCode());

                scr_button_setHighlightCOM scr = Instantiate(prefab_setHighlightCOM);
                RectTransform r = scr.GetComponent<RectTransform>();
                r.SetParent(externalJobRect, false);

                scr_SelectableText comp = scr.button;
                comp.Initialize(this, new button_ExternalMemberType(this, scr, comp, type, faction));
                comp.optionID = hash;
                buttonsByID.Add(comp.optionID, comp);
                validatorsByID.Add(comp.optionID, comp.Validator);
                comp.Validate();
                externalJobHashes.Add(hash);
            }
        }
    }

    void ClearExternalJobButtons()
    {
        UnregisterScheduleButtons(externalJobHashes);
    }

    void UnregisterScheduleButtons(List<int> hashes)
    {
        foreach (var hash in hashes)
        {
            buttonsByID.Remove(hash);
            if (validatorsByID.TryGetValue(hash, out var validator))
            {
                validatorsByID.Remove(hash);
                if (validator != null) validator.Destroy();
            }
        }
        hashes.Clear();
    }

    void ClearScheduleList(RectTransform rect)
    {
        if (rect == null) return;
        // Destroy is deferred, so bound traversal and hide old rows before repopulating.
        for (int i = rect.childCount - 1; i >= 0; i--)
        {
            var child = rect.GetChild(i).gameObject;
            child.SetActive(false);
            Destroy(child);
        }
    }

    public void OnChildDisable(JobAssignmentTab tabID, RectTransform rect)
    {
        // OnDisable also runs during shutdown; only release this tab's registrations here.
        if (scheduleButtonHashes.TryGetValue(tabID, out var hashes))
        {
            UnregisterScheduleButtons(hashes);
        }

        if (tabID == JobAssignmentTab.externalJob)
        {
            ClearExternalJobButtons();
            externalJobRect = null;
            externalJobBuiltForChara = null;
            externalJobBuiltForFaction = null;
        }
    }

    public void NotifyScheduleChanged()
    {
        
        ValidateAll();
    }

    public class ButtonValidator_charaSelect : ButtonValidator, I_ButtonClickable
    {
        //Character_Trainable target;

        int charaRefID;
        new scr_Canvas_Management parent;
        scr_SelectableText text;

        public ButtonValidator_charaSelect(scr_Canvas_Management parent, scr_SelectableText text, Character_Trainable chara) : base(parent)
        {
            this.charaRefID = chara.RefID;
            this.text = text;
            this.parent = parent;
            this.text.AttachOnHoverEnter(OnPointerEnter);
        }

        public override bool IsButtonValid()
        {
            //if (text == null) Debug.LogError("text null");
            if (parent.currentChara != null && parent.currentChara.RefID == charaRefID) text.Toggle(true, true);
            else text.Toggle(true, false);

            return true;
        }

        public void OnClickButton()
        {
            parent.SetCurrentChara(charaRefID);
            //parent.ValidateAll();
        }



        public void OnPointerEnter()
        {
            // OnPointerEnter is not hooked into page refresh, so we need to tie it manually
            parent.SetCurrentChara(charaRefID);
            parent.ValidateAll();
        }
    }


    public scr_Menu_addlinkfaction canvas_AddLink;
    public class button_modifyLinkFaction : ButtonValidator, I_ButtonClickable
    {
        new scr_Canvas_Management parent;
        public button_modifyLinkFaction(scr_Canvas_Management parent) : base(parent)
        {
            this.parent = parent;

        }

        string tempdisable = "temporarily disabled";
        public override bool IsButtonValid()
        {
            this.tooltip = LocalizeDictionary.QueryThenParse("ui_management_connectedFactions_edit_tooltip", "");

            if (parent.canvas_AddLink == null) return false;
            if (scr_System_CampaignManager.current.Factions.Count < 2)
            {
                string noneMsg = LocalizeDictionary.QueryThenParse("ui_management_connectedFactions_noneAvailable", "No faction can be added");
                this.tooltip = string.IsNullOrEmpty(this.tooltip) ? noneMsg : this.tooltip + "\n\n" + noneMsg;
                return false;
            }
            return true;
            //return parent.canvas_AddTR != null;
        }

        protected void OnChildExit()
        {
            //Debug.LogError("UNIMPLEMENTED");
            parent.overviewScript.Initialize(parent.CurrentFaction);
        }

        public void OnClickButton()
        {
            scr_Menu_addlinkfaction cvs = scr_System_SceneManager.current.LoadCanvasIntoScene(parent, parent.canvas_AddLink).GetComponent<scr_Menu_addlinkfaction>();
            cvs.InitializeWithArgument(this.parent.CurrentFaction, OnChildExit);
        }
    }

    public class ButtonValidator_partySelect : ButtonValidator, I_ButtonClickable
    {
        new scr_Canvas_Management parent;
        scr_SelectableText text;
        Manageable_Party party;
        scr_partyBTN script;
        bool isKidnap;
        public ButtonValidator_partySelect(scr_Canvas_Management parent, scr_partyBTN script, Manageable_Party party, bool isKidnap) : base(parent)
        {
            this.isKidnap = isKidnap;
            this.text = script.PartyButton;
            this.parent = parent;
            this.script = script;
            this.party = party;
            this.text.AttachOnHoverEnter(OnPointerEnter);

            if (isKidnap)
            {
                this.tooltip = party.Job.Expedition.Base.RescueConditionText;
            }
        }

        public override bool IsButtonValid()
        {
            //if (text == null) Debug.LogError("text null");
            if (!text.gameObject.activeInHierarchy) return false;

            if (parent.currentParty == this.party) text.Toggle(true, true);
            else text.Toggle(true, false);

            var names = new List<string>();
            foreach (var i in party.ManagedChara_Displayables) if (!i.isTemporaryActor) names.Add(i.FirstName);
            party.GetAvailability(out var status_tooltip);
            script.partyMembers.SetText($"{String.Join(" ", names)}{(party.Job.Expedition == null ? "" : $"\n{party.Job.DisplayName}")}");

            return true;
        }

        public void OnClickButton()
        {
            text.SetText(party.FactionDisplayName);
        }

        public void OnPointerEnter()
        {
            // OnPointerEnter is not hooked into page refresh, so we need to tie it manually
            parent.LoadParty(party, isKidnap);// (charaRefID);
            parent.ValidateAll();
        }

    }

    public class ButtonValidator_partyMemberSelect : ButtonValidator, I_ButtonClickable
    {
        new scr_Canvas_Management parent;
        scr_SelectableText text;
        Character_Trainable c;
        public ButtonValidator_partyMemberSelect(scr_Canvas_Management parent, scr_SelectableText text, Character_Trainable c) : base(parent)
        {
            this.text = text;
            this.parent = parent;
            this.c = c;

            text.isButtonToggle = true;
        }

        bool isJoin = false;

        public override bool IsButtonValid()
        {
            //if (text == null) Debug.LogError("text null");
            this.tooltip = "";
            if (!text.gameObject.activeInHierarchy) return false;
            if (parent.currentParty == null) return false;
            if (!parent.currentParty.isPlayerFaction) return false;
            if (parent.currentParty.ManagedRefs.Contains(c.RefID)) isJoin = false;
            else isJoin = true;

            string blocker = parent.currentParty.Job != null ? parent.currentParty.Job.GetMusterBlockerReason(c, false) : "";
            string label = string.IsNullOrEmpty(blocker)
                ? c.FirstName
                : LocalizeDictionary.QueryThenParse("ui_management_expedition_member_blocked")
                    .Replace("$name$", c.FirstName)
                    .Replace("$reason$", blocker);
            text.SetText(label);
            this.tooltip = parent.currentParty.Job != null ? parent.currentParty.Job.GetMemberReadinessTooltip(c) : "";

            text.Toggle(true, !isJoin);

            return true;
        }

        public void OnClickButton()
        {
            if (isJoin) parent.currentParty.AddToFaction(c, FactionUtility.MemberType_Member);
            else parent.currentParty.RemoveFromFaction(c);
            parent.LoadParty(parent.currentParty);
        }
    }

    public class ButtonValidator_partyEditMembers : ButtonValidator, I_ButtonClickable
    {
        new scr_Canvas_Management parent;
        scr_SelectableText text;
        public ButtonValidator_partyEditMembers(scr_Canvas_Management parent, scr_SelectableText text) : base(parent)
        {
            this.text = text;
            this.parent = parent;
            text.isButtonToggle = true;
        }

        bool isEditing = false;

        public override bool IsButtonValid()
        {
            //if (text == null) Debug.LogError("text null");
            if (!text.gameObject.activeInHierarchy) return false;
            if (parent.currentParty == null || parent.CurrentFaction == null) return false;
            if (parent.currentParty.isActive) return false;
            if (!parent.currentParty.isPlayerFaction) return false;

            if (parent.Script_Expeditions.CurrentMode == initScript_Expeditions.PartyEditUI.MembersEdit) isEditing = true;
            else isEditing = false;

            text.Toggle(true, isEditing);
            return true;
        }

        public void OnClickButton()
        {
            if (!isEditing) parent.Script_Expeditions.CurrentMode = initScript_Expeditions.PartyEditUI.MembersEdit;
            else parent.Script_Expeditions.CurrentMode = initScript_Expeditions.PartyEditUI.Neutral;
        }
    }
    

    public class ButtonValidator_partyCreate : ButtonValidator, I_ButtonClickable
    {
        new scr_Canvas_Management parent;
        scr_SelectableText text;
        public ButtonValidator_partyCreate(scr_Canvas_Management parent, scr_SelectableText text) : base(parent)
        {
            this.text = text;
            this.parent = parent;
        }

        public override bool IsButtonValid()
        {
            //if (text == null) Debug.LogError("text null");
            if (!text.gameObject.activeInHierarchy) return false;
            return parent.CurrentFaction != null;
        }

        public void OnClickButton()
        {
            var newParty = parent.CurrentFaction.CreateParty();
            parent.Script_Expeditions.Initialize(parent, parent.CurrentFaction, selectParty: newParty);
        }
    }

    public scr_SelectExp expSelectPage;
    

    public Expedition currentExpedition = null;
    
}

