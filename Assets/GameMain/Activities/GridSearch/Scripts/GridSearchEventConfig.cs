using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lokas.Activities.GridSearch
{
    /// <summary>
    /// 单期 GridSearch 关卡配置。Gate 数据来自运行时导出；GridOrigin 是在缺少原始格子映射时，
    /// 按 GatePos 和宝石占格尺寸生成的确定性、无重叠布局。
    /// </summary>
    [CreateAssetMenu(fileName = "GridSearchEventConfig", menuName = "GF/Activity/GridSearch/Event Config")]
    public sealed class GridSearchEventConfig : ScriptableObject
    {
        [SerializeField, Range(1, 2)] private int m_EventId = 1;
        [SerializeField] private GridSearchStageDefinition[] m_Stages = Array.Empty<GridSearchStageDefinition>();

        public int EventId => m_EventId;
        public IReadOnlyList<GridSearchStageDefinition> Stages => m_Stages;

        private void OnEnable()
        {
            if (m_Stages == null || m_Stages.Length == 0)
                m_Stages = CreateDefaultStages(m_EventId);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if ((m_EventId == 1 || m_EventId == 2) && !StagesBelongToEvent())
            {
                m_Stages = CreateDefaultStages(m_EventId);
                UnityEditor.EditorUtility.SetDirty(this);
            }
        }
#endif

        public bool TryGetStage(int stepId, out GridSearchStageDefinition stage)
        {
            if (m_Stages != null)
            {
                for (int index = 0; index < m_Stages.Length; index++)
                {
                    GridSearchStageDefinition candidate = m_Stages[index];
                    if (candidate == null || candidate.StepId != stepId) continue;
                    stage = candidate;
                    return true;
                }
            }

            stage = null;
            return false;
        }

        public GridSearchStageDefinition GetStage(int stepId)
        {
            if (TryGetStage(stepId, out GridSearchStageDefinition stage)) return stage;
            throw new InvalidOperationException($"GridSearch stage Event={m_EventId}, Step={stepId} is not configured.");
        }

        public void ValidateConfiguration(GridSearchGemVisualConfig gemVisualConfig)
        {
            if (m_EventId != 1 && m_EventId != 2)
                throw new InvalidOperationException($"GridSearch Event={m_EventId} is unsupported.");
            if (m_Stages == null || m_Stages.Length != 5)
                throw new InvalidOperationException($"GridSearch Event={m_EventId} needs exactly 5 stages.");
            if (gemVisualConfig == null)
                throw new ArgumentNullException(nameof(gemVisualConfig));

            var stepIds = new HashSet<int>();
            for (int stageIndex = 0; stageIndex < m_Stages.Length; stageIndex++)
            {
                GridSearchStageDefinition stage = m_Stages[stageIndex];
                if (stage == null)
                    throw new InvalidOperationException($"GridSearch Event={m_EventId} stage {stageIndex} is null.");
                if (stage.EventId != m_EventId)
                    throw new InvalidOperationException(
                        $"GridSearch Event={m_EventId} contains a stage owned by Event={stage.EventId}.");
                if (!stepIds.Add(stage.StepId))
                    throw new InvalidOperationException($"GridSearch Event={m_EventId}, Step={stage.StepId} is duplicated.");

                ValidateStage(stage, gemVisualConfig);
            }

            for (int stepId = 1; stepId <= 5; stepId++)
                if (!stepIds.Contains(stepId))
                    throw new InvalidOperationException($"GridSearch Event={m_EventId}, Step={stepId} is missing.");
        }

        [ContextMenu("Regenerate Default Stages")]
        private void RegenerateDefaultStages()
        {
            m_Stages = CreateDefaultStages(m_EventId);
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }

        [ContextMenu("Regenerate Derived Grid Placements")]
        private void RegenerateDerivedGridPlacements()
        {
            if (m_Stages == null) return;
            for (int index = 0; index < m_Stages.Length; index++)
            {
                GridSearchStageDefinition stage = m_Stages[index];
                if (stage == null) continue;
                AssignDerivedGridOrigins(stage.CellCount, stage.Gems);
            }

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }

        private bool StagesBelongToEvent()
        {
            if (m_Stages == null || m_Stages.Length == 0) return false;
            for (int index = 0; index < m_Stages.Length; index++)
                if (m_Stages[index] == null || m_Stages[index].EventId != m_EventId) return false;
            return true;
        }

        private static void ValidateStage(GridSearchStageDefinition stage, GridSearchGemVisualConfig gemVisualConfig)
        {
            if (stage.EventId <= 0 || stage.StepId <= 0 || stage.CellCount <= 0)
                throw new InvalidOperationException("GridSearch stage identifiers and CellCount must be positive.");
            if (stage.Gems == null || stage.Gems.Count == 0)
                throw new InvalidOperationException($"GridSearch stage Event={stage.EventId}, Step={stage.StepId} has no gems.");

            bool[] occupied = new bool[stage.CellCount * stage.CellCount];
            var gemIds = new HashSet<int>();
            for (int index = 0; index < stage.Gems.Count; index++)
            {
                GridSearchGemPlacement gem = stage.Gems[index];
                if (gem == null) throw new InvalidOperationException("GridSearch stage contains a null gem placement.");
                if (!gemIds.Add(gem.GemId))
                    throw new InvalidOperationException($"GridSearch stage contains duplicate GemId {gem.GemId}.");
                GridSearchGemVisualDefinition visual = gemVisualConfig.GetGemVisual(gem.GemType);
                if (visual == null)
                    throw new InvalidOperationException($"GridSearch GemId {gem.GemId} uses unknown type {gem.GemType}.");
                if (Math.Min(visual.GridSize.x, visual.GridSize.y) == 1 && visual.GridSize != Vector2Int.one)
                    throw new InvalidOperationException($"GridSearch stage {stage.StepId} uses retired strip type {gem.GemType}.");
                if (gem.GateScale <= 0f)
                    throw new InvalidOperationException($"GridSearch GemId {gem.GemId} has an invalid GateScale.");

                Vector2Int size = visual.GetRotatedGridSize(gem.GridQuarterTurns);
                if (gem.GridOrigin.x < 0 || gem.GridOrigin.y < 0 ||
                    gem.GridOrigin.x + size.x > stage.CellCount || gem.GridOrigin.y + size.y > stage.CellCount)
                    throw new InvalidOperationException(
                        $"GridSearch GemId {gem.GemId} is outside the {stage.CellCount}x{stage.CellCount} grid.");

                for (int row = gem.GridOrigin.y; row < gem.GridOrigin.y + size.y; row++)
                {
                    for (int column = gem.GridOrigin.x; column < gem.GridOrigin.x + size.x; column++)
                    {
                        int cellIndex = row * stage.CellCount + column;
                        if (occupied[cellIndex])
                            throw new InvalidOperationException(
                                $"GridSearch stage Event={stage.EventId}, Step={stage.StepId} overlaps at cell {cellIndex}.");
                        occupied[cellIndex] = true;
                    }
                }
            }
        }

        private static GridSearchStageDefinition[] CreateDefaultStages(int eventId)
        {
            return eventId switch
            {
                1 => CreateEvent01Stages(),
                2 => CreateEvent02Stages(),
                _ => Array.Empty<GridSearchStageDefinition>()
            };
        }

        private static GridSearchStageDefinition[] CreateEvent01Stages()
        {
            return new[]
            {
                BuildStage(1, 1, 4, 9001, GridSearchTreasureBoxType.Pink,
                    Gem(1, 5, 55, -100, 0, 0.4f), Gem(2, 5, -55, -100, 0, 0.4f),
                    Gem(3, 19, 0, 100, 0, 0.4f), Gem(4, 4, 0, 0, 0, 0.5f)),
                BuildStage(1, 2, 6, 9002, GridSearchTreasureBoxType.Blue,
                    Gem(1, 5, 0, 110, 0, 0.5f), Gem(2, 19, -100, -100, 0, 0.5f),
                    Gem(3, 19, 100, -100, 0, 0.5f), Gem(4, 6, -120, 50, 0, 0.5f),
                    Gem(5, 6, 120, 50, 0, 0.5f), Gem(6, 17, 0, 0, 90, 0.4f)),
                BuildStage(1, 3, 7, 9003, GridSearchTreasureBoxType.Yellow,
                    Gem(1, 5, -100, -100, 0, 0.4f), Gem(2, 5, 100, -100, 0, 0.4f),
                    Gem(3, 19, -150, 20, 90, 0.4f), Gem(4, 19, 150, 20, 90, 0.4f),
                    Gem(5, 9, 0, 135, 90, 0.4f), Gem(6, 13, 0, -10, 0, 0.5f)),
                BuildStage(1, 4, 8, 9004, GridSearchTreasureBoxType.Orange,
                    Gem(1, 19, 0, -150, 0, 0.4f), Gem(2, 20, -100, -100, 0, 0.4f),
                    Gem(3, 20, 100, -100, 0, 0.4f), Gem(4, 11, -125, 70, 0, 0.35f),
                    Gem(5, 11, 125, 70, 0, 0.35f), Gem(6, 12, 0, 140, 0, 0.3f),
                    Gem(7, 13, 0, -10, 0, 0.4f)),
                BuildStage(1, 5, 9, 9005, GridSearchTreasureBoxType.Purple,
                    Gem(1, 5, -80, 140, -45, 0.4f), Gem(2, 5, 80, 140, 45, 0.4f),
                    Gem(3, 20, -75, -150, 0, 0.4f), Gem(4, 20, 75, -150, 0, 0.4f),
                    Gem(5, 15, -130, 0, 90, 0.4f), Gem(6, 15, 130, 0, 90, 0.4f),
                    Gem(7, 12, 0, 140, 180, 0.25f), Gem(8, 14, 0, -25, 0, 0.4f))
            };
        }

        private static GridSearchStageDefinition[] CreateEvent02Stages()
        {
            return new[]
            {
                BuildStage(2, 1, 6, 9001, GridSearchTreasureBoxType.Pink,
                    Gem(1, 5, 0, 100, 0, 0.4f), Gem(2, 5, 0, -100, 0, 0.4f),
                    Gem(3, 20, 100, 100, 0, 0.4f), Gem(4, 20, -100, 100, 0, 0.4f),
                    Gem(5, 4, 0, 0, 0, 0.5f)),
                BuildStage(2, 2, 6, 9002, GridSearchTreasureBoxType.Blue,
                    Gem(1, 5, 0, 110, 0, 0.5f), Gem(2, 19, -100, -100, 0, 0.5f),
                    Gem(3, 19, 100, -100, 0, 0.5f), Gem(4, 6, -120, 50, 0, 0.5f),
                    Gem(5, 6, 120, 50, 0, 0.5f), Gem(6, 18, 0, 0, 90, 0.4f)),
                BuildStage(2, 3, 7, 9003, GridSearchTreasureBoxType.Yellow,
                    Gem(1, 5, -100, -100, 0, 0.4f), Gem(2, 5, 100, -100, 0, 0.4f),
                    Gem(3, 21, -140, 20, 90, 0.4f), Gem(4, 21, 140, 20, 90, 0.4f),
                    Gem(5, 9, 0, 140, 90, 0.4f), Gem(6, 13, 0, -10, 0, 0.5f)),
                BuildStage(2, 4, 8, 9004, GridSearchTreasureBoxType.Orange,
                    Gem(1, 19, 0, -130, 0, 0.4f), Gem(2, 22, 100, -65, 90, 0.4f),
                    Gem(3, 22, -100, -65, 90, 0.4f), Gem(4, 11, 120, 80, 90, 0.35f),
                    Gem(5, 11, -120, 80, 90, 0.35f), Gem(6, 12, 0, 140, 0, 0.3f),
                    Gem(7, 13, 0, -10, 0, 0.4f)),
                BuildStage(2, 5, 9, 9005, GridSearchTreasureBoxType.Purple,
                    Gem(1, 5, -75, 135, -45, 0.35f), Gem(2, 5, 75, 135, 45, 0.35f),
                    Gem(3, 20, -70, -150, 0, 0.35f), Gem(4, 20, 70, -150, 0, 0.35f),
                    Gem(5, 16, -130, 0, 90, 0.35f), Gem(6, 16, 130, 0, 90, 0.35f),
                    Gem(7, 12, 0, 145, 180, 0.3f), Gem(8, 14, 0, -30, 0, 0.4f))
            };
        }

        private static GridSearchGemPlacement Gem(int gemId, int gemType, float gateX, float gateY,
            float gateRotation, float gateScale)
        {
            return new GridSearchGemPlacement(gemId, gemType, gateX, gateY, gateRotation, gateScale);
        }

        private static GridSearchStageDefinition BuildStage(int eventId, int stepId, int cellCount, int rewardId,
            GridSearchTreasureBoxType boxType, params GridSearchGemPlacement[] gems)
        {
            AssignDerivedGridOrigins(cellCount, gems);
            return new GridSearchStageDefinition(eventId, stepId, cellCount, rewardId, boxType, gems);
        }

        private static void AssignDerivedGridOrigins(int cellCount, IReadOnlyList<GridSearchGemPlacement> gems)
        {
            bool[] occupied = new bool[cellCount * cellCount];
            var placementOrder = new List<GridSearchGemPlacement>(gems.Count);
            for (int index = 0; index < gems.Count; index++)
                if (gems[index] != null) placementOrder.Add(gems[index]);

            placementOrder.Sort((left, right) =>
            {
                Vector2Int leftSize = GetDefaultFootprint(left.GemType, left.GridQuarterTurns);
                Vector2Int rightSize = GetDefaultFootprint(right.GemType, right.GridQuarterTurns);
                int areaCompare = (rightSize.x * rightSize.y).CompareTo(leftSize.x * leftSize.y);
                return areaCompare != 0 ? areaCompare : left.GemId.CompareTo(right.GemId);
            });

            int budget = 250000;
            if (!TryAssignDerivedGridOrigins(0, placementOrder, occupied, cellCount, ref budget))
                throw new InvalidOperationException($"Cannot derive a non-overlapping {cellCount}x{cellCount} GridSearch layout.");
        }

        private static bool TryAssignDerivedGridOrigins(int index, List<GridSearchGemPlacement> gems,
            bool[] occupied, int cellCount, ref int budget)
        {
            if (index == gems.Count) return true;
            GridSearchGemPlacement gem = gems[index];
            Vector2Int size = GetDefaultFootprint(gem.GemType, gem.GridQuarterTurns);
            float targetColumn = (gem.GatePosition.x / 300f + 0.5f) * (cellCount - 1);
            float targetRow = (0.5f - gem.GatePosition.y / 300f) * (cellCount - 1);
            var candidates = new List<Vector2Int>();
            for (int row = 0; row <= cellCount - size.y; row++)
                for (int column = 0; column <= cellCount - size.x; column++)
                    candidates.Add(new Vector2Int(column, row));
            candidates.Sort((left, right) =>
            {
                float leftX = left.x + (size.x - 1) * 0.5f - targetColumn;
                float leftY = left.y + (size.y - 1) * 0.5f - targetRow;
                float rightX = right.x + (size.x - 1) * 0.5f - targetColumn;
                float rightY = right.y + (size.y - 1) * 0.5f - targetRow;
                int distance = (leftX * leftX + leftY * leftY).CompareTo(rightX * rightX + rightY * rightY);
                if (distance != 0) return distance;
                int row = left.y.CompareTo(right.y);
                return row != 0 ? row : left.x.CompareTo(right.x);
            });
            foreach (Vector2Int origin in candidates)
            {
                if (--budget < 0) return false;
                if (!GridSearchLayoutGenerator.CanPlace(occupied, cellCount, origin, size)) continue;
                GridSearchLayoutGenerator.Mark(occupied, cellCount, origin, size, true);
                if (TryAssignDerivedGridOrigins(index + 1, gems, occupied, cellCount, ref budget))
                {
                    gem.SetDerivedGridOrigin(origin);
                    return true;
                }
                GridSearchLayoutGenerator.Mark(occupied, cellCount, origin, size, false);
            }
            return false;
        }

        private static Vector2Int GetDefaultFootprint(int gemType, int quarterTurns)
        {
            Vector2Int size = GridSearchGemVisualDefinition.GetDefaultGridSize(gemType);
            return (GridSearchGemVisualDefinition.NormalizeQuarterTurns(quarterTurns) & 1) == 0
                ? size
                : new Vector2Int(size.y, size.x);
        }
    }
}
