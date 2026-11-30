using UnityEditor;
using UnityEngine;

namespace Lokas.Editor
{
    [CustomEditor(typeof(RewardCatalogSO))]
    public sealed class RewardCatalogSOEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.HelpBox("这里登记当前项目的全部奖励类型。数量 / 秒数填写在商品、任务或宝箱清单中；奖励的实际发放由所属游戏接收器处理。身份按 Scope + ResourceKey 唯一，不使用旧 PropType。", MessageType.Info);
            try { ((RewardCatalogSO)target).ValidateDefinitions(); }
            catch (System.InvalidOperationException error) { EditorGUILayout.HelpBox(error.Message, MessageType.Error); }
        }
    }

    /// <summary>商店和通用奖励清单使用同一个奖励目录选择器。</summary>
    internal static class RewardDefinitionPicker
    {
        internal static RewardCatalogSO LoadCatalog()
        {
            var configs = Object.FindObjectOfType<CustomConfigComponent>();
            string key = configs != null ? configs.RewardCatalogAssetName : RewardCatalogSO.DefaultAssetName;
            return AssetDatabase.LoadAssetAtPath<RewardCatalogSO>(AssetUtility.GetScriptableObjectAsset(key));
        }

        // 活动拥有的奖励定义仅出现在该活动资产的选择器中，不注册成公共可发奖资源。
        internal static System.Collections.Generic.IReadOnlyList<RewardDefinitionSO> LoadDefinitions(Object owner)
        {
            var catalog = LoadCatalog();
            var definitions = new System.Collections.Generic.List<RewardDefinitionSO>();
            if (catalog != null) definitions.AddRange(catalog.Definitions);
            string path = AssetDatabase.GetAssetPath(owner);
            const string prefix = "Assets/GameMain/Activities/";
            if (!path.StartsWith(prefix, System.StringComparison.Ordinal)) return definitions;
            int separator = path.IndexOf('/', prefix.Length);
            if (separator < 0) return definitions;
            string scope = path.Substring(prefix.Length, separator - prefix.Length);
            string folder = path.Substring(0, separator) + "/ScriptableObjects/Rewards/Definitions";
            if (!AssetDatabase.IsValidFolder(folder)) return definitions;
            foreach (string guid in AssetDatabase.FindAssets("t:RewardDefinitionSO", new[] { folder }))
            {
                var definition = AssetDatabase.LoadAssetAtPath<RewardDefinitionSO>(AssetDatabase.GUIDToAssetPath(guid));
                if (definition != null && definition.Scope == scope && !definitions.Contains(definition))
                    definitions.Add(definition);
            }
            return definitions;
        }

        internal static void Draw(Rect rect, SerializedProperty property, GUIContent label)
        {
            var catalog = LoadCatalog();
            if (catalog == null) { EditorGUI.PropertyField(rect, property, label); return; }
            var definitions = LoadDefinitions(property.serializedObject.targetObject);
            var selected = property.objectReferenceValue as RewardDefinitionSO;
            int index = 0;
            var labels = new System.Collections.Generic.List<string> { "无" };
            for (int i = 0; i < definitions.Count; i++)
            {
                var definition = definitions[i];
                labels.Add(definition != null ? $"{definition.displayName} ({definition.Scope} / {definition.ResourceKey})" : "空引用");
                if (selected != null && selected == definition) index = i + 1;
            }
            if (selected != null && index == 0) { index = labels.Count; labels.Add($"未登记：{selected.name}"); }
            bool previousMixed = EditorGUI.showMixedValue;
            EditorGUI.showMixedValue = property.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            int next = EditorGUI.Popup(rect, label, index, labels.ConvertAll(text => new GUIContent(text)).ToArray());
            if (EditorGUI.EndChangeCheck() && next <= definitions.Count)
                property.objectReferenceValue = next == 0 ? null : definitions[next - 1];
            EditorGUI.showMixedValue = previousMixed;
        }
    }
}
