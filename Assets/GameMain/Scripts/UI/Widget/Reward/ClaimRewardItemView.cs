using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    /// <summary>Bounded, reusable display effects. No flight or reward settlement here.</summary>
    public sealed class ClaimRewardItemView : MonoBehaviour
    {
        [SerializeField] private Image m_Icon;
        [SerializeField] private TMP_Text m_Quantity;
        [SerializeField] private RectTransform m_Light;
        [SerializeField] private CanvasGroup m_Fade;
        [SerializeField] private RectTransform[] m_Sparkles;
        private readonly List<Tween> m_Effects = new();
        public RectTransform Rect => (RectTransform)transform;
        public Vector3 IconPosition => m_Icon.transform.position;

        public void Bind(RewardItemViewData data)
        {
            m_Icon.sprite = data.Icon;
            m_Icon.enabled = data.Icon != null;
            // Items are created after the form's localization pass; inherit its current language font.
            if (UGuiForm.TMP_MainFont != null && m_Quantity.font != UGuiForm.TMP_MainFont)
                m_Quantity.font = UGuiForm.TMP_MainFont;
            m_Quantity.text = data.Text ?? string.Empty;
        }
        public void Show(float delay) => Show(delay, null);

        internal void Show(float delay, TweenCallback onReveal)
        {
            StopEffects();
            Rect.localScale = Vector3.zero;
            m_Fade.alpha = 0;
            m_Effects.Add(Rect.DOScale(1, 0.35f).SetEase(Ease.OutBack).SetDelay(delay).SetUpdate(true)
                .OnStart(onReveal));
            m_Effects.Add(m_Fade.DOFade(1, 0.2f).SetDelay(delay).SetUpdate(true));
            m_Light.localEulerAngles = Vector3.zero;
            m_Effects.Add(m_Light.DOLocalRotate(new Vector3(0, 0, 360), 5f, RotateMode.FastBeyond360)
                .SetEase(Ease.Linear).SetLoops(-1).SetUpdate(true));
            foreach (var star in m_Sparkles)
            {
                star.gameObject.SetActive(true);
                star.localScale = Vector3.zero;
                var graphic = star.GetComponent<Image>();
                var color = graphic.color; color.a = 0; graphic.color = color;
                float scale = Random.Range(0.5f, 1f);
                var sequence = DOTween.Sequence().SetUpdate(true).AppendInterval(delay + Random.Range(0, 0.5f));
                sequence.AppendCallback(() => star.anchoredPosition = Random.insideUnitCircle.normalized * Random.Range(85f, 125f));
                sequence.Append(graphic.DOFade(1, 0.12f)).Join(star.DOScale(scale, 0.15f).SetEase(Ease.OutBack));
                sequence.AppendInterval(0.1f).Append(graphic.DOFade(0, 0.25f)).Join(star.DOScale(0.2f, 0.25f));
                sequence.AppendInterval(0.12f).SetLoops(-1);
                m_Effects.Add(sequence);
            }
        }
        public void Hide()
        {
            StopEffects();
            m_Effects.Add(Rect.DOScale(0, 0.2f).SetEase(Ease.InBack).SetUpdate(true));
            m_Effects.Add(m_Fade.DOFade(0, 0.2f).SetUpdate(true));
        }

        public void StopEffects()
        {
            foreach (var effect in m_Effects) effect?.Kill(false);
            m_Effects.Clear();
            foreach (var star in m_Sparkles) star.gameObject.SetActive(false);
        }
        private void OnDisable() => StopEffects();
    }
}
