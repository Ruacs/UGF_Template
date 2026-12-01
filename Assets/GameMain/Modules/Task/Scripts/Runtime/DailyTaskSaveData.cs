using System;
using System.Collections.Generic;
using GameFramework;
using GameFramework.Setting;
using UnityEngine;

namespace Lokas
{
    public sealed class DailyTaskSaveData : IGameSaveData, ITaskProgressStorage
    {
        public const string SaveKey = "task_progress";
        private const string SettingKey = "JsonData_" + SaveKey;

        [Serializable]
        private sealed class State
        {
            public string periodId = Guid.NewGuid().ToString("N");
            public TaskSaveWrapper progress = new();
            public int points;
            public List<string> settledTasks = new();
            public List<int> claimedThresholds = new();
        }

        [Serializable]
        private sealed class StoredValue { public string value; }

        private readonly Func<string> _read;
        private readonly Action<string> _write;
        private State _state = new();

        public DailyTaskSaveData() : this(ReadSetting, WriteSetting) { }

        public DailyTaskSaveData(Func<string> read, Action<string> write)
        {
            _read = read ?? throw new ArgumentNullException(nameof(read));
            _write = write ?? throw new ArgumentNullException(nameof(write));
        }

        public int Points => _state.points;

        public void Load()
        {
            string json = _read();
            if (string.IsNullOrEmpty(json)) return;
            // 旧存档只有任务记录，没有任务组、日期或积分余额。
            if (!json.Contains("\"progress\""))
            {
                _state = new State { progress = JsonUtility.FromJson<TaskSaveWrapper>(json) };
                return;
            }

            _state = JsonUtility.FromJson<State>(json);
            if (_state.points < 0 || string.IsNullOrEmpty(_state.periodId))
                throw new InvalidOperationException("Invalid daily task save.");
        }

        public void Save() => _write(JsonUtility.ToJson(_state));

        public TaskSaveWrapper LoadProgress() =>
            JsonUtility.FromJson<TaskSaveWrapper>(JsonUtility.ToJson(_state.progress));

        public void SaveProgress(TaskSaveWrapper progress, bool resetPeriod)
        {
            bool nextPeriod = resetPeriod || progress.dailyGroupDate != _state.progress.dailyGroupDate ||
                progress.dailyGroupId != _state.progress.dailyGroupId;
            var next = nextPeriod ? new State() : CopyState();
            foreach (var record in progress.records)
            {
                if (record.status != (int)TaskStatus.Claimed || next.settledTasks.Contains(record.taskId)) continue;
                next.points = checked(next.points + record.awardedPoints);
                next.settledTasks.Add(record.taskId);
            }
            next.progress = progress;
            Commit(next);
        }

        internal bool IsChestClaimed(int threshold) => _state.claimedThresholds.Contains(threshold);
        internal string GetChestGrantId(int threshold) => $"task:{_state.periodId}:{threshold}";

        internal void MarkChestClaimed(int threshold)
        {
            var next = CopyState();
            next.claimedThresholds.Add(threshold);
            Commit(next);
        }

        private State CopyState() => JsonUtility.FromJson<State>(JsonUtility.ToJson(_state));

        private void Commit(State next)
        {
            _write(JsonUtility.ToJson(next));
            _state = next;
        }

        private static string ReadSetting()
        {
            string value = PlayerPrefsManager.GetString(SettingKey, string.Empty);
            return string.IsNullOrEmpty(value) ? string.Empty : JsonUtility.FromJson<StoredValue>(value).value;
        }

        private static void WriteSetting(string json)
        {
            string previous = PlayerPrefsManager.GetString(SettingKey, string.Empty);
            PlayerPrefsManager.SetString(SettingKey, JsonUtility.ToJson(new StoredValue { value = json }));
            if (GameFrameworkEntry.GetModule<ISettingManager>().Save()) return;

            PlayerPrefsManager.SetString(SettingKey, previous);
            throw new InvalidOperationException("Daily task progress could not be saved.");
        }
    }
}
