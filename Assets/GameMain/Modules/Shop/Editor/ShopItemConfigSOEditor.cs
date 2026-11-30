using UnityEditor;
using UnityEngine;

namespace Lokas.Editor
{
    /// <summary>按实际生效条件组织商品配置，保留隐藏字段的已有值。</summary>
    [CustomEditor(typeof(ShopItemConfigSO))]
    [CanEditMultipleObjects]
    public sealed class ShopItemConfigSOEditor : UnityEditor.Editor
    {
        private UnityEditor.Editor m_ProductEditor;
        private bool m_ExpandProduct;

        private void OnDisable()
        {
            if (m_ProductEditor != null) DestroyImmediate(m_ProductEditor);
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            using (new EditorGUI.DisabledScope(true))
            {
                Field("m_Script", "脚本");
                Field("id", "商品配置 ID", "本地配置标识，由项目统一分配；不是平台 SKU，不要重编号。");
            }
            Field("displayName", "配置名称", "配置的名称；礼包标题可用下面的文案覆盖，单品卡片优先显示奖励数量。");
            Field("sprite", "商品主图", "商品卡片的展示插图；奖励资源图标由奖励定义提供。");
            Field("sortOrder", "显示排序");
            Field("visible", "允许展示");
            Field("viewType", "卡片类型");
            Field("contentLocalizationKey", "标题本地化键");
            Field("descriptionLocalizationKey", "描述本地化键");
            var titleKey = serializedObject.FindProperty("contentLocalizationKey");
            if (titleKey.hasMultipleDifferentValues || string.IsNullOrWhiteSpace(titleKey.stringValue))
                Field("contentText", "标题直接文案");
            Field("viewTags", "视图事件标签");
            Field("rewards", "实际发放奖励");
            EditorGUILayout.HelpBox("奖励数量填写最终总数。赠送比例和折扣角标只负责展示，不会自动加奖励或修改价格。", MessageType.Info);

            DrawPurchase();
            DrawPromotion();
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawPurchase()
        {
            Field("priceType", "支付方式");
            var priceType = serializedObject.FindProperty("priceType");
            if (priceType.hasMultipleDifferentValues)
                EditorGUILayout.HelpBox("多选商品的支付方式不同；统一支付方式后再编辑对应价格。", MessageType.Info);
            else
                switch ((ShopPriceType)priceType.intValue)
                {
                    case ShopPriceType.IAP:
                        Field("productConfig", "平台商品配置");
                        EditorGUILayout.HelpBox("IAP 不使用商品自身的 Price / Price Text。显示价格优先取平台返回值，失败时取平台商品配置中的回退价格。", MessageType.Info);
                        var product = serializedObject.FindProperty("productConfig");
                        if (!product.hasMultipleDifferentValues)
                        {
                            var config = product.objectReferenceValue as ShopProductConfigSO;
                            if (config == null)
                                EditorGUILayout.HelpBox("请绑定平台商品配置。旧 SKU 兼容字段仍会保留，新商品不应依赖旧字段。", MessageType.Warning);
                            else
                            {
                                if (string.IsNullOrWhiteSpace(config.productId))
                                    EditorGUILayout.HelpBox("SKU 尚未填写：可以展示商品，禁止发起内购。", MessageType.Info);
                                m_ExpandProduct = EditorGUILayout.Foldout(m_ExpandProduct, "编辑平台 SKU 与回退价格", true);
                                if (m_ExpandProduct)
                                {
                                    // Commit the reference before editing its shared asset.
                                    serializedObject.ApplyModifiedProperties();
                                    UnityEditor.Editor.CreateCachedEditor(config, null, ref m_ProductEditor);
                                    using (new EditorGUI.IndentLevelScope()) m_ProductEditor.OnInspectorGUI();
                                }
                            }
                        }
                        break;
                    case ShopPriceType.Currency:
                        Field("paymentCurrency", "支付货币");
                        Field("price", "消耗货币数量");
                        EditorGUILayout.HelpBox("货币定义的 Kind 必须为 Currency，且已登记到奖励目录。默认支持公共金币，其它币种需要 ShopComponent 上的项目支付适配器。", MessageType.Info);
                        var price = serializedObject.FindProperty("price");
                        if (!price.hasMultipleDifferentValues && (float.IsNaN(price.floatValue) || float.IsInfinity(price.floatValue) ||
                            price.floatValue < 0 || (double)price.floatValue > int.MaxValue || price.floatValue != System.Math.Truncate(price.floatValue)))
                            EditorGUILayout.HelpBox("货币消耗无效：需要 0 到 int.MaxValue 范围内的整数。", MessageType.Error);
                        break;
                    case ShopPriceType.Free:
                        EditorGUILayout.HelpBox("免费领取，不需要配置价格或平台 SKU；奖励与限购规则仍然生效。", MessageType.Info);
                        break;
                    case ShopPriceType.AD:
                        EditorGUILayout.HelpBox("点击购买后播放激励视频，仅成功回调后发奖。无需配置价格或 SKU；失败不消耗领取次数，发奖失败后再次购买会重试原奖励。", MessageType.Info);
                        break;
                }
            Field("purchaseLimit", "购买次数限制");
            if (!priceType.hasMultipleDifferentValues && (priceType.intValue == (int)ShopPriceType.Free || priceType.intValue == (int)ShopPriceType.AD))
            {
                Field("claimPolicy", "领取时间规则");
                var policy = serializedObject.FindProperty("claimPolicy");
                if (!policy.hasMultipleDifferentValues && policy.intValue != (int)ShopClaimPolicy.None)
                {
                    Field("claimRecordKey", "领取存档键");
                    if (policy.intValue == (int)ShopClaimPolicy.Daily) Field("dailyClaimLimit", "每日领取次数");
                    if (policy.intValue == (int)ShopClaimPolicy.Cooldown) Field("claimCooldownSeconds", "领取后冷却（秒）", "6 小时填写 21600；从成功入账时间开始，零点不额外重置。");
                    EditorGUILayout.HelpBox("购买次数限制应为 Unlimited。Daily 本地零点刷新；Cooldown 按成功领取时间计算。", MessageType.Info);
                }
            }
            var limit = serializedObject.FindProperty("purchaseLimit");
            if (!limit.hasMultipleDifferentValues && limit.intValue == (int)ShopPurchaseLimit.Once)
            {
                Field("purchaseRecordKey", "限购存档键");
                EditorGUILayout.HelpBox("留空时按商品 ID 生成；已上线商品的记录键不要随意修改。", MessageType.Info);
            }
            bool allHaveNoAds = true;
            foreach (var obj in targets)
            {
                var item = new SerializedObject(obj);
                var rewards = item.FindProperty("rewards");
                bool hasNoAds = false;
                for (int i = 0; i < rewards.arraySize; i++)
                    hasNoAds |= rewards.GetArrayElementAtIndex(i).FindPropertyRelative("target").intValue == (int)ShopRewardTarget.NoAds;
                allHaveNoAds &= hasNoAds;
            }
            // Use pending serialized values for the single selected item.
            if (targets.Length == 1)
            {
                allHaveNoAds = false;
                var rewards = serializedObject.FindProperty("rewards");
                for (int i = 0; i < rewards.arraySize; i++)
                    allHaveNoAds |= rewards.GetArrayElementAtIndex(i).FindPropertyRelative("target").intValue == (int)ShopRewardTarget.NoAds;
            }
            if (allHaveNoAds) Field("hideWhenOwned", "拥有去广告后隐藏");
        }

        private void DrawPromotion()
        {
            Field("badge", "推荐类型");
            EditorGUILayout.HelpBox("None 隐藏整块推荐标签；热门 / 超值文案分别使用 Shop.MostPopular / Shop.BestValue。背景与文字样式在预制体的 Recommendation Label 中制作。", MessageType.Info);
            Field("discountPercent", "折扣减免比例 (%)");
            var discount = serializedObject.FindProperty("discountPercent");
            string description = discount.hasMultipleDifferentValues || discount.intValue <= 0
                ? "0 表示隐藏整块折扣标签；例如 70 表示减免 70%，即三折。\n折扣标签与推荐标签独立。实际内购价格仍在平台 / Product Config 中配置。"
                : $"当前标记：减免 {discount.intValue}%，即原价的 {100 - discount.intValue}%。\n独立显示预制体的 Discount Label，不会修改平台价格。";
            EditorGUILayout.HelpBox(description, MessageType.Info);
            Field("showBonus", "显示额外赠送标签");
            var show = serializedObject.FindProperty("showBonus");
            if (show.hasMultipleDifferentValues)
                EditorGUILayout.HelpBox("多选商品的赠送文案开关不同；统一开关后再编辑文案。", MessageType.Info);
            else if (show.boolValue)
            {
                Field("bonusPercent", "额外赠送比例 (%)");
                var percent = serializedObject.FindProperty("bonusPercent");
                if (percent.hasMultipleDifferentValues)
                    EditorGUILayout.HelpBox("各商品按自己的百分比填入 Shop.Bonus 本地化模板，不需要配置自定义文案。", MessageType.Info);
                else
                    EditorGUILayout.HelpBox($"预览：额外赠送 {percent.intValue}%\n统一使用 Shop.Bonus 本地化模板，百分比作为参数传入，不拼接运行时文案。", MessageType.Info);
            }
        }

        private void Field(string name, string label, string tooltip = null)
        {
            var property = serializedObject.FindProperty(name);
            EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip ?? property.tooltip), true);
        }
    }
}
