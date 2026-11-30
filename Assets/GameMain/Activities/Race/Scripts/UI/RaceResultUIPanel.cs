using Cysharp.Threading.Tasks;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.Race.UI
{
    /// <summary>先展示最终名次；Next 提交奖励后交给统一领奖页开箱，表现完成后关闭结算页。</summary>
    public sealed class RaceResultUIPanel : UGuiForm
    {
        [SerializeField] private TMP_Text m_RankText;
        [SerializeField] private TMP_Text m_EncouragementText;
        [SerializeField] private GameObject m_RankContent;
        [SerializeField] private Button m_NextButton;

        private readonly ActivityRewardClaimPresentation m_ClaimPresentation = new ActivityRewardClaimPresentation();
        private RaceActivityModule m_Module;
        private bool m_IsClaiming;
        private bool m_ResultAudioPlayed;
        private float m_NextRefreshAt;
        private CancellationToken m_TrackLifetime;
        private string m_ResultId;
        private int m_ResultRank;
        private bool m_CloseTrack;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            m_NextButton.AddSafeClickWithSound(OnClickNext);
        }

        protected override void OnOpen(object userData)
        {
            base.OnOpen(userData);
            m_RankContent.SetActive(true);
            var arguments = (userData as ActivityPageUserData)?.Request.Arguments as RaceResultPageArguments;
            m_TrackLifetime = arguments?.TrackLifetime ?? default;
            if (arguments == null || m_TrackLifetime.IsCancellationRequested) { Close(false); return; }
            m_Module = arguments.Module;
            m_ResultId = arguments.ResultId;
            m_CloseTrack = arguments.CloseTrack;
            m_ResultRank = m_Module?.GetSnapshot().PlayerRank ?? 0;
            m_ResultAudioPlayed = false;
            if (m_Module != null) m_Module.StateChanged += Refresh;
            Refresh();
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            CancellationToken trackLifetime = m_TrackLifetime;
            bool closeTrack = m_CloseTrack;
            m_ClaimPresentation.Cancel();
            if (m_Module != null) m_Module.StateChanged -= Refresh;
            m_Module = null;
            m_TrackLifetime = default;
            m_ResultId = null;
            m_CloseTrack = false;
            m_IsClaiming = false;
            base.OnClose(isShutdown, userData);

            if (!isShutdown && closeTrack && trackLifetime.CanBeCanceled && !trackLifetime.IsCancellationRequested &&
                GameEntry.UI.GetUIForm(UIFormId.RaceMainUIPanel) is RaceMainUIPanel track &&
                track.OwnsResult(trackLifetime))
                track.Close(false);
        }

        private void OnDestroy() => m_ClaimPresentation.Cancel();

        private void Update()
        {
            if (m_TrackLifetime.IsCancellationRequested) { if (Available) Close(false); return; }
            if (m_Module == null || Time.unscaledTime < m_NextRefreshAt) return;
            m_NextRefreshAt = Time.unscaledTime + 1f;
            Refresh();
        }

        private void Refresh()
        {
            if (m_Module == null)
            {
                m_NextButton.interactable = false;
                return;
            }
            RaceSnapshot snapshot = m_Module.GetSnapshot();
            RefreshRank(m_ResultRank > 0 ? m_ResultRank : snapshot.PlayerRank);
            if (snapshot.IsFinished && !m_ResultAudioPlayed)
            {
                m_ResultAudioPlayed = true;
                GameEntry.Sound?.PlayUISound(snapshot.PlayerRank >= 1 && snapshot.PlayerRank <= 3 ? SoundId.SFX_Race_Podium : SoundId.SFX_Race_Defeat);
            }
            m_NextButton.interactable = (m_ResultId == null || snapshot.ResultId == m_ResultId) &&
                snapshot.IsFinished && !snapshot.IsRewardClaimed &&
                (snapshot.CanClaim || !snapshot.HasEarnedReward) && !m_IsClaiming;
        }

        public override void InitLocalization()
        {
            base.InitLocalization();
            if (m_RankText != null && m_Module != null)
                RefreshRank(m_ResultRank);
        }

        private void RefreshRank(int rank)
        {
            m_RankText.text = FormatRank(rank);
            if (m_EncouragementText != null)
                m_EncouragementText.gameObject.SetActive(rank > 3);
        }

        private static string FormatRank(int rank)
        {
            if (rank <= 0) return string.Empty;
            if (GameEntry.Localization != null)
                return GameEntry.Localization.GetString(LocalizationKeys.Race_Result_Rank, rank);
            string suffix = rank % 100 >= 11 && rank % 100 <= 13 ? "th" :
                rank % 10 == 1 ? "st" : rank % 10 == 2 ? "nd" : rank % 10 == 3 ? "rd" : "th";
            return rank + suffix;
        }

        private void OnClickNext() => ClaimAsync().Forget(Debug.LogException);

        private async UniTask ClaimAsync()
        {
            if (m_Module == null || m_IsClaiming || m_ClaimPresentation.IsBusy) return;
            RaceActivityModule module = m_Module;
            RaceSnapshot snapshot = module.GetSnapshot();
            if (!snapshot.IsFinished || snapshot.IsRewardClaimed || snapshot.ResultId != m_ResultId || m_TrackLifetime.IsCancellationRequested) return;
            if (!snapshot.HasEarnedReward)
            {
                m_IsClaiming = true;
                Refresh();
                try
                {
                    await module.AcknowledgeResultAsync(m_ResultId, m_TrackLifetime);
                    if (ReferenceEquals(m_Module, module) && !m_TrackLifetime.IsCancellationRequested) Close();
                }
                finally { if (ReferenceEquals(m_Module, module)) { m_IsClaiming = false; Refresh(); } }
                return;
            }
            if (!snapshot.CanClaim) return;
            int version = m_ClaimPresentation.Version;
            RewardClaimData data = module.BuildResultClaimData(m_ResultId);
            string resultId = m_ResultId;
            m_IsClaiming = true;
            Refresh();
            m_RankContent.SetActive(false);
            bool granted = false;
            try
            {
                ActivityRewardReceipt receipt = await m_ClaimPresentation.ClaimAsync(data,
                    () => module.ClaimResultAsync(resultId, m_TrackLifetime), () => ReferenceEquals(m_Module, module) && m_ResultId == resultId && !m_TrackLifetime.IsCancellationRequested);
                granted = receipt.Status == ActivityRewardStatus.Granted || receipt.Status == ActivityRewardStatus.AlreadyGranted;
                if (!granted)
                    Debug.LogWarning("[RaceResultUIPanel] Claim failed: " + receipt.Reason);
                else if (version == m_ClaimPresentation.Version && ReferenceEquals(m_Module, module))
                    Close();
            }
            finally
            {
                if (version == m_ClaimPresentation.Version && ReferenceEquals(m_Module, module))
                {
                    m_IsClaiming = false;
                    if (!granted) m_RankContent.SetActive(true);
                    Refresh();
                }
            }
        }
    }
}
