using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.Race.UI
{
    public sealed class RaceLaneView : MonoBehaviour
    {
        [SerializeField] private int m_LaneIndex;

        [SerializeField] private TMP_Text m_PlayerNameText;
        [SerializeField] private TMP_Text m_Rank;
        [SerializeField] private Graphic m_Car;
        [SerializeField] private UI_AvatarBox m_Avatar;
        [SerializeField] private RectTransform m_RankTransform;
        [SerializeField] private RectTransform m_CarTransform;
        [SerializeField] private float m_RankOffset = 8f;
        [SerializeField, Range(0.1f, 1f)] private float m_TrackTravel01 = 0.87f;
        [SerializeField] private bool m_Horizontal;
        [SerializeField] private bool m_RankFollowsRacer = true;
        [SerializeField] private Image m_RankBadge;
        [SerializeField] private Sprite[] m_RankBadgeSprites;

        private bool m_CarBasePositionInitialized;
        private Vector2 m_CarBaseAnchoredPosition;
        private float m_DisplayedPosition;
        private bool m_ProgressInitialized;
        private float m_DisplayedProgress;
        private float m_ProgressStart;
        private float m_TargetProgress;
        private float m_ProgressElapsed;
        private float m_ProgressDuration;
        private float m_CrossingElapsed;

        public bool HasCrossedFinish => m_DisplayedProgress >= 1f && m_CrossingElapsed >= .2f;
        public bool IsProgressAnimationComplete => m_ProgressInitialized && Mathf.Approximately(m_DisplayedProgress, m_TargetProgress) &&
            (m_TargetProgress < 1f || HasCrossedFinish);
        public float PresentedProgress => HasCrossedFinish ? 1f : Mathf.Min(m_DisplayedProgress, .999f);

        public void ResetProgressPresentation() => m_ProgressInitialized = false;

        public void BindAnimated(RaceRacerSnapshot racer, bool showRank, float previouslyPresentedProgress)
        {
            Bind(racer, showRank, false);
            if (!m_ProgressInitialized)
            {
                m_DisplayedProgress = m_TargetProgress = Mathf.Clamp01(previouslyPresentedProgress);
                m_CrossingElapsed = m_DisplayedProgress >= 1f ? .2f : 0f;
                m_ProgressInitialized = true;
                ApplyPresentedPosition();
            }
            float target = Mathf.Clamp01(racer.Progress01);
            if (!Mathf.Approximately(target, m_TargetProgress))
            {
                m_ProgressStart = m_DisplayedProgress;
                m_TargetProgress = target;
                m_ProgressElapsed = 0f;
                m_ProgressDuration = target >= 1f ? .65f + .12f * Mathf.Max(0, racer.Rank - 1) : .7f;
                if (target < 1f || m_DisplayedProgress < 1f) m_CrossingElapsed = 0f;
            }
        }

        public void AdvanceProgressAnimation(float unscaledDeltaTime)
        {
            if (!m_ProgressInitialized || m_CarTransform == null) return;
            if (!Mathf.Approximately(m_DisplayedProgress, m_TargetProgress))
            {
                m_ProgressElapsed += unscaledDeltaTime;
                m_DisplayedProgress = Mathf.Lerp(m_ProgressStart, m_TargetProgress, Mathf.Clamp01(m_ProgressElapsed / m_ProgressDuration));
            }
            if (Mathf.Approximately(m_DisplayedProgress, m_TargetProgress)) m_DisplayedProgress = m_TargetProgress;
            if (m_DisplayedProgress >= 1f) m_CrossingElapsed = Mathf.Min(.2f, m_CrossingElapsed + unscaledDeltaTime);
            ApplyPresentedPosition();
            UpdateRankPosition();
        }

        private void ApplyPresentedPosition()
        {
            if (m_CarTransform == null) return;
            float position = m_DisplayedProgress * m_TrackTravel01;
            if (m_DisplayedProgress >= 1f)
            {
                float end = m_TrackTravel01 + .12f;
                if (m_Horizontal && !m_RankFollowsRacer && m_RankTransform != null && m_CarTransform.parent is RectTransform track && track.rect.width > 0)
                {
                    float distance = track.InverseTransformPoint(m_RankTransform.position).x - track.InverseTransformPoint(m_CarTransform.position).x;
                    float margin = m_CarTransform.rect.width * m_CarTransform.localScale.x * .15f;
                    end = Mathf.Max(m_TrackTravel01 + .04f, m_DisplayedPosition + (distance + margin) / track.rect.width);
                }
                position = Mathf.Lerp(m_TrackTravel01, end, Mathf.Clamp01(m_CrossingElapsed / .2f));
            }
            UpdateCarPosition(position);
        }

        public void SetLaneIndex(int index) => m_LaneIndex = index;

        public void BindSerializedReferences(TMP_Text playerNameText, TMP_Text rank, Graphic car,
            UI_AvatarBox avatar, RectTransform rankTransform, RectTransform carTransform)
        {
            m_PlayerNameText = playerNameText;
            m_Rank = rank;
            m_Car = car;
            m_Avatar = avatar;
            m_RankTransform = rankTransform;
            m_CarTransform = carTransform;
        }

        public void Bind(RaceRacerSnapshot racer, bool showRank = true) => Bind(racer, showRank, true);

        private void Bind(RaceRacerSnapshot racer, bool showRank, bool immediate)
        {
            if (racer == null) return;

            if (m_PlayerNameText != null)
                m_PlayerNameText.text = racer.IsPlayer ? GameEntry.SaveData.PlayerName : racer.DisplayName;
            bool rankVisible = showRank && (!m_Horizontal || (racer.Rank > 0 && racer.Rank <= 3));
            Sprite rankBadge = m_RankBadgeSprites != null && racer.Rank > 0 && racer.Rank <= m_RankBadgeSprites.Length
                ? m_RankBadgeSprites[racer.Rank - 1] : null;
            if (m_RankBadge != null)
            {
                m_RankBadge.sprite = rankBadge;
                m_RankBadge.enabled = rankVisible && rankBadge != null;
            }
            if (m_Rank != null)
            {
                m_Rank.text = racer.Rank.ToString();
                m_Rank.color = RaceUiFactory.RankColor(racer.Rank);
                m_Rank.gameObject.SetActive(rankVisible && (m_RankBadge == null || rankBadge == null));
            }

            if (m_CarTransform != null && immediate)
            {
                float position = Mathf.Clamp01(racer.Progress01) * m_TrackTravel01;
                UpdateCarPosition(position);
            }

            UpdateRankPosition();
            BindAvatar(racer.IsPlayer);
        }

        private void UpdateCarPosition(float normalizedPosition)
        {
            m_DisplayedPosition = normalizedPosition;
            if (!m_CarBasePositionInitialized)
            {
                m_CarBaseAnchoredPosition = m_CarTransform.anchoredPosition;
                m_CarBasePositionInitialized = true;
            }

            // Fix the movement-axis anchors so progress never stretches the racer image.
            if (m_Horizontal)
                m_CarTransform.anchorMax = new Vector2(m_CarTransform.anchorMin.x, m_CarTransform.anchorMax.y);
            else
                m_CarTransform.anchorMax = new Vector2(m_CarTransform.anchorMax.x, m_CarTransform.anchorMin.y);

            RectTransform parent = m_CarTransform.parent as RectTransform;
            float travel = parent == null ? 0f : (m_Horizontal ? parent.rect.width : parent.rect.height) * normalizedPosition;
            Vector2 direction = m_Horizontal ? Vector2.right : Vector2.up;
            m_CarTransform.anchoredPosition = m_CarBaseAnchoredPosition + direction * travel;
        }

        private void UpdateRankPosition()
        {
            if (!m_RankFollowsRacer || m_RankTransform == null || m_CarTransform == null) return;

            var corners = new Vector3[4];
            m_CarTransform.GetWorldCorners(corners);
            Vector3 carTopCenter = (corners[1] + corners[2]) * 0.5f;
            float rankHalfHeight = m_RankTransform.rect.height * m_RankTransform.lossyScale.y * 0.5f;
            m_RankTransform.position = carTopCenter + Vector3.up * (m_RankOffset + rankHalfHeight);
            if (m_RankTransform.GetSiblingIndex() < m_CarTransform.GetSiblingIndex())
                m_RankTransform.SetAsLastSibling();
        }

        private void BindAvatar(bool isPlayer)
        {
            if (m_Avatar == null) return;

            AvatarDatabaseSO database = GameEntry.CustomConfig == null ? null : GameEntry.CustomConfig.AvatarConfig;
            if (database == null) return;

            Sprite avatar = null;
            Sprite frame = null;
            if (isPlayer)
            {
                if (database.TryGetAvatar(GameEntry.SaveData.AvatarId, out AvatarEntrySO avatarEntry))
                    avatar = avatarEntry.sprite;
                if (database.TryGetFrame(GameEntry.SaveData.AvatarFrameId, out AvatarFrameEntrySO frameEntry))
                    frame = frameEntry.sprite;
            }
            else
            {
                IReadOnlyList<AvatarEntrySO> avatars = database.GetAllAvatars();
                if (avatars.Count > 0)
                {
                    AvatarEntrySO entry = avatars[m_LaneIndex % avatars.Count];
                    if (entry != null) avatar = entry.sprite;
                }
                IReadOnlyList<AvatarFrameEntrySO> frames = database.GetAllFrames();
                if (frames.Count > 0)
                {
                    AvatarFrameEntrySO entry = frames[m_LaneIndex % frames.Count];
                    if (entry != null) frame = entry.sprite;
                }
            }
            m_Avatar.SetAvatar(avatar);
            m_Avatar.SetFrame(frame);
        }
    }
}
