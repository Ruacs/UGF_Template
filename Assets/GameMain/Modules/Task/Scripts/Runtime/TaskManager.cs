using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lokas;

/// <summary>任务核心：条件进度、依赖、任务组选择与完成积分记录。不管理积分余额或礼盒。</summary>
public class TaskManager
{
    private readonly ITaskProgressStorage _storage;
    private readonly Func<DateTime> _today;
    private readonly List<string> _pendingCompletions = new();
    private Dictionary<string, TaskInstance> _tasks = new(StringComparer.Ordinal);
    private ITaskDailyDataProvider _dailyProvider;
    private DateTime _lastResetDate;
    private bool _initialized;
    private bool _dirty;
    private bool _pendingReset;
    private float _elapsed;
    public string DailyGroupId { get; private set; }
    public string DailyGroupDate { get; private set; }
    public IReadOnlyDictionary<string, TaskInstance> AllTasks => _tasks;
    public event Action Changed;
    public event Action Reset;
    public event Action<string> TaskClaimed;

    public TaskManager(ITaskProgressStorage storage, Func<DateTime> today = null)
    {
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        _today = today ?? (() => DateTime.Today);
    }

    public async UniTask InitializeAsync(ITaskDataProvider provider, CancellationToken cancellationToken = default)
    {
        if (_initialized) throw new InvalidOperationException("Task manager is already initialized.");
        if (provider == null) throw new ArgumentNullException(nameof(provider));
        var saved = _storage.LoadProgress() ?? new TaskSaveWrapper();
        _dailyProvider = provider as ITaskDailyDataProvider;
        TaskDailySelection selection = _dailyProvider?.SelectForDay(_today().Date, saved.dailyGroupId, saved.dailyGroupDate);
        var rawList = selection != null ? selection.Tasks : await provider.LoadAllTasksAsync();
        cancellationToken.ThrowIfCancellationRequested();
        var tasks = BuildTasks(rawList);
        bool restore = selection == null || (saved.dailyGroupId == selection.GroupId && saved.dailyGroupDate == FormatDate(selection.Date));
        if (restore)
            foreach (var record in saved.records ?? new List<TaskSaveRecord>())
                if (record != null && record.taskId != null && tasks.TryGetValue(record.taskId, out var task)) task.RestoreFromSave(record);
        _tasks = tasks;
        DailyGroupId = selection?.GroupId ?? saved.dailyGroupId ?? "default";
        DailyGroupDate = selection != null ? FormatDate(selection.Date) : saved.dailyGroupDate;
        DateTime.TryParseExact(DailyGroupDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _lastResetDate);
        _initialized = true;
        if (selection == null && _lastResetDate < _today().Date) ResetTasks(true);
        else CommitAndNotify(!restore, false);
    }

    private static Dictionary<string, TaskInstance> BuildTasks(IReadOnlyList<TaskRawData> rawList)
    {
        if (rawList == null) throw new InvalidOperationException("Task provider returned a null task list.");
        var tasks = new Dictionary<string, TaskInstance>(StringComparer.Ordinal);
        foreach (var raw in rawList)
        {
            if (raw == null || string.IsNullOrWhiteSpace(raw.taskId) || tasks.ContainsKey(raw.taskId))
                throw new InvalidOperationException("Task IDs must be present and unique.");
            if (raw.conditions == null || raw.conditions.Length == 0 || raw.conditions.Any(c => c == null || c.requiredCount <= 0))
                throw new InvalidOperationException($"Task '{raw.taskId}' requires positive condition targets.");
            if (raw.rewardPoints < 0) throw new InvalidOperationException($"Task '{raw.taskId}' has negative points.");
            tasks.Add(raw.taskId, new TaskInstance(raw, raw.conditions.Select(TaskConditionFactory.Create).ToList()));
        }
        ValidatePrerequisites(tasks);
        return tasks;
    }

    public void Tick(float dt)
    {
        if (!_initialized) return;
        _elapsed += Math.Max(0, dt);
        if (_elapsed < 1f) return;
        CheckAndResetIfNewDay();
        Flush();
        _elapsed = 0;
    }

    public void BroadcastEvent(string eventId, object data)
    {
        if (!_initialized || string.IsNullOrWhiteSpace(eventId)) return;
        CheckAndResetIfNewDay();
        bool changed = false;
        // 同一事实只推进事件开始时已进行中的任务，后续依赖从下一条事实开始。
        foreach (var task in _tasks.Values.Where(t => t.Status == TaskStatus.InProgress).ToArray())
            changed |= task.HandleEvent(eventId, data);
        if (changed) CommitAndNotify(false, false);
    }

    private void CommitAndNotify(bool resetPeriod, bool notifyReset)
    {
        if (resetPeriod) _pendingCompletions.Clear();
        for (int pass = 0; pass <= _tasks.Count; pass++)
        {
            bool changed = false;
            foreach (var task in _tasks.Values)
            {
                if (task.Status == TaskStatus.Locked && task.IsPrerequisiteSatisfied(_tasks)) { task.Unlock(); changed = true; }
                if (task.Status == TaskStatus.Available && task.Start()) changed = true;
                if (task.SettlePoints()) { _pendingCompletions.Add(task.RawData.taskId); changed = true; }
            }
            if (!changed) break;
        }
        _dirty = true;
        _pendingReset |= resetPeriod;
        SaveAndNotify(notifyReset);
    }

    private void SaveAndNotify(bool notifyReset)
    {
        // 保存失败时保留完成通知，等同一份结算快照成功写入后再发送。
        _storage.SaveProgress(Snapshot(), _pendingReset);
        _dirty = false;
        _pendingReset = false;
        var completed = _pendingCompletions.ToArray();
        _pendingCompletions.Clear();
        if (notifyReset) Reset?.Invoke();
        foreach (string id in completed) TaskClaimed?.Invoke(id);
        Changed?.Invoke();
    }

    private TaskSaveWrapper Snapshot() => new TaskSaveWrapper
    {
        dailyGroupId = DailyGroupId,
        dailyGroupDate = DailyGroupDate,
        records = _tasks.Values.Select(t => t.ToSaveRecord()).ToList()
    };

    public void Flush()
    {
        if (!_initialized || !_dirty) return;
        SaveAndNotify(false);
    }

    public bool CheckAndResetIfNewDay()
    {
        if (!_initialized || _lastResetDate >= _today().Date) return false;
        if (_dailyProvider == null) ResetTasks(true);
        else
        {
            var selection = _dailyProvider.SelectForDay(_today().Date, DailyGroupId, DailyGroupDate);
            ApplyDailySelection(selection);
        }
        return true;
    }

    private void ApplyDailySelection(TaskDailySelection selection)
    {
        var tasks = BuildTasks(selection.Tasks);
        _tasks = tasks;
        DailyGroupId = selection.GroupId;
        DailyGroupDate = FormatDate(selection.Date);
        _lastResetDate = selection.Date;
        CommitAndNotify(true, true);
    }

    public void ResetAllTasks() { if (_initialized) ResetTasks(false); }
    private void ResetTasks(bool dailyOnly)
    {
        foreach (var task in _tasks.Values)
            if (!dailyOnly || string.Equals(task.RawData.taskType, "daily", StringComparison.OrdinalIgnoreCase)) task.ResetToInitial();
        _lastResetDate = _today().Date > _lastResetDate ? _today().Date : _lastResetDate;
        DailyGroupDate = FormatDate(_lastResetDate);
        CommitAndNotify(true, true);
    }

    private static string FormatDate(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public TaskInstance GetTask(string id) => id != null && _tasks.TryGetValue(id, out var task) ? task : null;
    public IEnumerable<TaskInstance> GetByStatus(TaskStatus status) => _tasks.Values.Where(t => t.Status == status);

    private static void ValidatePrerequisites(Dictionary<string, TaskInstance> tasks)
    {
        var visiting = new HashSet<string>();
        var visited = new HashSet<string>();
        void Visit(string id)
        {
            if (visited.Contains(id)) return;
            if (!visiting.Add(id)) throw new InvalidOperationException($"Circular task prerequisite: '{id}'.");
            foreach (string prerequisite in tasks[id].RawData.prerequisiteIds ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(prerequisite) || !tasks.ContainsKey(prerequisite))
                    throw new InvalidOperationException($"Task '{id}' references missing prerequisite '{prerequisite}'.");
                Visit(prerequisite);
            }
            visiting.Remove(id);
            visited.Add(id);
        }
        foreach (string id in tasks.Keys) Visit(id);
    }
}
