using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Cellphone UI living inside the side rect (scr_Panel_SexComTarget.panel_Phone).
/// Uses MistEra's scr_Menu / scr_SelectableText / ButtonValidator canvas system while imitating a phone:
/// - Phone frame, home wallpaper, and per-app background drawing
/// - Status bar (clock + current app header)
/// - Navigation buttons wired by optionID: 100 = Home, 101 = Back
/// - Home screen populated via prefab_AppIcon (scr_phone_appicon: click on selfRect + icon + appname)
/// - Contacts screen listing the player's remote contacts (Character_Relationship.hasRemoteContact) via RemoteCommunicationUtility.GetContacts,
///   using a single scr_SelectableText button prefab (reusing parent canvas prefab_text_linkbutton).
/// </summary>
public partial class scr_panel_Cellphone : scr_Menu, IPointerClickHandler
{
    public enum PhoneScreen
    {
        Home,
        Contacts
    }

    public const int ID_BtnHome = 100;
    public const int ID_BtnBack = 101;

    [Header("Background Wallpaper")]
    public Image img_Wallpaper;
    public Sprite sprite_Wallpaper;

    [Header("Status Bar & Header (Optional)")]
    public TMP_Text statusTimeText;
    public TMP_Text headerTitleText;

    [Header("Screens")]
    public GameObject screen_Home;
    public RectTransform content_HomeApps;

    public GameObject screen_Contacts;
    public RectTransform content_Contacts;
    public scr_HoverableText empty_Contacts;

    [Header("Prefabs")]
    /// <summary>App icon tile prefab (handles click on selfRect + icon Image + appname scr_HoverableText).</summary>
    public scr_phone_appicon prefab_AppIcon;
    /// <summary>Single button prefab for each contact row (assign parent canvas prefab_text_linkbutton).</summary>
    public scr_SelectableText prefab_ContactButton;

    [Header("Duel canvases")]
    [SerializeField] private RectTransform deckBuilderCanvas;
    [UnityEngine.Serialization.FormerlySerializedAs("practiceDuelCanvas")]
    [SerializeField] private RectTransform duelSetupCanvas;

    [Header("App Icons (Optional)")]
    public Sprite icon_Contacts;
    public Sprite icon_DeckEdit;
    public Sprite icon_PracticeDuels;
    public Sprite icon_OnlineDuels;

    public class PhoneAppDef
    {
        public string id;
        public string labelKey;
        public string tooltipKey;
        public Sprite icon;
        public Action onOpen;
    }

    private PhoneScreen currentScreen = PhoneScreen.Home;
    private readonly Stack<PhoneScreen> navStack = new Stack<PhoneScreen>();
    private readonly List<PhoneAppDef> registeredApps = new List<PhoneAppDef>();
    private readonly List<scr_phone_appicon> homeTiles = new List<scr_phone_appicon>();
    private readonly List<scr_SelectableText> contactButtons = new List<scr_SelectableText>();
    private readonly List<GameObject> contactObjects = new List<GameObject>();
    private bool homeBuilt = false;

    public bool IsOnHomeScreen => currentScreen == PhoneScreen.Home;
    public bool HasPreviousScreen => navStack.Count > 0 || currentScreen != PhoneScreen.Home;

    protected override void Awake()
    {
        base.Awake();
        button_alwaysValid = new ButtonValidator_AlwaysTrue(this);
    }

    public override void Initialize()
    {
        base.Initialize();

        foreach (scr_SelectableText button in GetComponentsInChildren<scr_SelectableText>(true))
        {
            switch (button.optionID)
            {
                case ID_BtnHome:
                    button.Initialize(this, new Button_NavHome(this));
                    break;
                case ID_BtnBack:
                    button.Initialize(this, new Button_NavBack(this));
                    break;
                default:
                    continue;
            }

            if (!buttonsByID.ContainsKey(button.optionID))
            {
                buttonsByID.Add(button.optionID, button);
                validatorsByID.Add(button.optionID, button.Validator);
                AttachRightClickRelay(button.gameObject);
            }
        }

        RegisterDefaultApps();
        BuildHomeApps();
        ApplyScreenState();
    }

    /// <summary>
    /// Registers built-in cellphone apps shown on the Home screen.
    /// Add new apps here as future cellphone features are implemented.
    /// </summary>
    protected virtual void RegisterDefaultApps()
    {
        if (registeredApps.Count > 0) return;

        registeredApps.Add(new PhoneAppDef
        {
            id = "contacts",
            labelKey = "phone_app_contacts",
            tooltipKey = "phone_app_contacts_tooltip",
            icon = icon_Contacts,
            onOpen = () => OpenScreen(PhoneScreen.Contacts)
        });
        RegisterDuelApps();
    }

    // The duel apps open the duel canvases. Each canvas owns its control script and session handling.
    private void RegisterDuelApps()
    {
        if (!MistEra.Duels.DuelCatalog.Available) return;
        registeredApps.Add(new PhoneAppDef
        {
            id = "duel", labelKey = "phone_app_duel", tooltipKey = "phone_app_duel_tooltip",
            icon = icon_OnlineDuels,
            onOpen = () => OpenDuel(new scr_Menu_DuelCanvas.DuelSetupConfig { practice = false })
        });
        registeredApps.Add(new PhoneAppDef
        {
            id = "builder", labelKey = "phone_app_builder", tooltipKey = "phone_app_builder_tooltip",
            icon = icon_DeckEdit,
            onOpen = () => scr_Menu_DuelCanvas.OpenBuilder(this, deckBuilderCanvas.GetComponent<scr_Menu_DeckBuilder>())
        });
        registeredApps.Add(new PhoneAppDef
        {
            id = "practice", labelKey = "phone_app_practice", tooltipKey = "phone_app_practice_tooltip",
            icon = icon_PracticeDuels,
            onOpen = () => OpenDuel(new scr_Menu_DuelCanvas.DuelSetupConfig { practice = true })
        });
    }

    private void OpenDuel(scr_Menu_DuelCanvas.DuelSetupConfig config) =>
        scr_Menu_DuelCanvas.OpenDuel(this, duelSetupCanvas.GetComponent<scr_Menu_DuelSetup>(), config);

    // Set by the StartDuel event result; the side panel opens it once the room view is back.
    private static Character_Trainable requestedPlayer, requestedOpponent;
    public static bool HasDuelRequest => requestedOpponent != null;

    public static bool RequestDuel(Character_Trainable player, Character_Trainable opponent)
    {
        if (player == null || opponent == null || opponent.isTemporaryActor || opponent.RefID == player.RefID) return false;
        requestedPlayer = player;
        requestedOpponent = opponent;
        return true;
    }

    internal void ResumeTouchDuel()
    {
        if (!initialized) Initialize();
        scr_Menu_DuelCanvas.ResumeTouchBoard(this, duelSetupCanvas.GetComponent<scr_Menu_DuelSetup>());
    }

    /// <summary>Opens the duel setup with the requested opponent as duelist 2. A live duel is shown as is.</summary>
    public void OpenRequestedDuel()
    {
        var player = requestedPlayer;
        var opponent = requestedOpponent;
        requestedPlayer = requestedOpponent = null;
        var campaign = scr_System_CampaignManager.current;
        if (opponent == null || campaign == null || player != campaign.Player) return;
        // RefIDs are campaign-local: drop a request left over from another campaign.
        if (!ReferenceEquals(campaign.FindInstanceByID(opponent.RefID), opponent)) return;
        if (!initialized) Initialize();
        OpenDuel(new scr_Menu_DuelCanvas.DuelSetupConfig { practice = false, opponent = opponent });
    }

    /// <summary>Called by scr_Panel_SexComTarget whenever the Phone tab is opened or game state updates.</summary>
    public void RefreshPhone()
    {
        if (!initialized) Initialize();

        RefreshStatusBar();

        if (!homeBuilt) BuildHomeApps();
        for (int i = 0; i < homeTiles.Count; i++) homeTiles[i]?.Refresh();
        if (currentScreen == PhoneScreen.Contacts) RebuildContacts();

        ApplyScreenState();
        ValidateAll();
    }

    public void OpenScreen(PhoneScreen next)
    {
        if (currentScreen != next)
        {
            navStack.Push(currentScreen);
            currentScreen = next;
        }
        RefreshPhone();
    }

    public void GoHome()
    {
        navStack.Clear();
        currentScreen = PhoneScreen.Home;
        RefreshPhone();
    }

    public void GoBack()
    {
        if (navStack.Count > 0)
        {
            currentScreen = navStack.Pop();
        }
        else
        {
            currentScreen = PhoneScreen.Home;
        }
        RefreshPhone();
    }

    void ApplyScreenState()
    {
        if (screen_Home != null) screen_Home.SetActive(currentScreen == PhoneScreen.Home);
        if (screen_Contacts != null) screen_Contacts.SetActive(currentScreen != PhoneScreen.Home);

        RefreshAppearance();

        if (headerTitleText != null)
        {
            string key = currentScreen == PhoneScreen.Contacts ? "phone_app_contacts" : "phone_title_home";
            headerTitleText.text = LocalizeDictionary.QueryThenParse(key);
        }
    }

    /// <summary>Applies the wallpaper sprite to img_Wallpaper if assigned.</summary>
    void RefreshAppearance()
    {
        if (img_Wallpaper != null && sprite_Wallpaper != null)
        {
            img_Wallpaper.sprite = sprite_Wallpaper;
        }
    }

    void RefreshStatusBar()
    {
        if (statusTimeText == null || scr_System_Time.current == null) return;
        DateTime now = scr_System_Time.current.getCurrentTime();
        statusTimeText.text = now.Hour.ToString("D2") + ":" + now.Minute.ToString("D2");
    }

    void BuildHomeApps()
    {
        for (int i = 0; i < homeTiles.Count; i++)
        {
            if (homeTiles[i] != null) Destroy(homeTiles[i].gameObject);
        }
        homeTiles.Clear();
        homeBuilt = true;

        if (content_HomeApps == null || prefab_AppIcon == null) return;

        for (int i = 0; i < registeredApps.Count; i++)
        {
            var app = registeredApps[i];
            var tile = Instantiate(prefab_AppIcon);
            tile.transform.SetParent(content_HomeApps, false);
            tile.SetDisplay(app.icon, LocalizeDictionary.QueryThenParse(app.labelKey));
            tile.SetBadge(0);
            tile.Bind(
                onClickAction: () => app.onOpen?.Invoke(),
                isValidCheck: null,
                tooltipProvider: () => string.IsNullOrEmpty(app.tooltipKey) ? "" : LocalizeDictionary.QueryThenParse(app.tooltipKey)
            );
            homeTiles.Add(tile);
        }
    }

    void RebuildContacts()
    {
        ClearDynamicList(contactButtons, contactObjects);

        var player = scr_System_CampaignManager.current?.Player;
        if (player == null || content_Contacts == null) return;

        var contacts = RemoteCommunicationUtility.GetContacts(player);
        // Sort callable contacts first, then by RefID for stable order
        contacts.Sort((a, b) =>
        {
            int cmp = b.canCall.CompareTo(a.canCall);
            if (cmp != 0) return cmp;
            return a.target.RefID.CompareTo(b.target.RefID);
        });

        if (empty_Contacts != null)
        {
            empty_Contacts.gameObject.SetActive(contacts.Count == 0);
            if (contacts.Count == 0) empty_Contacts.SetText(LocalizeDictionary.QueryThenParse("phone_contacts_empty"));
        }

        if (prefab_ContactButton == null) return;

        for (int i = 0; i < contacts.Count; i++)
        {
            var entry = contacts[i];
            var target = entry.target;
            string displayName = target.FullName;
            string status = entry.canCall
                ? LocalizeDictionary.QueryThenParse("phone_contact_status_available")
                : LocalizeDictionary.QueryThenParse("phone_contact_status_noDevice");

            var btn = Instantiate(prefab_ContactButton);
            btn.SelfRect.SetParent(content_Contacts, false);
            RegisterDynamicButton(btn, new Button_ContactCall(this, target), contactButtons);
            btn.SetText($"{displayName} ({status})");
            contactObjects.Add(btn.gameObject);
        }
    }

    static string BuildContactTooltip(Character_Trainable player, Character_Trainable target)
    {
        bool playerOk = RemoteCommunicationUtility.CanRemoteCommunicate(player);
        bool targetOk = RemoteCommunicationUtility.CanRemoteCommunicate(target);
        string header;
        if (playerOk && targetOk)
            header = LocalizeDictionary.QueryThenParse("phone_contact_call_tooltip").Replace("$target$", target.FullName);
        else if (!playerOk)
            header = LocalizeDictionary.QueryThenParse("phone_player_noDevice");
        else
            header = LocalizeDictionary.QueryThenParse("phone_contact_noDevice").Replace("$target$", target != null ? target.FullName : "");

        string standings = BuildFactionStandingSummary(target);
        return string.IsNullOrEmpty(standings) ? header : $"{header}\n{standings}";
    }

    static string BuildFactionStandingSummary(Character_Trainable target)
    {
        if (target == null || target.FactionManager == null) return "";

        var lines = new List<string>();
        var seen = new HashSet<string>();

        void TryAdd(Manageable faction)
        {
            if (faction == null || faction is Manageable_WorkerPool) return;
            if (!string.IsNullOrEmpty(faction.ID) && !seen.Add(faction.ID)) return;
            var mt = faction.GetMemberType(target);
            if (mt != null && mt.isHidden) return;
            string standing = faction.GetCharaSocialStandingName(target);
            if (!string.IsNullOrEmpty(standing)) lines.Add(standing);
        }

        var fm = target.FactionManager;
        TryAdd(fm.Faction_Home);
        TryAdd(fm.Faction_Home_Temporary);
        if (fm.WorkFactions != null)
        {
            for (int i = 0; i < fm.WorkFactions.Count; i++) TryAdd(fm.WorkFactions[i]);
        }
        if (fm.RecreationFactions != null)
        {
            for (int i = 0; i < fm.RecreationFactions.Count; i++) TryAdd(fm.RecreationFactions[i]);
        }

        return lines.Count > 0 ? string.Join("\n", lines) : "";
    }

    void RegisterDynamicButton(scr_SelectableText button, ButtonValidator validator, List<scr_SelectableText> tracker)
    {
        int optionID = AssertUniqueHash(button.GetHashCode());
        if (!buttonsByID.ContainsKey(optionID))
        {
            button.Initialize(this, validator);
            button.optionID = optionID;
            buttonsByID.Add(optionID, button);
            validatorsByID.Add(optionID, button.Validator);
            tracker.Add(button);
            AttachRightClickRelay(button.gameObject);
        }
        else
        {
            Debug.LogError($"scr_panel_Cellphone: RegisterDynamicButton hash collision on {optionID}");
        }
    }

    void ClearDynamicList(List<scr_SelectableText> buttons, List<GameObject> objects)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            var btn = buttons[i];
            if (btn == null) continue;
            if (validatorsByID != null && validatorsByID.TryGetValue(btn.optionID, out var v))
            {
                v?.Destroy();
                validatorsByID.Remove(btn.optionID);
            }
            buttonsByID?.Remove(btn.optionID);
        }
        buttons.Clear();

        for (int i = 0; i < objects.Count; i++)
        {
            if (objects[i] != null) Destroy(objects[i]);
        }
        objects.Clear();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        HandleRightClick(eventData);
    }

    /// <summary>Right-click navigates back, and Home hides the phone.</summary>
    internal void HandleRightClick(PointerEventData eventData)
    {
        if (eventData == null || eventData.button != PointerEventData.InputButton.Right) return;
        if (!UtilityEX.isClickBelowDragThreshold(eventData)) return;

        if (HasPreviousScreen)
        {
            GoBack();
        }
        else
        {
            var sidePanel = GetComponentInParent<scr_Panel_SexComTarget>();
            if (sidePanel != null) sidePanel.ClosePhone();
            else gameObject.SetActive(false);
        }
    }

    void AttachRightClickRelay(GameObject obj)
    {
        if (obj == null) return;
        var relay = obj.GetComponent<PhoneRightClickRelay>();
        if (relay == null) relay = obj.AddComponent<PhoneRightClickRelay>();
        relay.owner = this;
    }

    class PhoneRightClickRelay : MonoBehaviour, IPointerClickHandler
    {
        public scr_panel_Cellphone owner;
        public Action localAction;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData != null && eventData.button == PointerEventData.InputButton.Right)
            {
                if (localAction == null) owner?.HandleRightClick(eventData);
                else if (!eventData.dragging && UtilityEX.isClickBelowDragThreshold(eventData)) localAction();
            }
        }
    }

    public override void Notify(int optionID)
    {
        if (validatorsByID == null || !validatorsByID.TryGetValue(optionID, out var validator)) return;
        if (validator is I_ButtonClickable clickable)
        {
            clickable.OnClickButton();
        }
        ValidateAll();
    }

    protected override void OnDestroy()
    {
        for (int i = 0; i < homeTiles.Count; i++)
        {
            if (homeTiles[i] != null) Destroy(homeTiles[i].gameObject);
        }
        homeTiles.Clear();
        ClearDynamicList(contactButtons, contactObjects);
        base.OnDestroy();
    }

    class Button_NavHome : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_Cellphone parent;

        public Button_NavHome(scr_panel_Cellphone parent) : base(parent)
        {
            this.parent = parent;
        }

        public override bool IsButtonValid()
        {
            tooltip = LocalizeDictionary.QueryThenParse("phone_nav_home_tooltip");
            bool valid = parent.currentScreen != PhoneScreen.Home;
            state = valid ? ButtonValidator_States.Valid : ButtonValidator_States.Invalid;
            return valid;
        }

        public void OnClickButton()
        {
            parent.GoHome();
        }
    }

    class Button_NavBack : ButtonValidator, I_ButtonClickable
    {
        new scr_panel_Cellphone parent;

        public Button_NavBack(scr_panel_Cellphone parent) : base(parent)
        {
            this.parent = parent;
        }

        public override bool IsButtonValid()
        {
            tooltip = LocalizeDictionary.QueryThenParse("phone_nav_back_tooltip");
            bool valid = parent.currentScreen != PhoneScreen.Home || parent.navStack.Count > 0;
            state = valid ? ButtonValidator_States.Valid : ButtonValidator_States.Invalid;
            return valid;
        }

        public void OnClickButton()
        {
            parent.GoBack();
        }
    }

    class Button_LaunchApp : ButtonValidator, I_ButtonClickable
    {
        PhoneAppDef app;

        public Button_LaunchApp(scr_panel_Cellphone parent, PhoneAppDef app) : base(parent)
        {
            this.app = app;
        }

        public override bool IsButtonValid()
        {
            tooltip = string.IsNullOrEmpty(app.tooltipKey) ? "" : LocalizeDictionary.QueryThenParse(app.tooltipKey);
            state = ButtonValidator_States.Valid;
            return true;
        }

        public void OnClickButton()
        {
            app.onOpen?.Invoke();
        }
    }

    class Button_ContactCall : ButtonValidator, I_ButtonClickable
    {
        Character_Trainable target;

        public Button_ContactCall(scr_panel_Cellphone parent, Character_Trainable target) : base(parent)
        {
            this.target = target;
            this.noValidate = true;
        }

        public override bool IsButtonValid()
        {
            var player = scr_System_CampaignManager.current?.Player;
            bool playerOk = RemoteCommunicationUtility.CanRemoteCommunicate(player);
            bool targetOk = RemoteCommunicationUtility.CanRemoteCommunicate(target);
            bool valid = playerOk && targetOk;

            tooltip = BuildContactTooltip(player, target);

            state = valid ? ButtonValidator_States.Valid : ButtonValidator_States.Invalid;
            return valid;
        }

        public void OnClickButton()
        {
            var player = scr_System_CampaignManager.current?.Player;
            RemoteCommunicationUtility.TryStartCall(player, target);
        }

        public override void Destroy()
        {
            target = null;
            base.Destroy();
        }
    }
}
