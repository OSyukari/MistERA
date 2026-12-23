using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using DuelPage = DuelSession.Page;

// Shared control script of the duel canvases. Each canvas root carries one subclass, which owns that canvas.
// The partial files in Cellphone/ (DuelCanvas, DuelBoardPage, DuelBuilderPhone, ...) hold the shared page logic.
public abstract partial class scr_Menu_DuelCanvas : scr_Menu, IPointerClickHandler
{
    [Header("Duel canvases")]
    [Tooltip("The canvases this one can switch to. Wire the same prefabs on every duel canvas.")]
    [SerializeField] protected scr_Menu_DuelSetup prefab_Setup;
    [SerializeField] protected scr_Menu_DuelBoard prefab_Board;
    [SerializeField] protected scr_Menu_DeckBuilder prefab_Builder;

    [Header("Duelist portraits (setup and board)")]
    public scr_CharPortraitBox duelistLeft;
    public scr_CharPortraitBox duelistRight;

    [Header("Card and tile prefabs")]
    public prefab_DuelCardView duelCardViewPrefab;
    public GameObject cardTextPrefab;
    public GameObject deckButtonPrefab;
    public GameObject cardTilePrefab;
    public GameObject duelBoardTilePrefab;
    public GameObject portraitPrefab;

    [Header("Fallback card art")]
    public Texture2D celestialBackTexture;
    public Texture2D heartFaceTexture;
    public Texture2D starFaceTexture;

    // The setup canvas's wired references, for the shared setup pages.
    private scr_Menu_DuelSetup SetupCanvas => (scr_Menu_DuelSetup)this;
    private scr_Menu_DuelBoard BoardCanvas => (scr_Menu_DuelBoard)this;
    private scr_Menu_DeckBuilder BuilderCanvas => (scr_Menu_DeckBuilder)this;

    // Session state that outlives any single canvas instance.
    public static DuelSession Session => DuelSession.Current;

    // Shared subsection hooks overridden by subclasses that carry these prefabs/panels.
    protected virtual initScript_DuelCalculator CalculatorView => null;
    protected virtual initScript_DuelGoals GoalsView => null;
    protected virtual DuelCardDetails ActiveCardDetails => null;
    protected virtual DuelRelatedPanel ActiveRelatedPanel => null;

    // Practice duels play the CPU with stasis copies. Set by the caller that opened this canvas.
    protected bool practice;
    // The menu that opened the duel. Stepping away closes its side panel.
    protected scr_Menu opener;

    public sealed class DuelSetupConfig
    {
        public bool practice;
        // Preselected first deck, or null for the last deck used.
        public string playerDeck;
        // Preselected duelist 2. Ignored in practice.
        public Character_Trainable opponent;
    }

    protected override void Awake()
    {
        // The prefab root does not list background images.
        background_solid ??= new List<Image>();
        background_transparent ??= new List<Image>();
        if (m_Canvas == null) m_Canvas = GetComponent<Canvas>();
        base.Awake();
        button_alwaysValid = new ButtonValidator_AlwaysTrue(this);
        artwork.SetPlaceholders(heartFaceTexture, starFaceTexture);
        if (CalculatorView != null && CalculatorView.comboRankShader != null)
            MistEra.Duels.ComboAcceleration.RankShader = CalculatorView.comboRankShader;
    }

    private bool stagingBoard;

    public override void Initialize()
    {
        base.Initialize();
        if (stagingBoard) return;
        // Register all persistent buttons authored with explicit optionIDs on this canvas.
        foreach (var button in GetComponentsInChildren<scr_SelectableText>(true))
        {
            if (button.optionID <= 0) continue;
            RegisterPersistentButton(button);
        }
    }

    protected void RegisterPersistentButton(scr_SelectableText button)
    {
        if (button == null || button.Validator != null) return;
        int id = button.optionID;
        if (id <= 0)
        {
            RegisterDynamicButton(button, new FixedDuelButton(this, button), pageButtons);
            button.Hover.UseButtonBounds = true;
            return;
        }
        if (buttonsByID.ContainsKey(id))
        {
            Debug.LogError($"{GetType().Name}: duplicate optionID {id} on {button.name}");
            return;
        }
        var validator = new FixedDuelButton(this, button);
        button.Initialize(this, validator);
        button.Hover.UseButtonBounds = true;
        buttonsByID.Add(id, button);
        validatorsByID.Add(id, validator);
        var relay = button.GetComponent<RightClickRelay>();
        if (relay == null) relay = button.gameObject.AddComponent<RightClickRelay>();
        relay.owner = this;
    }

    private void ConfigureNavigation(scr_Menu from, scr_Menu_DuelSetup setupPrefab, bool practiceMode)
    {
        opener = from;
        // Unity remaps the setup prefab's self-reference to its clone. Keep the original
        // asset across handovers, including when a saved match opens directly on the board.
        prefab_Setup = setupPrefab;
        practice = practiceMode;
    }

    private void Open(scr_Menu from, scr_Menu_DuelSetup setupPrefab, bool practiceMode)
    {
        ConfigureNavigation(from, setupPrefab, practiceMode);
        // NotifyClosed runs once on an explicit close, never on save/load teardown.
        timedBoard = liveBoard && ocgHost is { Transient: false };
        onSelfExit = () =>
        {
            closing = true;
            if (timedBoard && !handingOver)
                scr_System_CampaignManager.current.RegisterSceneUnloadActionCallback(
                    () => AdvanceDuelMinute("step_away", null));
        };
        if (!initialized) Initialize();
        Refresh();
    }

    // Opens the duel for any caller: the live board of this mode when one is running, else the setup.
    public static void OpenDuel(scr_Menu from, scr_Menu_DuelSetup setupPrefab, DuelSetupConfig config)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || TransitionPending || Session.TouchSuspended || !MistEra.Duels.DuelCatalog.Available) return;
        PrepareSession(campaign.Player, config);
        bool live = duelPage == DuelPage.Match && ocgHost != null && ocgHost.Practice == config.practice;
        if (live) OpenBoard(from, setupPrefab, config.practice);
        else OpenSetup(from, setupPrefab, config.practice);
    }

    internal static void ResumeTouchBoard(scr_Menu from, scr_Menu_DuelSetup setupPrefab)
    {
        var campaign = scr_System_CampaignManager.current;
        var host = campaign?.ActiveOcgDuelHost;
        if (Session.TouchSuspended || host == null || host.Transient || host.Finished || host.RestoreFailed) return;
        // Reattach after load without preparing a new opponent or changing the pending prompt.
        Session.LoadDuelSession(campaign.Player);
        if (ocgHost == host && duelPage == DuelPage.Match) OpenBoard(from, setupPrefab, host.Practice);
    }

    public static void OpenBuilder(scr_Menu from, scr_Menu_DeckBuilder builderPrefab)
    {
        if (Session.TouchSuspended) return;
        var builder = scr_System_SceneManager.current.LoadCanvasIntoScene(from, builderPrefab)
            .GetComponent<scr_Menu_DeckBuilder>();
        builder.Open(from, builderPrefab.prefab_Setup, false);
    }

    private static void OpenSetup(scr_Menu from, scr_Menu_DuelSetup setupPrefab, bool practiceMode)
    {
        var setup = scr_System_SceneManager.current.LoadCanvasIntoScene(from, setupPrefab)
            .GetComponent<scr_Menu_DuelSetup>();
        setup.Open(from, setupPrefab, practiceMode);
    }

    private bool timedBoard;
    private string exitAction;
    private static Character_Trainable transitioningPlayer;
    private static bool TransitionPending => transitioningPlayer != null &&
        transitioningPlayer == scr_System_CampaignManager.current?.Player;

    private static void AdvanceDuelMinute(string action, System.Action after)
    {
        var campaign = scr_System_CampaignManager.current;
        if (TransitionPending) return;
        var player = campaign.Player;
        transitioningPlayer = player;
        try
        {
            ActionPackage_DuelTransition.Advance(campaign, DuelText(action).Trim());
            campaign.StartCoroutine(WaitForRoom());
        }
        catch
        {
            transitioningPlayer = null;
            throw;
        }

        System.Collections.IEnumerator WaitForRoom()
        {
            // An event, a question or the log can keep the update open. Let the
            // normal room observers finish before replacing the duel canvas.
            do
            {
                yield return null;
                if (campaign != scr_System_CampaignManager.current || campaign.Player != player ||
                    transitioningPlayer != player) yield break;
            } while (scr_UpdateHandler.current.Lock || campaign.CurrentViewMode != ViewMode.View_Room);
            transitioningPlayer = null;
            after?.Invoke();
        }
    }

    private static void OpenBoard(scr_Menu from, scr_Menu_DuelSetup setupPrefab, bool practiceMode,
        scr_Menu_DuelCanvas setup = null, System.Func<System.Collections.IEnumerator> prepare = null)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || from == null || setupPrefab == null || TransitionPending ||
            Session.TouchSuspended || scr_System_LoadingScreen.IsLoading()) return;
        var host = ocgHost;
        if (prepare == null && host == null) return;
        if (prepare == null && host.Transient)
        {
            LoadBoard(from, setupPrefab, practiceMode);
            return;
        }

        var player = campaign.Player;
        var screen = scr_System_LoadingScreen.current;
        transitioningPlayer = player;
        campaign.StartCoroutine(Load());

        bool Live() => campaign == scr_System_CampaignManager.current && campaign.Player == player &&
            transitioningPlayer == player && from != null && setupPrefab != null && !Session.TouchSuspended &&
            (screen == null || screen.DuelLoading);

        System.Collections.IEnumerator Load()
        {
            bool prepared = false, opened = false, handedOver = false;
            GameObject staging = null;
            scr_Menu_DuelBoard board = null;
            AsyncInstantiateOperation<scr_Menu_DuelBoard> clone = null;
            bool attached = false;
            try
            {
                using var art = new MistEra.Duels.DuelArtwork();
                if (screen != null)
                {
                    screen.ShowDuel(DuelText("loading"), art.Back(), setupPrefab.celestialBackTexture);
                    scr_System_LoadingScreen.DuelStage("prepare");
                    screen.SetProgress(0f, DuelText("loading_prepare"));
                }
                // Present the overlay before creating the opponent, roster and engine.
                yield return null;
                if (!Live() || ocgHost != host) yield break;
                if (prepare != null)
                {
                    if (setup == null || setup.closing || campaign.ActiveOcgDuelHost != null) yield break;
                    var steps = DrivePortraitCache(prepare());
                    try
                    {
                        while (Live() && setup != null && !setup.closing && campaign.ActiveOcgDuelHost == null && steps.MoveNext())
                            yield return steps.Current;
                    }
                    finally { (steps as System.IDisposable)?.Dispose(); }
                    if (!Live() || setup == null || setup.closing) yield break;
                    host = ocgHost;
                    if (host == null || duelPage != DuelPage.Match) yield break;
                    prepared = true;
                }
                if (!Live() || host != campaign.ActiveOcgDuelHost) yield break;
                var roster = duelRoster;
                bool CurrentMatch() => Live() && host == ocgHost && host == campaign.ActiveOcgDuelHost &&
                    roster == duelRoster && (!prepared || handedOver || (setup != null && !setup.closing));
                string portraits = DuelText("loading_portraits");
                void Progress(float value, string name)
                {
                    if (screen != null) screen.SetProgress(0.1f + 0.8f * value, string.Format(portraits, name).TrimEnd());
                }
                if (roster != null)
                {
                    scr_System_LoadingScreen.DuelStage("portraits");
                    var cache = DrivePortraitCache(roster.CacheDuelPortraits(Progress, host));
                    try
                    {
                        while (CurrentMatch() && cache.MoveNext())
                            yield return cache.Current;
                    }
                    finally { (cache as System.IDisposable)?.Dispose(); }
                }
                if (!CurrentMatch()) yield break;
                if (screen != null) screen.SetProgress(0.9f, DuelText("loading_board"));
                scr_System_LoadingScreen.DuelStage("setup tiles");
                // Keep the clone outside the navigation stack until it is ready. An inactive
                // parent also lets us defer the OnEnable registration pass on active prefabs.
                staging = new GameObject("Duel board preparation", typeof(RectTransform));
                staging.SetActive(false);
                clone = InstantiateAsync(setupPrefab.prefab_Board, staging.transform);
                if (prepared)
                {
                    var release = setup.ReleaseSetupTiles();
                    while (CurrentMatch() && release.MoveNext()) yield return release.Current;
                }
                scr_System_LoadingScreen.DuelStage("board clone");
                while (!clone.isDone && CurrentMatch()) yield return null;
                if (!CurrentMatch()) yield break;
                board = clone.Result[0];
                board.stagingBoard = true;
                board.gameObject.SetActive(false);
                var group = board.gameObject.AddComponent<CanvasGroup>();
                group.alpha = 0;
                group.blocksRaycasts = group.interactable = false;
                scr_System_SceneManager.PositionCanvas(from, board);
                scr_System_LoadingScreen.DuelStage("board activation");
                board.gameObject.SetActive(true);
                yield return null;
                if (!CurrentMatch() || board == null) yield break;
                scr_System_LoadingScreen.DuelStage("board buttons");
                double deadline = Time.realtimeSinceStartupAsDouble + 0.004;
                foreach (var button in board.GetComponentsInChildren<scr_SelectableText>(true))
                {
                    if (button.optionID <= 0) continue;
                    board.RegisterPersistentButton(button);
                    if (Time.realtimeSinceStartupAsDouble < deadline) continue;
                    yield return null;
                    if (!CurrentMatch() || board == null) yield break;
                    deadline = Time.realtimeSinceStartupAsDouble + 0.004;
                }
                scr_System_LoadingScreen.DuelStage("board art");
                board.artwork.TakeLoadingBack(art);
                var warm = DrivePortraitCache(board.artwork.WarmBoardFrames());
                try
                {
                    while (CurrentMatch() && board != null && warm.MoveNext()) yield return warm.Current;
                }
                finally { (warm as System.IDisposable)?.Dispose(); }
                if (!CurrentMatch() || board == null) yield break;
                scr_System_LoadingScreen.DuelStage("board tiles");
                var tiles = board.PrepareBoardTiles();
                while (CurrentMatch() && board != null && tiles.MoveNext()) yield return tiles.Current;
                if (!CurrentMatch() || board == null) yield break;
                scr_System_LoadingScreen.DuelStage("duelist portraits");
                board.RefreshDuelistPortraits();
                yield return null;
                if (!CurrentMatch() || board == null) yield break;
                scr_System_LoadingScreen.DuelStage("handover");
                if (prepared)
                {
                    setup.HandOver();
                    handedOver = true;
                    yield return null;
                    if (!CurrentMatch() || board == null) yield break;
                }
                scr_System_SceneManager.current.RegisterCanvas(board);
                attached = true;
                board.stagingBoard = false;
                group.alpha = 1;
                group.blocksRaycasts = group.interactable = true;
                Destroy(group);
                scr_System_LoadingScreen.DuelStage("board draw");
                board.Open(from, setupPrefab, practiceMode);
                opened = true;
                if (screen != null && screen.DuelLoading) screen.SetProgress(1f, "");
            }
            finally
            {
                scr_System_LoadingScreen.DuelStage(null);
                if (clone != null && !clone.isDone) clone.Cancel();
                if (!attached && board != null) Destroy(board.gameObject);
                if (!opened && attached && board != null && campaign == scr_System_CampaignManager.current &&
                    campaign.Player == player) board.HandOver();
                if (staging != null) Destroy(staging);
                if (transitioningPlayer == player)
                {
                    transitioningPlayer = null;
                    if (screen != null && screen.DuelLoading) screen.Hide();
                    // A failed preload leaves the live host resumable from the room.
                    if (prepared && !opened && campaign == scr_System_CampaignManager.current &&
                        campaign.Player == player && host == campaign.ActiveOcgDuelHost &&
                        !scr_System_LoadingScreen.IsLoading() && campaign.CurrentViewMode == ViewMode.View_Duel)
                    {
                        if (setup != null && !setup.closing) setup.Close();
                        else campaign.ChangeCurrentViewMode(ViewMode.View_Room);
                    }
                }
            }
        }
    }

    // Drive nested portrait enumerators here so invalidation and exceptions unwind
    // the enclosing loading screen even when a handler yields another coroutine.
    private static System.Collections.IEnumerator DrivePortraitCache(System.Collections.IEnumerator cache)
    {
        var stack = new Stack<System.Collections.IEnumerator>();
        stack.Push(cache);
        try
        {
            while (stack.Count != 0)
            {
                var top = stack.Peek();
                if (!top.MoveNext()) (stack.Pop() as System.IDisposable)?.Dispose();
                else if (top.Current is System.Collections.IEnumerator nested) stack.Push(nested);
                else yield return top.Current;
            }
        }
        finally
        {
            while (stack.Count != 0) (stack.Pop() as System.IDisposable)?.Dispose();
        }
    }

    private static void LoadBoard(scr_Menu from, scr_Menu_DuelSetup setupPrefab, bool practiceMode)
    {
        // Like the other duel canvases, the board fills the opener's parent anchor.
        var board = scr_System_SceneManager.current.LoadCanvasIntoScene(from, setupPrefab.prefab_Board)
            .GetComponent<scr_Menu_DuelBoard>();
        board.Open(from, setupPrefab, practiceMode);
    }

    // The setup and the board replace each other as the duel starts and ends. The duel view stays.
    protected void SwitchToBoard()
    {
        if (TransitionPending) return;
        var from = opener;
        HandOver();
        OpenBoard(from, prefab_Setup, practice);
    }

    protected void SwitchToSetup()
    {
        var from = opener;
        var setup = prefab_Setup;
        bool practiceMode = practice;
        HandOver();
        if (timedBoard)
            AdvanceDuelMinute(exitAction ?? "done", () =>
            {
                if (from != null && setup != null && ocgHost == null) OpenSetup(from, setup, practiceMode);
            });
        else OpenSetup(from, setup, practiceMode);
    }

    // A finished test hand duel hands back to the deck builder.
    protected void SwitchToBuilder()
    {
        var from = opener;
        HandOver();
        OpenBuilder(from, prefab_Builder);
    }

    private void HandOver()
    {
        handingOver = true;
        Close();
    }

    private bool handingOver;

    // The builder hands over to a practice duel with the chosen deck.
    protected void OpenPractice(string deckKey)
    {
        var from = opener;
        HandOver();
        OpenDuel(from, prefab_Setup, new DuelSetupConfig { practice = true, playerDeck = deckKey });
    }

    // Removes this canvas. OnDestroy releases its pages.
    protected void Close()
    {
        if (closing) return;
        closing = true;
        var scenes = scr_System_SceneManager.current;
        if (scenes == null) Destroy(gameObject);
        else scenes.UnloadLastCanvasFromScene(GetType());
    }

    private bool closing;

    // Scene teardown destroys the canvas without a close, and must not change the view.
    protected override void OnDestroy()
    {
        CloseCardPage(returnToRoom: closing && !handingOver);
        base.OnDestroy();
    }

    public override void Notify(int optionID)
    {
        if (validatorsByID == null || !validatorsByID.TryGetValue(optionID, out var validator)) return;
        if (validator is I_ButtonClickable clickable) clickable.OnClickButton();
        // Duel rows validate before SetText. Do not parse the finished labels again.
        if (!(validator is DuelButton)) ValidateAll();
    }

    public void OnPointerClick(PointerEventData eventData) => HandleRightClick(eventData);

    // Editors and matches allow local dismissals only. The setup steps back, then closes.
    internal void HandleRightClick(PointerEventData eventData)
    {
        if (eventData == null || eventData.button != PointerEventData.InputButton.Right) return;
        if (scr_System_CentralControl.current != null && !UtilityEX.isClickBelowDragThreshold(eventData)) return;
        if (liveBuilder && builderPage == BuilderPage.Library && CopyNameOpen)
        {
            CloseCopyName();
            return;
        }
        if (liveBuilder && builderPage != BuilderPage.Library)
        {
            if (goalEditor != null && goalEditor.activeSelf) return;
            if (CloseInfo()) return;
            if (CopyNameOpen) CloseCopyName();
            else CloseCardFilters();
            return;
        }
        if (liveBoard)
        {
            if (goalEditor == null || !goalEditor.activeSelf) RightClickBoard();
            return;
        }
        GoBack();
    }

    // Back steps out of the open dialog or page, and closes the canvas when nothing is left.
    protected void GoBack()
    {
        if (CloseInfo()) return;
        if (liveBuilder ? GoBackInBuilder() : GoBackInDuel()) return;
        Close();
    }

    private void RegisterDynamicButton(scr_SelectableText button, ButtonValidator validator, List<scr_SelectableText> tracker)
    {
        int optionID = AssertUniqueHash(button.GetHashCode());
        if (buttonsByID.ContainsKey(optionID))
        {
            Debug.LogError($"{GetType().Name}: RegisterDynamicButton hash collision on {optionID}");
            return;
        }
        button.Initialize(this, validator);
        button.optionID = optionID;
        buttonsByID.Add(optionID, button);
        validatorsByID.Add(optionID, button.Validator);
        tracker.Add(button);
        var relay = button.GetComponent<RightClickRelay>();
        if (relay == null) relay = button.gameObject.AddComponent<RightClickRelay>();
        relay.owner = this;
    }

    private void ClearDynamicList(List<scr_SelectableText> buttons, List<GameObject> objects)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            var button = buttons[i];
            if (button == null) continue;
            if (validatorsByID != null && validatorsByID.TryGetValue(button.optionID, out var validator))
            {
                validator?.Destroy();
                validatorsByID.Remove(button.optionID);
            }
            buttonsByID?.Remove(button.optionID);
        }
        buttons.Clear();
        for (int i = 0; i < objects.Count; i++)
            if (objects[i] != null) Destroy(objects[i]);
        objects.Clear();
    }

    // Selectable controls relay right-click to the canvas unless a row supplies its own action.
    private sealed class RightClickRelay : MonoBehaviour, IPointerClickHandler
    {
        public scr_Menu_DuelCanvas owner;
        public System.Action localAction;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData == null || eventData.button != PointerEventData.InputButton.Right) return;
            if (localAction == null) owner?.HandleRightClick(eventData);
            else if (!eventData.dragging && UtilityEX.isClickBelowDragThreshold(eventData)) localAction();
        }
    }
}
