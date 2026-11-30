using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.SeasonPass.UI
{
    public sealed class SeasonPassEndUIPanel : UGuiForm
    {
        private const float FlightBackdropAlpha = 0.08f;

        [SerializeField] private Button m_NextButton;
        [SerializeField] private Button m_CloseButton;
        private ActivityEndPageArguments m_Arguments;
        private CanvasGroup m_Backdrop;
        private CancellationTokenSource m_PresentationLifetime;
        private IDisposable m_GoldDisplayHold;
        private int m_OpenVersion;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            m_Backdrop = GetComponent<CanvasGroup>();
            m_NextButton.AddSafeClickWithSound(() => SettleAndCloseAsync().Forget(Debug.LogException));
            m_CloseButton.AddSafeClickWithSound(() => Close(), SoundId.SFX_UI_Close);
        }

        protected override void OnOpen(object userData)
        {
            m_Backdrop.alpha = 1f;
            base.OnOpen(userData);
            m_OpenVersion++;
            m_PresentationLifetime = new CancellationTokenSource();
            m_Arguments = (userData as ActivityPageUserData)?.Request.Arguments as ActivityEndPageArguments;
            SetButtonsInteractable(true);
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            m_OpenVersion++;
            m_Arguments = null;
            m_PresentationLifetime?.Cancel();
            m_PresentationLifetime?.Dispose();
            m_PresentationLifetime = null;
            ReleaseGoldDisplay();
            base.OnClose(isShutdown, userData);
        }

        private async UniTask SettleAndCloseAsync()
        {
            if (!m_NextButton.interactable) return;
            int version = m_OpenVersion;
            CancellationToken token = m_PresentationLifetime.Token;
            SetButtonsInteractable(false);
            bool settled = false;
            bool fadeOnClose = true;
            try
            {
                if (!(m_Arguments?.Module is SeasonPassActivityModule module))
                {
                    settled = true;
                    return;
                }

                var home = GameEntry.UI.GetMainPanel();
                var gold = home != null ? home.GoldCurrency : null;
                var target = gold != null ? gold.rt_icon : null;
                bool canPresent = target != null && target.gameObject.activeInHierarchy && gold.Icon != null;
                int previousBalance = GameEntry.SaveData?.Money ?? 0;
                if (canPresent) m_GoldDisplayHold = GoldCurrency.HoldVisibleDisplays();

                long? grantedCoins = await module.SettleBonusBankAsync(m_Arguments);
                if (token.IsCancellationRequested || !grantedCoins.HasValue) return;
                settled = true;
                if (grantedCoins.Value > 0 && canPresent && target != null && target.gameObject.activeInHierarchy)
                {
                    fadeOnClose = false;
                    await PlayGoldFlightAsync(home, gold, target, grantedCoins.Value, previousBalance, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally
            {
                if (version == m_OpenVersion)
                {
                    ReleaseGoldDisplay();
                    if (settled) Close(fadeOnClose);
                    else SetButtonsInteractable(true);
                }
            }
        }

        private async UniTask PlayGoldFlightAsync(MainUIPanel home, GoldCurrency gold, RectTransform target,
            long amount, int previousBalance, CancellationToken token)
        {
            Vector2 start = ToScreenPoint((RectTransform)m_NextButton.transform);
            // Reveal the home bar while the popup still blocks input and owns the flight.
            await m_Backdrop.DOFade(FlightBackdropAlpha, FadeTime).SetUpdate(true)
                .ToUniTask(TweenCancelBehaviour.KillAndCancelAwait, token);
            if (target == null || !target.gameObject.activeInHierarchy) return;

            await RewardFlightUIPanel.PlayRewardAsync(RewardFlightKind.Gold, new RewardFlightRequest
            {
                Source = this,
                Sprite = gold.Icon,
                Amount = amount,
                Start = start,
                End = ToScreenPoint(target),
                SizeReference = target,
                OnFirstArrived = duration =>
                {
                    ReleaseGoldDisplay();
                    if (home != null && home.Visible) home.PlayGoldRollFrom(previousBalance, duration);
                }
            }, token);
        }

        private static Vector2 ToScreenPoint(RectTransform rect)
        {
            Canvas canvas = rect.GetComponentInParent<Canvas>()?.rootCanvas;
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            return RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
        }

        private void ReleaseGoldDisplay()
        {
            m_GoldDisplayHold?.Dispose();
            m_GoldDisplayHold = null;
        }

        private void SetButtonsInteractable(bool interactable)
        {
            m_NextButton.interactable = interactable;
            m_CloseButton.interactable = interactable;
        }
    }
}
