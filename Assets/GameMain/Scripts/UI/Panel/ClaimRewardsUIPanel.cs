using System;
using System.Collections.Generic;
using Ads;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Log = UnityGameFramework.Runtime.Log;

namespace Lokas
{

    public enum ChestSkinType
    {
        Chest_1 = 0,       //宝箱一
        Chest_2 = 1,     //宝箱二
        Chest_3 = 2,     //宝箱三
        Chest_4 = 3,    //  宝箱4
        FirstWin = 4,           //首胜宝箱
        WinStreak = 5           //连胜/FullCombo宝箱

    }


    public class ChestRewardData
    {


        public bool isChest;
        public ChestSkinType chestSkinType;
        public IReadOnlyList<RewardEntry> rewardDatas { get; }
        internal string GrantId { get; } = Guid.NewGuid().ToString("N");

        public Action OnChestOpen;

        public Action OnClaim;


        public object userData;

        public string sourcePage;


        public bool skipChestOpenAnimation;
        public bool autoClaim;

        public bool allowDoubleClaim;

        public bool showClaimButton = true;

        public bool applyRewardsOnClaim = true;

        public bool useShopChest;

        public int shopChestSkinIndex;

        // Optional presentation override. Existing callers keep their original selection.
        public string presentationKey;
        public int presentationVariant;

        internal void GetPresentation(out string key, out int variant)
        {
            if (!string.IsNullOrEmpty(presentationKey))
            {
                key = presentationKey;
                variant = presentationVariant;
                return;
            }
            bool shop = useShopChest || sourcePage == "Shop";
            key = shop ? "ShopChest" : isChest ? "Chest" : null;
            variant = shop ? shopChestSkinIndex : (int)chestSkinType;
        }

        public ChestRewardData(bool isChest, ChestSkinType skinType, IReadOnlyList<RewardEntry> rewardDatas, Action callback = null, string sourcePage = "", bool skipChestOpenAnimation = false, bool allowDoubleClaim = true)
        {
            this.isChest = isChest;
            this.chestSkinType = skinType;
            this.rewardDatas = new List<RewardEntry>(rewardDatas ?? Array.Empty<RewardEntry>()).AsReadOnly();
            this.OnChestOpen = callback;
            this.sourcePage = sourcePage;
            this.skipChestOpenAnimation = skipChestOpenAnimation;
            this.allowDoubleClaim = allowDoubleClaim;
        }

        //跳过宝箱动画，当个奖励
        public ChestRewardData(RewardEntry rewardData, string sourcePage = "", bool skipChestOpenAnimation = false, bool allowDoubleClaim = true)
        {
            rewardDatas = new List<RewardEntry> { rewardData }.AsReadOnly();
            this.sourcePage = sourcePage;
            this.skipChestOpenAnimation = skipChestOpenAnimation;
            this.allowDoubleClaim = allowDoubleClaim;
        }
    }

    public class RewardFlyTargetData
    {
        public object target;
        public Action<RewardEntry> onRewardArrived;
        public Action onAllArrived;

        public RewardFlyTargetData(object target, Action<RewardEntry> onRewardArrived = null, Action onAllArrived = null)
        {
            this.target = target;
            this.onRewardArrived = onRewardArrived;
            this.onAllArrived = onAllArrived;
        }
    }

    public class ClaimRewardsUIPanel : UGuiForm
    {
        /// <summary>Holds visible balances during resource loading as well as reward presentation.</summary>
        public static int? Show(RewardClaimData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            data.HoldGoldDisplay();
            try
            {
                int? serial = GameEntry.UI.OpenUIForm(UIFormId.ClaimRewardsUIPanel, data);
                if (serial.HasValue) WatchLoadingAsync(serial.Value, data).Forget();
                else data.NotifyLoadFailure("The reward page could not be opened.");
                return serial;
            }
            catch (Exception exception) { data.NotifyLoadFailure(exception.Message); throw; }
        }

        private static async UniTaskVoid WatchLoadingAsync(int serial, RewardClaimData data)
        {
            var ui = GameEntry.UI;
            float deadline = Time.realtimeSinceStartup + 15;
            try
            {
                while (ui != null && ui.IsLoadingUIForm(serial))
                {
                    if (data.PresentationOpened || data.PresentationClosed) return;
                    if (data.IsCurrent != null && !data.IsCurrent())
                    {
                        ui.CloseUIForm(serial);
                        data.NotifyLoadFailure("The reward request is no longer current.");
                        return;
                    }
                    if (Time.realtimeSinceStartup >= deadline)
                    {
                        ui.CloseUIForm(serial);
                        data.NotifyLoadFailure("Reward page loading timed out.");
                        return;
                    }
                    await UniTask.Yield();
                }
                if (!data.PresentationOpened && !data.PresentationClosed && (ui == null || !ui.HasUIForm(serial)))
                    data.NotifyLoadFailure("Reward page loading failed or was cancelled.");
            }
            catch (Exception exception)
            {
                data.NotifyLoadFailure(exception.Message);
                Log.Warning("[ClaimRewards] Loading interrupted: {0}", exception.Message);
            }
        }

        [SerializeField] private RectTransform m_TitleGroupRT;
        [SerializeField] private CanvasGroup[] m_ClaimFadeGroups;
        [SerializeField] private RectTransform m_Claim2BtnRT;
        [SerializeField] private RectTransform m_ClaimBtnRT;
        [SerializeField] private RectTransform m_RewardRoot;
        [SerializeField] private ClaimRewardItemView m_RewardItemPrefab;
        [SerializeField] private RewardRevealPlayer m_RevealPlayer;
        [SerializeField] private TMP_Text m_Message;
        private readonly List<ClaimRewardItemView> m_Items = new();
        private RewardClaimData m_Data;
        private ChestRewardData m_ChestRewardData;
        private Button m_ClaimButton, m_Claim2Button;
        private System.Threading.CancellationTokenSource m_Lifetime;
        private bool m_Revealed, m_Collecting, m_Collected, m_AdPending;
        private int m_Version;
        private int m_DisplayedMultiplier = 1;
        private int m_LastItemRevealFeedbackFrame = -1;
        private Sequence m_Fade;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            m_ClaimButton = m_ClaimBtnRT.GetComponentInChildren<Button>(true);
            m_Claim2Button = m_Claim2BtnRT.GetComponentInChildren<Button>(true);
            m_ClaimButton.AddSafeClick(OnClickClaim);
            m_Claim2Button.AddSafeClick(OnClickClaim2);
        }
        protected override void OnOpen(object userData)
        {
            base.OnOpen(userData);
            m_Version++;
            m_Lifetime = new System.Threading.CancellationTokenSource();
            m_Revealed = m_Collecting = m_Collected = m_AdPending = false;
            m_DisplayedMultiplier = 1;
            m_RevealPlayer.StopAndReset();
            m_ChestRewardData = userData as ChestRewardData;
            m_Data = Adapt(userData);
            m_Data?.MarkPresentationOpened();
            m_Data?.HoldGoldDisplay();
            foreach (var group in m_ClaimFadeGroups) { group.alpha = 1; group.blocksRaycasts = true; }
            if (m_Data == null || m_Data.Items.Count == 0) { Close(false); return; }
            AdsAnalytics.EventWithName("ClaimRewards_Open");
            m_ClaimBtnRT.localScale = m_Claim2BtnRT.localScale = Vector3.one * .8f;
            m_ClaimBtnRT.gameObject.SetActive(!m_Data.AutoCollect);
            m_Claim2BtnRT.gameObject.SetActive(!m_Data.AutoCollect && m_Data.AllowDouble);
            m_TitleGroupRT.gameObject.SetActive(!m_Data.AutoCollect && m_Data.AllowDouble);
            SetButtons(false);
            RefreshMessage();
            if (!IsCurrent) { Close(false); return; }
            int version = m_Version;
            if (string.IsNullOrEmpty(m_Data.PresentationKey) && m_Data.ChestStyle == null) Reveal();
            else m_RevealPlayer.Play(m_Data.PresentationKey, m_Data.PresentationVariant,
                () => { if (version == m_Version && IsCurrent) Reveal(); }, PlayUISound, m_Data.ChestStyle);
        }

        private RewardClaimData Adapt(object userData)
        {
            if (userData is RewardClaimData request) return request;
            if (userData is GiftRewardUIData gift)
            {
                var data = new RewardClaimData
                {
                    PresentationKey = "GiftReward", PresentationVariant = gift.GiftIndex,
                    AutoCollect = false, IsCurrent = gift.IsCurrent, Message = gift.Message,
                    TryCollect = _ => gift.TryCollect == null || gift.TryCollect(), OnClosed = gift.OnClosed
                };
                if (gift.Icons != null) for (int i = 0; i < gift.Icons.Length; i++)
                {
                    int count = gift.Amounts != null && i < gift.Amounts.Length ? gift.Amounts[i] : 0;
                    data.Items.Add(new RewardClaimItem
                    {
                        View = new RewardItemViewData(gift.Icons[i], count > 0 ? "x" + count : ""),
                        Amount = Mathf.Max(1, count)
                    });
                }
                return data;
            }
            if (userData is ChestRewardData chest)
            {
                chest.GetPresentation(out string key, out int variant);
                var target = chest.userData as RewardFlyTargetData;
                var data = new RewardClaimData
                {
                    PresentationKey = chest.skipChestOpenAnimation ? null : key, PresentationVariant = variant,
                    AutoCollect = chest.autoClaim || chest.skipChestOpenAnimation || !chest.showClaimButton,
                    AllowDouble = chest.allowDoubleClaim && chest.applyRewardsOnClaim &&
                        (chest.sourcePage != "FirstWin" || AdsServerConfig.Common.ShowFirstWinClaim2Button),
                    SourcePage = chest.sourcePage, OnRevealed = chest.OnChestOpen,
                    OnCompleted = () => { chest.OnClaim?.Invoke(); target?.onAllArrived?.Invoke(); }
                };
                string grantId = chest.GrantId;
                if (chest.applyRewardsOnClaim) data.TryCollect = multiplier =>
                {
                    if (!RewardQuantityUtility.TryPrepare(chest.rewardDatas, multiplier, out var rewards, out string reason) ||
                        !RewardQuantityUtility.TryGrantBatch(rewards, grantId, out reason))
                    { Log.Warning("[ClaimRewards] Cannot grant rewards: {0}", reason); return false; }
                    return true;
                };
                foreach (var reward in chest.rewardDatas)
                {
                    data.Add(reward);
                    var item = data.Items[data.Items.Count - 1];
                    item.LegacyTarget = target != null ? target.target : chest.userData;
                    item.OnAllArrived = () => target?.onRewardArrived?.Invoke(reward);
                }
                return data;
            }
            return null;
        }

        private bool IsCurrent => m_Data != null && (m_Data.IsCurrent == null || m_Data.IsCurrent());
        protected override void OnUpdate(float elapsed, float realElapsed)
        { base.OnUpdate(elapsed, realElapsed); if (m_Data != null && !IsCurrent) Close(false); }
        public override void InitLocalization()
        {
            base.InitLocalization();
            RefreshMessage();
            if (m_Data == null || !m_Revealed) return;
            for (int i = 0; i < m_Items.Count && i < m_Data.Items.Count; i++)
                if (m_Items[i] != null) m_Items[i].Bind(m_Data.Items[i].GetView(m_DisplayedMultiplier));
        }
        private void RefreshMessage()
        {
            if (m_Message == null) return;
            m_Message.text = m_Data?.Message?.Invoke() ?? string.Empty;
            m_Message.gameObject.SetActive(!string.IsNullOrEmpty(m_Message.text));
        }
        private void SetButtons(bool value) => m_ClaimButton.interactable = m_Claim2Button.interactable = value;

        private void Reveal()
        {
            if (m_Revealed || !IsCurrent) return;
            m_Revealed = true;
            m_RevealPlayer.StopAndReset();
            int count = m_Data.Items.Count;
            Vector2 cell = m_RewardItemPrefab.Rect.rect.size;
            int columns = Mathf.Min(4, count), rows = Mathf.CeilToInt((float)count / columns);
            const float gap = 24;
            float scale = Mathf.Min(1, m_RewardRoot.rect.width / (columns * cell.x + (columns - 1) * gap),
                m_RewardRoot.rect.height / (rows * cell.y + (rows - 1) * gap));
            m_RewardRoot.localScale = Vector3.one * scale;
            for (int i = 0; i < count; i++)
            {
                var item = Instantiate(m_RewardItemPrefab, m_RewardRoot);
                item.gameObject.SetActive(true);
                item.Bind(m_Data.Items[i].GetView(1));
                int row = i / columns, rowCount = Mathf.Min(columns, count - row * columns);
                item.Rect.anchoredPosition = new Vector2((i % columns - (rowCount - 1) * .5f) * (cell.x + gap),
                    ((rows - 1) * .5f - row) * (cell.y + gap));
                if (m_Data.Items[i].SpawnAnchor != null)
                    item.Rect.position = m_Data.Items[i].SpawnAnchor.position;
                bool isGold = m_Data.Items[i].IsGold;
                item.Show(i * .12f, () => PlayItemRevealFeedback(isGold));
                m_Items.Add(item);
            }
            int version = m_Version;
            m_Data.OnRevealed?.Invoke();
            if (version == m_Version) ReadyAsync(version, m_Lifetime.Token).Forget();
        }

        private void PlayItemRevealFeedback(bool isGold)
        {
            int frame = Time.frameCount;
            if (m_LastItemRevealFeedbackFrame == frame || !IsCurrent) return;
            m_LastItemRevealFeedbackFrame = frame;
            GameEntry.Sound?.PlayUISound(isGold ? SoundId.SFX_Coin_Reveal : SoundId.SFX_Reward_ItemReveal);
            if (GameEntry.SaveData != null)
                GameEntry.Vibrate(10);
        }

        private async UniTaskVoid ReadyAsync(int version, System.Threading.CancellationToken token)
        {
            try
            {
                await UniTask.Delay(TimeSpan.FromSeconds(.35f + .12f * (m_Items.Count - 1)), ignoreTimeScale: true, cancellationToken: token);
                if (version != m_Version) return;
                if (!m_Data.AutoCollect) { SetButtons(true); return; }
                await UniTask.Delay(TimeSpan.FromSeconds(Mathf.Max(0, m_Data.HoldSeconds)), ignoreTimeScale: true, cancellationToken: token);
                if (version == m_Version) CollectAsync(1).Forget();
            }
            catch (OperationCanceledException) { }
        }
        private void OnClickClaim()
        {
            if (m_Collecting || m_AdPending || !m_Revealed || !IsCurrent) return;
            PlayUISound(SoundId.UI_Click);
            CollectAsync(1).Forget();
        }
        private void OnClickClaim2()
        {
            if (m_Collecting || m_AdPending || !m_Revealed || !IsCurrent || !m_Data.AllowDouble) return;
            if (m_ChestRewardData != null &&
                !RewardQuantityUtility.TryPrepare(m_ChestRewardData.rewardDatas, 2, out _, out _)) return;
            int version = m_Version;
            m_AdPending = true;
            SetButtons(false);
            AdsAnalytics.EventWithName("ClickClaim2", ("scene", m_Data.SourcePage ?? "Unknown"));
            Action success = () =>
            {
                if (version != m_Version || !IsCurrent) return;
                m_AdPending = false;
                AdsAnalytics.EventWithName("Claim2Success", ("scene", m_Data.SourcePage ?? "Unknown"));
                CollectAsync(2).Forget();
            };
            if (GameEntry.GMMode) success();
            else AdsManager.ShowRewardedAd(success, _ =>
            {
                if (version != m_Version) return;
                m_AdPending = false; SetButtons(true);
            });
        }
        private async UniTaskVoid CollectAsync(int multiplier)
        {
            if (m_Collecting || m_Collected || !IsCurrent) return;
            m_Collecting = true;
            SetButtons(false);
            int version = m_Version;
            var data = m_Data;
            var token = m_Lifetime.Token;
            try
            {
                data.HoldGoldDisplay();
                bool committed = data.TryCollect == null || data.TryCollect(multiplier);
                if (version != m_Version) return;
                if (!committed) { RetryClaim(); return; }
                m_Collected = true;
                m_DisplayedMultiplier = multiplier;
                for (int i = 0; i < m_Items.Count; i++) m_Items[i].Bind(data.Items[i].GetView(multiplier));
                // Keep the multiplied amount visible briefly before flight begins.
                if (multiplier > 1) await UniTask.Delay(250, ignoreTimeScale: true, cancellationToken: token);
                m_Fade = DOTween.Sequence().SetUpdate(true);
                foreach (var group in m_ClaimFadeGroups) m_Fade.Join(group.DOFade(0, .3f));
                var flights = new List<UniTask<bool>>();
                var feedback = new RewardFlightFeedback();
                var propTargets = new HashSet<RectTransform>();
                bool flewToStart = false;
                for (int i = 0; i < m_Items.Count; i++)
                {
                    var item = data.Items[i];
                    m_Items[i].Hide();
                    if (!TryGetTargetPosition(item, out Vector2 targetPosition, out bool usesStartAnchor, out var propTarget)) continue;
                    flewToStart |= usesStartAnchor;
                    if (propTarget != null) propTargets.Add(propTarget);

                    var view = item.GetView(multiplier);
                    var request = new RewardFlightRequest
                    {
                        Source = this,
                        Sprite = view.Icon,
                        Text = view.Text,
                        Style = item.FlyStyle,
                        Amount = item.Amount,
                        BatchIndex = flights.Count,
                        Start = RectTransformUtility.WorldToScreenPoint(GetUICamera(), m_Items[i].IconPosition),
                        End = targetPosition,
                        SizeReference = item.IsGold ? (item.Target ?? item.LegacyTarget as RectTransform) : null,
                        OnFirstArrived = item.OnArrive
                    };
                    flights.Add(FlyAsync(item, request, feedback, token));
                }
                await UniTask.Delay(300, ignoreTimeScale: true, cancellationToken: token);
                bool[] results = await UniTask.WhenAll(flights);
                if (version != m_Version) return;
                foreach (bool arrived in results) if (!arrived) return;
                data.ReleaseGoldDisplay();
                await BouncePropTargetsAsync(propTargets, token);
                if (version != m_Version) return;
                if (flewToStart && IsCurrent) GameEntry.UI.GetMainPanel()?.TryBounceStartButton(this);
                data.OnCompleted?.Invoke();
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                Log.Error("[ClaimRewards] {0}", exception);
                if (!m_Collected && version == m_Version) RetryClaim();
            }
            finally
            {
                if (version == m_Version && m_Collected && gameObject.activeInHierarchy) Close(false);
            }
        }
        private async UniTask<bool> FlyAsync(RewardClaimItem item, RewardFlightRequest request,
            RewardFlightFeedback feedback, System.Threading.CancellationToken token)
        {
            var kind = item.IsGold ? RewardFlightKind.Gold :
                item.Reward?.Definition?.Kind == RewardResourceKind.Life ? RewardFlightKind.Power : RewardFlightKind.Prop;
            if (await RewardFlightUIPanel.PlayRewardAsync(kind, request, token, feedback))
            {
                token.ThrowIfCancellationRequested();
                item.OnAllArrived?.Invoke();
                return true;
            }
            return false;
        }
        private void RetryClaim()
        {
            m_Data?.ReleaseGoldDisplay();
            m_Collecting = false;
            m_ClaimBtnRT.gameObject.SetActive(true);
            SetButtons(true);
        }
        private async UniTask BouncePropTargetsAsync(HashSet<RectTransform> targets, System.Threading.CancellationToken token)
        {
            if (targets.Count == 0) return;
            var homeTarget = GameEntry.UI?.GetMainPanel()?.HomeRewardTarget;
            var scales = new Dictionary<RectTransform, Vector3>();
            Sequence bounce = null;
            try
            {
                foreach (var target in targets)
                {
                    if (target == homeTarget || !TryGetScreenTarget(target, out _)) continue;
                    Vector3 scale = target.localScale;
                    scales.Add(target, scale);
                    bounce ??= DOTween.Sequence().SetAutoKill(false).SetUpdate(true);
                    bounce.Insert(0, target.DOPunchScale(scale * .10f, .28f, 2, .35f));
                }
                if (bounce != null) await bounce.AwaitForComplete(TweenCancelBehaviour.CancelAwait, token);
            }
            finally
            {
                bounce?.Kill();
                foreach (var pair in scales) if (pair.Key != null) pair.Key.localScale = pair.Value;
            }
        }

        private bool TryGetScreenTarget(Transform target, out Vector2 position)
        {
            position = default;
            if (target == null || !target.gameObject.activeInHierarchy) return false;
            var targetCanvas = target.GetComponentInParent<Canvas>()?.rootCanvas;
            if (targetCanvas == null) return false;
            Camera camera = targetCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? targetCanvas.worldCamera : null;
            Vector3 center = target is RectTransform rect ? rect.TransformPoint(rect.rect.center) : target.position;
            position = RectTransformUtility.WorldToScreenPoint(camera, center);
            return GetComponent<Canvas>().rootCanvas.pixelRect.Contains(position);
        }

        private bool TryGetTargetPosition(RewardClaimItem item, out Vector2 position, out bool usesStartAnchor,
            out RectTransform propTarget)
        {
            usesStartAnchor = false;
            propTarget = null;
            Canvas canvas = GetComponent<Canvas>().rootCanvas;
            Rect viewport = canvas.pixelRect;
            var target = item.Target != null ? item.Target : item.LegacyTarget as Transform;
            if (TryGetScreenTarget(target, out position))
            {
                if (item.IsProp) propTarget = target as RectTransform;
                return true;
            }
            if (item.LegacyTarget is Vector2 v2 && viewport.Contains(v2)) { position = v2; return true; }
            if (item.LegacyTarget is Vector3 v3 && viewport.Contains(v3)) { position = v3; return true; }
            if (item.IsGold)
                return RewardFlightUIPanel.TryGetPublicRewardTarget(RewardFlightKind.Gold, canvas, out position);
            if (item.IsProp)
            {
                if (TryGetScreenTarget(m_Data?.PropTarget, out position))
                {
                    propTarget = m_Data.PropTarget;
                    return true;
                }
                usesStartAnchor = RewardFlightUIPanel.TryGetPublicRewardTarget(RewardFlightKind.Prop, canvas, out position);
                return usesStartAnchor;
            }
            position = default;
            return false;
        }
        private Camera GetUICamera()
        {
            var canvas = GetComponent<Canvas>();
            return canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        }
        protected override void OnClose(bool isShutdown, object userData)
        {
            m_Version++;
            var data = m_Data;
            bool collected = m_Collected;
            data?.MarkPresentationClosed();
            m_Data = null;
            m_ChestRewardData = null;
            m_Lifetime?.Cancel(); m_Lifetime?.Dispose(); m_Lifetime = null;
            m_Fade?.Kill(false); m_Fade = null;
            m_RevealPlayer.StopAndReset();
            foreach (var item in m_Items) { item.StopEffects(); Destroy(item.gameObject); }
            m_Items.Clear();
            data?.ReleaseGoldDisplay();
            base.OnClose(isShutdown, userData);
            if (!isShutdown) data?.OnClosed?.Invoke(collected);
        }
    }
}
