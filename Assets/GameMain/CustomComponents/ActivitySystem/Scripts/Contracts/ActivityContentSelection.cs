using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lokas
{
    [Serializable]
    public sealed class ActivityContentRule
    {
        [Min(1), Tooltip("显示关卡号，从 1 开始；与活动解锁等级独立。")]
        public int MinStageLevel = 1;
        [Tooltip("包含该关卡，-1 表示无上限。")]
        public int MaxStageLevel = -1;
        [Tooltip("开新一期时按数组顺序轮换；只有一个 ID 时固定使用该组。")]
        public int[] EventIds = Array.Empty<int>();
    }

    [Serializable]
    public sealed class ActivityContentSelection
    {
        public bool Enabled;
        public ActivityContentRule[] Rules = Array.Empty<ActivityContentRule>();

        public int Select(int stageLevel, int lastEventId, int fallbackEventId)
        {
            if (!Enabled) return fallbackEventId;
            foreach (ActivityContentRule rule in Rules)
            {
                if (stageLevel < rule.MinStageLevel || (rule.MaxStageLevel >= 0 && stageLevel > rule.MaxStageLevel)) continue;
                int previous = Array.IndexOf(rule.EventIds, lastEventId);
                return rule.EventIds[(previous + 1) % rule.EventIds.Length];
            }
            throw new InvalidOperationException($"No activity content rule covers stage {stageLevel}.");
        }

        public void Validate(Func<int, bool> hasContent)
        {
            if (!Enabled) return;
            if (Rules == null || Rules.Length == 0) throw new InvalidOperationException("Activity content rules are empty.");
            var ordered = new List<ActivityContentRule>(Rules);
            if (ordered.Exists(rule => rule == null)) throw new InvalidOperationException("Null activity content rule.");
            ordered.Sort((left, right) => left.MinStageLevel.CompareTo(right.MinStageLevel));
            long next = 1;
            foreach (ActivityContentRule rule in ordered)
            {
                if (rule.MinStageLevel != next || (rule.MaxStageLevel != -1 && rule.MaxStageLevel < rule.MinStageLevel))
                    throw new InvalidOperationException("Content stage ranges must cover stage 1 onward without overlaps or gaps.");
                next = rule.MaxStageLevel == -1 ? long.MaxValue : (long)rule.MaxStageLevel + 1;
                if (rule.EventIds == null || rule.EventIds.Length == 0) throw new InvalidOperationException("Content candidates are empty.");
                var ids = new HashSet<int>();
                foreach (int id in rule.EventIds)
                    if (id <= 0 || !ids.Add(id) || !hasContent(id))
                        throw new InvalidOperationException($"Missing or duplicate activity content {id}.");
            }
            if (next != long.MaxValue) throw new InvalidOperationException("Last content range must have no upper limit.");
        }

        internal static int GetPlayerStageLevel()
        {
            GameMode mode = GameEntry.GameManager?.PrimaryGameMode ?? GameMode.None;
            // Subgame CurrentLevel is a zero-based index; rules use the displayed stage number.
            return Math.Max(1, (GameEntry.SubGames?.Get(mode)?.CurrentLevel ?? 0) + 1);
        }
    }
}
