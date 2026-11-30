using System;
using TMPro;
using UnityEngine;

namespace Lokas
{
    /// <summary>一块促销标签：根节点包含背景和文本，显隐只由根节点控制。</summary>
    [Serializable]
    public sealed class ShopLabelBinding
    {
        [Tooltip("整块标签的根节点，可直接绑定带 Image 的背景对象；必须包含下方文本。")]
        public GameObject root;
        public TMP_Text text;

        public void Refresh(bool visible, string content)
        {
            if (text != null) text.text = visible ? content : string.Empty;
            if (root != null) root.SetActive(visible);
        }
    }
}
