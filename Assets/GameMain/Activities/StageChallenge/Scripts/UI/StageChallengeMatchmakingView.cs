using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.StageChallenge.UI
{
    /// <summary>Animates authored avatar slots and the logical player counter; owns no matchmaking rules.</summary>
    public sealed class StageChallengeMatchmakingView : MonoBehaviour
    {
        [SerializeField] private StageChallengeAvatarCellView[] m_Avatars = Array.Empty<StageChallengeAvatarCellView>();
        [SerializeField] private TMP_Text m_Count;
        [SerializeField] private Button m_ContinueButton;
        [SerializeField] private CanvasGroup m_ContinueHint;
        [SerializeField, Min(0.1f)] private float m_Duration = 2.4f;
        private Sequence m_Sequence;
        private Vector3[] m_Scales;
        private bool m_AudioSuppressed;
        public bool IsComplete { get; private set; }

        public void Play(StageChallengeSnapshot snapshot)
        {
            Stop();
            if (snapshot == null) return;
            if (m_Scales == null)
            {
                m_Scales = new Vector3[m_Avatars.Length];
                for (int i = 0; i < m_Avatars.Length; i++)
                    m_Scales[i] = m_Avatars[i].transform.localScale;
            }
            var database = GameEntry.CustomConfig == null ? null : GameEntry.CustomConfig.AvatarConfig;
            var avatars = database == null ? null : database.GetAllAvatars();
            int total = Mathf.Max(1, snapshot.JoinedUserCount);
            SetCount(0, total);
            var sequence = DOTween.Sequence().SetUpdate(true).AppendInterval(m_Duration);
            m_Sequence = sequence;
            float popDuration = Mathf.Min(.18f, m_Duration * .1f);
            for (int i = 0; i < m_Avatars.Length; i++)
            {
                var cell = m_Avatars[i];
                bool isPlayer = i == 0;
                if (database != null)
                    StageChallengeMainUIPanel.BindAvatarCell(cell, database, avatars, snapshot, i, isPlayer);
                cell.SetVisible(false);
                cell.transform.localScale = Vector3.zero;
                // Leave a beat after the last opponent, then reveal the player's own avatar.
                float at = isPlayer
                    ? m_Duration * .875f
                    : Mathf.Lerp(.075f, .75f, (i - 1f) / Mathf.Max(1, m_Avatars.Length - 2)) * m_Duration;
                int joined = isPlayer ? total : (int)((long)i * total / m_Avatars.Length);
                sequence.InsertCallback(at, () =>
                {
                    cell.SetVisible(true);
                    SetCount(joined, total);
                    PlayCue(SoundId.SFX_Challenge_MatchTick);
                });
                sequence.Insert(at, cell.transform.DOScale(m_Scales[i], popDuration).SetEase(Ease.OutBack));
            }
            sequence.OnComplete(() =>
            {
                m_Sequence = null;
                IsComplete = true;
                SetCount(total, total);
                if (m_ContinueButton != null) m_ContinueButton.interactable = true;
                if (m_ContinueHint != null) m_ContinueHint.alpha = 1f;
                PlayCue(SoundId.SFX_Challenge_Ready);
            });
        }

        public void SetAudioSuppressed(bool suppressed) => m_AudioSuppressed = suppressed;

        private void PlayCue(int soundId)
        {
            if (!m_AudioSuppressed && Application.isPlaying)
                GameEntry.Sound?.PlayUISound(soundId);
        }

        private void SetCount(int count, int total)
        {
            if (m_Count != null) m_Count.SetText("{0}/{1}", count, total);
        }

        public void Stop()
        {
            m_Sequence?.Kill(false);
            m_Sequence = null;
            IsComplete = false;
            if (m_ContinueButton != null) m_ContinueButton.interactable = false;
            if (m_ContinueHint != null) m_ContinueHint.alpha = 0f;
            if (m_Scales == null) return;
            for (int i = 0; i < m_Avatars.Length; i++)
                if (m_Avatars[i] != null) m_Avatars[i].transform.localScale = m_Scales[i];
        }

        private void OnDisable() => Stop();
        private void OnDestroy() => Stop();
    }
}
