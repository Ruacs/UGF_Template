using System;
using TMPro;
using UnityEngine;

namespace Lokas
{
    public enum CountdownDisplayMode
    {
        Standard = 0,
        Compact = 1
    }

    /// <summary>倒计时表现组件。只读取业务提供的剩余秒数，不决定到期、结算或发奖。</summary>
    [DisallowMultipleComponent]
    public sealed class CountdownView : MonoBehaviour
    {
        [SerializeField] private TMP_Text m_Text;
        [SerializeField] private CountdownDisplayMode m_DisplayMode;
        private Func<long> m_RemainingSeconds;
        private long m_Seconds;
        private float m_NextRefreshAt;
        private bool m_HasValue;

        public CountdownDisplayMode DisplayMode
        {
            get => m_DisplayMode;
            set { m_DisplayMode = value; RefreshNow(); }
        }

        /// <summary>绑定权威剩余时间源；重新绑定会替换旧来源，立即刷新。</summary>
        public void Bind(Func<long> remainingSeconds)
        {
            m_RemainingSeconds = remainingSeconds ?? throw new ArgumentNullException(nameof(remainingSeconds));
            m_HasValue = true;
            RefreshNow();
        }

        /// <summary>显示 UTC 截止时间；每次按真实时间重算，不受暂停及后台经过时间影响。</summary>
        public void SetEndTime(DateTimeOffset endUtc)
        {
            long endSeconds = endUtc.ToUnixTimeSeconds();
            Bind(() => Math.Max(0, endSeconds - DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
        }

        /// <summary>事件驱动的单次赋值；取消自动读取来源，但语言变化仍会刷新格式。</summary>
        public void SetRemainingSeconds(long remainingSeconds)
        {
            m_RemainingSeconds = null;
            m_Seconds = Math.Max(0, remainingSeconds);
            m_HasValue = true;
            RefreshNow();
        }

        /// <summary>拥有页面关闭或对象回池时调用，释放来源引用并清空显示。</summary>
        public void Clear()
        {
            m_RemainingSeconds = null;
            m_Seconds = 0;
            m_HasValue = false;
            if (m_Text != null && m_Text.text.Length > 0) m_Text.text = string.Empty;
        }

        public void RefreshNow()
        {
            if (!m_HasValue || m_Text == null) return;
            if (m_RemainingSeconds != null) m_Seconds = Math.Max(0, m_RemainingSeconds());
            string value = m_DisplayMode == CountdownDisplayMode.Compact && m_Seconds >= 86400
                ? NumberFormatUtil.FormatDayHourUnits(m_Seconds)
                : NumberFormatUtil.FormatTimeUnits(m_Seconds,
                    includeSeconds: m_DisplayMode != CountdownDisplayMode.Compact || m_Seconds < 3600);
            if (m_Text.text != value) m_Text.text = value;
            m_NextRefreshAt = Time.unscaledTime + .25f;
        }

        private void Update()
        {
            // Also detects locale changes for event-driven values, without subscribing to global events.
            if (m_HasValue && Time.unscaledTime >= m_NextRefreshAt) RefreshNow();
        }

        private void OnEnable() => RefreshNow();
        private void OnApplicationFocus(bool focused) { if (focused && isActiveAndEnabled) RefreshNow(); }
        private void OnApplicationPause(bool paused) { if (!paused && isActiveAndEnabled) RefreshNow(); }
        private void OnDestroy() => m_RemainingSeconds = null;
    }
}
