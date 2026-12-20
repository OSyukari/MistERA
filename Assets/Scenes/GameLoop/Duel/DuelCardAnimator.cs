using System;
using System.Collections;
using UnityEngine;

// Operates on a presentation card, never the actual field tile. The caller advances all
// members of one simultaneous action together, so this iterator only yields null.
public static class DuelCardAnimator
{
    public enum Kind
    {
        Draw, Reveal, Search, Play, Set, Activate, Target, Resolve, Discard, Destroy,
        Send, Banish, ReturnHand, ReturnDeck, Shuffle, Position, Control, Attach, Detach,
        Swap, Negate, Flip
    }

    private static float Duration(DuelAnimationSettings settings, Kind kind) => kind switch
    {
        Kind.Draw => settings.drawDuration,
        Kind.Search => settings.searchDuration,
        Kind.Play => settings.playDuration,
        Kind.Set => settings.setDuration,
        Kind.Activate => settings.activationDuration,
        Kind.Target => settings.targetDuration,
        Kind.Resolve => settings.resolutionDuration,
        Kind.Discard => settings.discardDuration,
        Kind.Destroy => settings.dissolveDuration,
        Kind.Send => settings.graveyardDuration,
        Kind.Banish => settings.banishDuration,
        Kind.ReturnHand => settings.returnHandDuration,
        Kind.ReturnDeck => settings.returnDeckDuration,
        Kind.Shuffle => settings.shuffleDuration,
        Kind.Position => settings.positionChangeDuration,
        Kind.Control => settings.controlChangeDuration,
        Kind.Attach => settings.attachDuration,
        Kind.Detach => settings.detachDuration,
        Kind.Swap => settings.swapDuration,
        Kind.Negate => settings.negateDuration,
        Kind.Flip => settings.flipDuration,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static float Ease(DuelAnimationSettings settings, float t)
    {
        if (t <= 0 || t >= 1) return Mathf.Clamp01(t);
        return settings.movementCurve == null || settings.movementCurve.length == 0
            ? Mathf.SmoothStep(0, 1, t) : settings.movementCurve.Evaluate(t);
    }

    // Called when returning an interrupted card to the pool, even if its iterator was abandoned.
    public static void Reset(RectTransform card)
    {
        if (!card) return;
        if (card.TryGetComponent(out CanvasGroup group)) group.alpha = 1;
        var glow = card.GetComponentInChildren<DuelCardGlow>(true);
        if (glow) glow.gameObject.SetActive(false);
    }

    // Supply only faces authorized at this event. Reveal restores the original face.
    // Search stays face-up at the destination unless the caller provides conceal.
    public static IEnumerator Play(DuelAnimationSettings settings, Kind kind, RectTransform card,
        Vector3 endWorldPosition, Vector3 endLocalScale, float endLocalAngle,
        Action flip = null, bool revealSearch = false, float shuffleDirection = 1,
        Action conceal = null)
    {
        if (!card || !settings) yield break;
        bool reveal = kind == Kind.Reveal || kind == Kind.Search && (revealSearch || flip != null);
        if (kind == Kind.Reveal) conceal ??= flip;
        Vector3 start = card.position;
        Vector3 scale = card.localScale;
        float angle = card.localEulerAngles.z;
        var layer = card.parent as RectTransform;
        Vector3 up = layer ? layer.TransformVector(Vector3.up) : Vector3.up;
        Vector3 right = layer ? layer.TransformVector(Vector3.right) : Vector3.right;
        if (kind == Kind.Reveal || kind == Kind.Target)
        {
            endWorldPosition = start;
            endLocalScale = scale;
            endLocalAngle = angle;
        }
        bool pulse = kind == Kind.Activate || kind == Kind.Target || kind == Kind.Resolve || kind == Kind.Negate;
        DuelCardGlow glow = null;
        if (settings.Speed > 0 && settings.glowTemplate && (pulse || reveal || kind == Kind.Destroy || kind == Kind.Banish))
        {
            glow = card.GetComponentInChildren<DuelCardGlow>(true);
            if (!glow) glow = UnityEngine.Object.Instantiate(settings.glowTemplate, card, false);
            glow.transform.SetAsLastSibling();
            glow.gameObject.SetActive(true);
        }
        card.TryGetComponent(out CanvasGroup group);

        float elapsed = 0;
        bool turned = false, hidden = false;
        while (settings && card && settings.Speed > 0)
        {
            float duration = reveal
                ? kind == Kind.Search ? settings.searchDuration : flip != null ? settings.flipDuration : 0
                : Duration(settings, kind);
            float impact = kind == Kind.Destroy ? settings.destructionDuration : 0;
            float show = reveal ? duration + settings.holdDuration : 0;
            float total = reveal ? show + (conceal != null ? settings.flipDuration : 0) : duration + impact;
            if (elapsed >= total) break;

            Vector3 position, size;
            float rotation;
            if (reveal)
            {
                // Searches travel directly to the hand. Reveals rotate at their current anchor.
                float t = duration > 0 ? Mathf.Clamp01(elapsed / duration) : 1;
                float travel = Ease(settings, t);
                position = Vector3.LerpUnclamped(start, endWorldPosition, travel);
                size = Vector3.LerpUnclamped(scale, endLocalScale, travel);
                rotation = Mathf.LerpAngle(angle, endLocalAngle, travel);
                if (glow) glow.Show(settings, kind, settings.holdDuration > 0 ?
                    (elapsed - duration) / settings.holdDuration : 0);
                if (flip != null)
                {
                    float face = Turn(elapsed, duration, settings.flipDuration);
                    SwapFace(flip, face, ref turned);
                    size.x *= Mathf.Abs(Mathf.Cos(Mathf.PI * face));
                }
                if (elapsed >= show && conceal != null)
                {
                    float face = Turn(elapsed - show, settings.flipDuration, settings.flipDuration);
                    SwapFace(conceal, face, ref hidden);
                    size.x *= Mathf.Abs(Mathf.Cos(Mathf.PI * face));
                }
            }
            else
            {
                float t = elapsed < impact ? 0 : (elapsed - impact) / duration;
                float travel = Ease(settings, t);
                float lift = Mathf.Sin(Mathf.PI * t);
                position = Vector3.LerpUnclamped(start, endWorldPosition, travel);
                rotation = Mathf.LerpAngle(angle, endLocalAngle, travel);
                size = Vector3.LerpUnclamped(scale, endLocalScale, travel);
                if (kind == Kind.Shuffle)
                    position += right * (shuffleDirection * settings.shuffleDistance * Mathf.Sin(4 * Mathf.PI * t) * lift);
                else if (kind != Kind.Target)
                {
                    if (start != endWorldPosition) position += up * (settings.movementArcHeight * lift);
                    size *= Mathf.Lerp(1, settings.liftScale, lift);
                }
                if (kind == Kind.Destroy && elapsed < impact)
                {
                    float hit = elapsed / impact;
                    size *= Mathf.Lerp(1, settings.liftScale, Mathf.Sin(Mathf.PI * hit));
                    if (glow) glow.Show(settings, kind, duration > 0 ? hit * .5f : hit);
                }
                else if (kind == Kind.Destroy || kind == Kind.Banish)
                {
                    if (glow) glow.Show(settings, kind, impact > 0 ? .5f + t * .5f : t);
                    if (group) group.alpha = 1 - Mathf.SmoothStep(0, 1, t);
                }
                else if (pulse && glow) glow.Show(settings, kind, t);
                if (flip != null)
                {
                    float face = Turn(elapsed - impact, duration, settings.flipDuration);
                    SwapFace(flip, face, ref turned);
                    size.x *= Mathf.Abs(Mathf.Cos(Mathf.PI * face));
                }
            }
            card.position = position;
            card.localScale = size;
            card.localRotation = Quaternion.Euler(0, 0, rotation);
            yield return null;
            if (settings) elapsed += Time.unscaledDeltaTime * settings.Speed;
        }
        if (glow) glow.gameObject.SetActive(false);
        if (!card || !settings) yield break;
        // A speed change to Instant (or a very short clip) can skip either midpoint.
        SwapFace(flip, 1, ref turned);
        if (reveal) SwapFace(conceal, 1, ref hidden);
        if (group) group.alpha = 1;
        card.position = endWorldPosition;
        card.localScale = endLocalScale;
        card.localRotation = Quaternion.Euler(0, 0, endLocalAngle);
    }

    private static float Turn(float elapsed, float duration, float flipDuration)
    {
        float width = Mathf.Min(duration, flipDuration);
        float offset = elapsed - duration * .5f;
        return width > 0 ? Mathf.Clamp01(.5f + offset / width) : offset < 0 ? 0 : 1;
    }

    private static void SwapFace(Action swap, float progress, ref bool done)
    {
        if (done || swap == null || progress < .5f) return;
        done = true;
        swap();
    }
}
