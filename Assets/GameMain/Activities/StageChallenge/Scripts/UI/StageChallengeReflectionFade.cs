using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.StageChallenge.UI
{
    /// <summary>Fades the separate upside-down platform sprite into the water.</summary>
    public sealed class StageChallengeReflectionFade : BaseMeshEffect
    {
        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            Rect rect = ((RectTransform)transform).rect;
            UIVertex vertex = default;
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref vertex, i);
                float opacity = Mathf.InverseLerp(rect.yMin, rect.yMax, vertex.position.y);
                Color color = vertex.color; color.a *= opacity; vertex.color = color;
                vh.SetUIVertex(vertex, i);
            }
        }
    }
}
