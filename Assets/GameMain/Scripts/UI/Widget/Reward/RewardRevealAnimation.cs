using System;
using UnityEngine;

namespace Lokas
{
    /// <summary>Presentation only. A reveal signal never grants or collects a reward.</summary>
    public abstract class RewardRevealAnimation : MonoBehaviour
    {
        [SerializeField] private bool m_UseUnscaledTime = true;
        [SerializeField, Min(0.1f)] private float m_RevealTimeout = 10f;
        private Action m_OnReveal;
        private Action<int> m_OnSound;
        private float m_Elapsed;
        private bool m_Playing;

        protected bool UseUnscaledTime => m_UseUnscaledTime;

        public virtual void SetChestStyle(RewardChestStyleSO style) { }

        public void Play(int variant, Action onReveal, Action<int> onSound = null)
        {
            StopAndReset();
            m_OnReveal = onReveal;
            m_OnSound = onSound;
            m_Playing = true;
            OnPlay(variant);
        }

        // Public so an Animation Event can use the same signal as Spine and other players.
        public void NotifyReveal()
        {
            if (!m_Playing || m_OnReveal == null) return;
            Action callback = m_OnReveal;
            m_OnReveal = null;
            OnRevealed();
            callback();
        }

        public void StopAndReset()
        {
            m_Playing = false;
            m_OnReveal = null;
            m_OnSound = null;
            m_Elapsed = 0;
            OnStop();
        }

        protected void PlaySound(int soundId)
        {
            if (m_Playing && soundId >= 0) m_OnSound?.Invoke(soundId);
        }

        protected abstract void OnPlay(int variant);
        protected abstract void OnStop();
        protected virtual void OnRevealed() { }
        protected virtual void Tick(float deltaTime) { }

        private void Update()
        {
            if (!m_Playing) return;
            Tick(UseUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime);
            if (!m_Playing || m_OnReveal == null) return;
            m_Elapsed += Time.unscaledDeltaTime;
            if (m_Elapsed < m_RevealTimeout) return;
            Debug.LogWarning($"[RewardReveal] {name} did not signal reveal; showing rewards after timeout.", this);
            NotifyReveal();
        }

        protected virtual void OnDisable() => StopAndReset();
    }
}
