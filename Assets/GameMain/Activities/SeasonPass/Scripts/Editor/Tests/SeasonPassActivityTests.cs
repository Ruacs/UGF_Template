using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using Lokas.Activities.SeasonPass.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

namespace Lokas.Activities.SeasonPass.Editor.Tests
{
    public sealed class SeasonPassActivityTests
    {
        private static readonly List<UnityEngine.Object> s_TestAssets = new List<UnityEngine.Object>();
        private static int s_RuntimeClaims;

        [TearDown]
        public void DestroyTestAssets()
        {
            foreach (UnityEngine.Object asset in s_TestAssets)
                if (asset != null) UnityEngine.Object.DestroyImmediate(asset);
            s_TestAssets.Clear();
        }
        private sealed class Clock : IActivityClock
        {
            public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.FromUnixTimeSeconds(1789430400);
            public double MonotonicSeconds => 1;
            public ActivityClockSource Source => ActivityClockSource.LocalEstimated;
        }

        private sealed class Storage : IActivityStorage
        {
            public string Payload;
            public int SchemaVersion = 4;
            public bool FailWrites;
            public UniTask<ActivityStorageReadResult> ReadAsync(string key, System.Threading.CancellationToken cancellationToken = default)
                => UniTask.FromResult(string.IsNullOrEmpty(Payload)
                    ? new ActivityStorageReadResult(ActivityStorageReadStatus.Missing)
                    : new ActivityStorageReadResult(ActivityStorageReadStatus.Found, Payload, SchemaVersion));
            public UniTask WriteAsync(string key, string payload, int schemaVersion, System.Threading.CancellationToken cancellationToken = default)
            {
                if (FailWrites) throw new IOException("Test storage is unavailable.");
                Payload = payload;
                SchemaVersion = schemaVersion;
                return UniTask.CompletedTask;
            }
            public UniTask FlushAsync(System.Threading.CancellationToken cancellationToken = default) => UniTask.CompletedTask;
        }

        private sealed class Checkout
        {
            public int Calls;
            public Action Succeed;
            public Action<string> Fail;

            public void Purchase(string sku, string name, Action onSuccess, Action<string> onFail)
            {
                Assert.That(sku, Is.EqualTo("test-gold-pass"));
                Assert.That(name, Is.EqualTo("Gold Pass"));
                Calls++;
                Succeed = onSuccess;
                Fail = onFail;
            }
        }

        private static SeasonPassActivityModule CreatePurchaseModule(SeasonPassActivityConfig config, Checkout checkout) =>
            (SeasonPassActivityModule)Activator.CreateInstance(typeof(SeasonPassActivityModule),
                BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[] { config, null, (Action<string, string, Action, Action<string>>)checkout.Purchase }, null);

        private static UniTask<(ShopBuyResult Result, string Message)> PurchaseGoldPass(SeasonPassActivityModule module)
        {
            var product = ScriptableObject.CreateInstance<ShopProductConfigSO>();
            product.productId = "test-gold-pass";
            product.productName = "Gold Pass";
            s_TestAssets.Add(product);
            return (UniTask<(ShopBuyResult, string)>)typeof(SeasonPassActivityModule)
                .GetMethod("PurchaseGoldPassAsync", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(module, new object[] { product });
        }

        private sealed class Facts : IActivityGameFacts
        {
            private readonly List<Action<IActivityGameFact>> m_Handlers = new List<Action<IActivityGameFact>>();
            public IDisposable Subscribe<TFact>(Action<TFact> handler) where TFact : class, IActivityGameFact
            {
                Action<IActivityGameFact> wrapper = fact => { if (fact is TFact typed) handler(typed); };
                m_Handlers.Add(wrapper);
                return new Subscription(() => m_Handlers.Remove(wrapper));
            }
            public void Publish(IActivityGameFact fact)
            {
                foreach (Action<IActivityGameFact> handler in m_Handlers.ToArray()) handler(fact);
            }
            private sealed class Subscription : IDisposable
            {
                private readonly Action m_Dispose;
                public Subscription(Action dispose) { m_Dispose = dispose; }
                public void Dispose() => m_Dispose();
            }
        }

        private sealed class Rewards : IActivityRewardGateway
        {
            public int Grants;
            public ActivityRewardRequest LastRequest;
            public ActivityRewardStatus ReceiptStatus = ActivityRewardStatus.Granted;
            public bool CanGrant(string resourceKey, string target) => resourceKey == "currency.money" && target == "profile";
            public UniTask<ActivityRewardReceipt> GrantAsync(ActivityRewardRequest request, System.Threading.CancellationToken cancellationToken = default)
            {
                Grants++;
                LastRequest = request;
                return UniTask.FromResult(new ActivityRewardReceipt(request.GrantId, ReceiptStatus, "test"));
            }
            public UniTask<ActivityRewardReceipt> GetReceiptAsync(string grantId, System.Threading.CancellationToken cancellationToken = default)
                => UniTask.FromResult(new ActivityRewardReceipt(grantId, ActivityRewardStatus.NotFound));
        }

        private sealed class UI : IActivityUI
        {
            public ActivityPageRequest LastRequest;
            public UniTask<ActivityUiOpenResult> OpenAsync(ActivityPageRequest request, System.Threading.CancellationToken cancellationToken = default)
            {
                LastRequest = request;
                return UniTask.FromResult(new ActivityUiOpenResult(ActivityUiOpenStatus.Opened,
                    new ActivityPageHandle(SeasonPassActivityModule.Id, 1, 1)));
            }
            public UniTask CloseAsync(ActivityPageHandle handle) => UniTask.CompletedTask;
            public UniTask CloseAllAsync() => UniTask.CompletedTask;
        }

        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(true, true)]
        public void EndPageSettlesSixBankTiersOnlyForPurchasedPass(bool buyGoldPass, bool alreadyGranted)
        {
            var config = CreateTestConfig();
            s_TestAssets.Add(config);
            var clock = new Clock { UtcNow = config.StartUtc.AddHours(1) };
            var facts = new Facts();
            var storage = new Storage();
            var rewards = new Rewards { ReceiptStatus = alreadyGranted ? ActivityRewardStatus.AlreadyGranted : ActivityRewardStatus.Granted };
            var checkout = new Checkout();
            var context = new Context(clock, storage, facts, rewards);
            var module = CreatePurchaseModule(config, checkout);
            module.InitializeAsync(context, default).GetAwaiter().GetResult();

            if (buyGoldPass)
            {
                var purchase = PurchaseGoldPass(module);
                checkout.Succeed();
                Assert.That(purchase.GetAwaiter().GetResult().Result, Is.EqualTo(ShopBuyResult.Success));
            }
            for (int i = 1; i <= 62; i++)
                facts.Publish(new ActivityLevelCompletedFact("bank-win-" + i, "Game", "session", i, clock.UtcNow, "1", true));
            Assert.That(module.GetSnapshot().BonusBankTier, Is.EqualTo(6));
            Assert.That(OpenPassEnd(module).Status, Is.EqualTo(ActivityUiOpenStatus.Unavailable));
            module.ShutdownAsync().GetAwaiter().GetResult();

            // Load the next pass after being offline at the previous deadline.
            clock.UtcNow = config.EndUtc;
            var next = ScriptableObject.CreateInstance<SeasonPassActivityConfig>();
            s_TestAssets.Add(next);
            next.SetInstallationData("next", "Next", "2026-10-01 00:00:00 +00:00", "2026-11-01 00:00:00 +00:00",
                0, 1, false, new[] { new SeasonPassTierDefinition(1, 0, (SeasonPassRewardDefinition)null) });
            module = new SeasonPassActivityModule(next);
            module.InitializeAsync(context, default).GetAwaiter().GetResult();
            var page = OpenPassEnd(module);
            Assert.That(page.Status, Is.EqualTo(ActivityUiOpenStatus.Opened));
            var ui = (UI)context.UI;
            Assert.That(ui.LastRequest.PageKey, Is.EqualTo(SeasonPassPageKeys.End));
            Assert.That(rewards.Grants, Is.Zero);

            ui.CloseAsync(page.Handle).GetAwaiter().GetResult();
            Assert.That(OpenPassEnd(module).Status, Is.EqualTo(ActivityUiOpenStatus.Opened));
            Assert.That(rewards.Grants, Is.Zero);
            object arguments = ui.LastRequest.Arguments;
            Assert.That(SettlePassEnd(module, arguments), Is.EqualTo(buyGoldPass && !alreadyGranted ? 6000L : 0L));
            Assert.That(SettlePassEnd(module, arguments), Is.Null);
            Assert.That(rewards.Grants, Is.EqualTo(buyGoldPass ? 1 : 0));
            if (buyGoldPass)
            {
                Assert.That(rewards.LastRequest.GrantId, Is.EqualTo("season_pass/test/bonus_bank"));
                Assert.That(rewards.LastRequest.Items[0].ResourceKey, Is.EqualTo("currency.money"));
                Assert.That(rewards.LastRequest.Items[0].Amount, Is.EqualTo(6000));
            }

            module.ShutdownAsync().GetAwaiter().GetResult();
            module = new SeasonPassActivityModule(next);
            module.InitializeAsync(context, default).GetAwaiter().GetResult();
            Assert.That(OpenPassEnd(module).Status, Is.EqualTo(ActivityUiOpenStatus.Unavailable));
            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        private static ActivityUiOpenResult OpenPassEnd(SeasonPassActivityModule module) =>
            ((UniTask<ActivityUiOpenResult>)typeof(SeasonPassActivityModule)
                .GetMethod("OpenPendingEndAsync", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(module, new object[] { System.Threading.CancellationToken.None })).GetAwaiter().GetResult();

        private static long? SettlePassEnd(SeasonPassActivityModule module, object arguments) =>
            ((UniTask<long?>)typeof(SeasonPassActivityModule)
                .GetMethod("SettleBonusBankAsync", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(module, new[] { arguments })).GetAwaiter().GetResult();

        private sealed class Context : IActivityContext
        {
            public string ModuleId => SeasonPassActivityModule.Id;
            public string ProfileId => "test";
            public long Generation => 1;
            public System.Threading.CancellationToken LifetimeToken => default;
            public IActivityClock Clock { get; }
            public IActivityStorage Storage { get; }
            public IActivityGameFacts GameFacts { get; }
            public IActivityRewardGateway Rewards { get; }
            public IActivityUI UI { get; }
            public Context(Clock clock, Storage storage, Facts facts, Rewards rewards)
            {
                Clock = clock;
                Storage = storage;
                GameFacts = facts;
                Rewards = rewards;
                UI = new UI();
            }
        }

        [Test]
        public void CompletedFactIsDeduplicatedAndFreeRewardIsClaimedOnce()
        {
            var clock = new Clock();
            var storage = new Storage();
            var facts = new Facts();
            var rewards = new Rewards();
            var module = new SeasonPassActivityModule(CreateTestConfig());
            module.InitializeAsync(new Context(clock, storage, facts, rewards), default).GetAwaiter().GetResult();

            facts.Publish(new ActivityLevelCompletedFact("fact-1", "Game", "session", 1, clock.UtcNow, "1", true));
            facts.Publish(new ActivityLevelCompletedFact("fact-1", "Game", "session", 1, clock.UtcNow, "1", true));
            Assert.That(module.GetSnapshot().Charge, Is.EqualTo(1));

            ActivityRewardReceipt first = module.ClaimFreeAsync(1).GetAwaiter().GetResult();
            ActivityRewardReceipt repeated = module.ClaimFreeAsync(1).GetAwaiter().GetResult();
            Assert.That(first.Status, Is.EqualTo(ActivityRewardStatus.Granted));
            Assert.That(repeated.Status, Is.EqualTo(ActivityRewardStatus.AlreadyGranted));
            Assert.That(rewards.Grants, Is.EqualTo(1));
            Assert.That(module.GetSnapshot().Tiers[0].FreeClaimed, Is.True);
            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        [Test]
        public void TripleTokenConfigPreservesSavedMainTrackProgressAndDeduplication()
        {
            var config = AssetDatabase.LoadAssetAtPath<SeasonPassActivityConfig>(
                "Assets/GameMain/Activities/SeasonPass/ScriptableObjects/Config/SeasonPassDefault.asset");
            Assert.That(config.ChargePerCompletedLevel, Is.EqualTo(3));
            var clock = new Clock { UtcNow = config.StartUtc.AddDays(1) };
            var storage = new Storage
            {
                SchemaVersion = 4,
                Payload = "{\"passId\":\"season_pass_default\",\"charge\":141,\"premiumActivated\":true," +
                    "\"claimedFreeTiers\":[10],\"claimedPremiumTiers\":[10],\"processedFactIds\":[\"previous-win\"]}"
            };
            var facts = new Facts();
            var context = new Context(clock, storage, facts, new Rewards());
            var module = new SeasonPassActivityModule(config);
            module.InitializeAsync(context, default).GetAwaiter().GetResult();
            var snapshot = module.GetSnapshot();
            Assert.That(snapshot.Charge, Is.EqualTo(141));
            Assert.That(snapshot.CurrentTier, Is.EqualTo(11));
            Assert.That(snapshot.IsPremiumActivated, Is.True);
            Assert.That(snapshot.Tiers[9].FreeClaimed, Is.True);
            Assert.That(snapshot.Tiers[9].PremiumClaimed, Is.True);

            facts.Publish(new ActivityLevelCompletedFact("previous-win", "Game", "session", 1, clock.UtcNow, "1", true));
            Assert.That(module.GetSnapshot().Charge, Is.EqualTo(141));
            facts.Publish(new ActivityLevelCompletedFact("new-win", "Game", "session", 2, clock.UtcNow, "2", true));
            Assert.That(module.GetSnapshot().Charge, Is.EqualTo(144));
            module.ShutdownAsync().GetAwaiter().GetResult();

            var reloaded = new SeasonPassActivityModule(config);
            reloaded.InitializeAsync(context, default).GetAwaiter().GetResult();
            Assert.That(reloaded.GetSnapshot().Charge, Is.EqualTo(144));
            reloaded.ShutdownAsync().GetAwaiter().GetResult();
        }

        [Test]
        public void TripleTokenConfigKeepsBonusBankAtTenWinsPerTier()
        {
            var config = AssetDatabase.LoadAssetAtPath<SeasonPassActivityConfig>(
                "Assets/GameMain/Activities/SeasonPass/ScriptableObjects/Config/SeasonPassDefault.asset");
            var clock = new Clock { UtcNow = config.StartUtc.AddDays(1) };
            const int bankTier = 2;
            var storage = new Storage
            {
                SchemaVersion = 4,
                Payload = $"{{\"passId\":\"{config.PassId}\",\"charge\":1296," +
                    $"\"bonusBankTier\":{bankTier},\"bonusBankProgress\":9}}"
            };
            var facts = new Facts();
            var module = new SeasonPassActivityModule(config);
            module.InitializeAsync(new Context(clock, storage, facts, new Rewards()), default).GetAwaiter().GetResult();
            var snapshot = module.GetSnapshot();
            Assert.That(snapshot.Charge, Is.EqualTo(1296));
            Assert.That(snapshot.IsBasePassCompleted, Is.True);
            Assert.That(snapshot.BonusBankTier, Is.EqualTo(bankTier));
            Assert.That(snapshot.BonusBankTokens, Is.EqualTo(27));
            Assert.That(snapshot.BonusBankRequiredTokens, Is.EqualTo(30));

            facts.Publish(new ActivityLevelCompletedFact("bank-win", "Game", "session", 1, clock.UtcNow, "1", true));
            snapshot = module.GetSnapshot();
            Assert.That(snapshot.BonusBankTier, Is.EqualTo(bankTier + 1));
            Assert.That(snapshot.BonusBankTokens, Is.Zero);
            var getPending = typeof(SeasonPassActivityModule).GetMethod("GetPendingHomeKeys", BindingFlags.Instance | BindingFlags.NonPublic);
            var pending = ((int Count, int Charge, long Revision))getPending.Invoke(module, null);
            Assert.That(pending.Count, Is.EqualTo(3));
            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        [Test]
        public void InactivePassIsHiddenAndCannotBeOpened()
        {
            var clock = new Clock { UtcNow = DateTimeOffset.FromUnixTimeSeconds(1790812800) };
            var module = new SeasonPassActivityModule(CreateTestConfig());
            module.InitializeAsync(new Context(clock, new Storage(), new Facts(), new Rewards()), default).GetAwaiter().GetResult();
            Assert.That(module.GetEntries(), Is.Empty);
            Assert.Throws<InvalidOperationException>(() => module.OpenEntryAsync("main", default).GetAwaiter().GetResult());
            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        [TestCase("User cancelled")]
        [TestCase("Product unavailable")]
        public void FailedGoldPassCheckoutCanBeRetriedAndSuccessfulPurchasePersists(string message)
        {
            var config = CreateTestConfig();
            s_TestAssets.Add(config);
            var storage = new Storage();
            var checkout = new Checkout();
            var module = CreatePurchaseModule(config, checkout);
            try
            {
                module.InitializeAsync(new Context(new Clock(), storage, new Facts(), new Rewards()), default).GetAwaiter().GetResult();
                var failedPurchase = PurchaseGoldPass(module);
                Assert.That(PurchaseGoldPass(module).GetAwaiter().GetResult().Result, Is.EqualTo(ShopBuyResult.Pending));
                Assert.That(checkout.Calls, Is.EqualTo(1));
                Assert.That(module.GetSnapshot().IsPremiumActivated, Is.False);
                checkout.Fail(message);
                Assert.That(failedPurchase.GetAwaiter().GetResult(), Is.EqualTo((ShopBuyResult.PaymentUnavailable, message)));
                Assert.That(module.GetSnapshot().IsPremiumActivated, Is.False);
                Assert.That(storage.Payload ?? string.Empty, Does.Not.Contain("premiumActivated\":true"));

                var retry = PurchaseGoldPass(module);
                checkout.Succeed();
                Assert.That(retry.GetAwaiter().GetResult().Result, Is.EqualTo(ShopBuyResult.Success));
                Assert.That(checkout.Calls, Is.EqualTo(2));
                Assert.That(module.GetSnapshot().IsPremiumActivated, Is.True);
                Assert.That(PurchaseGoldPass(module).GetAwaiter().GetResult().Result, Is.EqualTo(ShopBuyResult.NotVisible));
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }

            var reloaded = new SeasonPassActivityModule(config);
            reloaded.InitializeAsync(new Context(new Clock(), storage, new Facts(), new Rewards()), default).GetAwaiter().GetResult();
            Assert.That(reloaded.GetSnapshot().IsPremiumActivated, Is.True);
            reloaded.ShutdownAsync().GetAwaiter().GetResult();
        }

        [Test]
        public void PaidGoldPassRetriesDeliveryWithoutASecondCheckout()
        {
            var config = CreateTestConfig();
            s_TestAssets.Add(config);
            var storage = new Storage();
            var checkout = new Checkout();
            var module = CreatePurchaseModule(config, checkout);
            module.InitializeAsync(new Context(new Clock(), storage, new Facts(), new Rewards()), default).GetAwaiter().GetResult();
            try
            {
                storage.FailWrites = true;
                var purchase = PurchaseGoldPass(module);
                checkout.Succeed();
                Assert.That(purchase.GetAwaiter().GetResult().Result, Is.EqualTo(ShopBuyResult.RewardDeliveryFailed));
                Assert.That(module.GetSnapshot().IsPremiumActivated, Is.False);

                storage.FailWrites = false;
                Assert.That(PurchaseGoldPass(module).GetAwaiter().GetResult().Result, Is.EqualTo(ShopBuyResult.Success));
                Assert.That(checkout.Calls, Is.EqualTo(1));
                Assert.That(module.GetSnapshot().IsPremiumActivated, Is.True);
            }
            finally
            {
                storage.FailWrites = false;
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void GoldPassRewardUnlocksAfterActivationAndCanBeClaimedOnce()
        {
            SeasonPassActivityConfig config = CreateRowTestConfig();
            var clock = new Clock();
            var facts = new Facts();
            var rewards = new Rewards();
            var checkout = new Checkout();
            var module = CreatePurchaseModule(config, checkout);
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, rewards), default).GetAwaiter().GetResult();
                facts.Publish(new ActivityLevelCompletedFact("gold-pass-tier-1", "Game", "session", 1, clock.UtcNow, "1", true));
                var getPending = typeof(SeasonPassActivityModule).GetMethod("GetPendingHomeKeys",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                var completeFlight = typeof(SeasonPassActivityModule).GetMethod("CompleteHomeKeyFlight",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                var firstFlight = ((int Count, int Charge, long Revision))getPending.Invoke(module, null);
                facts.Publish(new ActivityLevelCompletedFact("gold-pass-tier-2", "Game", "session", 2, clock.UtcNow, "1", true));

                SeasonPassTierSnapshot beforeActivation = module.GetSnapshot().Tiers[1];
                Assert.That(beforeActivation.CanClaimPremium, Is.False);
                Assert.That(module.GetSnapshot().Charge, Is.EqualTo(2));
                Assert.That(module.GetEntries()[0].BadgeCount, Is.EqualTo(1));
                var landing = new object[] { firstFlight.Count, firstFlight.Charge, firstFlight.Revision };
                completeFlight.Invoke(module, landing);
                completeFlight.Invoke(module, landing);
                Assert.That(module.GetEntries()[0].BadgeCount, Is.EqualTo(1));
                var secondFlight = ((int Count, int Charge, long Revision))getPending.Invoke(module, null);
                Assert.That(secondFlight.Count, Is.EqualTo(1));
                completeFlight.Invoke(module, new object[] { secondFlight.Count, secondFlight.Charge, secondFlight.Revision });
                Assert.That(module.GetEntries()[0].BadgeCount, Is.EqualTo(2));
                Assert.That(module.ClaimPremiumAsync(2).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Failed));

                var purchase = PurchaseGoldPass(module);
                checkout.Succeed();
                Assert.That(purchase.GetAwaiter().GetResult().Result, Is.EqualTo(ShopBuyResult.Success));
                Assert.That(module.GetSnapshot().Tiers[1].CanClaimPremium, Is.True);
                Assert.That(module.GetEntries()[0].BadgeCount, Is.EqualTo(3));
                Assert.That(module.ClaimPremiumAsync(2).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Granted));
                Assert.That(module.ClaimPremiumAsync(2).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.AlreadyGranted));
                Assert.That(module.GetSnapshot().Tiers[1].PremiumClaimed, Is.True);
                Assert.That(module.GetEntries()[0].BadgeCount, Is.EqualTo(2));
                Assert.That(module.ClaimFreeAsync(1).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Granted));
                Assert.That(module.GetEntries()[0].BadgeCount, Is.EqualTo(1));
                Assert.That(module.ClaimFreeAsync(2).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Granted));
                Assert.That(module.GetEntries()[0].BadgeCount, Is.Zero);
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void UnlimitedRewardUsesTheConfiguredActivityReceiver()
        {
            var resource = ScriptableObject.CreateInstance<RewardDefinitionSO>();
            resource.Configure("common", "prop.test", "Test", null, RewardResourceKind.Item, "currency.money");
            var bundle = ScriptableObject.CreateInstance<SeasonPassRewardDefinition>();
            bundle.ConfigureEntries(new[] { new RewardEntry(resource, RewardGrantMode.UnlimitedUse, 1800) });
            s_TestAssets.Add(resource);
            s_TestAssets.Add(bundle);
            var config = CreateTestConfig();
            s_TestAssets.Add(config);
            config.GetTier(1).SetRewardAssets(bundle, null);
            var gateway = new Rewards();
            var module = new SeasonPassActivityModule(config);
            module.InitializeAsync(new Context(new Clock(), new Storage(), new Facts(), gateway), default).GetAwaiter().GetResult();
            Assert.That(module.GetSnapshot().Tiers[0].CanClaimFree, Is.True);
            Assert.That(module.ClaimFreeAsync(1).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Granted));
            Assert.That(gateway.Grants, Is.EqualTo(1));
            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        [UnityTest]
        public IEnumerator ProgressPresentationCrossesTiersAndResumesAfterDisable()
        {
            yield return new EnterPlayMode();
            // Create captured locals only after the domain reload; Unity does not preserve closures across it.
            yield return ExerciseProgressPresentation();
            yield return new ExitPlayMode();
        }

        private static IEnumerator ExerciseProgressPresentation()
        {
            var clock = new Clock();
            var facts = new Facts();
            // This presentation test needs no reward assets or Editor-domain asset tracking.
            var config = ScriptableObject.CreateInstance<SeasonPassActivityConfig>();
            config.SetInstallationData("presentation-test", "Presentation", "2026-09-03 00:00:00 +00:00", "2026-10-01 00:00:00 +00:00", 0, 1, false,
                new[]
                {
                    new SeasonPassTierDefinition(1, 0, (SeasonPassRewardDefinition)null),
                    new SeasonPassTierDefinition(2, 2, (SeasonPassRewardDefinition)null),
                    new SeasonPassTierDefinition(3, 3, (SeasonPassRewardDefinition)null),
                    new SeasonPassTierDefinition(4, 3, (SeasonPassRewardDefinition)null)
                });
            var module = new SeasonPassActivityModule(config);
            var root = new GameObject("SeasonPassProgressTest", typeof(RectTransform));
            float previousTimeScale = Time.timeScale;
            var displayedCharge = typeof(SeasonPassActivityModule).GetProperty("DisplayedCharge",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Func<float> readDisplayedCharge = () => (float)displayedCharge.GetValue(module);
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, new Rewards()), default).GetAwaiter().GetResult();
                for (int i = 0; i < 5; i++)
                    facts.Publish(new ActivityLevelCompletedFact("presentation-" + i, "Game", "row", i + 1, clock.UtcNow, "1", true));
                Assert.That(readDisplayedCharge(), Is.Zero, "Earning charge must not mark it as presented.");
                displayedCharge.SetValue(module, 1f);
                var panel = root.AddComponent<SeasonPassMainPanel>();
                var fillObject = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                fillObject.transform.SetParent(root.transform, false);
                Image fill = fillObject.GetComponent<Image>();
                fill.type = Image.Type.Filled;
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(SeasonPassMainPanel).GetField("m_Module", flags).SetValue(panel, module);
                typeof(SeasonPassMainPanel).GetField("m_ProgressFill", flags).SetValue(panel, fill);
                var refresh = typeof(SeasonPassMainPanel).GetMethod("Refresh", flags);
                var tweenField = typeof(SeasonPassMainPanel).GetField("m_ProgressTween", flags);
                refresh.Invoke(panel, null);
                Assert.That(fill.fillAmount, Is.EqualTo(0.5f).Within(0.001f));
                Tween tween = (Tween)tweenField.GetValue(panel);
                tween.Pause();
                tween.Goto(0.76f);
                Assert.That(fill.fillAmount, Is.EqualTo(1f).Within(0.001f), "Crossing a tier must visibly fill it first.");
                tween.Goto(0.95f);
                Assert.That(readDisplayedCharge(), Is.GreaterThan(2f).And.LessThan(5f));
                refresh.Invoke(panel, null);
                Assert.That(tweenField.GetValue(panel), Is.SameAs(tween), "Unchanged state must not restart animation.");
                float interruptedCharge = readDisplayedCharge();
                root.SetActive(false);
                Assert.That(tween.IsActive(), Is.False);
                Assert.That(readDisplayedCharge(), Is.EqualTo(interruptedCharge));
                Time.timeScale = 0f;
                root.SetActive(true);
                yield return new WaitForSecondsRealtime(1.1f);
                Assert.That(readDisplayedCharge(), Is.EqualTo(5f).Within(0.001f));
                Assert.That(fill.fillAmount, Is.Zero, "At an exact threshold the next tier starts empty.");
                refresh.Invoke(panel, null);
                Assert.That(tweenField.GetValue(panel), Is.Null, "Completed presentation must not replay.");
            }
            finally
            {
                Time.timeScale = previousTimeScale;
                UnityEngine.Object.DestroyImmediate(root);
                module.ShutdownAsync().GetAwaiter().GetResult();
                UnityEngine.Object.DestroyImmediate(module.Config);
            }
        }

        [Test]
        public void CurrentTierProgressAdvancesOneTierAtATime()
        {
            var clock = new Clock();
            var facts = new Facts();
            var module = new SeasonPassActivityModule(CreateTierProgressConfig());
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, new Rewards()), default).GetAwaiter().GetResult();

                SeasonPassTierProgress initial = module.GetSnapshot().CurrentTierProgress;
                Assert.That(module.GetSnapshot().CurrentTier, Is.EqualTo(2));
                Assert.That(initial.TargetTier, Is.EqualTo(2));
                Assert.That(initial.CurrentCharge, Is.Zero);
                Assert.That(initial.RequiredCharge, Is.EqualTo(2));

                facts.Publish(new ActivityLevelCompletedFact("tier-progress-1", "Game", "row", 1, clock.UtcNow, "1", true));
                SeasonPassTierProgress partial = module.GetSnapshot().CurrentTierProgress;
                Assert.That(partial.TargetTier, Is.EqualTo(2));
                Assert.That(partial.CurrentCharge, Is.EqualTo(1));
                Assert.That(partial.RequiredCharge, Is.EqualTo(2));
                Assert.That(partial.FillAmount, Is.EqualTo(0.5f));
                SeasonPassSnapshot partialSnapshot = module.GetSnapshot();
                Assert.That(partialSnapshot.GetTierFillAmount(partialSnapshot.Tiers[0]), Is.EqualTo(1f));
                Assert.That(partialSnapshot.GetTierFillAmount(partialSnapshot.Tiers[1]), Is.EqualTo(0.5f));
                Assert.That(partialSnapshot.GetTierFillAmount(partialSnapshot.Tiers[2]), Is.Zero);

                facts.Publish(new ActivityLevelCompletedFact("tier-progress-2", "Game", "row", 2, clock.UtcNow, "1", true));
                SeasonPassTierProgress next = module.GetSnapshot().CurrentTierProgress;
                Assert.That(next.TargetTier, Is.EqualTo(3));
                Assert.That(next.CurrentCharge, Is.Zero);
                Assert.That(next.RequiredCharge, Is.EqualTo(3));

                // Tier 3 and Tier 4 each require their own local charge.
                facts.Publish(new ActivityLevelCompletedFact("tier-progress-3", "Game", "row", 3, clock.UtcNow, "1", true));
                SeasonPassTierProgress afterSharedThreshold = module.GetSnapshot().CurrentTierProgress;
                Assert.That(afterSharedThreshold.TargetTier, Is.EqualTo(3));
                Assert.That(afterSharedThreshold.CurrentCharge, Is.EqualTo(1));
                Assert.That(afterSharedThreshold.RequiredCharge, Is.EqualTo(3));

                for (int i = 4; i <= 5; i++)
                    facts.Publish(new ActivityLevelCompletedFact("tier-progress-next-" + i, "Game", "row", i, clock.UtcNow, "1", true));

                SeasonPassTierProgress tierFourInitial = module.GetSnapshot().CurrentTierProgress;
                Assert.That(module.GetSnapshot().CurrentTier, Is.EqualTo(4));
                Assert.That(tierFourInitial.TargetTier, Is.EqualTo(4));
                Assert.That(tierFourInitial.CurrentCharge, Is.Zero);
                Assert.That(tierFourInitial.RequiredCharge, Is.EqualTo(3));
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
                UnityEngine.Object.DestroyImmediate(module.Config);
            }
        }

        [UnityTest]
        public IEnumerator RuntimeRewardSlotsSwitchAndChestPreviewDoesNotClaim()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            yield return ExerciseRewardSlotClicks();
            yield return new ExitPlayMode();
        }

        private static IEnumerator ExerciseRewardSlotClicks()
        {
            var canvasObject = new GameObject("RewardRuntimeTest", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            GameObject eventObject = EventSystem.current == null ? new GameObject("RewardTestEvents", typeof(EventSystem)) : null;
            var config = AssetDatabase.LoadAssetAtPath<SeasonPassActivityConfig>("Assets/GameMain/Activities/SeasonPass/ScriptableObjects/Config/SeasonPassDefault.asset");
            var module = new SeasonPassActivityModule(config);
            s_RuntimeClaims = 0;
            try
            {
                module.InitializeAsync(new Context(new Clock(), new Storage(), new Facts(), new Rewards()), default).GetAwaiter().GetResult();
                SeasonPassTierRowView row = CreateTierRow();
                row.transform.SetParent(canvasObject.transform, false);
                var rect = (RectTransform)row.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = Vector2.zero;
                rect.localScale = Vector3.one * Mathf.Min(Screen.width / 1080f, 1f);
                SeasonPassTierSnapshot tier = module.GetSnapshot().Tiers[9];
                int purchaseClicks = 0;
                row.Bind(tier, 100, 1f, _ => s_RuntimeClaims++, _ => s_RuntimeClaims++, () => purchaseClicks++);
                yield return null;
                Canvas.ForceUpdateCanvases();
                var slot = row.transform.Find("Root/FreeLane/RewardCard/RewardContentRoot").GetComponentInChildren<RewardSlotView>(true);
                var chest = slot.GetComponentInChildren<RewardChestView>(true);
                var item = slot.transform.Find("RewardItemView");
                Assert.That(chest.gameObject.activeInHierarchy, Is.True);
                Assert.That(item.gameObject.activeSelf, Is.False);
                var freeTooltip = chest.GetComponentInChildren<RewardTooltipView>(true);
                CenterRewardInTestCanvas(rect, (RectTransform)chest.transform);
                yield return null;
                Assert.That(ClickRewardAtCenter((RectTransform)chest.transform), Is.SameAs(chest.gameObject));
                Assert.That(freeTooltip.IsVisible, Is.True);
                Assert.That(s_RuntimeClaims, Is.Zero);

                freeTooltip.HideImmediate();
                Canvas.ForceUpdateCanvases();
                Transform premiumLane = row.transform.Find("Root/PremiumLane");
                var premiumChest = premiumLane.GetComponentInChildren<RewardChestView>();
                Assert.That(premiumChest, Is.Not.Null);
                var premiumTooltip = premiumChest.GetComponentInChildren<RewardTooltipView>(true);
                CenterRewardInTestCanvas(rect, (RectTransform)premiumLane);
                yield return null;
                Assert.That(ClickRewardAtCenter((RectTransform)premiumChest.transform), Is.SameAs(premiumChest.gameObject));
                Assert.That(premiumTooltip.IsVisible, Is.True, "A locked Gold Pass chest still previews its rewards.");
                Assert.That(purchaseClicks, Is.Zero);
                Assert.That(s_RuntimeClaims, Is.Zero);

                premiumTooltip.HideImmediate();
                Canvas.ForceUpdateCanvases();
                var lockIcon = (RectTransform)premiumLane.Find("LockedMask/LockIcon");
                Assert.That(ClickRewardAtCenter(lockIcon), Is.SameAs(premiumLane.gameObject));
                Assert.That(purchaseClicks, Is.EqualTo(1));

                row.Bind(tier, 100, 1f, _ => s_RuntimeClaims++, _ => s_RuntimeClaims++, () => purchaseClicks++,
                    premiumActivated: true);
                Canvas.ForceUpdateCanvases();
                Assert.That(ClickRewardAtCenter((RectTransform)premiumChest.transform), Is.SameAs(premiumChest.gameObject));
                Assert.That(premiumTooltip.IsVisible, Is.True);
                Assert.That(purchaseClicks, Is.EqualTo(1));
                yield return new WaitForSecondsRealtime(0.35f);
                CaptureRewardRow(canvas);

                row.Bind(module.GetSnapshot().Tiers[0], 100, 1f, _ => s_RuntimeClaims++);
                Assert.That(item.gameObject.activeInHierarchy, Is.True);
                Assert.That(chest.gameObject.activeSelf, Is.False);
                Assert.That(freeTooltip.IsVisible, Is.False);
                Assert.That(premiumTooltip.IsVisible, Is.False);
                Assert.That(s_RuntimeClaims, Is.Zero);
                // 条目基底允许没有旋转背景，领奖动效仍能正常执行并随隐藏清理。
                item.GetComponent<RewardItemView>().DoPlayMove(Vector2.zero);
                yield return null;
                row.gameObject.SetActive(false);
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
                UnityEngine.Object.Destroy(canvasObject);
                if (eventObject != null) UnityEngine.Object.Destroy(eventObject);
            }
        }

        private static void CenterRewardInTestCanvas(RectTransform row, RectTransform target)
        {
            // The standalone row uses the current Game View, which can be narrower than the shipped page.
            var screenCenter = new Vector2(Screen.width, Screen.height) * .5f;
            Vector2 targetCenter = RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(target.rect.center));
            row.position += (Vector3)(screenCenter - targetCenter);
            Canvas.ForceUpdateCanvases();
        }

        private static GameObject ClickRewardAtCenter(RectTransform target)
        {
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(target.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Canvas canvas = target.GetComponentInParent<Canvas>().rootCanvas;
            var hit = hits.Find(result => result.gameObject.GetComponentInParent<Canvas>()?.rootCanvas == canvas);
            Assert.That(hit.gameObject, Is.Not.Null, $"No hit on {target.name} at {pointer.position} in {Screen.width}×{Screen.height}.");
            return ExecuteEvents.ExecuteHierarchy(hit.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }

        private static void CaptureRewardRow(Canvas canvas)
        {
            // 独立渲染目标 UI，避免项目启动加载页遮住测试画面。
            var cameraObject = new GameObject("RewardCaptureCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(1080, 600, 24);
            var texture = new Texture2D(1080, 600, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            Transform[] nodes = canvas.GetComponentsInChildren<Transform>(true);
            var layers = new int[nodes.Length];
            try
            {
                for (int i = 0; i < nodes.Length; i++) { layers[i] = nodes[i].gameObject.layer; nodes[i].gameObject.layer = 30; }
                camera.cullingMask = 1 << 30;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.1f, 0.13f, 0.2f);
                camera.orthographic = true;
                camera.transform.position = new Vector3(0, 0, -10);
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 10;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, 1080, 600), 0, 0);
                texture.Apply();
                System.IO.File.WriteAllBytes("Temp/RewardSO-runtime.png", texture.EncodeToPNG());
            }
            finally
            {
                canvas.worldCamera = null;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                for (int i = 0; i < nodes.Length; i++) nodes[i].gameObject.layer = layers[i];
                RenderTexture.active = previous;
                camera.targetTexture = null;
                UnityEngine.Object.Destroy(texture);
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(cameraObject);
                Canvas.ForceUpdateCanvases();
            }
        }

        [Test]
        public void ModuleAssetsKeepThe25TierConfigAndDesignerOwnedLocalUiContracts()
        {
            var config = AssetDatabase.LoadAssetAtPath<SeasonPassActivityConfig>("Assets/GameMain/Activities/SeasonPass/ScriptableObjects/Config/SeasonPassDefault.asset");
            var definition = AssetDatabase.LoadAssetAtPath<SeasonPassActivityDefinition>(
                "Assets/GameMain/Activities/SeasonPass/ScriptableObjects/Registry/SeasonPassActivityDefinition.asset");
            Assert.That(config, Is.Not.Null);
            Assert.That(config.Tiers.Count, Is.EqualTo(25));
            Assert.That(config.ChargePerCompletedLevel, Is.EqualTo(3));
            Assert.That(config.GetTier(25).RequiredCharge, Is.EqualTo(210));
            Assert.That(definition, Is.Not.Null);
            var catalog = ScriptableObject.CreateInstance<ActivityModuleCatalogConfig>();
            try
            {
                catalog.SetModules(new[] { definition });
                ActivityPageRegistry.Install(catalog);
                Assert.That(ActivityPageRegistry.TryGetPrefabAsset("SeasonPassMainPanel", out string mainPath), Is.True);
                Assert.That(mainPath, Is.EqualTo("Assets/GameMain/Activities/SeasonPass/UI/SeasonPassMainPanel.prefab"));
                Assert.That(ActivityPageRegistry.TryGetPage(SeasonPassActivityModule.Id, SeasonPassPageKeys.Main, out ActivityPageDefinition mainPage), Is.True);
                Assert.That(mainPage.UIFormId, Is.EqualTo(UIFormIdRanges.SeasonPassMain));
                Assert.That(ActivityPageRegistry.TryGetPage(SeasonPassActivityModule.Id, SeasonPassPageKeys.Rules, out ActivityPageDefinition rulesPage), Is.True);
                Assert.That(rulesPage.UIFormId, Is.EqualTo(UIFormIdRanges.SeasonPassRules));
                Assert.That(ActivityPageRegistry.TryGetPage(SeasonPassActivityModule.Id, SeasonPassPageKeys.GoldPassPurchase, out ActivityPageDefinition purchasePage), Is.True);
                Assert.That(purchasePage.UIFormId, Is.EqualTo(UIFormIdRanges.SeasonPassGoldPassPurchase));
                Assert.That(purchasePage.AssetName, Is.EqualTo("SeasonPassGoldPassPurchasePanel"));
            }
            finally
            {
                ActivityPageRegistry.Clear();
                UnityEngine.Object.DestroyImmediate(catalog);
            }
        }

        [Test]
        public void TierRowPrefabRefreshesLockedAvailableClaimedAndUnsupportedRewards()
        {
            SeasonPassActivityConfig config = CreateRowTestConfig();
            var clock = new Clock();
            var facts = new Facts();
            var rewards = new Rewards();
            var module = new SeasonPassActivityModule(config);
            SeasonPassTierRowView row = CreateTierRow();
            int clicks = 0;
            int purchaseClicks = 0;
            Action<int> onClaim = _ => clicks++;
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, rewards), default).GetAwaiter().GetResult();
                Transform free = row.transform.Find("Root/FreeLane/RewardCard");
                Transform premium = row.transform.Find("Root/PremiumLane");
                Button claim = free.Find("ClaimButton").GetComponent<Button>();
                Image progress = row.transform.Find("Root/MilestoneLane/Root/LevelBox/ProgressBox/Fill_Progress").GetComponent<Image>();

                row.Bind(module.GetSnapshot().Tiers[1], 0, 0f, onClaim, null, () => purchaseClicks++, false);
                Assert.That(free.Find("LockedMask").gameObject.activeSelf, Is.False);
                Assert.That(free.Find("ClaimedMask").gameObject.activeSelf, Is.False);
                Assert.That(claim.gameObject.activeSelf, Is.False);
                Assert.That(claim.interactable, Is.False);
                Assert.That(claim.GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("Claim"));
                Assert.That(progress.fillAmount, Is.Zero);
                claim.onClick.Invoke();
                Assert.That(clicks, Is.Zero);

                for (int i = 0; i < 2; i++)
                    facts.Publish(new ActivityLevelCompletedFact("row-fact-" + i, "Game", "row", i + 1, clock.UtcNow, "1", true));

                SeasonPassSnapshot partialSnapshot = module.GetSnapshot();
                row.Bind(partialSnapshot.Tiers[1], partialSnapshot.Charge,
                    partialSnapshot.GetTierFillAmount(partialSnapshot.Tiers[1]), onClaim, null, () => purchaseClicks++, false);
                Assert.That(free.Find("LockedMask").gameObject.activeSelf, Is.False);
                Assert.That(claim.gameObject.activeSelf, Is.True);
                Assert.That(claim.interactable, Is.True);
                Assert.That(claim.GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("Claim"));
                Assert.That(progress.fillAmount, Is.EqualTo(1f),
                    "A reached tier must use its own completed fill instead of the whole pass progress.");
                Assert.That(row.transform.Find("Root/MilestoneLane/Root/LevelBox/LevelBox/LevelText").GetComponent<TMP_Text>().text, Is.EqualTo("2"));
                Assert.That(premium.Find("LockedMask").gameObject.activeSelf, Is.True);
                Assert.That(premium.GetComponent<Button>().interactable, Is.True);
                Assert.That(premium.Find("ClaimButton").gameObject.activeSelf, Is.False);
                Assert.That(premium.Find("ClaimButton").GetComponent<Button>().interactable, Is.False);
                premium.GetComponent<Button>().onClick.Invoke();
                premium.Find("ClaimButton").GetComponent<Button>().onClick.Invoke();
                Assert.That(clicks, Is.Zero, "Premium buttons must not dispatch a free claim.");
                Assert.That(purchaseClicks, Is.EqualTo(1), "An inactive Gold Pass lane opens its purchase flow.");

                facts.Publish(new ActivityLevelCompletedFact("row-fact-2", "Game", "row", 3, clock.UtcNow, "1", true));
                SeasonPassSnapshot completedSnapshot = module.GetSnapshot();
                row.Bind(completedSnapshot.Tiers[1], completedSnapshot.Charge,
                    completedSnapshot.GetTierFillAmount(completedSnapshot.Tiers[1]), onClaim);
                Assert.That(progress.fillAmount, Is.EqualTo(1f));

                ActivityRewardReceipt receipt = module.ClaimFreeAsync(2).GetAwaiter().GetResult();
                Assert.That(receipt.Status, Is.EqualTo(ActivityRewardStatus.Granted));
                SeasonPassSnapshot claimedSnapshot = module.GetSnapshot();
                row.Bind(claimedSnapshot.Tiers[1], claimedSnapshot.Charge,
                    claimedSnapshot.GetTierFillAmount(claimedSnapshot.Tiers[1]), onClaim);
                Assert.That(free.Find("ClaimedMask").gameObject.activeSelf, Is.True);
                Assert.That(free.Find("LockedMask").gameObject.activeSelf, Is.False);
                Assert.That(claim.gameObject.activeSelf, Is.False);
                claim.onClick.Invoke();
                Assert.That(clicks, Is.Zero);

                row.Bind(claimedSnapshot.Tiers[2], claimedSnapshot.Charge,
                    claimedSnapshot.GetTierFillAmount(claimedSnapshot.Tiers[2]), onClaim);
                Assert.That(free.Find("ClaimedMask").gameObject.activeSelf, Is.False);
                Assert.That(free.Find("LockedMask").gameObject.activeSelf, Is.False);
                Assert.That(claim.gameObject.activeSelf, Is.False);
                Assert.That(claim.interactable, Is.False);
                Assert.That(claim.GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("Claim"));

                SeasonPassSnapshot initialSnapshot = module.GetSnapshot();
                row.Bind(initialSnapshot.Tiers[0], 0,
                    initialSnapshot.GetTierFillAmount(initialSnapshot.Tiers[0]), onClaim);
                Assert.That(progress.fillAmount, Is.EqualTo(1f), "The zero-charge first tier is immediately complete.");

                row.Bind(claimedSnapshot.Tiers[0], claimedSnapshot.Charge,
                    claimedSnapshot.GetTierFillAmount(claimedSnapshot.Tiers[0]), onClaim);
                Assert.That(premium.Find("RewardContentRoot").gameObject.activeSelf, Is.False);
                Assert.That(premium.Find("ClaimButton").gameObject.activeSelf, Is.False);
                Assert.That(premium.Find("LockedMask").gameObject.activeSelf, Is.False);
                Assert.That(premium.Find("ClaimedMask").gameObject.activeSelf, Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(row.gameObject);
                module.ShutdownAsync().GetAwaiter().GetResult();
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void TierRowRebindingAndReenablingDispatchesTheLatestCallbackOncePerClick()
        {
            SeasonPassActivityConfig config = CreateRowTestConfig();
            var clock = new Clock();
            var facts = new Facts();
            var module = new SeasonPassActivityModule(config);
            SeasonPassTierRowView row = CreateTierRow();
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, new Rewards()), default).GetAwaiter().GetResult();
                for (int i = 0; i < 2; i++)
                    facts.Publish(new ActivityLevelCompletedFact("row-rebind-" + i, "Game", "row", i + 1, clock.UtcNow, "1", true));

                int staleClicks = 0;
                var claimedTiers = new List<int>();
                SeasonPassSnapshot snapshot = module.GetSnapshot();
                row.Bind(snapshot.Tiers[0], snapshot.Charge, snapshot.GetTierFillAmount(snapshot.Tiers[0]), _ => staleClicks++);
                row.Bind(snapshot.Tiers[1], snapshot.Charge, snapshot.GetTierFillAmount(snapshot.Tiers[1]), claimedTiers.Add);
                row.gameObject.SetActive(false);
                row.gameObject.SetActive(true);
                row.Bind(snapshot.Tiers[1], snapshot.Charge, snapshot.GetTierFillAmount(snapshot.Tiers[1]), claimedTiers.Add);

                Transform free = row.transform.Find("Root/FreeLane/RewardCard");
                free.GetComponent<Button>().onClick.Invoke();
                free.Find("ClaimButton").GetComponent<Button>().onClick.Invoke();
                Assert.That(staleClicks, Is.Zero);
                Assert.That(claimedTiers, Is.EqualTo(new[] { 2 }), "Only the claim button may claim; the reward card is presentation.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(row.gameObject);
                module.ShutdownAsync().GetAwaiter().GetResult();
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        private static SeasonPassTierRowView CreateTierRow()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameMain/Activities/SeasonPass/UI/SeasonPassTierRowView.prefab");
            Assert.That(prefab, Is.Not.Null);
            var row = UnityEngine.Object.Instantiate(prefab).GetComponent<SeasonPassTierRowView>();
            Assert.That(row, Is.Not.Null);
            return row;
        }

        private static SeasonPassActivityConfig CreateRowTestConfig()
        {
            var config = ScriptableObject.CreateInstance<SeasonPassActivityConfig>();
            config.SetInstallationData("row-test", "Row Test", "2026-09-03 00:00:00 +00:00", "2026-10-01 00:00:00 +00:00", 0, 1, false, new[]
            {
                new SeasonPassTierDefinition(1, 0, Bundle("金币", "currency.money", 100)),
                new SeasonPassTierDefinition(2, 2, Bundle("金币", "currency.money", 200), Bundle("金币", "currency.money", 500)),
                new SeasonPassTierDefinition(3, 3, Bundle("炸弹", "prop.tnt", 1))
            });
            return config;
        }

        private static SeasonPassActivityConfig CreateTierProgressConfig()
        {
            var config = ScriptableObject.CreateInstance<SeasonPassActivityConfig>();
            config.SetInstallationData("tier-progress-test", "Tier Progress Test", "2026-09-03 00:00:00 +00:00", "2026-10-01 00:00:00 +00:00", 0, 1, false, new[]
            {
                new SeasonPassTierDefinition(1, 0, Bundle("金币", "currency.money", 100)),
                new SeasonPassTierDefinition(2, 2, Bundle("金币", "currency.money", 100)),
                new SeasonPassTierDefinition(3, 3, Bundle("金币", "currency.money", 100)),
                new SeasonPassTierDefinition(4, 3, Bundle("金币", "currency.money", 100)),
                new SeasonPassTierDefinition(5, 5, Bundle("金币", "currency.money", 100))
            });
            return config;
        }

        private static SeasonPassActivityConfig CreateTestConfig()
        {
            var config = ScriptableObject.CreateInstance<SeasonPassActivityConfig>();
            config.SetInstallationData("test", "Test", "2026-09-03 00:00:00 +00:00", "2026-10-01 00:00:00 +00:00", 0, 1, false, new[]
            {
                new SeasonPassTierDefinition(1, 0, Bundle("金币", "currency.money", 100)),
                new SeasonPassTierDefinition(2, 2, Bundle("炸弹", "prop.tnt", 1))
            });
            return config;
        }

        private static SeasonPassRewardDefinition Bundle(string label, string key, int amount)
        {
            var resource = ScriptableObject.CreateInstance<RewardDefinitionSO>();
            resource.Configure("common", key, label, null, RewardResourceKind.Item);
            var bundle = ScriptableObject.CreateInstance<SeasonPassRewardDefinition>();
            bundle.ConfigureEntries(new[] { new RewardEntry(resource, RewardGrantMode.AddQuantity, amount) });
            s_TestAssets.Add(resource);
            s_TestAssets.Add(bundle);
            return bundle;
        }
    }
}
