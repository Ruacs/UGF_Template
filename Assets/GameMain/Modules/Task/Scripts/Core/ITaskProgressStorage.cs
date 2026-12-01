namespace Lokas
{
    /// <summary>宿主统一提交任务快照与积分结算；任务核心不依赖具体存档或礼盒。</summary>
    public interface ITaskProgressStorage
    {
        TaskSaveWrapper LoadProgress();
        void SaveProgress(TaskSaveWrapper progress, bool resetPeriod);
    }
}
