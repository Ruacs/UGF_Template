using System;
using System.Collections.Generic;
using Ads;
using Cysharp.Threading.Tasks;
using GameFramework.Event;
using Lokas;
using UnityEngine;
using UnityGameFramework.Runtime;
using GameEntry = Lokas.GameEntry;

public class TaskComponent : GameFrameworkComponent
{
    public enum DataSourceMode { ScriptableObject, Json, Remote, Custom }

    [SerializeField] private DataSourceMode _dataSourceMode = DataSourceMode.ScriptableObject;
    [SerializeField] private TaskSOProvider _soProvider;
    [SerializeField] private string _jsonRelativePath = "Tasks/task_config.json";
    [SerializeField] private string _remoteApiUrl;

    public ITaskDataProvider CustomProvider { get; set; }
    public DailyTaskService Daily { get; private set; }
    public bool IsInitialized { get; private set; }
    public event Action Initialized;
    public bool IsUnlocked => IsInitialized &&
        GameEntry.SubGames.Get(GameEntry.GameManager.PrimaryGameMode) is { } game &&
        game.DisplayLevel >= AdsServerConfig.Common.TaskUnlockLevel;

    internal async UniTask StartAfterPreload()
    {
        var provider = _dataSourceMode switch
        {
            DataSourceMode.ScriptableObject => _soProvider != null
                ? (ITaskDataProvider)_soProvider : throw new InvalidOperationException("TaskSOProvider is missing."),
            DataSourceMode.Json => new TaskJsonProvider(_jsonRelativePath),
            DataSourceMode.Remote => new TaskRemoteProvider(_remoteApiUrl),
            DataSourceMode.Custom => CustomProvider ?? throw new InvalidOperationException("Custom task provider is missing."),
            _ => throw new InvalidOperationException("Unsupported task data source.")
        };
        var store = GameEntry.SaveData.Store;
        var save = new DailyTaskSaveData();
        store.Register(save);
        Daily = new DailyTaskService(save, GameEntry.CustomConfig.RewardConfig);
        var cancellationToken = this.GetCancellationTokenOnDestroy();
        await Daily.Tasks.InitializeAsync(provider, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        Daily.Tasks.TaskClaimed += OnTaskCompleted;
        GameEntry.Event.Subscribe(LevelPassedEventArgs.EventId, OnLevelPassed);
        GameEntry.Event.Subscribe(ItemUsedEventArgs.EventId, OnItemUsed);
        GameEntry.Event.Subscribe(TileEliminatedEventArgs.EventId, OnTileEliminated);
        IsInitialized = true;
        Initialized?.Invoke();
    }

    private void Update()
    {
        if (IsInitialized) Daily.Tasks.Tick(Time.unscaledDeltaTime);
    }

    public void CheckDailyRefresh()
    {
        if (IsInitialized) Daily.Tasks.CheckAndResetIfNewDay();
    }

    public void BroadcastEvent(string eventId, object data)
    {
        if (IsUnlocked) Daily.Tasks.BroadcastEvent(eventId, data);
    }

    public TaskInstance GetTask(string taskId) => Daily.Tasks.GetTask(taskId);
    public IEnumerable<TaskInstance> GetByStatus(TaskStatus status) => Daily.Tasks.GetByStatus(status);

    public void ResetAllTasks()
    {
        if (IsInitialized) Daily.Tasks.ResetAllTasks();
    }

    private void OnLevelPassed(object sender, GameEventArgs args) =>
        BroadcastEvent(PassLevelCondition.EventId, ((LevelPassedEventArgs)args).levelId);

    private void OnItemUsed(object sender, GameEventArgs args)
    {
        var item = (ItemUsedEventArgs)args;
        BroadcastEvent(UseItemCondition.EventId, (item.itemId, item.count));
    }

    private void OnTileEliminated(object sender, GameEventArgs args)
    {
        var tile = (TileEliminatedEventArgs)args;
        BroadcastEvent(EliminateTileCondition.EventId, (tile.tileId, tile.count));
    }

    private void OnTaskCompleted(string taskId) => GameEntry.Event.Fire(this, TaskClaimedEventArgs.Create(taskId));

    private void OnApplicationFocus(bool focused)
    {
        if (focused) CheckDailyRefresh();
    }

    private void OnDestroy()
    {
        if (!IsInitialized) return;
        Daily.Tasks.TaskClaimed -= OnTaskCompleted;
        // BaseComponent 可能先于本组件销毁，并已清空 GF 事件池。
        var events = GameEntry.Event;
        if (events == null) return;
        if (events.Check(LevelPassedEventArgs.EventId, OnLevelPassed))
            events.Unsubscribe(LevelPassedEventArgs.EventId, OnLevelPassed);
        if (events.Check(ItemUsedEventArgs.EventId, OnItemUsed))
            events.Unsubscribe(ItemUsedEventArgs.EventId, OnItemUsed);
        if (events.Check(TileEliminatedEventArgs.EventId, OnTileEliminated))
            events.Unsubscribe(TileEliminatedEventArgs.EventId, OnTileEliminated);
    }
}
