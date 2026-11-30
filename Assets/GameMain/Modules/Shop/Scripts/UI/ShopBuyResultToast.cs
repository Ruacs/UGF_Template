using UnityEngine;

namespace Lokas
{
    public static class ShopBuyResultToast
    {
        public static void Show(ShopBuyResult result, string message = null)
        {
            Show(result, message, isClaim: false);
        }

        internal static void Show(ShopBuyResult result, string message, bool isClaim)
        {
            if (result == ShopBuyResult.Pending)
                return;

            if (!string.IsNullOrWhiteSpace(message))
            {
                Debug.Log($"[Shop] Purchase result {result}: {message}");
            }

            string key = result switch
            {
                ShopBuyResult.Success => isClaim ? LocalizationKeys.Shop_ClaimSuccess : LocalizationKeys.Shop_PurchaseSuccess,
                ShopBuyResult.NotEnoughCurrency => "Shop.PurchaseFailed",
                ShopBuyResult.ClaimUnavailable => "timeNotCome",
                _ => "Shop.PurchaseFailed"
            };

            PromptUIPanel.ShowToast(GameEntry.Localization.GetString(key));
        }
    }
}
