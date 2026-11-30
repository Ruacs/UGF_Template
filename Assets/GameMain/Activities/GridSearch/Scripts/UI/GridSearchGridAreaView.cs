using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.GridSearch.UI
{
    [DisallowMultipleComponent]
    public sealed class GridSearchGridAreaView : MonoBehaviour
    {
        [SerializeField] private GridLayoutGroup m_Layout;
        [SerializeField] private RectTransform m_GemRoot;
        [SerializeField] private RectTransform m_PickaxeCounter;
        [SerializeField] private TMP_Text m_PickaxeCountText;
        [SerializeField] private GridSearchCellView[] m_Cells;

        internal RectTransform RectTransform => (RectTransform)transform;
        internal GridLayoutGroup Layout => m_Layout;
        internal RectTransform GemRoot => m_GemRoot;
        internal RectTransform PickaxeCounter => m_PickaxeCounter;
        internal TMP_Text PickaxeCountText => m_PickaxeCountText;
        internal IReadOnlyList<GridSearchCellView> Cells => m_Cells;
    }
}
