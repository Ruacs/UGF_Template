using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.Race.UI
{
    /// <summary>全员按实际进度移动；前三名冲线或超时后，等待进度动画完成再结算。</summary>
    public sealed class RaceMainUIPanel : UGuiForm
    {
        [SerializeField] private RaceActivityModule m_Module;
        [SerializeField] private TMP_Text m_Countdown;
        [SerializeField] private TMP_Text m_GoalDescription;
        [SerializeField] private Button m_DetailsButton;
        [SerializeField] private Button m_CloseButton;
        [SerializeField] private RewardChestView[] m_RewardChests;
        private int m_BoundRewardEventId;
        [SerializeField] private RaceLaneView[] m_Lanes;
        [SerializeField] private RaceTrackUvScroll[] m_TrackUvScrollers;
        [SerializeField] private int m_PlayerLaneIndex = 2;
        private CancellationTokenSource m_OpenCancellation;
        private int m_ResultSerialId = -1;
        private bool m_HasRequestedResult;
        private float m_NextRefreshAt;
        private Tween m_OpeningTween;
        private bool m_IsCovered;
        private bool m_TrackIntroPending;
        private int? m_HoofbeatSerial;
        private int m_LastPresentedRank;
        private float m_NextPassSoundAt;
        private float m_NextOpponentFinishSoundAt;
        private RaceSnapshot m_Snapshot;
        private int m_PresentationRevision = -1;

        protected override void OnCover()
        {
            base.OnCover();
            m_IsCovered = true;
            HideRewardPreviews();
            StopHoofbeatAudio();
        }

        protected override void OnReveal()
        {
            base.OnReveal();
            m_IsCovered = false;
            m_PresentationRevision = -1;
        }

        protected override Tween OnOpenUIAnimation()
        {
            m_OpeningTween = base.OnOpenUIAnimation();
            return m_OpeningTween;
        }

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);

            InitializeLanes();
            if (m_DetailsButton != null) m_DetailsButton.AddSafeClickWithSound(OnClickDetails);
            if (m_CloseButton != null) m_CloseButton.AddSafeClickWithSound(OnClickClose, SoundId.SFX_UI_Close);
        }

        protected override void OnOpen(object userData)
        {
            base.OnOpen(userData);
            var trackArguments = (userData as ActivityPageUserData)?.Request.Arguments as RaceTrackPageArguments;
            m_OpenCancellation = trackArguments?.OwnerLifetime.CanBeCanceled == true
                ? CancellationTokenSource.CreateLinkedTokenSource(trackArguments.OwnerLifetime)
                : new CancellationTokenSource();
            m_ResultSerialId = -1;
            if (m_OpenCancellation.IsCancellationRequested) { Close(false); return; }
            m_HasRequestedResult = false;
            m_IsCovered = false;
            m_TrackIntroPending = true;
            ResetTrackUvScroll();
            m_LastPresentedRank = 0;
            m_NextPassSoundAt = m_NextOpponentFinishSoundAt = 0f;
            StopHoofbeatAudio();
            if (m_Lanes != null)
                foreach (var lane in m_Lanes) if (lane != null) lane.ResetProgressPresentation();
            m_Module = ExtractModule(userData);
            if (m_Module != null) m_Module.StateChanged += Refresh;
            BindRewards();
            Refresh();
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            m_TrackIntroPending = false;
            ResetTrackUvScroll();
            HideRewardPreviews();
            StopHoofbeatAudio();
            m_OpenCancellation?.Cancel();
            CloseOwnedResult();
            m_OpenCancellation?.Dispose();
            m_OpenCancellation = null;
            if (m_Module != null) m_Module.StateChanged -= Refresh;
            m_Module = null;
            m_Snapshot = null;
            base.OnClose(isShutdown, userData);
        }

        private void Update()
        {
            if (m_Module == null || m_OpenCancellation == null || m_OpenCancellation.IsCancellationRequested)
            {
                StopHoofbeatAudio();
                if (m_OpenCancellation?.IsCancellationRequested == true && Available) Close(false);
                return;
            }
            if (Time.unscaledTime >= m_NextRefreshAt)
            {
                m_NextRefreshAt = Time.unscaledTime + 1f;
                if (!m_Module.IsOpen && !m_Module.HasPendingResult && !m_HasRequestedResult) { if (Available) Close(); return; }
                Refresh();
            }
            if (!CanShowFinish() || (m_OpeningTween != null && m_OpeningTween.IsActive() && !m_OpeningTween.IsComplete())) return;
            if (m_TrackIntroPending)
            {
                m_TrackIntroPending = false;
                GameEntry.Sound?.PlayUISound(SoundId.SFX_Race_StartHorn);
            }
            bool complete = true;
            bool moving = false;
            bool playerMoving = false;
            int crossed = 0;
            if (m_Lanes != null)
                for (int index = 0; index < m_Lanes.Length; index++)
                {
                    RaceLaneView lane = m_Lanes[index];
                    if (lane == null || !lane.gameObject.activeSelf) continue;
                    float previous = lane.PresentedProgress;
                    moving |= !lane.IsProgressAnimationComplete;
                    bool previouslyCrossed = lane.HasCrossedFinish;
                    lane.AdvanceProgressAnimation(Time.unscaledDeltaTime);
                    if (index == m_PlayerLaneIndex)
                    {
                        bool moved = lane.PresentedProgress > previous;
                        playerMoving = moved;
                        if (!previouslyCrossed && lane.HasCrossedFinish)
                            GameEntry.Sound?.PlayUISound(SoundId.SFX_Race_Finish);
                    }
                    else if (!previouslyCrossed && lane.HasCrossedFinish && Time.unscaledTime >= m_NextOpponentFinishSoundAt)
                    {
                        GameEntry.Sound?.PlayUISound(SoundId.SFX_Race_Finish);
                        m_NextOpponentFinishSoundAt = Time.unscaledTime + .25f;
                    }
                    m_Module.SetPresentedProgress(GetRacerIdForLane(index), lane.PresentedProgress);
                    complete &= lane.IsProgressAnimationComplete;
                    if (lane.HasCrossedFinish) crossed++;
                }
            UpdateHoofbeatAudio(moving && !complete);
            if (m_Snapshot != null && (!m_Snapshot.IsFinished || !complete) && m_TrackUvScrollers != null)
                foreach (var scroller in m_TrackUvScrollers)
                    if (scroller != null) scroller.Advance(Time.unscaledDeltaTime);
            UpdateOvertakeAudio(playerMoving);
            if (complete && m_Snapshot != null && m_Snapshot.IsFinished && !m_Snapshot.IsRewardClaimed &&
                crossed >= m_Snapshot.FinishedRacerCount && !m_HasRequestedResult &&
                m_OpenCancellation != null && !m_OpenCancellation.IsCancellationRequested)
                OpenResultAsync().Forget(Debug.LogException);
        }

        private void ResetTrackUvScroll()
        {
            if (m_TrackUvScrollers != null)
                foreach (var scroller in m_TrackUvScrollers)
                    if (scroller != null) scroller.ResetScroll();
        }

        private void UpdateHoofbeatAudio(bool moving)
        {
            if (!moving) { StopHoofbeatAudio(); return; }
            if (!m_HoofbeatSerial.HasValue && GameEntry.Sound != null)
                m_HoofbeatSerial = GameEntry.Sound.PlaySound(SoundId.SFX_Race_HoofbeatLoop);
        }

        private void StopHoofbeatAudio()
        {
            if (m_HoofbeatSerial.HasValue && GameEntry.Sound != null)
                GameEntry.Sound.StopSound(m_HoofbeatSerial.Value, .1f);
            m_HoofbeatSerial = null;
        }

        private void OnDestroy() => StopHoofbeatAudio();

        private void UpdateOvertakeAudio(bool playerMoving)
        {
            if (m_Lanes == null || m_PlayerLaneIndex < 0 || m_PlayerLaneIndex >= m_Lanes.Length) return;
            var player = m_Lanes[m_PlayerLaneIndex];
            if (player == null || !player.gameObject.activeSelf) return;
            int rank = 1;
            foreach (var lane in m_Lanes)
                if (lane != null && lane != player && lane.gameObject.activeSelf &&
                    lane.PresentedProgress > player.PresentedProgress) rank++;
            if (playerMoving && !player.HasCrossedFinish && m_LastPresentedRank > rank && Time.unscaledTime >= m_NextPassSoundAt)
            {
                GameEntry.Sound?.PlayUISound(SoundId.SFX_Race_PassBy);
                m_NextPassSoundAt = Time.unscaledTime + .65f;
            }
            m_LastPresentedRank = rank;
        }

        public override void InitLocalization()
        {
            base.InitLocalization();
            if (m_RewardChests != null)
                foreach (var chest in m_RewardChests)
                    if (chest != null) chest.RefreshLocalization();
            if (m_Module != null) RefreshGoalDescription(m_Module.GetSnapshot());
        }

        private void BindRewards()
        {
            m_BoundRewardEventId = m_Module?.CurrentEventId ?? 0;
            var rewards = m_Module?.CurrentRankRewards;
            if (m_RewardChests == null) return;
            for (int index = 0; index < m_RewardChests.Length; index++)
            {
                var chest = m_RewardChests[index];
                if (chest == null) continue;
                RewardDataSO bundle = null;
                if (rewards != null)
                    foreach (var reward in rewards)
                        if (reward != null && reward.ContainsRank(index + 1))
                        {
                            bundle = reward.Reward;
                            break;
                        }
                chest.SetRewards(bundle?.Entries);
            }
        }

        private void HideRewardPreviews()
        {
            if (m_RewardChests != null)
                foreach (var chest in m_RewardChests)
                    if (chest != null) chest.HidePreview();
        }

        private void RefreshGoalDescription(RaceSnapshot snapshot)
        {
            if (m_GoalDescription != null && GameEntry.Localization != null)
                m_GoalDescription.text = GameEntry.Localization.GetString(
                    LocalizationKeys.Race_GoalDescription, snapshot.TargetStages);
        }

        private void Refresh()
        {
            if (m_Module == null) return;
            // Keep the finished track behind its result/chest even if claiming rolls the module into a new period.
            if (m_HasRequestedResult && m_Snapshot?.IsFinished == true) return;
            if (m_BoundRewardEventId != m_Module.CurrentEventId) BindRewards();
            RaceSnapshot snapshot = m_Module.GetSnapshot();
            m_Snapshot = snapshot;
            RefreshGoalDescription(snapshot);
            if (m_PresentationRevision != m_Module.PresentationRevision)
            {
                m_PresentationRevision = m_Module.PresentationRevision;
                if (m_Lanes != null)
                    foreach (var lane in m_Lanes) if (lane != null) lane.ResetProgressPresentation();
            }
            if (m_Countdown != null)
                m_Countdown.text = RaceUiFactory.FormatCountdown(snapshot.EndUtc - DateTimeOffset.UtcNow);

            if (m_Lanes != null)
            {
                bool showRanks = snapshot.CompletedStages > 0 || snapshot.FinishedRacerCount > 0 || snapshot.IsFinished;
                for (int index = 0; index < m_Lanes.Length; index++)
                {
                    RaceLaneView lane = m_Lanes[index];
                    if (lane == null) continue;
                    RaceRacerSnapshot racer = FindRacerForLane(snapshot.Racers, index);
                    lane.gameObject.SetActive(racer != null);
                    if (racer != null) lane.BindAnimated(racer, showRanks, m_Module.GetPresentedProgress(racer.RacerId));
                }
            }

        }

        private void InitializeLanes()
        {
            if (m_Lanes == null) return;
            for (int index = 0; index < m_Lanes.Length; index++)
            {
                if (m_Lanes[index] != null) m_Lanes[index].SetLaneIndex(index);
            }
        }

        private RaceRacerSnapshot FindRacerForLane(IReadOnlyList<RaceRacerSnapshot> racers, int laneIndex)
        {
            if (racers == null) return null;
            string racerId = GetRacerIdForLane(laneIndex);
            for (int index = 0; index < racers.Count; index++)
            {
                RaceRacerSnapshot racer = racers[index];
                if (racer != null && string.Equals(racer.RacerId, racerId, StringComparison.Ordinal)) return racer;
            }
            return null;
        }

        private string GetRacerIdForLane(int laneIndex)
        {
            if (laneIndex == m_PlayerLaneIndex) return "player";
            return laneIndex < m_PlayerLaneIndex ? $"npc-{laneIndex + 1}" : $"npc-{laneIndex}";
        }

        private void OnClickDetails()
        {
            if (m_Module != null) m_Module.OpenRulesAsync().Forget(Debug.LogException);
        }

        private void OnClickClose()
        {
            m_OpenCancellation?.Cancel();
            Close();
        }

        private async UniTask OpenResultAsync()
        {
            var module = m_Module;
            var cancellation = m_OpenCancellation;
            m_HasRequestedResult = true;
            try
            {
                CancellationToken token = cancellation.Token;
                await UniTask.WaitUntil(() => CanShowFinish() && (m_OpeningTween == null || !m_OpeningTween.IsActive() || m_OpeningTween.IsComplete()),
                    cancellationToken: token);
                await UniTask.Delay(150, ignoreTimeScale: true, cancellationToken: token);
                await UniTask.WaitUntil(CanShowFinish, cancellationToken: token);
                token.ThrowIfCancellationRequested();
                if (!Available || !ReferenceEquals(m_Module, module) || !module.HasPendingResult) return;
                ActivityUiOpenResult result = await module.OpenTrackResultAsync(cancellation.Token);
                if (result.Status != ActivityUiOpenStatus.Opened && result.Status != ActivityUiOpenStatus.Reused)
                    throw new InvalidOperationException(result.Reason ?? "The Race result could not be opened.");
                if (result.Status == ActivityUiOpenStatus.Opened && result.Handle.IsValid)
                {
                    if (cancellation.IsCancellationRequested)
                        GameEntry.UI.CloseUIForm(result.Handle.SerialId);
                    else m_ResultSerialId = result.Handle.SerialId;
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch
            {
                if (ReferenceEquals(m_OpenCancellation, cancellation)) m_HasRequestedResult = false;
                throw;
            }
        }

        private bool CanShowFinish() => Visible && !m_IsCovered && gameObject.activeInHierarchy;

        internal bool OwnsResult(CancellationToken trackLifetime) =>
            m_OpenCancellation != null && m_OpenCancellation.Token == trackLifetime;

        private void CloseOwnedResult()
        {
            int serial = m_ResultSerialId;
            m_ResultSerialId = -1;
            var ui = GameEntry.UI;
            if (serial <= 0 || ui == null) return;
            // A result closes its track after its own OnClose; do not re-enter that same close operation.
            if (ui.IsLoadingUIForm(serial) || (ui.GetUIForm(serial)?.Logic is UGuiForm result && result.Available))
                ui.CloseUIForm(serial);
        }

        private static RaceActivityModule ExtractModule(object userData)
        {
            object arguments = (userData as ActivityPageUserData)?.Request.Arguments;
            return (arguments as RaceTrackPageArguments)?.Module ?? arguments as RaceActivityModule;
        }

    }

}
