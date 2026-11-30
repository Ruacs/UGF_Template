using UnityEngine;

namespace Lokas
{
    /// <summary>Samples legacy Animation clips, including while the game is paused.</summary>
    [RequireComponent(typeof(Animation))]
    public sealed class AnimationRewardRevealAnimation : RewardRevealAnimation
    {
        [SerializeField] private AnimationClip[] m_Clips;
        private AnimationClip m_Clip;
        private float m_Time;
        private float m_RevealTime;

        protected override void OnPlay(int variant)
        {
            var animationComponent = GetComponent<Animation>();
            animationComponent.playAutomatically = false;
            animationComponent.Stop();
            // This component owns sampling. Legacy Animation's automatic evaluation
            // must not restore the previous/default clip's object-reference curves.
            animationComponent.enabled = false;
            m_Clip = m_Clips != null && m_Clips.Length > 0
                ? m_Clips[Mathf.Clamp(variant, 0, m_Clips.Length - 1)] : animationComponent.clip;
            if (m_Clip == null) { NotifyReveal(); return; }

            // SampleAnimation does not dispatch Animation Events. Forward this contract's
            // marker explicitly so scaled and unscaled playback have identical semantics.
            m_RevealTime = m_Clip.length;
            foreach (var marker in m_Clip.events)
                if (marker.functionName == nameof(NotifyReveal))
                    m_RevealTime = Mathf.Min(m_RevealTime, marker.time);
            m_Clip.SampleAnimation(gameObject, 0);
            if (m_RevealTime <= 0) NotifyReveal();
        }

        protected override void Tick(float deltaTime)
        {
            if (m_Clip == null) return;
            m_Time = Mathf.Min(m_Time + deltaTime, m_Clip.length);
            m_Clip.SampleAnimation(gameObject, m_Time);
            if (m_Time >= m_Clip.length) m_Clip = null;
            if (m_Time >= m_RevealTime) NotifyReveal();
        }

        protected override void OnStop()
        {
            m_Clip = null;
            m_Time = 0;
            var animationComponent = GetComponent<Animation>();
            if (animationComponent != null) animationComponent.Stop();
        }

    }
}
