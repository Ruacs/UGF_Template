using Lokas.Activities.Collector.UI;
using UnityEditor;
using UnityEngine;

namespace Lokas.Activities.Collector.Editor
{
    [CustomEditor(typeof(CollectorActivityConfig))]
    internal sealed class CollectorActivityConfigEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "m_HomeWidgetAssetName");

            var address = serializedObject.FindProperty("m_HomeWidgetAssetName");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(address.stringValue);
            EditorGUI.BeginChangeCheck();
            var selected = (GameObject)EditorGUILayout.ObjectField("首页 Widget", prefab, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck())
            {
                if (selected == null || selected.transform is RectTransform &&
                    selected.GetComponent<CollectorHomeWidget>() != null)
                    address.stringValue = selected != null ? AssetDatabase.GetAssetPath(selected) : string.Empty;
                else
                    EditorUtility.DisplayDialog("无效的首页 Widget", "请选用根节点挂有 CollectorHomeWidget 的 Prefab。", "确定");
            }

            if (!string.IsNullOrEmpty(address.stringValue) &&
                AssetDatabase.LoadAssetAtPath<GameObject>(address.stringValue) == null)
                EditorGUILayout.HelpBox("首页 Widget 的资源地址已失效，请重新选择 Prefab。", MessageType.Warning);

            serializedObject.ApplyModifiedProperties();
        }
    }
}
