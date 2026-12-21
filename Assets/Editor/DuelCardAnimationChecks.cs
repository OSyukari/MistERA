using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Kind = DuelCardAnimator.Kind;

public static class DuelCardAnimationChecks
{
    public static void Run()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab");
        var board = prefab.GetComponent<scr_Menu_DuelBoard>();
        Assert.IsNotNull(board.playbackSpeed);
        Assert.IsNotNull(board.animationSettings);
        Assert.IsFalse(board.animationLayer.GetComponent<CanvasGroup>().blocksRaycasts);
        Assert.IsFalse(board.animationSettings.glowTemplate.raycastTarget);
        Assert.IsTrue(board.animationSettings.glowTemplate.transform.IsChildOf(board.animationLayer));

        var layer = new GameObject("Playback", typeof(RectTransform), typeof(DuelAnimationSettings));
        try
        {
            var settings = layer.GetComponent<DuelAnimationSettings>();
            EditorUtility.CopySerialized(board.animationSettings, settings);
            // Check the authored data, then use deterministic choices on the test copy so
            // tuning (including a zero-duration animation) does not break the test.
            CollectionAssert.IsNotEmpty(settings.playbackSpeedOptions);
            foreach (float option in settings.playbackSpeedOptions) Assert.GreaterOrEqual(option, 0f);
            foreach (var field in typeof(DuelAnimationSettings).GetFields())
            {
                if (field.FieldType != typeof(float) || !field.Name.EndsWith("Duration")) continue;
                Assert.GreaterOrEqual((float)field.GetValue(settings), 0f, field.Name);
                field.SetValue(settings, .25f);
            }
            settings.playbackSpeedOptions = new float[] { 1, 2, 4, 0 };
            settings.enableAnimations = true;
            settings.playbackSpeed = 1;
            foreach (float expected in new float[] { 2, 4, 0, 1 })
            {
                settings.CycleSpeed();
                Assert.AreEqual(expected, settings.Speed);
            }
            settings.playbackSpeedOptions = new float[] { .5f, 3, 0 };
            settings.CycleSpeed();
            Assert.AreEqual(.5f, settings.Speed, "custom Inspector speed");
            settings.enableAnimations = false;
            Assert.AreEqual(0f, settings.Speed);
            settings.enableAnimations = true;

            var card = (RectTransform)new GameObject("Card", typeof(RectTransform), typeof(CanvasGroup)).transform;
            settings.holdDuration = .4f;
            card.SetParent(layer.transform, false);
            var end = new Vector3(140, 24);
            var finalSize = new Vector3(.5f, .5f, 1);
            var flight = new DuelCardAnimator.FlightState { endPosition = end, endScale = finalSize };
            foreach (float overlap in new[] { 0f, 25f, 50f, 75f, 100f })
            {
                settings.movementOverlap = overlap;
                flight.progress = 1 - overlap / 100;
                Assert.IsTrue(flight.CanStartNext(settings));
                if (overlap == 100) continue;
                flight.progress -= .001f;
                Assert.IsFalse(flight.CanStartNext(settings));
            }
            settings.movementOverlap = 50;
            var draw = DuelCardAnimator.Play(settings, Kind.Draw, card, end, finalSize, 0, flight: flight);
            Assert.IsTrue(draw.MoveNext());
            Assert.IsFalse(flight.CanStartNext(settings));
            flight.endPosition += Vector3.right * 10;
            settings.playbackSpeed = 0;
            Assert.IsTrue(flight.CanStartNext(settings));
            Assert.IsFalse(draw.MoveNext());
            Assert.AreEqual(flight.endPosition, card.position, "Land in the updated hand slot");
            Assert.AreEqual(1, flight.progress);
            CheckShuffle(settings, card);
            foreach (Kind kind in System.Enum.GetValues(typeof(Kind)))
            {
                card.position = Vector3.zero;
                card.localRotation = Quaternion.identity;
                card.localScale = Vector3.one;
                settings.playbackSpeed = 1;
                var clip = DuelCardAnimator.Play(settings, kind, card, end, finalSize, 90);
                Assert.IsTrue(clip.MoveNext(), kind + " should animate");
                Assert.IsNull(clip.Current, kind + " must step with its simultaneous peers");
                Assert.AreNotEqual(end, card.position, kind + " jumped to the result");
                settings.playbackSpeed = 0;
                Assert.IsFalse(clip.MoveNext(), kind + " failed to finish on Instant");
                bool stationary = kind == Kind.Target || kind == Kind.Reveal;
                Assert.AreEqual(stationary ? Vector3.zero : end, card.position);
                Assert.AreEqual(stationary ? Vector3.one : finalSize, card.localScale);
                Assert.AreEqual(stationary ? 0f : 90f, card.localEulerAngles.z, .001f);
                Assert.AreEqual(1f, card.GetComponent<CanvasGroup>().alpha);
            }
            var glows = card.GetComponentsInChildren<DuelCardGlow>(true);
            Assert.AreEqual(1, glows.Length, "reuse a single glow per card");
            Assert.IsFalse(glows[0].gameObject.activeSelf);

            // Start directly in the hold phase, independent of the Editor clock.
            settings.playbackSpeed = 1;
            settings.flipDuration = 0;
            settings.searchDuration = 0;
            settings.holdDuration = 1;
            var source = new Vector3(-96, 52);
            foreach (Kind kind in new[] { Kind.Reveal, Kind.Search })
            {
                int turns = 0;
                card.position = source;
                card.localRotation = Quaternion.Euler(0, 0, 180);
                card.localScale = Vector3.one;
                var clip = DuelCardAnimator.Play(settings, kind, card, end, finalSize, 90,
                    () => turns++, conceal: kind == Kind.Search ? () => turns++ : null);
                Assert.IsTrue(clip.MoveNext());
                Assert.AreEqual(1, turns);
                Assert.AreEqual(kind == Kind.Search ? end : source, card.position);
                Assert.AreEqual(kind == Kind.Search ? finalSize : Vector3.one, card.localScale);
                Assert.AreEqual(kind == Kind.Search ? 90 : 180, card.localEulerAngles.z, .001f);
                Assert.IsTrue(glows[0].gameObject.activeSelf);
                settings.enableAnimations = false;
                Assert.IsFalse(clip.MoveNext());
                Assert.AreEqual(2, turns, "conceal the card even when playback is skipped");
                settings.enableAnimations = true;
            }
            card.position = source;
            card.localScale = Vector3.one;
            var target = DuelCardAnimator.Play(settings, Kind.Target, card, end, finalSize, 0);
            Assert.IsTrue(target.MoveNext());
            Assert.AreEqual(source, card.position);
            Assert.AreEqual(Vector3.one, card.localScale);
            Assert.IsTrue(glows[0].gameObject.activeSelf);
            settings.playbackSpeed = 0;
            Assert.IsFalse(target.MoveNext());
            settings.playbackSpeed = 1;
            CheckHighlight(glows[0], settings);
            Assert.IsFalse(DuelCardAnimator.Play(settings, Kind.Search, card, end, finalSize, 0).MoveNext(),
                "a private search skips the public display");
            var interrupted = DuelCardAnimator.Play(settings, Kind.Banish, card, end, finalSize, 0);
            Assert.IsTrue(interrupted.MoveNext());
            Assert.IsTrue(glows[0].gameObject.activeSelf);
            card.GetComponent<CanvasGroup>().alpha = .3f;
            DuelCardAnimator.Reset(card);
            Assert.AreEqual(1f, card.GetComponent<CanvasGroup>().alpha);
            Assert.IsFalse(glows[0].gameObject.activeSelf);
        }
        finally { Object.DestroyImmediate(layer); }
    }

    static void CheckShuffle(DuelAnimationSettings settings, RectTransform card)
    {
        var path = typeof(DuelCardAnimator).GetMethod("ShufflePosition",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Vector3 Sample(Vector3 start, Vector3 middle, Vector3 end, float t) =>
            (Vector3)path.Invoke(null, new object[] { start, middle, end, t });
        var center = new Vector3(30, 12);
        for (int i = 0; i < 4; i++)
        {
            var start = center + Vector3.right * (20 * i - 30);
            var end = center + Vector3.right * (20 * ((i + 1) % 4) - 30);
            Assert.AreEqual(start, Sample(start, center, end, 0));
            Assert.AreEqual(center, Sample(start, center, end, .5f));
            Assert.AreEqual(end, Sample(start, center, end, 1));
        }
        foreach (int side in new[] { -1, 1 })
        {
            var offset = Vector3.right * (side * 20);
            Assert.AreEqual(center + offset * .5f, Sample(center, center + offset, center, .25f));
            Assert.AreEqual(center + offset, Sample(center, center + offset, center, .5f));
            Assert.AreEqual(center + offset * .5f, Sample(center, center + offset, center, .75f));
            Assert.AreEqual(center, Sample(center, center + offset, center, 1));
        }
        settings.playbackSpeed = 1;
        var hand = new DuelCardAnimator.FlightState { shuffleCenter = center,
            endPosition = center + Vector3.right * 30, endScale = Vector3.one };
        card.position = center - Vector3.right * 30;
        var clip = DuelCardAnimator.Play(settings, Kind.Shuffle, card, hand.endPosition, hand.endScale, 0,
            flight: hand);
        Assert.IsTrue(clip.MoveNext());
        Assert.AreEqual(center - Vector3.right * 30, card.position);
        settings.playbackSpeed = 0;
        Assert.IsFalse(clip.MoveNext());
        Assert.AreEqual(hand.endPosition, card.position);
    }

    static void CheckHighlight(DuelCardGlow glow, DuelAnimationSettings settings)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic;
        var show = typeof(DuelCardGlow).GetMethod("Show", flags);
        var build = typeof(DuelCardGlow).GetMethod("OnPopulateMesh", flags, null,
            new[] { typeof(UnityEngine.UI.VertexHelper) }, null);
        settings.highlightWidth = 3;
        settings.highlightIntensity = 1;
        settings.highlightFaceOpacity = .3f;
        settings.highlightPulses = 2;
        settings.targetColor = Color.yellow;
        foreach (var kind in new[] { Kind.Target, Kind.Reveal, Kind.Search })
        {
            using var mesh = new UnityEngine.UI.VertexHelper();
            show.Invoke(glow, new object[] { settings, kind, .25f });
            build.Invoke(glow, new object[] { mesh });
            Assert.AreEqual(20, mesh.currentVertCount, kind + " needs a rim and a face flash");
            var vertex = new UIVertex();
            mesh.PopulateUIVertex(ref vertex, 4);
            Assert.AreEqual((Color32)Color.yellow, vertex.color);
            mesh.PopulateUIVertex(ref vertex, 16);
            Assert.AreEqual(.3f, vertex.color.a / 255f, .005f);
        }
    }
}
