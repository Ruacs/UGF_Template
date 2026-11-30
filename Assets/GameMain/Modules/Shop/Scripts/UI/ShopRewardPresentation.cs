using TMPro;
using UnityEngine;

namespace Lokas
{
    public enum ShopRewardTextFormat { Multiplier = 0, Number = 1, Hidden = 2 }

    /// <summary>商店奖励的展示适配，不发奖、不决定布局。</summary>
    internal static class ShopRewardPresentation
    {
        public static void Bind(RewardItemView view, ShopRewardData reward,
            ShopRewardTextFormat format = ShopRewardTextFormat.Multiplier, Sprite iconOverride = null)
        {
            if (view == null || reward == null) return;
            Sprite icon = reward.ResolveIcon(iconOverride);
            string text = format == ShopRewardTextFormat.Number ? Mathf.Max(0, reward.count).ToString()
                : $"x{Mathf.Max(0, reward.count)}";
            if (reward.target == ShopRewardTarget.Quantity && reward.grantMode != RewardGrantMode.AddQuantity)
                text = RewardPresentation.FormatValue(reward.ToEntry());
            if (reward.target == ShopRewardTarget.NoAds)
                text = GetNoAdsText(reward);
            view.RefreshUI(icon, format == ShopRewardTextFormat.Hidden ? string.Empty : text);
            if (UGuiForm.TMP_MainFont != null)
                foreach (var label in view.GetComponentsInChildren<TMP_Text>(true)) label.font = UGuiForm.TMP_MainFont;
        }

        internal static void ShowClaimRewards(ShopItemConfigSO item, RectTransform goldTarget, bool autoCollect = false,
            RectTransform propTarget = null)
        {
            if (item?.rewards == null || GameEntry.UI.HasUIForm(UIFormId.ClaimRewardsUIPanel)) return;

            // ShopComponent has already committed the purchase. The claim button only plays the presentation.
            var data = new RewardClaimData { AutoCollect = autoCollect, PropTarget = propTarget };
            foreach (var reward in item.rewards)
            {
                if (reward?.target == ShopRewardTarget.Quantity)
                {
                    var entry = new RewardEntry(reward.definition, reward.grantMode, reward.count, reward.iconOverride);
                    bool isGold = entry.Definition.Scope == "common" && entry.ResourceKey == "currency.money";
                    data.Add(entry, isGold ? goldTarget : null);
                }
                else if (reward?.target == ShopRewardTarget.NoAds)
                {
                    data.Items.Add(new RewardClaimItem
                    {
                        View = new RewardItemViewData(reward.ResolveIcon(item.sprite), string.Empty)
                    });
                }
            }
            if (data.Items.Count > 0) ClaimRewardsUIPanel.Show(data);
        }

        private static string GetNoAdsText(ShopRewardData reward)
        {
            string text = reward.descriptionText;
            if (!string.IsNullOrWhiteSpace(text) && text != "Product.removeAd") return text;
            return GameEntry.Localization != null && GameEntry.Localization.HasRawString(LocalizationKeys.Shop_RemoveAd)
                ? GameEntry.Localization.GetString(LocalizationKeys.Shop_RemoveAd) : "No Ads";
        }
    }
}
