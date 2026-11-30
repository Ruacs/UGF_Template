using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    /// <summary>一个动态商店分区，仅处理标题和网格布局。</summary>
    public sealed class ShopSectionView : MonoBehaviour
    {
        [Tooltip("分区标题；完整文案由分区配置的本地化 Key 提供。")]
        [SerializeField] private TMP_Text m_Title; 

        [SerializeField] private RectTransform m_CellRoot;

        public RectTransform CellRoot { get => m_CellRoot;}

        public void SetTitle(ShopSectionConfig config)
        {
            m_Title.text = !string.IsNullOrWhiteSpace(config.titleLocalizationKey) && GameEntry.Localization != null
                ? GameEntry.Localization.GetString(config.titleLocalizationKey) : config.title;
            if (UGuiForm.TMP_MainFont != null) m_Title.font = UGuiForm.TMP_MainFont;
        }
    }
}
