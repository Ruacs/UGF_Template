using System;
using Cysharp.Threading.Tasks;

namespace Lokas
{
    /// <summary>Page-owned presentation of committed activity rewards. Never grants rewards itself.</summary>
    internal sealed class ActivityRewardClaimPresentation
    {
        private readonly Func<RewardClaimData, int?> m_Show;
        private readonly Action<int> m_Close;
        private RewardClaimData m_Data;
        private UniTaskCompletionSource m_Closed;
        private int? m_Serial;
        public int Version { get; private set; }
        public bool IsBusy { get; private set; }
        internal UGuiForm OpenPanel => m_Serial.HasValue
            ? GameEntry.UI?.GetUIForm(m_Serial.Value)?.Logic as UGuiForm
            : null;

        public ActivityRewardClaimPresentation(Func<RewardClaimData, int?> show = null, Action<int> close = null)
        {
            m_Show = show ?? ClaimRewardsUIPanel.Show;
            m_Close = close ?? (serial =>
            {
                var ui = GameEntry.UI;
                if (ui != null && (ui.HasUIForm(serial) || ui.IsLoadingUIForm(serial))) ui.CloseUIForm(serial);
            });
        }

        public static RewardClaimData Build(RewardDataSO reward, string sourcePage)
        {
            var data = new RewardClaimData { SourcePage = sourcePage }.WithChestStyle(reward?.ChestStyle);
            if (reward != null)
                foreach (RewardEntry entry in reward.Entries) data.Add(entry);
            return data;
        }

        public async UniTask<ActivityRewardReceipt> ClaimAsync(RewardClaimData data,
            Func<UniTask<ActivityRewardReceipt>> claim, Func<bool> isCurrent)
        {
            if (IsBusy) throw new InvalidOperationException("An activity claim is already in progress.");
            int version = Version;
            IsBusy = true;
            m_Data = data;
            data.IsCurrent = () => version == Version && isCurrent();
            data.HoldGoldDisplay();
            try
            {
                ActivityRewardReceipt receipt = await claim();
                bool shouldPresent = receipt.Status == ActivityRewardStatus.Granted;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                // A test reset clears the tier's claimed flag, but the economy keeps the original receipt.
                shouldPresent |= data.ReplayAlreadyGranted && receipt.Status == ActivityRewardStatus.AlreadyGranted &&
                    !string.IsNullOrEmpty(receipt.ReceiptId);
#endif
                if (!data.IsCurrent() || !shouldPresent || data.Items.Count == 0)
                    return receipt;

                if (data.PlayInlinePresentation != null)
                {
                    await data.PlayInlinePresentation();
                    if (data.IsCurrent()) data.OnCompleted?.Invoke();
                    return receipt;
                }

                var closed = new UniTaskCompletionSource();
                m_Closed = closed;
                data.OnClosed = _ => closed.TrySetResult();
                data.OnLoadFailed = reason =>
                {
                    UnityEngine.Debug.LogWarning($"[{data.SourcePage}] Reward presentation failed: {reason}");
                    closed.TrySetResult();
                };
                m_Serial = m_Show(data);
                if (m_Serial.HasValue) await closed.Task;
                return receipt;
            }
            finally
            {
                data.ReleaseGoldDisplay();
                if (version == Version)
                {
                    m_Data = null;
                    m_Closed = null;
                    m_Serial = null;
                    IsBusy = false;
                }
            }
        }

        public void Cancel()
        {
            Version++;
            int? serial = m_Serial;
            var closed = m_Closed;
            m_Data?.ReleaseGoldDisplay();
            m_Data = null;
            m_Serial = null;
            m_Closed = null;
            IsBusy = false;
            try { if (serial.HasValue) m_Close(serial.Value); }
            finally { closed?.TrySetResult(); }
        }
    }
}
