using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    /// <summary>三个礼包共用的首页入口；美术替换只需更新此预制体。</summary>
    public sealed class GiftPackEntry : MonoBehaviour
    {
        [SerializeField] private int m_ItemId;
        [SerializeField] private UIFormId m_PanelId;
        [SerializeField] private Button m_Button;
        [SerializeField] private TMP_Text m_Title;

        private void Awake() => m_Button.AddSafeClick(Open);

        internal void RefreshVisibility()
        {
            var shop = GameEntry.Shop;
            var item = shop?.GetItem(m_ItemId);
            bool visible = item != null && shop.CanShowGiftPack(item);
            if (visible) m_Title.text = GetEntryTitle(item);
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
        }

        private static string GetEntryTitle(ShopItemConfigSO item)
        {
            string key = item?.contentLocalizationKey switch
            {
                LocalizationKeys.Shop_RemoveAd => LocalizationKeys.Shop_Entry_NoAds,
                LocalizationKeys.Shop_BeginnerPack => LocalizationKeys.Shop_Entry_Starter,
                LocalizationKeys.Shop_WelcomePack => LocalizationKeys.Shop_Entry_Welcome,
                _ => null
            };
            var localization = GameEntry.Localization;
            return key != null && localization != null && localization.HasRawString(key)
                ? localization.GetString(key) : GiftPackUIPanel.GetTitle(item);
        }

        public void Open()
        {
            var shop = GameEntry.Shop;
            if (shop == null || !shop.CanShowGiftPack(shop.GetItem(m_ItemId))) return;
            GameEntry.Sound?.PlayUISound(SoundId.UI_Click);
            GameEntry.UI.OpenUIForm(m_PanelId);
        }
    }
}
