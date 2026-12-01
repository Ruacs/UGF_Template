using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;

namespace Lokas.Editor.Tests
{
    public sealed class DailyTaskTests
    {
        private const string TaskAssets = "Assets/GameMain/Modules/Task/ScriptableObjects/";
        private const string FirstPassTask = "Task_pass_level_1";
        private const string SecondPassTask = "Task_pass_level_2";

        private string _json;
        private DateTime _today;
        private bool _failSave;
        private TaskSOProvider _pool;
        private TaskGroupSO _passGroup;

        [SetUp]
        public void SetUp()
        {
            _today = new DateTime(2026, 1, 15);
            _json = null;
            _failSave = false;
            _pool = AssetDatabase.LoadAssetAtPath<TaskSOProvider>(TaskAssets + "Pools/TaskSOProvider.asset");
            _passGroup = AssetDatabase.LoadAssetAtPath<TaskGroupSO>(TaskAssets + "Groups/TaskGroup_PassLevels.asset");
            Assert.That(_pool, Is.Not.Null);
            Assert.That(_passGroup, Is.Not.Null);
        }

        [Test]
        public void ThreeConfiguredGroupsStaySelectedOnTheSameDayAndRotateNextDay()
        {
            var groupIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in new[] { "PassLevels", "ClearTiles", "UseItems" })
            {
                var group = AssetDatabase.LoadAssetAtPath<TaskGroupSO>(TaskAssets + "Groups/TaskGroup_" + name + ".asset");
                Assert.That(group, Is.Not.Null);
                Assert.That(groupIds.Add(group.GroupId), Is.True);
                var selection = _pool.SelectForDay(_today, group.GroupId, "2026-01-15");
                Assert.That(selection.GroupId, Is.EqualTo(group.GroupId));
                Assert.That(selection.Tasks.Count, Is.EqualTo(3));
                Assert.That(_pool.SelectForDay(_today.AddDays(-1), group.GroupId, "2026-01-15").GroupId,
                    Is.EqualTo(group.GroupId));
                Assert.That(_pool.SelectForDay(_today.AddDays(1), group.GroupId, "2026-01-15").GroupId,
                    Is.Not.EqualTo(group.GroupId));
            }
        }

        [Test]
        public void CompletionAwardsPointsOnceAndTheSameEventDoesNotAdvanceTheNextTask()
        {
            var (manager, save) = StartPassGroup();
            PassLevels(manager, 4);
            Assert.That(save.Points, Is.Zero);
            Assert.That(manager.GetTask(SecondPassTask).Status, Is.EqualTo(TaskStatus.Locked));

            PassLevels(manager, 1);
            Assert.That(save.Points, Is.EqualTo(5));
            Assert.That(manager.GetTask(FirstPassTask).Status, Is.EqualTo(TaskStatus.Claimed));
            Assert.That(manager.GetTask(SecondPassTask).CurrentCount, Is.Zero);
            PassLevels(manager, 1);

            var (reloaded, reloadedSave) = Reload();
            Assert.That(reloadedSave.Points, Is.EqualTo(5));
            Assert.That(reloaded.GetTask(SecondPassTask).CurrentCount, Is.EqualTo(1));
            PassLevels(reloaded, 9);
            Assert.That(reloadedSave.Points, Is.EqualTo(15));
        }

        [Test]
        public void NewDayRotatesBeforeApplyingEventsAndClearsPreviousPoints()
        {
            var (manager, save) = StartPassGroup();
            PassLevels(manager, 5);
            Assert.That(save.Points, Is.EqualTo(5));

            _today = _today.AddDays(1);
            PassLevels(manager, 1);

            Assert.That(manager.DailyGroupId, Is.Not.EqualTo(_passGroup.GroupId));
            Assert.That(save.Points, Is.Zero);
            Assert.That(manager.GetTask(FirstPassTask), Is.Null);
        }

        [Test]
        public void SaveFailureRetainsOneSettlementForTheNextSuccessfulWrite()
        {
            var (manager, save) = StartPassGroup();
            PassLevels(manager, 4);
            int completions = 0;
            manager.TaskClaimed += _ => completions++;

            _failSave = true;
            Assert.Throws<InvalidOperationException>(() => PassLevels(manager, 1));
            Assert.That(save.Points, Is.Zero);
            Assert.That(completions, Is.Zero);

            _failSave = false;
            manager.Flush();
            manager.Flush();
            Assert.That(save.Points, Is.EqualTo(5));
            Assert.That(completions, Is.EqualTo(1));
        }

        private (TaskManager manager, DailyTaskSaveData save) StartPassGroup()
        {
            NewSave().SaveProgress(new TaskSaveWrapper
            {
                dailyGroupId = _passGroup.GroupId,
                dailyGroupDate = "2026-01-15"
            }, true);
            return Reload();
        }

        private (TaskManager, DailyTaskSaveData) Reload()
        {
            var save = NewSave();
            save.Load();
            var manager = new TaskManager(save, () => _today);
            manager.InitializeAsync(_pool).GetAwaiter().GetResult();
            return (manager, save);
        }

        private DailyTaskSaveData NewSave() => new(() => _json, value =>
        {
            if (_failSave) throw new InvalidOperationException("Test write failed.");
            _json = value;
        });

        private static void PassLevels(TaskManager manager, int count)
        {
            for (int i = 0; i < count; i++)
                manager.BroadcastEvent(PassLevelCondition.EventId, "level_1");
        }
    }
}
