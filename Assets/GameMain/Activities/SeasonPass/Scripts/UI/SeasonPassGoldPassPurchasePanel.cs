using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.SeasonPass.UI
{
    public sealed class SeasonPassGoldPassPurchasePanel : UGuiForm
    {
        [SerializeField] private Button m_CloseButton;
        private SeasonPassGoldPassPurchaseView m_View;
        private SeasonPassActivityModule m_Module;
        private ShopComponent m_Shop;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            m_View = GetComponentInChildren<SeasonPassGoldPassPurchaseView>(true);
            if (m_CloseButton != null)
                m_CloseButton.AddSafeClickWithSound(() => Close(), SoundId.SFX_UI_Close);
            else
                Debug.LogError("Gold Pass purchase panel requires a close button.", this);

            if (m_View != null && m_View.PurchaseButton != null)
                m_View.PurchaseButton.AddSafeClickWithSound(() => PurchaseAsync().Forget(Debug.LogException));
        }

        protected override void OnOpen(object userData)
        {
            base.OnOpen(userData);
            m_Module = (userData as ActivityPageUserData)?.Request.Arguments as SeasonPassActivityModule;
            if (m_Module != null) m_Module.GoldPassPurchaseChanged += Refresh;
            m_Shop = GameEntry.Shop;
            if (m_Shop != null)
            {
                m_Shop.OnProductInfoUpdated += Refresh;
                m_Shop.OnEnableShopChanged += OnShopEnabledChanged;
                m_Shop.RefreshProductInfo();
            }
            Refresh();
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            if (m_Module != null) m_Module.GoldPassPurchaseChanged -= Refresh;
            if (m_Shop != null)
            {
                m_Shop.OnProductInfoUpdated -= Refresh;
                m_Shop.OnEnableShopChanged -= OnShopEnabledChanged;
            }
            m_Module = null;
            m_Shop = null;
            base.OnClose(isShutdown, userData);
        }

        private void Refresh()
        {
            if (m_View == null || m_View.PurchaseButton == null) return;
            ShopProductConfigSO product = m_View.Product;
            m_View.PurchaseButton.interactable = m_Module != null && m_Module.CanPurchaseGoldPass &&
                (Ads.AdsManager.IsIapEnabled || m_Module.HasPaidGoldPassPendingSave) &&
                product != null && !string.IsNullOrWhiteSpace(product.productId);
            m_View.SetPrice(m_Module?.HasPaidGoldPassPendingSave == true
                ? GameEntry.Localization.GetString(LocalizationKeys.Btn_Retry)
                : m_Shop?.GetProductPriceText(product) ?? product?.GetFallbackPriceText());
        }

        private void OnShopEnabledChanged(bool enabled) => Refresh();

        private async UniTask PurchaseAsync()
        {
            SeasonPassActivityModule module = m_Module;
            if (module == null || m_View == null) return;

            var purchase = await module.PurchaseGoldPassAsync(m_View.Product);
            if (this == null || !ReferenceEquals(module, m_Module)) return;

            ShopBuyResultToast.Show(purchase.Result, purchase.Message);
            if (purchase.Result == ShopBuyResult.Success)
            {
                GameEntry.Sound?.PlayUISound(SoundId.SFX_Pass_PurchaseSuccess);
                Close();
            }
        }
    }
}
