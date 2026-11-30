using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lokas.Activities.GridSearch
{
    [Serializable]
    public sealed class GridSearchGemLayout
    {
        public int gemId;
        public int gemType;
        public Vector2Int origin;
        public int quarterTurns;
    }

    /// <summary>保存实际落位，不依赖未来版本的随机数或生成算法重放。</summary>
    [Serializable]
    public sealed class GridSearchStageLayout
    {
        public int eventId;
        public int stepId;
        public int cellCount;
        public List<GridSearchGemLayout> gems = new List<GridSearchGemLayout>();

        public static GridSearchStageLayout Capture(GridSearchStageDefinition stage)
        {
            var layout = new GridSearchStageLayout
                { eventId = stage.EventId, stepId = stage.StepId, cellCount = stage.CellCount };
            foreach (GridSearchGemPlacement gem in stage.Gems)
                layout.gems.Add(new GridSearchGemLayout { gemId = gem.GemId, gemType = gem.GemType,
                    origin = gem.GridOrigin, quarterTurns = gem.GridQuarterTurns });
            return layout;
        }

        public GridSearchStageDefinition Restore(GridSearchActivityConfig config, GridSearchStageDefinition template)
        {
            if (eventId != template.EventId || stepId != template.StepId || cellCount != template.CellCount ||
                gems == null || gems.Count != template.Gems.Count)
                throw new InvalidOperationException("GridSearch saved layout does not match the configured stage.");
            var occupied = new bool[cellCount * cellCount];
            var byId = new Dictionary<int, GridSearchGemLayout>();
            foreach (GridSearchGemLayout gem in gems)
            {
                if (gem == null || byId.ContainsKey(gem.gemId))
                    throw new InvalidOperationException("GridSearch saved layout contains duplicate or missing gems.");
                byId.Add(gem.gemId, gem);
            }
            var placements = new GridSearchGemPlacement[gems.Count];
            for (int i = 0; i < placements.Length; i++)
            {
                GridSearchGemPlacement source = template.Gems[i];
                if (!byId.TryGetValue(source.GemId, out GridSearchGemLayout saved) || saved.gemType != source.GemType ||
                    saved.quarterTurns < 0 || saved.quarterTurns > 3)
                    throw new InvalidOperationException("GridSearch saved gem does not match its configuration.");
                Vector2Int size = config.GetGemVisual(source.GemType).GetRotatedGridSize(saved.quarterTurns);
                if (!GridSearchLayoutGenerator.CanPlace(occupied, cellCount, saved.origin, size))
                    throw new InvalidOperationException("GridSearch saved layout overlaps or exceeds the board.");
                GridSearchLayoutGenerator.Mark(occupied, cellCount, saved.origin, size, true);
                placements[i] = source.WithGridPlacement(saved.origin, saved.quarterTurns);
            }
            return new GridSearchStageDefinition(template.EventId, template.StepId, template.CellCount,
                template.RewardId, template.TreasureBoxType, placements);
        }
    }

    public static class GridSearchLayoutGenerator
    {
        private struct Candidate
        {
            public Vector2Int Origin;
            public Vector2Int Size;
            public int Turns;
        }

        public static GridSearchStageLayout Generate(GridSearchActivityConfig config, GridSearchStageDefinition stage, int seed)
        {
            var random = new System.Random(seed);
            var order = new List<int>();
            var candidates = new List<Candidate>[stage.Gems.Count];
            int totalArea = 0;
            for (int i = 0; i < stage.Gems.Count; i++)
            {
                order.Add(i);
                Vector2Int baseSize = config.GetGemVisual(stage.Gems[i].GemType).GridSize;
                totalArea += baseSize.x * baseSize.y;
                candidates[i] = new List<Candidate>();
                // Square food stays upright. Rectangles may lie horizontally or vertically.
                for (int turn = 0; turn < (baseSize.x == baseSize.y ? 1 : 2); turn++)
                {
                    Vector2Int size = turn == 0 ? baseSize : new Vector2Int(baseSize.y, baseSize.x);
                    for (int y = 0; y <= stage.CellCount - size.y; y++)
                        for (int x = 0; x <= stage.CellCount - size.x; x++)
                            candidates[i].Add(new Candidate { Origin = new Vector2Int(x, y), Size = size, Turns = turn });
                }
                Shuffle(candidates[i], random);
            }
            if (totalArea > stage.CellCount * stage.CellCount)
                throw new InvalidOperationException("GridSearch gems occupy more cells than the board.");
            Shuffle(order, random);
            // Stable area sort retains the shuffled order among equal-sized gems.
            for (int i = 1; i < order.Count; i++)
            {
                int item = order[i];
                Vector2Int size = config.GetGemVisual(stage.Gems[item].GemType).GridSize;
                int j = i - 1;
                while (j >= 0)
                {
                    Vector2Int other = config.GetGemVisual(stage.Gems[order[j]].GemType).GridSize;
                    if (other.x * other.y >= size.x * size.y) break;
                    order[j + 1] = order[j--];
                }
                order[j + 1] = item;
            }
            var chosen = new Candidate[stage.Gems.Count];
            var occupied = new bool[stage.CellCount * stage.CellCount];
            int budget = 250000;
            if (!Place(0, order, candidates, chosen, occupied, stage.CellCount, ref budget))
                throw new InvalidOperationException("Cannot generate a complete GridSearch layout within the search limit.");
            var layout = new GridSearchStageLayout
                { eventId = stage.EventId, stepId = stage.StepId, cellCount = stage.CellCount };
            for (int i = 0; i < stage.Gems.Count; i++)
                layout.gems.Add(new GridSearchGemLayout { gemId = stage.Gems[i].GemId,
                    gemType = stage.Gems[i].GemType, origin = chosen[i].Origin, quarterTurns = chosen[i].Turns });
            return layout;
        }

        private static bool Place(int depth, List<int> order, List<Candidate>[] candidates,
            Candidate[] chosen, bool[] occupied, int width, ref int budget)
        {
            if (depth == order.Count) return true;
            int index = order[depth];
            foreach (Candidate candidate in candidates[index])
            {
                if (--budget < 0) return false;
                if (!CanPlace(occupied, width, candidate.Origin, candidate.Size)) continue;
                Mark(occupied, width, candidate.Origin, candidate.Size, true);
                chosen[index] = candidate;
                if (Place(depth + 1, order, candidates, chosen, occupied, width, ref budget)) return true;
                Mark(occupied, width, candidate.Origin, candidate.Size, false);
            }
            return false;
        }

        internal static bool CanPlace(bool[] occupied, int width, Vector2Int origin, Vector2Int size)
        {
            if (size.x <= 0 || size.y <= 0 || origin.x < 0 || origin.y < 0 ||
                origin.x + size.x > width || origin.y + size.y > width) return false;
            for (int y = origin.y; y < origin.y + size.y; y++)
                for (int x = origin.x; x < origin.x + size.x; x++)
                    if (occupied[y * width + x]) return false;
            return true;
        }

        internal static void Mark(bool[] occupied, int width, Vector2Int origin, Vector2Int size, bool value)
        {
            for (int y = origin.y; y < origin.y + size.y; y++)
                for (int x = origin.x; x < origin.x + size.x; x++) occupied[y * width + x] = value;
        }

        private static void Shuffle<T>(IList<T> items, System.Random random)
        {
            for (int i = items.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                T swap = items[i]; items[i] = items[j]; items[j] = swap;
            }
        }
    }
}
