using UnityEditor;
using UnityEngine;

namespace Lokas.Editor
{
    [CustomEditor(typeof(ShopCatalogSO))]
    public sealed class ShopCatalogSOEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.HelpBox("礼包放在 Bundles；独立商品放在 Single Sections。每个分区选择布局预制体、Cell 和商品列表，页面会自动生成。奖励类型从统一奖励目录选择，分区不按奖励类型推断。默认去广告引用已在分区中时不会重复聚合。", MessageType.Info);
            try { ((ShopCatalogSO)target).ValidateCatalog(RewardDefinitionPicker.LoadCatalog()); }
            catch (System.InvalidOperationException error) { EditorGUILayout.HelpBox(error.Message, MessageType.Error); }
        }
    }
}
