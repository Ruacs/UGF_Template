using UnityEditor;
using UnityEngine;

namespace Lokas.Editor
{
    [CustomEditor(typeof(ShopProductConfigSO))]
    [CanEditMultipleObjects]
    public sealed class ShopProductConfigSOEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            using (new EditorGUI.DisabledScope(true)) Field("m_Script", "脚本");
            Field("productId", "平台 SKU");
            Field("productName", "SDK 产品名称");
            Field("fallbackPriceText", "回退价格文案");
            var text = serializedObject.FindProperty("fallbackPriceText");
            if (text.hasMultipleDifferentValues || string.IsNullOrWhiteSpace(text.stringValue))
                Field("fallbackPrice", "回退价格数值");
            EditorGUILayout.HelpBox("显示顺序：平台返回的格式化价格 → 回退价格文案 → 回退价格数值。填写文案（例如 $3.99）后不用再填写数值；两者都不决定平台实际扣费。", MessageType.Info);
            var sku = serializedObject.FindProperty("productId");
            if (!sku.hasMultipleDifferentValues && string.IsNullOrWhiteSpace(sku.stringValue))
                EditorGUILayout.HelpBox("SKU 为空：绑定此配置的 IAP 商品可以展示，但禁止购买。", MessageType.Info);
            serializedObject.ApplyModifiedProperties();
        }

        private void Field(string name, string label)
        {
            var property = serializedObject.FindProperty(name);
            EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip));
        }
    }
}
