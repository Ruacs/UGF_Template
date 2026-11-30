using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lokas.Activities.Collector;
using Lokas.Activities.GridSearch;
using Lokas.Activities.Race;
using Lokas.Activities.SeasonPass;
using Lokas.Activities.StageChallenge;
using Lokas.Activities.WinStreak;
using UnityEngine;

namespace Lokas
{
    public partial class MainUIPanel
    {
        [SerializeField] private Sprite m_SeasonPassHomeToken;
        private CancellationTokenSource m_ActivityPopupLifetime;

        private void StartActivityPopups()
        {
            StopActivityPopups();
            m_ActivityPopupLifetime = new CancellationTokenSource();
            RunActivityPopupsAsync(m_ActivityPopupLifetime.Token).SuppressCancellationThrow().Forget(Debug.LogException);
        }

        private void StopActivityPopups()
        {
            if (m_ActivityPopupLifetime == null) return;
            m_ActivityPopupLifetime.Cancel();
            m_ActivityPopupLifetime.Dispose();
            m_ActivityPopupLifetime = null;
        }

        private async UniTask RunActivityPopupsAsync(CancellationToken token)
        {
            await UniTask.NextFrame(cancellationToken: token);
            var host = GameEntry.Activities;
            if (host == null) return;

            host.TryGetModule(RaceActivityModule.Id, out RaceActivityModule race);
            host.TryGetModule(WinStreakActivityModule.Id, out WinStreakActivityModule streak);
            host.TryGetModule(StageChallengeActivityModule.Id, out StageChallengeActivityModule challenge);
            host.TryGetModule(GridSearchActivityModule.Id, out GridSearchActivityModule grid);
            host.TryGetModule(CollectorActivityModule.Id, out CollectorActivityModule collection);
            host.TryGetModule(SeasonPassActivityModule.Id, out SeasonPassActivityModule pass);

            await PresentActivityProgressAsync(pass, collection, grid, token);

            if (challenge?.GetSnapshot()?.HasPendingProgress == true)
                await OpenActivityPopupAsync(challenge.OpenPendingProgressAsync, token);
            if (race?.HasPendingResult == true)
                await OpenActivityPopupAsync(race.OpenPendingResultAsync, token);
            if (streak?.HasPendingHomeCheckpoint == true)
                await OpenActivityPopupAsync(streak.OpenPendingHomeCheckpointAsync, token);
            if (grid?.HasPendingEnd == true)
                await OpenActivityPopupAsync(grid.OpenPendingEndAsync, token);
            if (challenge?.HasPendingEnd == true)
                await OpenActivityPopupAsync(challenge.OpenPendingEndAsync, token);
            if (streak?.HasPendingEnd == true)
                await OpenActivityPopupAsync(streak.OpenPendingEndAsync, token);
            if (pass?.HasPendingEnd == true)
                await OpenActivityPopupAsync(pass.OpenPendingEndAsync, token);

            if (race != null) await OpenActivityPopupAsync(race.TryOpenStartAsync, token);
            if (streak != null) await OpenActivityPopupAsync(streak.TryOpenStartAsync, token);
            if (challenge != null) await OpenActivityPopupAsync(challenge.TryOpenStartAsync, token);
            if (grid != null) await OpenActivityPopupAsync(grid.TryOpenStartAsync, token);
            if (collection != null) await OpenActivityPopupAsync(collection.TryOpenStartAsync, token);
            if (pass != null) await OpenActivityPopupAsync(pass.TryOpenStartAsync, token);
        }

        private async UniTask PresentActivityProgressAsync(SeasonPassActivityModule pass,
            CollectorActivityModule collection, GridSearchActivityModule grid, CancellationToken token)
        {
            if (pass != null)
            {
                var pending = pass.GetPendingHomeKeys();
                if (await PlayProgressFlightAsync(SeasonPassActivityModule.Id, m_SeasonPassHomeToken, pending.Count, token))
                    pass.CompleteHomeKeyFlight(pending.Count, pending.Charge, pending.Revision);
            }

            if (collection != null)
            {
                var pending = collection.GetPendingHomeCollection();
                if (await PlayProgressFlightAsync(CollectorActivityModule.Id, collection.Config.CollectibleIcon, pending.Count, token))
                    await collection.CompleteHomeCollectionAsync(pending.Count, pending.Revision);
            }

            if (grid != null)
            {
                var pending = grid.GetPendingHomePickaxes();
                if (await PlayProgressFlightAsync(GridSearchActivityModule.Id, grid.Config.PickaxeIcon, pending.Count, token))
                    grid.CompleteHomePickaxeFlight(pending.Count, pending.Revision);
            }
        }

        private async UniTask<bool> PlayProgressFlightAsync(string moduleId, Sprite icon, long count, CancellationToken token)
        {
            if (count <= 0) return false;
            await WaitForActivityHomeAsync(token);
            var anchor = m_ActivityEntryLauncher?.GetRewardAnchor(moduleId);
            if (anchor == null || icon == null) return true;

            var canvas = anchor.GetComponentInParent<Canvas>()?.rootCanvas;
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 destination = RectTransformUtility.WorldToScreenPoint(camera, anchor.TransformPoint(anchor.rect.center));
            return await RewardFlightUIPanel.PlayRewardAsync(RewardFlightKind.Collector, new RewardFlightRequest
            {
                Source = this,
                Sprite = icon,
                Amount = count,
                Start = new Vector2(Screen.width, Screen.height) * .5f,
                End = destination
            }, token);
        }

        private UniTask WaitForActivityHomeAsync(CancellationToken token) =>
            UniTask.WaitUntil(() => Available && UIForm.UIGroup.CurrentUIForm == UIForm &&
                GameEntry.UI.GetUIGroup("Dialog")?.CurrentUIForm == null, cancellationToken: token);

        private async UniTask OpenActivityPopupAsync(
            Func<CancellationToken, UniTask<ActivityUiOpenResult>> open, CancellationToken token)
        {
            var ui = GameEntry.UI;
            await WaitForActivityHomeAsync(token);
            var result = await open(token);
            if (result.Handle.IsValid)
            {
                int serial = result.Handle.SerialId;
                using (token.Register(() =>
                {
                    if (result.Status == ActivityUiOpenStatus.Opened &&
                        (ui.IsLoadingUIForm(serial) || ui.HasUIForm(serial)))
                        ui.CloseUIForm(serial);
                }))
                {
                    await UniTask.WaitWhile(() => ui.IsLoadingUIForm(serial) || ui.HasUIForm(serial),
                        cancellationToken: token);
                }
            }
        }
    }
}
