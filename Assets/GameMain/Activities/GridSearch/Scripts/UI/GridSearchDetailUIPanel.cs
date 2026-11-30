using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.GridSearch.UI
{
    /// <summary>GridSearch 玩法说明页；点击说明区域即可返回。</summary>
    public sealed class GridSearchDetailUIPanel : RulesUIPanel
    {
#if UNITY_EDITOR
        public void BindSerializedReferences(Button continueButton)
        {
            BindRuleButtons(null, continueButton);
        }
#endif
    }
}
