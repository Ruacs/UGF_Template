using UnityEngine;

namespace Lokas.Activities.StageChallenge.UI
{
    /// <summary>Small unscaled decorative motion; never targets the gameplay landing anchors.</summary>
    public sealed class StageChallengeIdleMotion : MonoBehaviour
    {
        [SerializeField] private Vector2 m_Travel = new Vector2(0, 3);
        [SerializeField] private Vector2 m_ScaleAmplitude = new Vector2(.006f, .012f);
        [SerializeField] private float m_Period = 3.6f;
        [SerializeField] private float m_Phase;
        private RectTransform m_Rect;
        private Vector2 m_Position;
        private Vector3 m_Scale;
        private float m_Elapsed;

        private void OnEnable()
        {
            m_Rect = (RectTransform)transform;
            m_Position = m_Rect.anchoredPosition;
            m_Scale = m_Rect.localScale;
            m_Elapsed = 0;
        }

        private void Update()
        {
            m_Elapsed += Time.unscaledDeltaTime;
            float wave = Mathf.Sin(m_Elapsed * Mathf.PI * 2 / Mathf.Max(.1f, m_Period) + m_Phase);
            m_Rect.anchoredPosition = m_Position + m_Travel * wave;
            m_Rect.localScale = Vector3.Scale(m_Scale,
                new Vector3(1 + m_ScaleAmplitude.x * wave, 1 + m_ScaleAmplitude.y * wave, 1));
        }

        private void OnDisable()
        {
            if (m_Rect == null) return;
            m_Rect.anchoredPosition = m_Position;
            m_Rect.localScale = m_Scale;
        }
    }
}
