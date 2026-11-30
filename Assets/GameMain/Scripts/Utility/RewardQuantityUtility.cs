using System;
using System.Collections.Generic;

namespace Lokas
{
    public readonly struct QuantityReward
    {
        public string ResourceKey { get; }
        public int Amount { get; }
        public GameMode GameMode { get; }

        public QuantityReward(string resourceKey, int amount, GameMode gameMode)
        {
            ResourceKey = resourceKey;
            Amount = amount;
            GameMode = gameMode;
        }
    }

    /// <summary>奖励按显式作用域交给游戏接收器；数量/时长与回执一起保存。时长键的 Amount 单位固定为秒。</summary>
    public static class RewardQuantityUtility
    {
        public static bool TryResolve(RewardEntry entry, int multiplier, out QuantityReward reward, out string reason)
        {
            reward = default;
            if (entry == null || multiplier <= 0) { reason = "Missing reward or invalid multiplier."; return false; }
            try { entry.Validate(); }
            catch (InvalidOperationException error) { reason = error.Message; return false; }
            var catalog = GameEntry.CustomConfig?.RewardCatalog;
            if (catalog != null && !catalog.TryGetDefinition(entry.Definition.Scope, entry.Definition.ResourceKey, out _))
            {
                reason = "The reward definition is not registered in the reward catalog.";
                return false;
            }
            if (entry.GrantMode != RewardGrantMode.AddQuantity &&
                (entry.Definition.Scope != "common" || !TimedRewardSaveData.IsSupported(entry.ResourceKey)))
            {
                reason = "No duration receiver is registered for this resource.";
                return false;
            }
            if (entry.Amount > int.MaxValue / multiplier)
            {
                reason = "The reward amount exceeds the local integer limit.";
                return false;
            }
            GameMode gameMode = GameMode.None;
            if (CommonRewardTransaction.IsCommon(entry.ResourceKey))
            {
                if (entry.Definition.Scope != "common") { reason = "This resource must use the common scope."; return false; }
            }
            else if (!Enum.TryParse(entry.Definition.Scope, out gameMode) || gameMode == GameMode.None ||
                     !Enum.IsDefined(typeof(GameMode), gameMode) || gameMode.ToString() != entry.Definition.Scope)
            {
                reason = "The reward needs an explicit game scope.";
                return false;
            }
            reward = new QuantityReward(entry.ResourceKey, (int)(entry.Amount * multiplier), gameMode);
            reason = null;
            return true;
        }

        public static bool TryPrepare(IReadOnlyList<RewardEntry> entries, int multiplier,
            out IReadOnlyList<QuantityReward> rewards, out string reason)
        {
            rewards = null;
            if (entries == null || entries.Count == 0) { reason = "The reward list is empty."; return false; }
            var result = new List<QuantityReward>(entries.Count);
            foreach (RewardEntry entry in entries)
            {
                if (!TryResolve(entry, multiplier, out QuantityReward reward, out reason)) return false;
                result.Add(reward);
            }
            if (!ValidateBatch(result, out reason)) return false;
            rewards = result.AsReadOnly();
            return true;
        }

        public static bool CanGrant(string resourceKey, GameMode gameMode) =>
            ValidateBatch(new[] { new QuantityReward(resourceKey, 1, gameMode) }, out _);

        public static bool ValidateBatch(IReadOnlyList<QuantityReward> rewards, out string reason, int goldCost = 0)
        {
            var saveData = GameEntry.SaveData;
            return TryPrepareBatch(rewards, saveData == null ? null : saveData.Store, goldCost, out _, out _, out reason);
        }

        private static bool TryPrepareBatch(IReadOnlyList<QuantityReward> rewards, SaveDataStore store, int goldCost,
            out GameMode mode, out int money, out string reason)
        {
            money = 0;
            if (!TryGetReceiverMode(rewards, out mode, out reason)) return false;
            if (store == null) { reason = "Save data is unavailable."; return false; }
            try { CommonRewardTransaction.Prepare(store, rewards); }
            catch (OverflowException error) { reason = error.Message; return false; }
            if (mode != GameMode.None)
            {
                var receiver = GameEntry.SubGames?.Get(mode);
                if (receiver != null) return receiver.ValidateQuantityRewards(rewards, goldCost, out reason);
                reason = "The game reward receiver is unavailable.";
                return false;
            }
            return TryCalculateBalance(rewards, "currency.money", GameMode.None, store.Money, goldCost, out money, out reason);
        }
        public static bool TryGrant(QuantityReward reward, out string reason) =>
            TryGrantBatch(new[] { reward }, Guid.NewGuid().ToString("N"), out reason);

        /// <summary>grantId 标识一次领取；相同回执不重复发放，内容不同则拒绝。</summary>
        public static bool TryGrantBatch(IReadOnlyList<QuantityReward> rewards, string grantId, out string reason, int goldCost = 0)
        {
            if (string.IsNullOrWhiteSpace(grantId)) { reason = "Missing grant id."; return false; }
            var saveData = GameEntry.SaveData;
            var store = saveData == null ? null : saveData.Store;
            if (store == null) { reason = "Save data is unavailable."; return false; }
            string fingerprint = GetFingerprint(rewards, goldCost);
            if (store.TryGetQuantityReceipt(grantId, out string previous))
            {
                reason = previous == fingerprint ? null : "Grant id was used for different rewards.";
                return reason == null;
            }
            if (!TryPrepareBatch(rewards, store, goldCost, out GameMode mode, out int money, out reason)) return false;
            if (mode != GameMode.None)
                return GameEntry.SubGames.Get(mode).TryGrantQuantityRewards(rewards, goldCost, grantId, out reason);
            try { store.CommitQuantityRewards(money, grantId, fingerprint, null, rewards); return true; }
            catch (Exception error) { reason = error.Message; return false; }
        }
        public static bool TryGetReceiverMode(IReadOnlyList<QuantityReward> rewards, out GameMode mode, out string reason)
        {
            mode = GameMode.None;
            // Empty quantity batches still commit a receipt for entitlement-only shop purchases.
            if (rewards == null) { reason = "The reward list is missing."; return false; }
            foreach (var reward in rewards)
            {
                if (reward.Amount <= 0 || string.IsNullOrWhiteSpace(reward.ResourceKey))
                { reason = "Invalid quantity reward."; return false; }
                if (CommonRewardTransaction.IsCommon(reward.ResourceKey) && reward.GameMode == GameMode.None) continue;
                if (reward.GameMode == GameMode.None || !Enum.IsDefined(typeof(GameMode), reward.GameMode) ||
                    (mode != GameMode.None && mode != reward.GameMode))
                { reason = "A reward batch must use one explicit game scope."; return false; }
                mode = reward.GameMode;
            }
            reason = null;
            return true;
        }
        public static bool TryCalculateBalance(IReadOnlyList<QuantityReward> rewards, string key, GameMode mode,
            int balance, int cost, out int result, out string reason)
        {
            result = balance;
            if (balance < 0 || cost < 0 || cost > balance) { reason = "Insufficient balance."; return false; }
            long total = (long)balance - cost;
            foreach (var reward in rewards)
                if (reward.ResourceKey == key && reward.GameMode == mode)
                {
                    if (reward.Amount <= 0) { reason = "Quantity must be positive."; return false; }
                    total += reward.Amount;
                    if (total > int.MaxValue) { reason = "Reward balance overflow."; return false; }
                }
            result = (int)total;
            reason = null;
            return true;
        }
        public static string GetFingerprint(IReadOnlyList<QuantityReward> rewards, int goldCost)
        {
            var parts = new List<string>();
            if (rewards != null) foreach (var reward in rewards)
                parts.Add(((int)reward.GameMode) + ":" + reward.ResourceKey + ":" + reward.Amount);
            parts.Sort(StringComparer.Ordinal);
            return goldCost + "|" + string.Join("|", parts);
        }
    }
}
