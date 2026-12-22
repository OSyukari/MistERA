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
    [SerializeField] RawImage duelCard;
    [SerializeField, Min(0.1f)] float duelRotationSeconds;
    public bool DuelLoading { get; private set; }
    Quaternion cardTilt;
    Coroutine cardTurn;

    bool isLoading;

    void Awake()
    {
        current = this;
        if (duelCard != null)
        {
            cardTilt = duelCard.rectTransform.localRotation;
            ResetDuelCard();
        }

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
        if (duelCard == null) return;
        // DuelArtwork.Back uses a standalone, full-texture sprite.
        duelCard.texture = back != null ? back.texture : fallback;
        if (duelCard.texture == null) return;
        duelCard.gameObject.SetActive(true);
        if (duelRotationSeconds > 0f) cardTurn = StartCoroutine(TurnDuelCard());
    }

    System.Collections.IEnumerator TurnDuelCard()
    {
        float start = Time.unscaledTime;
        while (DuelLoading)
        {
            // Swap to the identical opposite face at each edge so the back is never mirrored.
            float degrees = (Time.unscaledTime - start) * 360f / duelRotationSeconds;
            float face = Mathf.Repeat(degrees + 90f, 180f) - 90f;
            duelCard.rectTransform.localRotation = cardTilt * Quaternion.AngleAxis(face, Vector3.up);
            yield return null;
        }
    }

    void ResetDuelCard()
    {
        DuelLoading = false;
        if (cardTurn != null) StopCoroutine(cardTurn);
        cardTurn = null;
        if (duelCard == null) return;
        duelCard.gameObject.SetActive(false);
        duelCard.texture = null;
        duelCard.rectTransform.localRotation = cardTilt;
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
