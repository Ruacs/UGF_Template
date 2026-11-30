using System;
using System.Collections;
using System.Reflection;
using DG.Tweening;
using NUnit.Framework;
using Spine.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityGameFramework.Runtime;

namespace Lokas.Editor.Tests
{
    public sealed class FlyItemAnimationTestHost : ScriptableObject
    {
        public FlyItemAnimationSettings animation = new FlyItemAnimationSettings();
    }

    public sealed class FlyItemAnimationTests
    {
        private FlyItemUI m_View;
        private static readonly MethodInfo PlayMethod = typeof(FlyItemUI).GetMethod("Play", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SequenceField = typeof(FlyItemUI).GetField("m_Sequence", BindingFlags.Instance | BindingFlags.NonPublic);

        [Test]
        public void ManagedReferenceKeepsOnlySelectedMotionFieldsAndRoundTrips()
        {
            var host = ScriptableObject.CreateInstance<FlyItemAnimationTestHost>();
            var restored = ScriptableObject.CreateInstance<FlyItemAnimationTestHost>();
            try
            {
                var serialized = new SerializedObject(host);
                var move = serialized.FindProperty("animation.move");
                Assert.That(move.FindPropertyRelative("height"), Is.Not.Null);
                Assert.That(move.FindPropertyRelative("radius"), Is.Null);
                move.managedReferenceValue = new SpreadMoveSettings { radius = 123, spreadDuration = 0.45f };
                serialized.ApplyModifiedPropertiesWithoutUndo();
                serialized.Update();
                move = serialized.FindProperty("animation.move");
                Assert.That(move.FindPropertyRelative("height"), Is.Null);
                Assert.That(move.FindPropertyRelative("radius"), Is.Not.Null);
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(host), restored);
                Assert.That(restored.animation.move, Is.TypeOf<SpreadMoveSettings>());
                Assert.That(((SpreadMoveSettings)restored.animation.move).radius, Is.EqualTo(123));
                Assert.That(((SpreadMoveSettings)restored.animation.move).spreadDuration, Is.EqualTo(0.45f));
                move.managedReferenceValue = new DirectMoveSettings();
                serialized.ApplyModifiedPropertiesWithoutUndo();
                serialized.Update();
                move = serialized.FindProperty("animation.move");
                Assert.That(move.FindPropertyRelative("height"), Is.Null);
                Assert.That(move.FindPropertyRelative("radius"), Is.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(restored);
            }
        }

        public void SetUp()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/GameMain/CustomComponents/FlyItemUI/Prefabs/FlyItem_IconOnly.prefab");
            m_View = UnityEngine.Object.Instantiate(prefab).GetComponent<FlyItemUI>();
            m_View.OnSpawn();
        }

        public void TearDown()
        {
            m_View.OnRecycle();
            UnityEngine.Object.DestroyImmediate(m_View.gameObject);
        }

        private Sequence Play(FlyItemUIData data, Action arrived, Action appearanceStarted = null, float departureDelay = 0f)
        {
            PlayMethod.Invoke(m_View, new object[]
                { data, Vector2.zero, new Vector2(300, 100), 0.1f, arrived, null, appearanceStarted, departureDelay, null });
            var sequence = (Sequence)SequenceField.GetValue(m_View);
            sequence.SetUpdate(UpdateType.Manual).Play();
            return sequence;
        }

        [UnityTest]
        public IEnumerator AnimationCombinationsAndCancellationInPlayMode()
        {
            yield return new EnterPlayMode();
            foreach (var motion in new FlyItemMoveSettings[] { new DirectMoveSettings(), new CurveMoveSettings(), new SpreadMoveSettings() })
            {
                foreach (FlyItemAppear appear in Enum.GetValues(typeof(FlyItemAppear)))
                {
                    SetUp();
                    try { PresetsComposeWithEveryMotion(appear, motion); }
                    finally { TearDown(); }
                }
                SetUp();
                try { CustomSequenceIsOwnedAndCancelledAndPoolStateResets(motion); }
                finally { TearDown(); }
            }
            SetUp();
            try { CustomDurationCannotChangeBatchArrivalTiming(); }
            finally { TearDown(); }
            SetUp();
            try { IndependentSpreadDurationAndSharedConfiguration(); }
            finally { TearDown(); }
            SetUp();
            try { CoinMatchesScaledCurrencyIconAndPoolSizeResets(); }
            finally { TearDown(); }
            SetUp();
            try { SpineCoinStartsAfterDelayAndResetsOnReuse(); }
            finally { TearDown(); }
            yield return new ExitPlayMode();
        }

        [TestCase(300f, 0f)]
        [TestCase(-300f, 0f)]
        [TestCase(0f, 300f)]
        [TestCase(0f, -300f)]
        public void RewardMotionRetreatsAndBendsOnTheExpectedSide(float x, float y)
        {
            var parent = new GameObject("Reward flight viewport", typeof(RectTransform));
            var viewport = (RectTransform)parent.transform;
            viewport.sizeDelta = new Vector2(800, 600);
            var icon = new GameObject("Reward flight icon", typeof(RectTransform));
            var rect = (RectTransform)icon.transform;
            rect.SetParent(viewport, false);
            var settings = (FlyItemAnimationSettings)typeof(RewardFlightUIPanel)
                .GetField("s_RewardAnimation", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            Vector2 start = Vector2.zero;
            Vector2 end = new Vector2(x, y);
            Vector2 direction = end.normalized;
            Vector2 bendSide = x == 0 ? Vector2.right : Vector2.up;
            Tween tween = null;
            try
            {
                tween = settings.move.CreateFlight(rect, start, end, settings.move.duration).SetAutoKill(false).Pause();
                tween.Goto(.13f);
                Assert.That(Vector2.Dot(rect.anchoredPosition, direction), Is.LessThan(-25f));
                Assert.That(Vector2.Dot(rect.anchoredPosition, bendSide), Is.Zero.Within(.1f));
                tween.Goto(.48f);
                Assert.That(Vector2.Dot(rect.anchoredPosition, direction), Is.GreaterThan(0f));
                Assert.That(Vector2.Dot(rect.anchoredPosition, bendSide), Is.GreaterThan(40f));
                tween.Goto(settings.move.duration);
                Assert.That(Vector2.Distance(rect.anchoredPosition, end), Is.LessThan(.01f));
            }
            finally
            {
                tween?.Kill();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void CoinOriginsChangeBetweenBatchesAndStayInTheClampedSquare()
        {
            var settings = (FlyItemAnimationSettings)typeof(RewardFlightUIPanel)
                .GetField("s_RewardAnimation", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            var motion = settings.move.GetType();
            const BindingFlags methods = BindingFlags.Static | BindingFlags.NonPublic;
            var viewport = new Rect(-200, -300, 400, 600);
            var area = (Rect)motion.GetMethod("GetCoinSpawnArea", methods)
                .Invoke(null, new object[] { new Vector2(190, 290), viewport });
            Assert.That(area.size, Is.EqualTo(new Vector2(100, 100)));
            Assert.That(area.max, Is.EqualTo(viewport.max));

            var sample = motion.GetMethod("SampleCoinOrigins", methods);
            var first = (Vector2[])sample.Invoke(null, new object[] { area, 8, new System.Random(11) });
            var second = (Vector2[])sample.Invoke(null, new object[] { area, 8, new System.Random(42) });
            Assert.That(first, Is.Not.EqualTo(second));
            foreach (var batch in new[] { first, second })
            {
                var seen = new System.Collections.Generic.HashSet<Vector2>();
                foreach (Vector2 point in batch)
                {
                    Assert.That(area.Contains(point), Is.True);
                    Assert.That(seen.Add(point), Is.True);
                }
            }
        }

        private void SpineCoinStartsAfterDelayAndResetsOnReuse()
        {
            var canvas = new GameObject("CoinSpineTestCanvas", typeof(Canvas));
            m_View.transform.SetParent(canvas.transform, false);
            var spine = m_View.GetComponentInChildren<SkeletonGraphic>(true);
            var icon = Sprite.Create(Texture2D.whiteTexture,
                new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), Vector2.one * 0.5f);
            try
            {
                Assert.That(spine, Is.Not.Null);
                Assert.That(spine.gameObject.activeSelf, Is.False);
                var coin = new FlyItemUIData { sprite = icon };
                typeof(FlyItemUIData).GetField("isGold", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(coin, true);
                typeof(FlyItemUIData).GetField("batchRevealHold", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(coin, .10f);
                int appearances = 0;
                int arrivals = 0;
                var sequence = Play(coin, () => arrivals++, () => appearances++, departureDelay: .16f);
                sequence.ManualUpdate(0.05f, 0.05f);
                m_View.OnRecycle();
                Assert.That(appearances, Is.Zero);
                Assert.That(arrivals, Is.Zero);

                m_View.OnSpawn();
                sequence = Play(coin, () => arrivals++, () => appearances++, departureDelay: .16f);
                sequence.ManualUpdate(0.05f, 0.05f);
                Assert.That(spine.gameObject.activeSelf, Is.False);
                Assert.That(m_View.icon.enabled, Is.False);
                Assert.That(appearances, Is.Zero);

                sequence.ManualUpdate(0.1f, 0.1f);
                Assert.That(appearances, Is.EqualTo(1));
                Assert.That(spine.gameObject.activeInHierarchy, Is.True);
                Assert.That(spine.AnimationState.GetCurrent(0).Loop, Is.True);
                Assert.That(m_View.Rect.anchoredPosition, Is.EqualTo(Vector2.zero),
                    "Batch coins play Spine during appearance and remain at their spawn point until departure.");
                spine.UpdateMesh();
                var mesh = spine.GetLastMesh();
                Assert.That(mesh.vertexCount, Is.GreaterThan(0));
                mesh.RecalculateBounds();
                var center = spine.rectTransform.TransformPoint(mesh.bounds.center);
                Assert.That(Vector2.Distance(m_View.icon.rectTransform.position, center), Is.LessThan(2f));
                spine.Update(0.1667f);
                Assert.That(spine.Skeleton.FindBone("jinbi1").ScaleX, Is.EqualTo(0f).Within(0.01f));
                var shadow = spine.Skeleton.FindBone("coin_shadow");
                Assert.IsNotNull(shadow, "The imported Spine contains the contour shadow.");
                Assert.That(spine.Skeleton.FindSlot("coin_shadow").A, Is.EqualTo(76f / 255f).Within(.01f));
                Assert.That(spine.Skeleton.FindBone("coin_shadow_jinbi1").ScaleX,
                    Is.EqualTo(spine.Skeleton.FindBone("jinbi1").ScaleX).Within(.01f), "Shadow deformation follows coin rotation.");

                sequence.Goto(.81f);
                spine.Update(0f);
                Assert.That(shadow.X, Is.GreaterThan(shadow.Data.X));
                Assert.That(shadow.Y, Is.LessThan(shadow.Data.Y), "In-flight shadow extends downward.");
                sequence.Goto(sequence.Duration() - .005f);
                spine.Update(0f);
                Assert.That(shadow.X, Is.EqualTo(shadow.Data.X).Within(.02f));
                Assert.That(shadow.Y, Is.EqualTo(shadow.Data.Y).Within(.02f), "Shadow retracts before arrival.");

                m_View.OnRecycle();
                Assert.That(shadow.X, Is.EqualTo(shadow.Data.X));
                Assert.That(shadow.Y, Is.EqualTo(shadow.Data.Y));
                Assert.That(sequence.IsActive(), Is.False);
                Assert.That(spine.gameObject.activeSelf, Is.False);
                Assert.That(arrivals, Is.Zero);
                m_View.OnSpawn();
                sequence = Play(coin, () => arrivals++, () => appearances++, departureDelay: .16f);
                sequence.ManualUpdate(0.15f, 0.15f);
                Assert.That(spine.Skeleton.FindBone("jinbi1").ScaleX, Is.EqualTo(1f).Within(0.01f));
                sequence.Complete(true);
                Assert.That(appearances, Is.EqualTo(2));
                Assert.That(arrivals, Is.EqualTo(1));

                m_View.OnRecycle();
                m_View.OnSpawn();
                Play(new FlyItemUIData { sprite = icon }, null);
                Assert.That(m_View.icon.enabled, Is.True);
                Assert.That(spine.gameObject.activeSelf, Is.False);
            }
            finally
            {
                m_View.transform.SetParent(null, false);
                UnityEngine.Object.DestroyImmediate(canvas);
                UnityEngine.Object.DestroyImmediate(icon);
            }
        }

        private void CoinMatchesScaledCurrencyIconAndPoolSizeResets()
        {
            var canvasObject = new GameObject("CoinSizeTestCanvas", typeof(Canvas));
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var target = new GameObject("CurrencyIcon", typeof(RectTransform)).GetComponent<RectTransform>();
            target.SetParent(canvas.transform, false);
            target.sizeDelta = new Vector2(128, 128);
            target.localScale = Vector3.one * 0.75f;
            var flightRoot = new GameObject("FlightRoot", typeof(RectTransform)).GetComponent<RectTransform>();
            flightRoot.SetParent(canvas.transform, false);
            flightRoot.localScale = Vector3.one * 0.6f;
            m_View.transform.SetParent(flightRoot, false);
            Vector2 defaultSize = m_View.icon.rectTransform.sizeDelta;
            try
            {
                Canvas.ForceUpdateCanvases();
                var data = new FlyItemUIData();
                typeof(FlyItemUIData).GetField("sizeReference", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(data, target);
                var sequence = Play(data, null);
                sequence.ManualUpdate(0.41f, 0.41f);
                AssertIconMatchesTarget(target);
                sequence.Complete(true);
                AssertIconMatchesTarget(target);
                m_View.OnRecycle();
                m_View.OnSpawn();
                Assert.That(m_View.icon.rectTransform.sizeDelta, Is.EqualTo(defaultSize));
                var ordinaryFlight = Play(new FlyItemUIData(), null);
                ordinaryFlight.Complete(true);
                Assert.That(m_View.Rect.localScale.x, Is.EqualTo(0.65f).Within(0.001f));
            }
            finally
            {
                m_View.transform.SetParent(null, false);
                UnityEngine.Object.DestroyImmediate(canvasObject);
            }
        }

        private void AssertIconMatchesTarget(RectTransform target)
        {
            var expected = new Vector3[4];
            var actual = new Vector3[4];
            target.GetWorldCorners(expected);
            m_View.icon.rectTransform.GetWorldCorners(actual);
            Assert.That(Vector3.Distance(actual[0], actual[3]),
                Is.EqualTo(Vector3.Distance(expected[0], expected[3])).Within(0.01f));
            Assert.That(Vector3.Distance(actual[0], actual[1]),
                Is.EqualTo(Vector3.Distance(expected[0], expected[1])).Within(0.01f));
        }

        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
        }

        public void PresetsComposeWithEveryMotion(
            FlyItemAppear appear, FlyItemMoveSettings motion)
        {
            int arrived = 0;
            motion.duration = 0.5f;
            var sequence = Play(new FlyItemUIData
            {
                animation = new FlyItemAnimationSettings
                {
                    appear = new FlyItemAppearSettings { preset = appear, duration = 0.2f },
                    move = motion, holdDuration = 0.1f
                }
            }, () => arrived++);
            sequence.ManualUpdate(0.05f, 0.05f);
            Assert.That(m_View.Rect.localScale.x == 0 || m_View.Fade.alpha == 0, Is.True, "Hidden during delay");
            sequence.ManualUpdate(0.26f, 0.26f);
            Assert.That(m_View.Rect.localScale.x, Is.EqualTo(1).Within(0.001));
            Assert.That(m_View.Fade.alpha, Is.EqualTo(1).Within(0.001));
            if (!(motion is SpreadMoveSettings)) Assert.That(m_View.Rect.anchoredPosition, Is.EqualTo(Vector2.zero));
            Assert.That(arrived, Is.Zero);
            Assert.That(sequence.Duration(), Is.EqualTo(0.9f).Within(0.001));
            sequence.ManualUpdate(0.34f, 0.34f);
            var midpoint = m_View.Rect.anchoredPosition;
            if (motion is CurveMoveSettings curve)
            {
                Vector2 expected = new Vector2(150, 50) + new Vector2(-100, 300).normalized * curve.height * 0.5f;
                Assert.That(Vector2.Distance(midpoint, expected), Is.LessThan(0.01f));
            }
            else if (motion is DirectMoveSettings)
                Assert.That(Vector2.Distance(midpoint, new Vector2(150, 50)), Is.LessThan(0.01f));
            sequence.Complete(true);
            Assert.That(Vector2.Distance(m_View.Rect.anchoredPosition, new Vector2(300, 100)), Is.LessThan(0.01f));
            Assert.That(arrived, Is.EqualTo(1));
        }

        public void CustomSequenceIsOwnedAndCancelledAndPoolStateResets(FlyItemMoveSettings motion)
        {
            Tween custom = null;
            int arrived = 0;
            var sequence = Play(new FlyItemUIData
            {
                animation = new FlyItemAnimationSettings { move = motion },
                customAppear = (view, seconds) =>
                {
                    view.Rect.localScale = Vector3.zero;
                    view.Rect.localRotation = Quaternion.Euler(0, 0, 45);
                    custom = DOTween.Sequence()
                        .Append(view.Rect.DOScale(1, seconds))
                        .Join(view.Rect.DOLocalRotate(Vector3.zero, seconds));
                    return custom;
                }
            }, () => arrived++);
            sequence.ManualUpdate(0.15f, 0.15f);
            Assert.That(m_View.Rect.localScale.x, Is.GreaterThan(0).And.LessThan(1));
            m_View.OnRecycle();
            Assert.That(sequence.IsActive(), Is.False);
            Assert.That(custom.IsActive(), Is.False);
            Assert.That(arrived, Is.Zero);
            m_View.OnSpawn();
            Assert.That(m_View.Rect.localScale, Is.EqualTo(Vector3.one));
            Assert.That(m_View.Rect.localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(m_View.Fade.alpha, Is.EqualTo(1));
        }

        public void CustomDurationCannotChangeBatchArrivalTiming()
        {
            Tween custom = null;
            var error = Assert.Throws<TargetInvocationException>(() => Play(new FlyItemUIData
            {
                customAppear = (view, seconds) => custom = view.Rect.DOScale(1, seconds * 2)
            }, null));
            Assert.That(error.InnerException, Is.TypeOf<InvalidOperationException>());
            Assert.That(custom.IsActive(), Is.False);
        }

        private void IndependentSpreadDurationAndSharedConfiguration()
        {
            var settings = new FlyItemAnimationSettings
            {
                appear = new FlyItemAppearSettings { duration = 0.2f },
                holdDuration = 0.1f,
                move = new SpreadMoveSettings { radius = 0, spreadDuration = 0.6f, duration = 0.5f }
            };
            string before = JsonUtility.ToJson(settings);
            for (int i = 0; i < 2; i++)
            {
                int arrived = 0;
                var sequence = Play(new FlyItemUIData { animation = settings }, () => arrived++);
                Assert.That(sequence.Duration(), Is.EqualTo(1.3f).Within(0.001));
                sequence.ManualUpdate(0.75f, 0.75f);
                Assert.That(m_View.Rect.anchoredPosition, Is.EqualTo(Vector2.zero), "Still holding after spreading");
                Assert.That(arrived, Is.Zero);
                sequence.Complete(true);
                Assert.That(arrived, Is.EqualTo(1));
                Assert.That(JsonUtility.ToJson(settings), Is.EqualTo(before), "Playback must not mutate shared settings");
            }
        }
    }
}
