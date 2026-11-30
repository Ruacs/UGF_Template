using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lokas.Activities.GridSearch
{
    [Serializable]
    public sealed class GridSearchGateThemeDefinition
    {
        [SerializeField, Range(1, 5)] private int m_StepId = 1;
        [SerializeField] private Sprite m_BackSprite;
        [SerializeField] private Sprite m_SceneSprite;

        public int StepId => m_StepId;
        public Sprite BackSprite => m_BackSprite;
        public Sprite SceneSprite => m_SceneSprite;

        internal GridSearchGateThemeDefinition(int stepId)
        {
            m_StepId = stepId;
        }
    }

    /// <summary>Step1-5 的 Gate 主题图片配置，与关卡和宝石配置独立维护。</summary>
    [CreateAssetMenu(fileName = "GridSearchGateThemeConfig", menuName = "GF/Activity/GridSearch/Gate Theme Config")]
    public sealed class GridSearchGateThemeConfig : ScriptableObject
    {
        [SerializeField] private GridSearchGateThemeDefinition[] m_Themes = Array.Empty<GridSearchGateThemeDefinition>();

        public IReadOnlyList<GridSearchGateThemeDefinition> Themes => m_Themes;

        private void OnEnable()
        {
            if (m_Themes == null || m_Themes.Length == 0)
                m_Themes = CreateDefaultThemes();
        }

        public GridSearchGateThemeDefinition GetTheme(int stepId)
        {
            if (m_Themes != null)
            {
                for (int index = 0; index < m_Themes.Length; index++)
                {
                    GridSearchGateThemeDefinition theme = m_Themes[index];
                    if (theme != null && theme.StepId == stepId) return theme;
                }
            }

            return null;
        }

        public void ValidateConfiguration(bool requireSprites = true)
        {
            if (m_Themes == null || m_Themes.Length != 5)
                throw new InvalidOperationException("GridSearch Gate theme config needs exactly 5 themes.");

            var stepIds = new HashSet<int>();
            for (int index = 0; index < m_Themes.Length; index++)
            {
                GridSearchGateThemeDefinition theme = m_Themes[index];
                if (theme == null)
                    throw new InvalidOperationException($"GridSearch Gate theme {index} is null.");
                if (theme.StepId < 1 || theme.StepId > 5)
                    throw new InvalidOperationException($"GridSearch Gate theme Step={theme.StepId} is invalid.");
                if (!stepIds.Add(theme.StepId))
                    throw new InvalidOperationException($"GridSearch Gate theme Step={theme.StepId} is duplicated.");
                if (requireSprites && (theme.BackSprite == null || theme.SceneSprite == null))
                    throw new InvalidOperationException(
                        $"GridSearch Gate theme Step={theme.StepId} has incomplete sprites.");
            }

            for (int stepId = 1; stepId <= 5; stepId++)
                if (!stepIds.Contains(stepId))
                    throw new InvalidOperationException($"GridSearch Gate theme Step={stepId} is missing.");
        }

        private static GridSearchGateThemeDefinition[] CreateDefaultThemes()
        {
            return new[]
            {
                new GridSearchGateThemeDefinition(1),
                new GridSearchGateThemeDefinition(2),
                new GridSearchGateThemeDefinition(3),
                new GridSearchGateThemeDefinition(4),
                new GridSearchGateThemeDefinition(5)
            };
        }
    }
}
