using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.WinStreak.UI
{
    /// <summary>塔段的业务类型；独立预制体分别编辑各自的布局。</summary>
    public enum TowerType
    {
        Top = 0,
        Main = 1,
        Bottom = 2
    }

    [Serializable]
    public struct WinStreakNodeStyle
    {
        [Tooltip("未领取：例如 purple / pink。")]
        public Sprite DefaultSprite;
        [Tooltip("领取后：与本组默认图配对，例如 blue / green。")]
        public Sprite ClaimedSprite;
    }

    /// <summary>
    /// 连胜塔中的一个节点。奖励节点绑定检查点快照，底部节点使用 BindBottom 单独绑定。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WinStreakCheckpointRowView : MonoBehaviour
    {
        [SerializeField] private TowerType m_TowerType = TowerType.Main;
        [Tooltip("塔顶海面裁剪区域；可见时保持背景与塔体同步。")]
        [SerializeField] private RectTransform m_SurfaceRect;

        [SerializeField] private RectTransform m_StageBoxRT;
        [SerializeField] private RectTransform m_CheckpointBadgeRT;
        [SerializeField] private RectTransform m_ProgressTrackRT;

        [Header("Labels")]
        [SerializeField] private TMP_Text m_Checkpoint;

        [Header("Visuals")]
        [SerializeField] private Image m_Tower;
        [SerializeField] private Image m_Chest;
        [SerializeField] private Image m_Stage;
        [Tooltip("当前节点负责的局部进度条；不是整个活动的总进度。")]
        [SerializeField] private Image m_ProgressFill;
        [SerializeField] private GameObject m_CheckpointBadge;
        [SerializeField] private GameObject m_ClaimedState;
        [Tooltip("平台图：0 张保留预制体图片；1 张全部复用；多张按节点序号循环，首个奖励从元素 0 开始。与宝箱档位无关。")]
        [SerializeField] private Sprite[] m_StageSprites;
        [SerializeField] private Image m_DefaultNode;
        [Tooltip("节点配色：0 组保留预制体图片；1 组全部复用；多组从下往上循环，首个奖励用第 0 组，塔底用最后一组。每组包含默认/已领取配对。")]
        [SerializeField] private WinStreakNodeStyle[] m_NodeStyles;
        [SerializeField] private RewardChestView m_ChestView;

        [Header("Interaction")]
        [SerializeField] private Button m_ClaimButton;

        private int m_VisualIndex;
        private Action m_ClaimAction;
        private int m_SegmentStart;
        private int m_SegmentEnd;
        private int m_ClaimCheckpoint = -1;
        private bool m_CanClaim;
        [SerializeField] private WinStreakArtLayer m_ArtLayer;
        private WinStreakArtLayer m_StageArtLayer;

        public TowerType Type => m_TowerType;
        public RectTransform SurfaceRect => m_SurfaceRect;
        public int SegmentStart => m_SegmentStart;
        public int SegmentEnd => m_SegmentEnd;

        private void Awake()
        {
            ResolveOptionalReferences();
            if (m_ClaimButton != null) m_ClaimButton.AddSafeClickWithSound(OnClickClaim);
            // The authored row is also used as a runtime template. Keep the action hidden until
            // Bind supplies a reached, claimable checkpoint.
            SetClaimButtonVisible(-1f);
            SetTower(m_TowerType);
        }

        private void OnDisable()
        {
            m_ClaimAction = null;
            m_ClaimCheckpoint = -1;
            m_CanClaim = false;
        }

        public void ConfigureArtLayer(Canvas owner, RectTransform viewport)
        {
            if (owner == null || viewport == null) return;
            if (m_ArtLayer != null)
                m_ArtLayer.Configure(owner, viewport, m_TowerType == TowerType.Top ? -1 : -2);
            // StageBox also owns the chest/tooltip foreground. Only its rock platform belongs
            // behind the progress track; keep its authored transform and viewport clipping.
            if (m_Stage != null)
            {
                if (m_StageArtLayer == null)
                    m_StageArtLayer = m_Stage.GetComponent<WinStreakArtLayer>() ?? m_Stage.gameObject.AddComponent<WinStreakArtLayer>();
                m_StageArtLayer.Configure(owner, viewport, -1);
            }
        }
        /// <summary>设置业务类型；独立预制体不在绑定时改写美术布局。</summary>
        public void SetTowerType(TowerType towerType)
        {
            m_TowerType = towerType;
            SetTower(towerType);
        }

        /// <summary>
        /// 绑定奖励检查点及其局部塔段。进度仍由活动累计值提供，但 fill 只计算本段范围。
        /// </summary>
        public void Bind(WinStreakCheckpointSnapshot checkpoint, float currentProgress, int segmentStart,
            int segmentEnd, Action claimAction)
        {
            if (checkpoint == null)
            {
                m_ClaimAction = null;
                gameObject.SetActive(false);
                return;
            }

            ResolveOptionalReferences();
            gameObject.SetActive(true);
            m_ClaimAction = claimAction;
            m_SegmentStart = segmentStart;
            m_SegmentEnd = segmentEnd;
            m_ClaimCheckpoint = checkpoint.Checkpoint;
            m_CanClaim = checkpoint.CanClaim;
            SetTower(m_TowerType);

            if (m_Checkpoint != null) m_Checkpoint.SetText(checkpoint.Checkpoint.ToString());
            SetChestSprite(checkpoint);
            SetCheckpointState(checkpoint.IsClaimed);
            SetSegmentProgress(currentProgress, segmentStart, segmentEnd);

            SetRewardVisible(true);
            if (m_ChestView != null) m_ChestView.SetRewards(checkpoint.Rewards);
            SetClaimButtonVisible(currentProgress);
        }

        /// <summary>
        /// 绑定无奖励的塔底。它默认显示为已领取，只有累计值达到 first checkpoint 时填满进度。
        /// </summary>
        public void BindBottom(int firstCheckpoint, float currentProgress)
        {
            ResolveOptionalReferences();
            gameObject.SetActive(true);
            m_ClaimAction = null;
            m_ClaimCheckpoint = -1;
            m_CanClaim = false;
            SetTowerType(TowerType.Bottom);

            // The base marker is the already-complete level immediately before the first reward.
            // Its only outgoing segment is the one that completes at the first reward checkpoint.
            int baseCheckpoint = Mathf.Max(0, firstCheckpoint - 1);
            m_SegmentStart = baseCheckpoint;
            m_SegmentEnd = firstCheckpoint;
            if (m_Checkpoint != null) m_Checkpoint.SetText(baseCheckpoint.ToString());
            SetRewardVisible(false);
            SetStageVisible(false);
            SetCheckpointState(claimed: true);
            SetSegmentProgress(currentProgress);
            SetClaimButtonVisible(currentProgress);
        }

        /// <summary>兼容旧调用方的单检查点绑定入口。</summary>
        public void Bind(WinStreakCheckpointSnapshot checkpoint, Action claimAction)
        {
            int checkpointValue = checkpoint != null ? checkpoint.Checkpoint : 0;
            Bind(checkpoint, checkpointValue, checkpointValue, checkpointValue, claimAction);
        }

        public static float CalculateSegmentProgress(int currentProgress, int segmentStart, int segmentEnd)
        {
            return CalculateSegmentProgress((float)currentProgress, segmentStart, segmentEnd);
        }

        public static float CalculateSegmentProgress(float currentProgress, int segmentStart, int segmentEnd)
        {
            if (segmentEnd <= segmentStart)
                return currentProgress >= segmentEnd ? 1f : 0f;
            return Mathf.Clamp01((currentProgress - segmentStart) / (float)(segmentEnd - segmentStart));
        }

        /// <summary>按活动累计值立即更新当前塔段的局部填充。</summary>
        public void SetProgress(float currentProgress)
        {
            SetSegmentProgress(currentProgress);
            SetClaimButtonVisible(currentProgress);
        }

        public bool ContainsProgress(float currentProgress)
        {
            if (m_TowerType == TowerType.Top)
                return currentProgress >= m_SegmentEnd;
            return currentProgress >= m_SegmentStart && currentProgress <= m_SegmentEnd;
        }

        /// <summary>取得累计进度在本塔段轨道上的世界坐标，供 Character 与 Fill 共用。</summary>
        public bool TryGetProgressWorldPosition(float currentProgress, out Vector3 worldPosition)
        {
            if (m_TowerType == TowerType.Top || m_ProgressTrackRT == null)
            {
                if (m_CheckpointBadgeRT == null)
                {
                    worldPosition = default;
                    return false;
                }

                worldPosition = m_CheckpointBadgeRT.TransformPoint(m_CheckpointBadgeRT.rect.center);
                return true;
            }

            float progress = CalculateSegmentProgress(currentProgress, m_SegmentStart, m_SegmentEnd);
            Rect trackRect = m_ProgressTrackRT.rect;
            Vector3 localPoint = new Vector3(trackRect.center.x,
                Mathf.Lerp(trackRect.yMin, trackRect.yMax, progress), 0f);
            worldPosition = m_ProgressTrackRT.TransformPoint(localPoint);
            return true;
        }

        private void OnClickClaim()
        {
            m_ClaimAction?.Invoke();
        }

        private void ResolveOptionalReferences()
        {
            if (m_ChestView == null && m_Chest != null)
                m_ChestView = m_Chest.GetComponentInParent<RewardChestView>();
        }

        /// <summary>首个奖励为 0，向上递增；塔底为 -1。按顺序而非检查点数值交替。</summary>
        public void SetVisualIndex(int index)
        {
            m_VisualIndex = index;
            ApplyVisualStyle();
        }

        private void ApplyVisualStyle()
        {
            if (m_Stage != null && m_StageSprites != null && m_StageSprites.Length > 0)
                ApplySprite(m_Stage, m_StageSprites[CycleIndex(m_StageSprites.Length)]);
            if (m_NodeStyles == null || m_NodeStyles.Length == 0) return;
            WinStreakNodeStyle style = m_NodeStyles[CycleIndex(m_NodeStyles.Length)];
            ApplySprite(m_DefaultNode, style.DefaultSprite);
            if (m_ClaimedState != null)
                ApplySprite(m_ClaimedState.GetComponent<Image>(), style.ClaimedSprite);
        }

        private int CycleIndex(int count) => ((m_VisualIndex % count) + count) % count;

        private static void ApplySprite(Image image, Sprite sprite)
        {
            if (image == null || sprite == null) return;
            image.sprite = sprite;
            image.enabled = true;
        }

        private void SetChestSprite(WinStreakCheckpointSnapshot checkpoint)
        {
            if (m_Chest == null) return;
            RewardChestStyleSO style = checkpoint.Reward != null ? checkpoint.Reward.ChestStyle : null;
            Sprite sprite = style != null
                ? checkpoint.IsClaimed && style.OpenedSprite != null ? style.OpenedSprite : style.ClosedSprite
                : null;
            m_Chest.sprite = sprite;
            m_Chest.enabled = sprite != null;
        }

        private void SetTower(TowerType towerType)
        {
            if (m_ProgressTrackRT != null) m_ProgressTrackRT.gameObject.SetActive(towerType != TowerType.Top);
            SetStageVisible(towerType != TowerType.Bottom);
            SetRewardVisible(towerType != TowerType.Bottom);
        }

        private void SetCheckpointState(bool claimed)
        {
            ApplyVisualStyle();
            SetActive(m_ClaimedState, claimed);
            if (m_DefaultNode != null) m_DefaultNode.gameObject.SetActive(!claimed);

            if (m_CheckpointBadge == null) return;

            // Some authored versions put ClaimedState inside CheckpointBadge, while others use
            // sibling objects. Keep the container alive for the nested version.
            bool claimedNested = m_ClaimedState != null &&
                                 m_ClaimedState.transform.IsChildOf(m_CheckpointBadge.transform);
            m_CheckpointBadge.SetActive(!claimed || claimedNested);
        }

        private void SetStageVisible(bool visible)
        {
            if (m_StageBoxRT != null && m_StageBoxRT != transform)
                m_StageBoxRT.gameObject.SetActive(visible);
            else if (m_Stage != null)
                m_Stage.gameObject.SetActive(visible);
        }

        private void SetRewardVisible(bool visible)
        {
            GameObject rewardRoot = FindRewardRoot();
            if (rewardRoot != null && rewardRoot.transform != transform)
                rewardRoot.SetActive(visible);

            if (rewardRoot == null)
            {
                if (m_Chest != null) m_Chest.gameObject.SetActive(visible);
            }

            if (!visible) SetClaimButtonVisible(-1f);
        }

        private void SetClaimButtonVisible(float currentProgress)
        {
            if (m_ClaimButton == null || m_ClaimButton.transform == transform) return;

            // A claim action is only presented after the animated/displayed progress reaches
            // this row's checkpoint. This also prevents a newly reached reward from appearing
            // before the progress animation has visually arrived at its marker.
            bool visible = m_CanClaim && m_ClaimCheckpoint >= 0 &&
                           currentProgress >= m_ClaimCheckpoint;
            m_ClaimButton.gameObject.SetActive(visible);
            m_ClaimButton.interactable = visible;
        }

        private GameObject FindRewardRoot()
        {
            if (m_ChestView != null) return m_ChestView.gameObject;
            Transform chestParent = m_Chest != null ? m_Chest.transform.parent : null;
            if (chestParent != null && chestParent != transform) return chestParent.gameObject;

            return null;
        }

        private void SetSegmentProgress(float currentProgress, int segmentStart, int segmentEnd)
        {
            ApplySegmentProgress(CalculateSegmentProgress(currentProgress, segmentStart, segmentEnd));
        }

        private void SetSegmentProgress(float currentProgress)
        {
            SetSegmentProgress(currentProgress, m_SegmentStart, m_SegmentEnd);
        }

        private void ApplySegmentProgress(float progress)
        {
            if (m_ProgressFill == null) return;
            progress = Mathf.Clamp01(progress);
            if (m_ProgressFill.type == Image.Type.Filled)
            {
                m_ProgressFill.fillAmount = progress;
                return;
            }

            RectTransform rect = m_ProgressFill.rectTransform;
            Vector2 max = rect.anchorMax;
            max.y = progress;
            rect.anchorMax = max;
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null) target.SetActive(active);
        }
    }
}
