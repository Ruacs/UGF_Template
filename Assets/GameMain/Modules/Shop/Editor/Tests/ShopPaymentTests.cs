using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Lokas.Editor.Tests
{
    public sealed class ShopPaymentTests
    {
        private ShopItemConfigSO m_Item;
        private readonly Dictionary<string, long> m_Receipts = new();
        private readonly DateTimeOffset m_Now = new(2026, 10, 21, 18, 0, 0, TimeSpan.FromHours(8));
        [SetUp] public void SetUp()
        {
            m_Item = ScriptableObject.CreateInstance<ShopItemConfigSO>();
            m_Item.id = 91001; m_Item.priceType = ShopPriceType.Free;
            m_Item.claimRecordKey = "Tests.Claims";
            m_Item.rewards.Add(new ShopRewardData { target = ShopRewardTarget.NoAds });
        }
        [TearDown] public void TearDown() { Object.DestroyImmediate(m_Item); m_Receipts.Clear(); }
        private long? Receipt(string key) => m_Receipts.TryGetValue(key, out var ticks) ? ticks : null;

        [Test]
        public void DailyLimitHonorsLegacyCountAndResetsAtMidnight()
        {
            m_Item.claimPolicy = ShopClaimPolicy.Daily; m_Item.dailyClaimLimit = 2;
            var claim = ShopClaimSchedule.Evaluate(m_Item, m_Now, Receipt, legacyDailyCount: 1);
            Assert.IsTrue(claim.Available);
            m_Receipts.Add(claim.GrantId, m_Now.UtcDateTime.Ticks);
            var exhausted = ShopClaimSchedule.Evaluate(m_Item, m_Now, Receipt, legacyDailyCount: 1);
            Assert.IsFalse(exhausted.Available);
            Assert.That(exhausted.RemainingSeconds, Is.EqualTo(21600));
            Assert.IsTrue(ShopClaimSchedule.Evaluate(m_Item, m_Now.AddHours(6), Receipt).Available);
        }

        [Test]
        public void SixHourCooldownSurvivesReopenAndMidnightAndStartsFromCommit()
        {
            m_Item.claimPolicy = ShopClaimPolicy.Cooldown; m_Item.claimCooldownSeconds = 21600;
            var started = m_Now.AddHours(5);
            var claim = ShopClaimSchedule.Evaluate(m_Item, started, Receipt);
            // The video finishes two minutes later. The timer starts from the saved receipt.
            m_Receipts[claim.GrantId] = started.AddMinutes(2).UtcDateTime.Ticks;
            var reopened = ShopClaimSchedule.Evaluate(m_Item, started.AddHours(1), Receipt); // lost cursor recovery
            Assert.IsFalse(reopened.Available);
            Assert.That(reopened.RemainingSeconds, Is.EqualTo(18120));
            Assert.IsFalse(ShopClaimSchedule.Evaluate(m_Item, started.AddHours(6), Receipt, 1).Available);
            var ready = ShopClaimSchedule.Evaluate(m_Item, started.AddHours(6).AddMinutes(2), Receipt, 1);
            Assert.IsTrue(ready.Available);
            Assert.That(ready.Sequence, Is.EqualTo(2));
            Assert.That(ready.GrantId, Is.Not.EqualTo(claim.GrantId));
        }

        [Test]
        public void FailedClaimHasNoReceiptAndDoesNotConsumeQuota()
        {
            m_Item.claimPolicy = ShopClaimPolicy.Daily;
            var before = ShopClaimSchedule.Evaluate(m_Item, m_Now, Receipt);
            var after = ShopClaimSchedule.Evaluate(m_Item, m_Now.AddMinutes(1), Receipt);
            Assert.IsTrue(after.Available); Assert.That(after.GrantId, Is.EqualTo(before.GrantId));
        }

        [Test]
        public void CurrencyRequiresCurrencyDefinitionAndKeepsSerializedEnumValues()
        {
            Assert.That((int)ShopPriceType.Currency, Is.EqualTo(1));
            Assert.That((int)ShopPriceType.AD, Is.EqualTo(2));
            Assert.That((int)ShopBuyResult.NotEnoughCurrency, Is.EqualTo(3));
            m_Item.priceType = ShopPriceType.Currency; m_Item.price = 10;
            Assert.IsFalse(m_Item.ValidateConfiguration(out _));
            var currency = ScriptableObject.CreateInstance<RewardDefinitionSO>();
            try
            {
                currency.Configure("common", "currency.diamonds", "Diamonds", null, RewardResourceKind.Currency);
                m_Item.paymentCurrency = currency;
                Assert.IsTrue(m_Item.ValidateConfiguration(out var reason), reason);
                m_Item.price = 1.5f; Assert.IsFalse(m_Item.ValidateConfiguration(out _));
                m_Item.price = 1; currency.Configure("common", "prop.drill", "Drill", null, RewardResourceKind.Item);
                Assert.IsFalse(m_Item.ValidateConfiguration(out _));
            }
            finally { Object.DestroyImmediate(currency); }
        }

        [Test]
        public void InvalidScheduleCannotCombineWithIapOrOnce()
        {
            m_Item.claimPolicy = ShopClaimPolicy.Daily;
            m_Item.purchaseLimit = ShopPurchaseLimit.Once;
            Assert.IsFalse(m_Item.ValidateConfiguration(out _));
            m_Item.purchaseLimit = ShopPurchaseLimit.Unlimited;
            m_Item.priceType = ShopPriceType.IAP;
            var product = ScriptableObject.CreateInstance<ShopProductConfigSO>();
            try
            {
                product.productId = "test";
                m_Item.productConfig = product;
                Assert.IsFalse(m_Item.ValidateConfiguration(out _));
            }
            finally { Object.DestroyImmediate(product); }
        }

        private sealed class Payment : IShopCurrencyPayment
        {
            public int Calls;
            public bool Succeeds = true;
            public bool Supports(RewardDefinitionSO currency) => true;
            public ShopBuyResult Validate(RewardDefinitionSO currency, int amount, IReadOnlyList<QuantityReward> rewards) => ShopBuyResult.Success;
            public bool TryPayAndGrant(RewardDefinitionSO currency, int amount, IReadOnlyList<QuantityReward> rewards, string grantId, out string reason)
            { Calls++; reason = Succeeds ? null : "Failed commit"; return Succeeds; }
        }
        private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private object Delivery(Payment payment)
        {
            var type = typeof(ShopComponent).GetNestedType("Delivery", BindingFlags.NonPublic);
            var delivery = Activator.CreateInstance(type);
            void Set(string key, object value) => type.GetField(key).SetValue(delivery, value);
            Set("item", m_Item); Set("grantId", "ad-test"); Set("rewardedAd", true);
            Set("rewards", new List<QuantityReward>()); Set("currencyPayment", payment);
            return delivery;
        }
        private static ShopBuyResult Start(ShopComponent shop, object delivery, Action<Action, Action<string>> play) =>
            (ShopBuyResult)typeof(ShopComponent).GetMethod("StartAdPurchase", Private).Invoke(shop, new object[] { delivery, play });

        [Test]
        public void AdCallbacksAreProcessedOnceAndFailedDeliveryRetriesWithoutVideo()
        {
            var root = new GameObject("Shop test"); root.SetActive(false);
            var shop = root.AddComponent<ShopComponent>();
            try
            {
                var payment = new Payment { Succeeds = false };
                Action success = null; Action<string> fail = null;
                int finished = 0; shop.OnBuyFinished += (_, _, _) => finished++;
                Assert.That(Start(shop, Delivery(payment), (s, f) => { success = s; fail = f; }), Is.EqualTo(ShopBuyResult.Pending));
                Assert.That(typeof(ShopComponent).GetField("m_IsRewardedAdPending", Private).GetValue(shop), Is.True);
                success(); success(); fail("late failure");
                Assert.That(finished, Is.EqualTo(1)); Assert.That(payment.Calls, Is.EqualTo(1));
                payment.Succeeds = true;
                Assert.That(shop.TryBuy(m_Item), Is.EqualTo(ShopBuyResult.Success));
                Assert.That(payment.Calls, Is.EqualTo(2));
                Assert.That(finished, Is.EqualTo(2));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void AdFailureAndSynchronousCompletionReleasePendingState()
        {
            var root = new GameObject("Shop test"); root.SetActive(false);
            var shop = root.AddComponent<ShopComponent>();
            try
            {
                var payment = new Payment();
                Assert.That(Start(shop, Delivery(payment), (_, fail) => fail("cancelled")), Is.EqualTo(ShopBuyResult.PaymentUnavailable));
                Assert.That(payment.Calls, Is.Zero);
                Assert.That(Start(shop, Delivery(payment), (_, _) => throw new InvalidOperationException("SDK unavailable")), Is.EqualTo(ShopBuyResult.PaymentUnavailable));
                Assert.That(Start(shop, Delivery(payment), (success, _) => success()), Is.EqualTo(ShopBuyResult.Success));
                Assert.That(typeof(ShopComponent).GetField("m_IsRewardedAdPending", Private).GetValue(shop), Is.False);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
