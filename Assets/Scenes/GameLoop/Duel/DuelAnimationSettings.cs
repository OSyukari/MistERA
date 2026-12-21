using UnityEngine;

[DisallowMultipleComponent]
public sealed class DuelAnimationSettings : MonoBehaviour
{
    [Header("Playback")]
    public bool enableAnimations = true;
    [Tooltip("Multiplier for all card animations. Zero plays the result instantly.")]
    [Min(0)] public float playbackSpeed = 1;
    [Tooltip("The speed button cycles through these multipliers. Zero means instant.")]
    [Min(0)] public float[] playbackSpeedOptions = { 1, 2, 4, 0 };
    [Min(0)] public float delayBetweenActions;
    [Min(0)] public float botPause = 0.5f;
    [Tooltip("Overlap consecutive moves between the same zones. 0% waits for landing, 50% starts halfway, 100% starts together.")]
    [Range(0, 100)] public float movementOverlap = 50;

    [Header("Movement (seconds)")]
    [Min(0)] public float drawDuration;
    [Min(0)] public float playDuration;
    [Min(0)] public float setDuration;
    [Min(0)] public float discardDuration;
    [Min(0)] public float graveyardDuration;
    [Min(0)] public float returnHandDuration;
    [Min(0)] public float returnDeckDuration;
    public AnimationCurve movementCurve;
    [Min(0)] public float movementArcHeight;
    [Min(0)] public float liftScale;

    [Header("Reveal and search")]
    [Tooltip("Travel directly from deck to hand before highlighting a visible search.")]
    [Min(0)] public float searchDuration;
    [Tooltip("The flip fits inside the current movement. Shorter values turn the card over faster.")]
    [Min(0)] public float flipDuration;
    [Tooltip("Yellow highlight duration for an in-place reveal or visible search arrival.")]
    [Min(0)] public float holdDuration;

    [Header("Activation and targeting (seconds)")]
    [Min(0)] public float activationDuration;
    [Min(0)] public float targetDuration;
    [Min(0)] public float resolutionDuration;
    [Min(0)] public float negateDuration;

    [Header("Destruction and banishment (seconds)")]
    [Min(0)] public float destructionDuration;
    [Min(0)] public float dissolveDuration;
    [Min(0)] public float banishDuration;

    [Header("Other movements")]
    [Min(0)] public float shuffleDuration;
    [Min(0)] public float shuffleDistance;
    [Min(0)] public float positionChangeDuration;
    [Min(0)] public float controlChangeDuration;
    [Min(0)] public float attachDuration;
    [Min(0)] public float detachDuration;
    [Min(0)] public float swapDuration;

    [Header("Card highlights")]
    public DuelCardGlow glowTemplate;
    [Min(0)] public float highlightWidth;
    [Range(0, 1)] public float highlightIntensity;
    [Min(1)] public int highlightPulses;
    [Range(0, 1)] public float highlightFaceOpacity;
    public Color activationColor, targetColor, negateColor, destructionColor, banishColor;

    public float Speed => enableAnimations && playbackSpeed > 0 ? playbackSpeed : 0;

    public void CycleSpeed()
    {
        if (playbackSpeedOptions == null || playbackSpeedOptions.Length == 0) return;
        var options = playbackSpeedOptions;
        int current = System.Array.IndexOf(options, Speed);
        // Enlarging an array in the Inspector duplicates its last element.
        for (int i = 1; i <= options.Length; ++i)
        {
            int index = (current + i) % options.Length;
            float next = options[index];
            if (next < 0 || System.Array.IndexOf(options, next) != index) continue;
            playbackSpeed = next;
            enableAnimations = true;
            break;
        }
    }
}
