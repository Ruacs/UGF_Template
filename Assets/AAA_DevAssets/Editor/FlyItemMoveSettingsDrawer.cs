using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Lokas.Editor
{
    [CustomPropertyDrawer(typeof(FlyItemMoveSettings), true)]
    public sealed class FlyItemMoveSettingsDrawer : PropertyDrawer
    {
        private static readonly Type[] Types = TypeCache.GetTypesDerivedFrom<FlyItemMoveSettings>()
            .Where(t => !t.IsAbstract && !t.ContainsGenericParameters && t.IsSerializable && t.GetConstructor(Type.EmptyTypes) != null)
            .OrderBy(t => t.Name).ToArray();
        private static readonly string[] Names = Types.Select(t => t.Name).ToArray();

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float height = EditorGUIUtility.singleLineHeight;
            if (!property.isExpanded || property.managedReferenceValue == null) return height;
            var child = property.Copy();
            var end = child.GetEndProperty();
            if (child.NextVisible(true))
                do
                {
                    if (SerializedProperty.EqualContents(child, end)) break;
                    height += EditorGUIUtility.standardVerticalSpacing + EditorGUI.GetPropertyHeight(child, true);
                } while (child.NextVisible(false));
            return height;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            var row = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            var title = new Rect(row.x, row.y, EditorGUIUtility.labelWidth, row.height);
            property.isExpanded = EditorGUI.Foldout(title, property.isExpanded, label, true);
            var selector = new Rect(title.xMax, row.y, row.width - title.width, row.height);
            using (new EditorGUI.DisabledScope(property.serializedObject.isEditingMultipleObjects))
            {
                int current = Array.IndexOf(Types, property.managedReferenceValue?.GetType());
                EditorGUI.BeginChangeCheck();
                int selected = EditorGUI.Popup(selector, current, Names);
                if (EditorGUI.EndChangeCheck() && selected >= 0)
                {
                    var previous = property.managedReferenceValue as FlyItemMoveSettings;
                    var next = (FlyItemMoveSettings)Activator.CreateInstance(Types[selected]);
                    if (previous != null) { next.duration = previous.duration; next.ease = previous.ease; }
                    property.managedReferenceValue = next;
                    property.isExpanded = true;
                }
            }
            if (property.isExpanded && property.managedReferenceValue != null)
            {
                EditorGUI.indentLevel++;
                var child = property.Copy();
                var end = child.GetEndProperty();
                if (child.NextVisible(true))
                    do
                    {
                        if (SerializedProperty.EqualContents(child, end)) break;
                        row.y += row.height + EditorGUIUtility.standardVerticalSpacing;
                        row.height = EditorGUI.GetPropertyHeight(child, true);
                        EditorGUI.PropertyField(row, child, true);
                    } while (child.NextVisible(false));
                EditorGUI.indentLevel--;
            }
            EditorGUI.EndProperty();
        }
    }
}
