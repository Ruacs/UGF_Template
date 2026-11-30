using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lokas
{
    /// <summary>商店展示分区。商品所属分区由清单显式定义，不按奖励类型推断。</summary>
    [Serializable]
    public sealed class ShopSectionConfig
    {
        [Tooltip("稳定的分区标识，例如 Claims、Coins；在 ShopUIPanel 配置对应展示，不随标题或语言变化。")]
        public string sectionId;
        [Tooltip("分区名称，用于编辑器识别和本地化缺失时的回退显示。")]
        public string title;
        [Tooltip("分区标题的完整本地化 Key，例如 Shop.Coins。")]
        public string titleLocalizationKey;
        [Tooltip("该分区的商品清单。新增道具商品直接加入这里，不需要修改商店页面。")]
        public List<ShopItemConfigSO> items = new();
    }
}
