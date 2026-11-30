using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    /// <summary>没有专用动画素材时，在领奖页播放宝箱图片的开箱过渡。</summary>
    public sealed class SpriteChestRevealAnimation : RewardRevealAnimation
    {
        [SerializeField] private Image m_Icon;
        [SerializeField] private int m_OpenSoundId = -1;
        private RewardChestStyleSO m_Style;
        private Sequence m_Sequence;

        public override void SetChestStyle(RewardChestStyleSO style) => m_Style = style;

        protected override void OnPlay(int variant)
        {
            if (m_Icon == null || m_Style == null || m_Style.ClosedSprite == null)
            {
                NotifyReveal();
                return;
            }
            m_Icon.sprite = m_Style.ClosedSprite;
            m_Icon.preserveAspect = true;
            m_Sequence = DOTween.Sequence().SetUpdate(UseUnscaledTime);
            m_Sequence.Append(m_Icon.transform.DOPunchRotation(new Vector3(0, 0, 12), 0.45f, 5, 0.5f));
            m_Sequence.AppendCallback(() =>
            {
                m_Icon.sprite = m_Style.OpenedSprite != null ? m_Style.OpenedSprite : m_Style.ClosedSprite;
                PlaySound(m_OpenSoundId);
            });
            m_Sequence.Append(m_Icon.transform.DOScale(1.08f, 0.18f).SetEase(Ease.OutBack));
            m_Sequence.AppendInterval(0.3f);
            m_Sequence.AppendCallback(NotifyReveal);
        }

        protected override void OnStop()
        {
            m_Sequence?.Kill();
            m_Sequence = null;
            if (m_Icon == null) return;
            m_Icon.transform.localRotation = Quaternion.identity;
            m_Icon.transform.localScale = Vector3.one;
        }
    }
}
