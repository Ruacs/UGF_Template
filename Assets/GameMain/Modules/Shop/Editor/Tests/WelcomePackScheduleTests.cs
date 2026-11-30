using NUnit.Framework;
using UnityEngine;

namespace Lokas.Editor.Tests
{
    public sealed class WelcomePackScheduleTests
    {
        private WelcomePackConfigSO m_Config;
        private const long Now = 2000000000;
        [SetUp] public void SetUp() => m_Config = ScriptableObject.CreateInstance<WelcomePackConfigSO>();
        [TearDown] public void TearDown() => Object.DestroyImmediate(m_Config);

        [Test] public void FirstEntryStartsFortyEightHours() =>
            Assert.AreEqual(Now + 48 * 3600, m_Config.EvaluateExpiry(Now, Now, 0));

        [TestCase(60)]
        [TestCase(86400)]
        [TestCase(48 * 3600)]
        [TestCase(10 * 86400)]
        public void MissingDeadlineUsesOriginalFirstEntryRatherThanNow(int elapsed)
        {
            Assert.AreEqual(Now + 48 * 3600, m_Config.EvaluateExpiry(Now + elapsed, Now, 0));
        }

        [TestCase(-10)]
        [TestCase(0)]
        [TestCase(600)]
        public void ExistingDeadlineDoesNotExtendOnReopenRestartOrExpiry(int remaining)
        {
            long expiry = Now + remaining;
            Assert.AreEqual(expiry, m_Config.EvaluateExpiry(Now, Now - 86400, expiry));
            Assert.AreEqual(expiry, m_Config.EvaluateExpiry(Now + 10 * 86400, Now - 86400, expiry));
        }

        [Test] public void NoFirstEntryOrBackwardClockDoesNotCreateAnOffer()
        {
            Assert.AreEqual(0, m_Config.EvaluateExpiry(Now, 0, 0));
            Assert.AreEqual(0, m_Config.EvaluateExpiry(Now, Now + 100, 0));
        }

        [Test] public void DurationIsConfigurableAndInactivityHasNoEffect()
        {
            m_Config.inactiveDays = 999;
            m_Config.durationHours = 72;
            Assert.AreEqual(Now + 72 * 3600, m_Config.EvaluateExpiry(Now, Now, 0));
        }
    }
}
