using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Cysharp.Threading.Tasks;

namespace Lokas.Activities.StageChallenge.UI
{
    public sealed class StageChallengeEndUIPanel : UGuiForm
    { 
        [SerializeField] private TMP_Text m_BestProgress;
        [SerializeField] private TMP_Text m_PrizePool;
        [SerializeField] private Button m_CloseButton;
        private StageChallengeActivityModule m_Module;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            if (m_CloseButton != null) m_CloseButton.AddSafeClickWithSound(() => Close(), SoundId.SFX_UI_Close);
        }

        protected override void OnOpen(object userData)
        {
            var arguments = (userData as ActivityPageUserData)?.Request.Arguments as ActivityEndPageArguments;
            m_Module = StageChallengeUIUtility.ResolveModule(userData);
            if (arguments?.Module is StageChallengeActivityModule module) m_Module = module;
            base.OnOpen(userData);
            if (m_Module == null) return;
            StageChallengeEndSummary summary = string.IsNullOrEmpty(arguments?.Notice.summary) ? null :
                JsonUtility.FromJson<StageChallengeEndSummary>(arguments.Notice.summary);
            if (summary == null)
            {
                StageChallengeSnapshot snapshot = m_Module.GetSnapshot();
                summary = new StageChallengeEndSummary
                {
                    bestProgress = snapshot.BestProgress, stepCount = snapshot.StepCount, rewardCoinPool = snapshot.RewardCoinPool
                };
            }
            if (m_BestProgress != null) m_BestProgress.SetText("{0}/{1}", summary.bestProgress, summary.stepCount);
            if (m_PrizePool != null) m_PrizePool.SetText("{0}", summary.rewardCoinPool);
            if (arguments != null) arguments.ConfirmShownAsync().Forget(Debug.LogException);
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            m_Module = null;
            base.OnClose(isShutdown, userData);
        }
    }
}
