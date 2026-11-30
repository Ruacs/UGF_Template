using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityGameFramework.Runtime;

namespace Lokas
{
    /// <summary>A reward presentation request. Null TryCollect means rewards have already been committed.</summary>
    public sealed class RewardClaimData
    {
        public readonly List<RewardClaimItem> Items = new();
        public string PresentationKey;
        public int PresentationVariant;
        public RewardChestStyleSO ChestStyle;
        public bool AutoCollect = true;
        internal Func<UniTask> PlayInlinePresentation;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool ReplayAlreadyGranted;
#endif
        public bool AllowDouble;
        public float HoldSeconds = 0.8f;
        public string SourcePage;
        /// <summary>来源页面的道具默认落点；单项 Target 优先，不参与图标尺寸匹配。失效时使用公共开始按钮锚点。</summary>
        public RectTransform PropTarget;
        public Func<int, bool> TryCollect;
        public Func<bool> IsCurrent;
        public Func<string> Message;
        public Action OnRevealed;
        public Action OnCompleted;
        public Action<bool> OnClosed;
        public Action<string> OnLoadFailed;
        private IDisposable m_GoldDisplayHold;
        internal bool PresentationOpened { get; private set; }
        internal bool PresentationClosed { get; private set; }
        private bool m_LoadFailureNotified;

        public RewardClaimData WithChestStyle(RewardChestStyleSO style)
        {
            ChestStyle = style;
            PresentationKey = style?.PresentationKey;
            PresentationVariant = style != null ? style.PresentationVariant : 0;
            return this;
        }

        internal void MarkPresentationOpened() => PresentationOpened = true;
        internal void MarkPresentationClosed() => PresentationClosed = true;
        internal void NotifyLoadFailure(string reason)
        {
            if (PresentationOpened || PresentationClosed || m_LoadFailureNotified) return;
            m_LoadFailureNotified = true;
            ReleaseGoldDisplay();
            OnLoadFailed?.Invoke(reason);
        }

        /// <summary>Call before committing rewards if business code may refresh UI synchronously.</summary>
        public void HoldGoldDisplay() => m_GoldDisplayHold ??= GoldCurrency.HoldVisibleDisplays();

        /// <summary>Idempotent: all flights arrived, presentation aborted, or owning page closed.</summary>
        public void ReleaseGoldDisplay()
        {
            m_GoldDisplayHold?.Dispose();
            m_GoldDisplayHold = null;
        }

        public RewardClaimData Add(RewardEntry entry, RectTransform target = null, Action<float> onArrive = null)
        {
            Items.Add(new RewardClaimItem
            {
                Reward = entry, View = RewardPresentation.BuildItem(entry), Amount = entry.Amount,
                IsGold = entry.Definition.Scope == "common" && entry.ResourceKey == "currency.money",
                Target = target, OnArrive = onArrive
            });
            return this;
        }
    }

    public sealed class RewardClaimItem
    {
        public RewardEntry Reward;
        public RewardItemViewData View;
        public long Amount = 1;
        internal bool IsGold;
        public RectTransform SpawnAnchor;
        public RectTransform Target;
        public object LegacyTarget;
        public FlyItemStyle FlyStyle = FlyItemStyle.IconOnly;
        public Action<float> OnArrive;
        public Action OnAllArrived;
        internal bool IsProp => Reward?.Definition?.Kind == RewardResourceKind.Item;
        public RewardItemViewData GetView(int multiplier) => Reward != null
            ? RewardPresentation.BuildItem(Reward, multiplier) : View;
    }
}
