using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lokas.Activities.StageChallenge
{
    [Serializable]
    public sealed class StageChallengeEventDefinition
    {
        [SerializeField] private int m_EventId = 2;
        [SerializeField, Min(1)] private int m_StepCount = 5;
        [SerializeField, Min(1)] private int m_IntervalSeconds = 1800;
        [SerializeField, Min(1)] private int m_RewardCoinPool = 10000;
        [SerializeField, Min(1)] private int m_JoinedUserCount = 100;
        [SerializeField, Range(0f, 1f)] private float m_AllStepClearMinRate = 0.06f;
        [SerializeField, Range(0f, 1f)] private float m_AllStepClearMaxRate = 0.07f;
        [SerializeField, Min(0.01f)] private float m_CrowdDecay = 1.05f;

        // Move each intermediate sample by up to 0.22 of one platform spacing.
        private const float StepJitter = 0.22f;

        public int EventId => m_EventId;
        public int StepCount => m_StepCount;
        public int IntervalSeconds => m_IntervalSeconds;
        public int RewardCoinPool => m_RewardCoinPool;
        public int JoinedUserCount => m_JoinedUserCount;
        public float AllStepClearMinRate => m_AllStepClearMinRate;
        public float AllStepClearMaxRate => m_AllStepClearMaxRate;

        public StageChallengeEventDefinition(int eventId, int stepCount, int intervalSeconds,
            int rewardCoinPool, int joinedUserCount, float minRate, float maxRate)
        {
            m_EventId = eventId;
            m_StepCount = stepCount;
            m_IntervalSeconds = intervalSeconds;
            m_RewardCoinPool = rewardCoinPool;
            m_JoinedUserCount = joinedUserCount;
            m_AllStepClearMinRate = minRate;
            m_AllStepClearMaxRate = maxRate;
        }

        public int EstimateUsersAtStep(int step)
        {
            int[] counts = CreateUserCounts(m_EventId);
            return counts[Mathf.Clamp(step, 0, counts.Length - 1)];
        }

        /// <summary>
        /// Creates the logical survivor count for every authored platform, including the starting
        /// platform at index zero. The round seed determines both the winners and the pace of elimination.
        /// </summary>
        public int[] CreateUserCounts(int seed)
        {
            int stepCount = Mathf.Max(1, m_StepCount);
            int joinedCount = Mathf.Max(1, m_JoinedUserCount);
            int finalCount = SelectFinalUserCount(seed, joinedCount);
            var result = new int[stepCount + 1];
            result[0] = joinedCount;
            result[stepCount] = finalCount;

            float decay = m_CrowdDecay > 0f ? m_CrowdDecay : 1.05f;
            float endWeight = Mathf.Exp(-decay);
            uint stepSeed = Mix(unchecked((uint)seed) ^ unchecked((uint)(m_EventId * 397)));
            int previous = joinedCount;
            for (int step = 1; step < stepCount; step++)
            {
                stepSeed = Mix(stepSeed);
                float offset = Mathf.Lerp(-StepJitter, StepJitter, (stepSeed >> 8) / 16777215f);
                float progress = (step + offset) / stepCount;
                float remaining = Mathf.InverseLerp(endWeight, 1f, Mathf.Exp(-decay * progress));
                int estimate = Mathf.RoundToInt(Mathf.Lerp(finalCount, joinedCount, remaining));
                int minimum = Mathf.Min(previous - 1, finalCount + stepCount - step);
                int maximum = Mathf.Max(finalCount, previous - 1);
                result[step] = Mathf.Clamp(estimate, minimum, maximum);
                previous = result[step];
            }

            return result;
        }

        public bool IsValidUserCounts(IReadOnlyList<int> counts)
        {
            if (counts == null || counts.Count != m_StepCount + 1 || counts[0] != m_JoinedUserCount)
                return false;
            int minFinal = GetMinimumFinalUserCount(m_JoinedUserCount);
            int maxFinal = GetMaximumFinalUserCount(m_JoinedUserCount, minFinal);
            if (counts[counts.Count - 1] < minFinal || counts[counts.Count - 1] > maxFinal) return false;
            for (int index = 1; index < counts.Count; index++)
                if (counts[index] <= 0 || counts[index] >= counts[index - 1]) return false;
            return true;
        }

        private int SelectFinalUserCount(int seed, int joinedCount)
        {
            int minFinal = GetMinimumFinalUserCount(joinedCount);
            int maxFinal = GetMaximumFinalUserCount(joinedCount, minFinal);
            uint hash = Mix(unchecked((uint)seed) ^ unchecked((uint)(m_EventId * 397)));
            return minFinal + (int)(hash % (uint)(maxFinal - minFinal + 1));
        }

        private int GetMinimumFinalUserCount(int joinedCount) => Mathf.Clamp(
            Mathf.RoundToInt(joinedCount * m_AllStepClearMinRate), 1, joinedCount);

        private int GetMaximumFinalUserCount(int joinedCount, int minimum) => Mathf.Clamp(
            Mathf.RoundToInt(joinedCount * m_AllStepClearMaxRate), minimum, joinedCount);

        private static uint Mix(uint value)
        {
            value += 0x9e3779b9u;
            value = (value ^ (value >> 16)) * 0x85ebca6bu;
            value = (value ^ (value >> 13)) * 0xc2b2ae35u;
            return value ^ (value >> 16);
        }

        internal void Validate()
        {
            if (m_EventId <= 0) throw new InvalidOperationException("Stage Challenge event ID must be positive.");
            if (m_StepCount <= 0) throw new InvalidOperationException("Stage Challenge step count must be positive.");
            if (m_IntervalSeconds <= 0) throw new InvalidOperationException("Stage Challenge interval must be positive.");
            if (m_RewardCoinPool <= 0) throw new InvalidOperationException("Stage Challenge prize pool must be positive.");
            if (m_JoinedUserCount <= 0) throw new InvalidOperationException("Stage Challenge player count must be positive.");
            if (m_AllStepClearMinRate < 0f || m_AllStepClearMaxRate > 1f ||
                m_AllStepClearMinRate > m_AllStepClearMaxRate)
                throw new InvalidOperationException("Stage Challenge clear-rate range is invalid.");
        }
    }

    /// <summary>Stage Challenge 的静态 UI 与规则配置；运行进度保存在活动模块存档中。</summary>
    [CreateAssetMenu(fileName = "StageChallengeActivityConfig",
        menuName = "GF/Activity/Stage Challenge/Config")]
    public sealed class StageChallengeActivityConfig : ScriptableObject
    {
        [SerializeField] private string m_ChallengeId = "stage_challenge_default";
        [SerializeField] private string m_DisplayName = "Stage Challenge";
        [SerializeField] private string m_EntryLabel = "Challenge.Title";
        [SerializeField, Min(0)] private int m_UnlockLevel = 40;
        [SerializeField] private bool m_EditorAlwaysOpen = true;
        [SerializeField] private int m_DefaultEventId = 2;
        [SerializeField] private Sprite m_EntryIcon;
        [SerializeField] private StageChallengeEventDefinition[] m_Events =
        {
            new StageChallengeEventDefinition(1, 7, 1200, 10000, 100, 0.04f, 0.06f),
            new StageChallengeEventDefinition(2, 5, 1800, 10000, 100, 0.06f, 0.07f)
        };

        public string ChallengeId => m_ChallengeId;
        public string DisplayName => m_DisplayName;
        public string EntryLabel => m_EntryLabel;
        public int UnlockLevel => m_UnlockLevel;
        public bool EditorAlwaysOpen => m_EditorAlwaysOpen;
        public Sprite EntryIcon => m_EntryIcon;

        public StageChallengeEventDefinition GetCurrentEvent()
        {
            StageChallengeEventDefinition configured = GetEvent(m_DefaultEventId);
            if (configured != null) return configured;
            return m_Events != null && m_Events.Length > 0 ? m_Events[0] : null;
        }

        public StageChallengeEventDefinition GetEvent(int eventId)
        {
            if (m_Events == null) return null;
            foreach (StageChallengeEventDefinition definition in m_Events)
                if (definition != null && definition.EventId == eventId) return definition;
            return null;
        }

        [SerializeField] private ActivityWeeklySchedule m_WeeklySchedule = new ActivityWeeklySchedule
        {
            Enabled = true,
            Windows = new[] { new ActivityWeeklyWindow(4, 0, 7, 0) }
        };
        [SerializeField] private ActivityContentSelection m_ContentSelection = new ActivityContentSelection();
        public ActivityContentSelection ContentSelection => m_ContentSelection;
        public ActivityWeeklySchedule WeeklySchedule => m_WeeklySchedule;
        public ActivityPeriod GetPeriod(DateTimeOffset now) =>
            m_WeeklySchedule.Resolve(now, DateTimeOffset.MinValue, DateTimeOffset.MaxValue);

        public bool IsOpenAt(DateTimeOffset utcNow)
        {
#if UNITY_EDITOR
            if (m_EditorAlwaysOpen) return true;
#endif
            return GetPeriod(utcNow).Contains(utcNow);
        }

        public DateTimeOffset GetWindowEndUtc(DateTimeOffset utcNow) => GetPeriod(utcNow).EndUtc;
        public DateTimeOffset? GetNextOpenStateChangeUtc(DateTimeOffset utcNow) => GetPeriod(utcNow).NextBoundaryUtc;
        public void ValidateConfiguration()
        {
            m_WeeklySchedule.Validate();
            m_ContentSelection.Validate(id => GetEvent(id) != null);
            ActivityContract.RequireId(m_ChallengeId, nameof(m_ChallengeId));
            if (string.IsNullOrWhiteSpace(m_DisplayName))
                throw new InvalidOperationException("Stage Challenge display name is required.");
            if (string.IsNullOrWhiteSpace(m_EntryLabel))
                throw new InvalidOperationException("Stage Challenge entry label is required.");
            if (m_UnlockLevel < 0) throw new InvalidOperationException("Unlock level cannot be negative.");
            if (m_Events == null || m_Events.Length == 0)
                throw new InvalidOperationException("Stage Challenge needs at least one event definition.");

            foreach (StageChallengeEventDefinition definition in m_Events)
            {
                if (definition == null) throw new InvalidOperationException("Stage Challenge contains a null event.");
                definition.Validate();
            }
            if (GetCurrentEvent() == null)
                throw new InvalidOperationException("Stage Challenge default event is not configured.");
        }
    }
}
