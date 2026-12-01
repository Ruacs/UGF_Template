using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    public sealed class DailyTaskRow : MonoBehaviour
    {
        [SerializeField] private TMP_Text m_Title;
        [SerializeField] private TMP_Text m_Points;
        [SerializeField] private TMP_Text m_Progress;
        [SerializeField] private Image m_ProgressFill;
        [SerializeField] private GameObject[] m_CompletedBackgrounds;
        [SerializeField] private GameObject m_CompletedMark;
        [SerializeField] private GameObject m_PointsRoot;

        public void Bind(TaskInstance task)
        {
            var localization = GameEntry.Localization;
            var title = string.IsNullOrWhiteSpace(task.RawData.title) ? task.RawData.description : task.RawData.title;
            if (string.IsNullOrWhiteSpace(title)) title = task.RawData.taskId;
            m_Title.text = localization.HasRawString(title) ? localization.GetString(title, task.TargetCount) : title;
            m_Points.text = $"+{task.RawData.rewardPoints}";

            bool done = task.Status == TaskStatus.Claimed;
            m_Progress.text = done ? localization.GetString(LocalizationKeys.Task_Done)
                : task.Status == TaskStatus.Locked ? localization.GetString(LocalizationKeys.Task_Locked)
                : $"{task.CurrentCount} / {task.TargetCount}";
            m_ProgressFill.fillAmount = done ? 1 : task.TotalProgress;
            foreach (var background in m_CompletedBackgrounds) background.SetActive(done);
            m_CompletedMark.SetActive(done);
            m_PointsRoot.SetActive(!done);
        }
    }
}
