using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.SeasonPass.UI
{
    public sealed class SeasonPassGoldPassPurchaseView : MonoBehaviour
    {
        [SerializeField] private ShopProductConfigSO m_Product;
        [SerializeField] private TMP_Text m_PriceText;
        [SerializeField] private Button m_PurchaseButton;

        internal ShopProductConfigSO Product => m_Product;
        internal Button PurchaseButton => m_PurchaseButton;

        private void OnEnable()
        {
            if (m_Product == null || m_PriceText == null || m_PurchaseButton == null)
            {
                Debug.LogError("Gold Pass purchase view requires a product, price label and purchase button.", this);
                return;
            }

            SetPrice(m_Product.GetFallbackPriceText());
        }

        internal void SetPrice(string price)
        {
            if (m_PriceText != null) m_PriceText.SetText(price);
        }
    }
}
