using System;
using System.Collections.Generic;
using ConfigSO;
using UnityEngine;

namespace Lokas
{
    /// <summary>一套每日任务，仅引用 N 个任务。积分与礼盒由游戏侧每日业务管理。</summary>
    [CreateAssetMenu(fileName = "TaskGroup", menuName = "GF/Common/Tasks/Group")]
    public sealed class TaskGroupSO : IdOnlyConfigSO
    {
        [SerializeField, HideInInspector] private string m_GroupId = Guid.NewGuid().ToString("N");
        [Tooltip("本套任务，数组顺序即面板中的任务顺序；每个任务各自显示一行。")]
        [SerializeField] private TaskDataSO[] m_Tasks = Array.Empty<TaskDataSO>();

        public string GroupId => m_GroupId;
        public IReadOnlyList<TaskDataSO> Tasks => m_Tasks ?? Array.Empty<TaskDataSO>();

        public IReadOnlyList<TaskRawData> LoadTasks()
        {
            if (Tasks.Count == 0) throw new InvalidOperationException($"Task group '{name}' has no tasks.");
            var result = new List<TaskRawData>();
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (var task in Tasks)
            {
                if (task == null) throw new InvalidOperationException($"Task group '{name}' has a missing task.");
                if (string.IsNullOrWhiteSpace(task.taskId) || !unique.Add(task.taskId))
                    throw new InvalidOperationException($"Task group '{name}' has an empty or duplicate task ID: '{task.taskId}'.");
                if (task.taskType != TaskType.Daily)
                    throw new InvalidOperationException($"Task '{task.name}' in daily group '{name}' must use Daily type.");
                result.Add(task.ToRawData());
            }
            return result;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            // 资产 GUID 本身不变；将它记入运行数据，重复资产也会获得各自的稳定选择 ID。
            string path = UnityEditor.AssetDatabase.GetAssetPath(this);
            string guid = string.IsNullOrEmpty(path) ? null : UnityEditor.AssetDatabase.AssetPathToGUID(path);
            if (!string.IsNullOrEmpty(guid) && m_GroupId != guid)
            {
                m_GroupId = guid;
                UnityEditor.EditorUtility.SetDirty(this);
            }
        }
#endif
    }
}
