using System;
using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace Lokas.Editor
{
    [CustomPropertyDrawer(typeof(ActivityWeeklySchedule))]
    public sealed class ActivityWeeklyScheduleDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing +
            EditorGUI.GetPropertyHeight(property.FindPropertyRelative("Windows"), true) + 38f;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            float line = EditorGUIUtility.singleLineHeight;
            var enabled = property.FindPropertyRelative("Enabled");
            var windows = property.FindPropertyRelative("Windows");
            EditorGUI.PropertyField(new Rect(position.x, position.y, position.width, line), enabled,
                new GUIContent("按本地时间每周循环", "关闭后使用该活动原有固定档期；Challenge 关闭后为不限期。"));
            position.y += line + EditorGUIUtility.standardVerticalSpacing;
            using (new EditorGUI.DisabledScope(!enabled.boolValue))
                EditorGUI.PropertyField(new Rect(position.x, position.y, position.width,
                    EditorGUI.GetPropertyHeight(windows, true)), windows, new GUIContent("每周开放时段"), true);
            position.y += EditorGUI.GetPropertyHeight(windows, true) + 2f;
            EditorGUI.HelpBox(new Rect(position.x, position.y, position.width, 34f),
                "按玩家设备本地时间。可选择包含结束整秒；未勾选时结束边界不包含。时段不能重叠。",
                MessageType.Info);
            EditorGUI.EndProperty();
        }
    }

    [CustomPropertyDrawer(typeof(ActivityWeeklyWindow))]
    public sealed class ActivityWeeklyWindowDrawer : PropertyDrawer
    {
        private static readonly string[] StartDays = { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };
        private static readonly string[] EndDays = { "周一", "周二", "周三", "周四", "周五", "周六", "周日", "下周一" };
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            (EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing) * 4;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            float line = EditorGUIUtility.singleLineHeight;
            EditorGUI.LabelField(new Rect(position.x, position.y, position.width, line), label);
            position.y += line + EditorGUIUtility.standardVerticalSpacing;
            DrawBoundary(new Rect(position.x, position.y, position.width, line), "开始", property, "Start", StartDays);
            position.y += line + EditorGUIUtility.standardVerticalSpacing;
            DrawBoundary(new Rect(position.x, position.y, position.width, line), "结束", property, "End", EndDays);
            position.y += line + EditorGUIUtility.standardVerticalSpacing;
            EditorGUI.PropertyField(new Rect(position.x, position.y, position.width, line),
                property.FindPropertyRelative("IncludeEndSecond"), new GUIContent("包含结束整秒"));
            EditorGUI.EndProperty();
        }

        private static void DrawBoundary(Rect position, string label, SerializedProperty property,
            string prefix, string[] days)
        {
            var day = property.FindPropertyRelative(prefix + "Day");
            var seconds = property.FindPropertyRelative(prefix + "Second");
            float labelWidth = Mathf.Min(100f, position.width * 0.32f);
            EditorGUI.LabelField(new Rect(position.x, position.y, labelWidth, position.height), label);
            float width = (position.width - labelWidth - 6f) * 0.5f;
            day.intValue = EditorGUI.Popup(new Rect(position.x + labelWidth, position.y, width, position.height), day.intValue, days);
            bool nextMonday = prefix == "End" && day.intValue == 7;
            if (nextMonday) seconds.intValue = 0;
            using (new EditorGUI.DisabledScope(nextMonday))
            {
                string formatted = TimeSpan.FromSeconds(seconds.intValue).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
                EditorGUI.BeginChangeCheck();
                string edited = EditorGUI.DelayedTextField(new Rect(position.xMax - width, position.y, width, position.height), formatted);
                if (EditorGUI.EndChangeCheck())
                {
                    if (TimeSpan.TryParseExact(edited, new[] { @"hh\:mm\:ss", @"h\:mm\:ss", @"hh\:mm", @"h\:mm" },
                        CultureInfo.InvariantCulture, out TimeSpan time) && time >= TimeSpan.Zero && time.TotalDays < 1)
                        seconds.intValue = (int)time.TotalSeconds;
                    else Debug.LogWarning("活动时间格式应为 HH:mm:ss（00:00:00 至 23:59:59），本次输入未保存。");
                }
            }
        }
    }
}
