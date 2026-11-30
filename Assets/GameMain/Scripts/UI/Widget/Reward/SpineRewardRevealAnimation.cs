using DG.Tweening;
using Spine;
using Spine.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    public sealed class SpineRewardRevealAnimation : RewardRevealAnimation
    {
        [SerializeField] private SkeletonGraphic m_Skeleton;
        [SerializeField] private string[] m_Skins;
        [SerializeField] private string m_IdleAnimation = "idle";
        [SerializeField] private string m_OpenAnimation = "open";
        [SerializeField] private string m_RevealEvent = "reveal";
        [SerializeField, Tooltip("Reveal only when the open track completes; ignores timed and Spine event reveal markers.")]
        private bool m_RevealOnOpenComplete;
        [SerializeField, Tooltip("For existing assets without a reveal event. Delay starts when open begins.")]
        private bool m_UseTimedReveal;
        [SerializeField, Min(0)] private float m_RevealDelay = 0.3f;
        [SerializeField] private bool m_HideOnReveal = true;
        [SerializeField] private int m_StartSoundId = -1;
        [SerializeField] private int m_OpenSoundId = -1;
        [SerializeField, Min(0)] private float m_OpenSoundDelay;
        [SerializeField] private int m_RevealSoundId = -1;
        private Sequence m_Sequence;
        private Tween m_HideTween;
        private Tween m_OpenSoundTween;
        private TrackEntry m_OpenTrack;

        protected override void OnPlay(int variant)
        {
            if (m_Skeleton == null) { NotifyReveal(); return; }
            m_Skeleton.Initialize(false);
            if (m_Skeleton.Skeleton == null) { NotifyReveal(); return; }
            if (m_Skeleton.allowMultipleCanvasRenderers)
            {
                // This Spine version uses RawImage children for submeshes. UGUI can
                // replace their mesh/material after LateUpdate, exposing the full atlas.
                // Register after UGUI's rebuild callback so Spine submits the final mesh.
                _ = CanvasUpdateRegistry.instance;
                Canvas.willRenderCanvases += RestoreSpineSubmeshes;
            }
            m_Skeleton.unscaledTime = UseUnscaledTime;
            if (m_Skins != null && m_Skins.Length > 0)
            {
                string skin = m_Skins[Mathf.Clamp(variant, 0, m_Skins.Length - 1)];
                if (m_Skeleton.Skeleton.Data.FindSkin(skin) != null)
                    m_Skeleton.Skeleton.SetSkin(skin);
            }
            m_Skeleton.Skeleton.SetSlotsToSetupPose();
            m_Skeleton.AnimationState.Apply(m_Skeleton.Skeleton);
            var idle = m_Skeleton.Skeleton.Data.FindAnimation(m_IdleAnimation);
            PlaySound(m_StartSoundId);
            if (idle != null) m_Skeleton.AnimationState.SetAnimation(0, m_IdleAnimation, false);
            m_Sequence = DOTween.Sequence().SetUpdate(UseUnscaledTime);
            m_Sequence.AppendInterval(idle != null ? idle.Duration : 0f);
            m_Sequence.AppendCallback(Open);
            if (m_UseTimedReveal && !m_RevealOnOpenComplete)
            {
                m_Sequence.AppendInterval(m_RevealDelay);
                m_Sequence.AppendCallback(NotifyReveal);
            }
        }

        private void Open()
        {
            if (m_Skeleton.Skeleton.Data.FindAnimation(m_OpenAnimation) == null)
            {
                NotifyReveal();
                return;
            }
            m_OpenTrack = m_Skeleton.AnimationState.SetAnimation(0, m_OpenAnimation, false);
            if (m_RevealOnOpenComplete) m_OpenTrack.Complete += OnOpenComplete;
            else m_OpenTrack.Event += OnSpineEvent;
            if (m_OpenSoundDelay <= 0) PlaySound(m_OpenSoundId);
            else m_OpenSoundTween = DOVirtual.DelayedCall(m_OpenSoundDelay,
                () => PlaySound(m_OpenSoundId)).SetUpdate(UseUnscaledTime);
        }

        private void OnSpineEvent(TrackEntry track, Spine.Event evt)
        {
            if (track == m_OpenTrack && evt.Data.Name == m_RevealEvent) NotifyReveal();
        }

        private void OnOpenComplete(TrackEntry track)
        {
            if (track == m_OpenTrack) NotifyReveal();
        }

        private void RestoreSpineSubmeshes()
        {
            if (m_Skeleton != null && m_Skeleton.isActiveAndEnabled && m_Skeleton.IsValid &&
                m_Skeleton.allowMultipleCanvasRenderers)
                m_Skeleton.UpdateMesh();
        }

        protected override void OnRevealed()
        {
            PlaySound(m_RevealSoundId);
            if (m_HideOnReveal)
                m_HideTween = transform.DOScale(0f, 0.3f).SetEase(Ease.InBack).SetUpdate(UseUnscaledTime);
        }

        protected override void OnStop()
        {
            Canvas.willRenderCanvases -= RestoreSpineSubmeshes;
            if (m_OpenTrack != null)
            {
                m_OpenTrack.Event -= OnSpineEvent;
                m_OpenTrack.Complete -= OnOpenComplete;
            }
            m_OpenTrack = null;
            m_Sequence?.Kill();
            m_Sequence = null;
            m_HideTween?.Kill();
            m_HideTween = null;
            m_OpenSoundTween?.Kill();
            m_OpenSoundTween = null;
            if (m_Skeleton != null) m_Skeleton.AnimationState?.ClearTracks();
            transform.localScale = Vector3.one;
        }
    }
}
