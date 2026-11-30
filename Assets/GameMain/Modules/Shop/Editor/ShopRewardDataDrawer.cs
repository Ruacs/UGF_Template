using UnityEditor;
using UnityEngine;

namespace Lokas.Editor
{
    /// <summary>去广告权益不显示会被忽略的资源定义和数量。</summary>
    [CustomPropertyDrawer(typeof(ShopRewardData))]
    public sealed class ShopRewardDataDrawer : PropertyDrawer
    {
        private static float Line => EditorGUIUtility.singleLineHeight;
        private static float Gap => EditorGUIUtility.standardVerticalSpacing;
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            if (!property.isExpanded) return Line;
            var target = property.FindPropertyRelative("target");
            int rows = target.hasMultipleDifferentValues ? 7 : target.intValue == (int)ShopRewardTarget.NoAds ? 4 : 6;
            return rows * Line + (rows - 1) * Gap;
        }
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            position.height = Line;
            property.isExpanded = EditorGUI.Foldout(position, property.isExpanded, label, true);
            if (property.isExpanded)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    var target = property.FindPropertyRelative("target");
                    Draw(ref position, target, "奖励处理方式");
                    if (target.hasMultipleDifferentValues || target.intValue != (int)ShopRewardTarget.NoAds)
                    {
                        position.y += Line + Gap;
                        RewardDefinitionPicker.Draw(position, property.FindPropertyRelative("definition"), new GUIContent("奖励资源定义", "从当前项目的奖励目录中选择。"));
                        var mode = property.FindPropertyRelative("grantMode");
                        Draw(ref position, mode, "发放方式");
                        Draw(ref position, property.FindPropertyRelative("count"), mode.intValue == (int)RewardGrantMode.AddQuantity ? "最终发放数量" : "持续时长（秒）");
                    }
                    if (target.hasMultipleDifferentValues || target.intValue == (int)ShopRewardTarget.NoAds)
                        Draw(ref position, property.FindPropertyRelative("descriptionText"), "去广告展示文案");
                    Draw(ref position, property.FindPropertyRelative("iconOverride"), "图标覆盖（可选）");
                }
            }
            EditorGUI.EndProperty();
        }
        private static void Draw(ref Rect position, SerializedProperty property, string label)
        {
            position.y += Line + Gap;
            EditorGUI.PropertyField(position, property, new GUIContent(label, property.tooltip));
        }
    }
}
