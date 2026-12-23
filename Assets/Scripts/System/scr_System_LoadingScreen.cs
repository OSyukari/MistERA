using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Single shared loading screen for the whole game - boot (scr_System_Serializer) and campaign
/// load flows (scr_System_CampaignManager's new game / load save) both drive it through their own
/// Observer_LoadStart/Progress/Complete events. Also exposes Show/SetProgress/Hide directly so any
/// other flow can drive the same screen instance without going through an event. Does not drive
/// any loading logic itself - callers dictate what gets displayed via the description string
/// passed to SetProgress.
///
/// Lives on a GameObject in System.unity (the persistent, DontDestroyOnLoad boot scene) so it
/// exists and is subscribed before any loading flow - boot or in-game - can start. This matters
/// for campaign loads in particular: scr_System_CampaignManager can start firing progress events
/// before the gameplay scene it's loading has finished coming in, so the screen can't live there.
///
/// statusLabel's font is reassigned dynamically to the current language's fallback font
/// (scr_System_CentralControl.GetFallbackFont) every time Show/SetProgress runs, so whatever
/// font is assigned to it in the Inspector is only ever used for the single placeholder frame in
/// Awake(), before that's guaranteed safe to read.
/// </summary>
public class scr_System_LoadingScreen : MonoBehaviour
{
    public static scr_System_LoadingScreen current;

    /// <summary>
    /// True whenever the loading screen is shown, including duel preparation.
    /// </summary>
    public static bool IsLoading() => current != null && current.isLoading;

    [Header("UI References")]
    public Slider progressBar;
    public TMP_Text statusLabel;
    public TMP_Text statusTitle;
    public CanvasGroup SelfCanvasGroup;

    [Header("Duel loading")]
    [SerializeField] RectTransform duelCardContainer;
    [SerializeField] RectTransform duelCardPivot;
    [SerializeField] RawImage duelCard;
    [SerializeField, Min(0.1f)] float duelRotationSeconds;
    public bool DuelLoading { get; private set; }
    Rect cardUV;
    Coroutine cardTurn;

#if UNITY_EDITOR
    string stage;
    double stageStart, lastTurn, longestGap;
    double lastFrame, maximumGap;
    int turns, steadyTurns;
    float previousProgress;
#endif

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public static void DuelStage(string name)
    {
#if UNITY_EDITOR
        if (current != null && current.DuelLoading) current.TraceStage(name);
#endif
    }

#if UNITY_EDITOR
    void TraceStage(string name)
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (stage == null)
        {
            maximumGap = 0;
            lastFrame = now;
        }
        else if (name == null)
            Debug.Log($"Duel loading maximum card gap={System.Math.Max(maximumGap, now - lastFrame)*1000:F1}ms");
        if (stage != null)
        {
            longestGap = System.Math.Max(longestGap, now - lastTurn);
            Debug.Log($"Duel loading [{stage}] elapsed={(now-stageStart)*1000:F1}ms longest segment={longestGap*1000:F1}ms turns={turns} unchanged progress={steadyTurns}");
        }
        stage = name;
        stageStart = lastTurn = now;
        longestGap = 0;
        turns = steadyTurns = 0;
        previousProgress = progressBar != null ? progressBar.value : 0;
    }
#endif

    bool isLoading;

    void Awake()
    {
        current = this;
        if (duelCard != null) cardUV = duelCard.uvRect;
        ResetDuelCard();

        // Don't touch scr_System_CentralControl.current here - Awake-to-Awake ordering between
        // sibling singletons isn't guaranteed, so CentralControl might not have set its own
        // `current` yet. Show()/SetProgress() apply the correct language font as soon as it's
        // safe to read (see their own comments).
        SetActive(true);
        if (progressBar != null) progressBar.value = 0f;
        if (statusTitle != null) statusTitle.text = "Initializing...";
        if (statusLabel != null) statusLabel.text = "Loading...";
    }

    void Start()
    {
        var serializer = scr_System_Serializer.current;
        serializer.Observer_LoadStart    += OnLoadStart;
        serializer.Observer_LoadProgress += OnLoadProgress;
        serializer.Observer_LoadComplete += OnLoadComplete;

        var campaign = scr_System_CampaignManager.current;
        campaign.Observer_LoadStart    += OnLoadStart;
        campaign.Observer_LoadProgress += OnLoadProgress;
        campaign.Observer_LoadComplete += OnLoadComplete;
    }

    void OnDestroy()
    {
        var serializer = scr_System_Serializer.current;
        if (serializer != null)
        {
            serializer.Observer_LoadStart    -= OnLoadStart;
            serializer.Observer_LoadProgress -= OnLoadProgress;
            serializer.Observer_LoadComplete -= OnLoadComplete;
        }

        var campaign = scr_System_CampaignManager.current;
        if (campaign != null)
        {
            campaign.Observer_LoadStart    -= OnLoadStart;
            campaign.Observer_LoadProgress -= OnLoadProgress;
            campaign.Observer_LoadComplete -= OnLoadComplete;
        }
    }

    void SetActive(bool active)
    {
        isLoading = active;
        SelfCanvasGroup.alpha = active ? 1 : 0;
        SelfCanvasGroup.interactable = active;
        SelfCanvasGroup.blocksRaycasts = active;
    }

    // All call sites only ever run after Start() has begun scene-wide, so
    // scr_System_CentralControl.current is guaranteed set by the time this runs. The one
    // exception is the very first boot Show() call, which can in rare sibling-ordering cases
    // fire a frame before scr_System_CentralControl.Start() has loaded UserPrefs.json - worst
    // case Language reads as the hardcoded default for one placeholder frame, self-correcting on
    // the next SetProgress call. Not worth guarding further.
    void ApplyCurrentLanguageFont()
    {
        if (statusLabel == null) return;
        var cc = scr_System_CentralControl.current;
        var font = cc.GetFallbackFont(cc.Language);
        if (font != null) statusLabel.font = font;
    }

    public void Show(string initialStatus = "Loading...")
    {
        ResetDuelCard();
        ApplyCurrentLanguageFont();
        if (progressBar != null) progressBar.value = 0f;
        if (statusTitle != null) statusTitle.text = initialStatus;
        SetActive(true);
    }

    public void ShowDuel(string title, Sprite back, Texture2D fallback)
    {
        Show(title);
        DuelLoading = true;
        if (statusLabel != null) statusLabel.text = string.Empty;
        if (duelCard == null || duelCardPivot == null || duelCardContainer == null) return;
        // DuelArtwork.Back uses a standalone, full-texture sprite.
        duelCard.texture = back != null ? back.texture : fallback;
        if (duelCard.texture == null) return;
        duelCard.gameObject.SetActive(true);
        duelCardPivot.gameObject.SetActive(true);
        duelCardContainer.gameObject.SetActive(true);
        if (duelRotationSeconds > 0f) cardTurn = StartCoroutine(TurnDuelCard());
    }

    System.Collections.IEnumerator TurnDuelCard()
    {
        float start = Time.unscaledTime;
        while (DuelLoading)
        {
            SetDuelCardAngle((Time.unscaledTime - start) * 360f / duelRotationSeconds);
#if UNITY_EDITOR
            if (stage != null)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                maximumGap = System.Math.Max(maximumGap, now - lastFrame);
                lastFrame = now;
                longestGap = System.Math.Max(longestGap, now - lastTurn);
                lastTurn = now;
                turns++;
                if (progressBar != null && progressBar.value == previousProgress) steadyTurns++;
                if (progressBar != null) previousProgress = progressBar.value;
            }
#endif
            yield return null;
        }
    }

    void SetDuelCardAngle(float degrees)
    {
        // The tilted child's diagonal lies on the square pivot's vertical axis.
        // Keep the pivot turning continuously and reverse only the artwork on the far side.
        float angle = Mathf.Repeat(degrees, 360f);
        duelCardPivot.localRotation = Quaternion.AngleAxis(angle, Vector3.up);
        var uv = cardUV;
        if (angle > 90f && angle < 270f)
        {
            uv.x += uv.width;
            uv.width = -uv.width;
        }
        duelCard.uvRect = uv;
    }

    void ResetDuelCard()
    {
        DuelStage(null);
        DuelLoading = false;
        if (cardTurn != null) StopCoroutine(cardTurn);
        cardTurn = null;
        if (duelCardContainer != null) duelCardContainer.gameObject.SetActive(false);
        if (duelCardPivot != null) duelCardPivot.localRotation = Quaternion.identity;
        if (duelCard == null) return;
        duelCard.gameObject.SetActive(false);
        duelCard.texture = null;
        duelCard.uvRect = cardUV;
    }

    public void SetProgress(float progress, string description)
    {
        ApplyCurrentLanguageFont();
        if (progressBar != null) progressBar.value = progress;
        if (statusLabel != null) statusLabel.text = description;
    }

    public void Hide()
    {
        ResetDuelCard();
        SetActive(false);
    }

    void OnLoadStart() => Show();
    void OnLoadProgress(float progress, string description) => SetProgress(progress, description);
    void OnLoadComplete() => Hide();
}
