using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.StageChallenge.UI
{
    /// <summary>Two soft elliptical water rings. Uses the default UI material and needs no texture.</summary>
    [RequireComponent(typeof(CanvasRenderer)), DisallowMultipleComponent]
    public sealed class StageChallengeWaterRipple : MaskableGraphic
    {
        [SerializeField] private float m_Period = 3.8f;
        [SerializeField] private float m_Phase;
        [SerializeField, Range(.01f, .08f)] private float m_RingWidth = .018f;
        [SerializeField] private Color m_SubmergedShade = Color.clear;
        private float m_Elapsed;
        protected override void OnEnable() { base.OnEnable(); m_Elapsed = 0; raycastTarget = false; }
        private void Update() { m_Elapsed += Time.unscaledDeltaTime; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            const int segments = 64;
            Rect rect = rectTransform.rect;
            if (m_SubmergedShade.a > 0f)
            {
                AddSubmergedShade(vh, rect, segments);
                Vector2 ringSize = new Vector2(rect.width * .56f, rect.height * .3f);
                rect = new Rect(rect.center - ringSize * .5f, ringSize);
            }
            for (int ring = 0; ring < 2; ring++)
            {
                float phase = Mathf.Repeat(m_Elapsed / Mathf.Max(.1f, m_Period) + m_Phase + ring * .5f, 1);
                float radius = Mathf.Lerp(.48f, .98f, phase);
                float alpha = Mathf.Sin(phase * Mathf.PI) * .7f;
                int first = vh.currentVertCount;
                for (int i = 0; i <= segments; i++)
                {
                    float angle = i * Mathf.PI * 2 / segments;
                    for (int edge = 0; edge < 3; edge++)
                    {
                        float r = radius + (edge - 1) * m_RingWidth;
                        var v = UIVertex.simpleVert;
                        v.position = rect.center + new Vector2(Mathf.Cos(angle) * rect.width * .5f * r,
                            Mathf.Sin(angle) * rect.height * .5f * r);
                        Color tint = color; tint.a *= edge == 1 ? alpha : 0; v.color = tint;
                        vh.AddVert(v);
                    }
                    if (i == segments) continue;
                    int index = first + i * 3;
                    for (int edge = 0; edge < 2; edge++)
                    {
                        vh.AddTriangle(index + edge, index + edge + 3, index + edge + 1);
                        vh.AddTriangle(index + edge + 1, index + edge + 3, index + edge + 4);
                    }
                }
            }
        }

        private void AddSubmergedShade(VertexHelper mesh, Rect rect, int segments)
        {
            // A broad soft shadow behind the submerged post, with the water visible through its edge.
            var vertex = UIVertex.simpleVert;
            vertex.position = rect.center;
            vertex.color = m_SubmergedShade;
            mesh.AddVert(vertex);
            for (int ring = 1; ring <= 3; ring++)
            {
                float radius = ring / 3f;
                Color tint = m_SubmergedShade;
                tint.a *= 1f - Mathf.SmoothStep(0f, 1f, radius);
                vertex.color = tint;
                int first = mesh.currentVertCount;
                for (int i = 0; i < segments; i++)
                {
                    float angle = i * (2f * Mathf.PI / segments);
                    vertex.position = rect.center + Vector2.Scale(rect.size * (.5f * radius),
                        new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)));
                    mesh.AddVert(vertex);
                    int a = first + i, b = first + (i + 1) % segments;
                    if (ring == 1) mesh.AddTriangle(0, b, a);
                    else
                    {
                        mesh.AddTriangle(a - segments, b, a);
                        mesh.AddTriangle(a - segments, b - segments, b);
                    }
                }
            }
        }
    }
}
