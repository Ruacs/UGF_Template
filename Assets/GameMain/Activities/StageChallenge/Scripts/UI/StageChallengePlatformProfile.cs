using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.StageChallenge.UI
{
    /// <summary>Preserves the drum and the rounded foot while varying the length of the post.</summary>
    [RequireComponent(typeof(Image))]
    public sealed class StageChallengePlatformProfile : BaseMeshEffect
    {
        // Cuts in the 336 x 332 platform sprite, measured from its bottom.
        private const float Foot = 18f / 332f;
        private const float Shoulder = 107f / 332f;

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || mesh.currentVertCount != 4) return;
            var image = (Image)graphic;
            if (image.sprite == null || image.type != Image.Type.Simple) return;
            UIVertex bl = default, tl = default, tr = default, br = default;
            mesh.PopulateUIVertex(ref bl, 0);
            mesh.PopulateUIVertex(ref tl, 1);
            mesh.PopulateUIVertex(ref tr, 2);
            mesh.PopulateUIVertex(ref br, 3);
            float height = tl.position.y - bl.position.y;
            if (height <= 0f) return;
            float nativeHeight = (br.position.x - bl.position.x) * image.sprite.rect.height / image.sprite.rect.width;
            float scale = Mathf.Min(nativeHeight / height, 1f / (Foot + 1f - Shoulder));
            mesh.Clear();
            Row(mesh, bl, tl, br, tr, 0f, 0f);
            Row(mesh, bl, tl, br, tr, Foot * scale, Foot);
            Row(mesh, bl, tl, br, tr, 1f - (1f - Shoulder) * scale, Shoulder);
            Row(mesh, bl, tl, br, tr, 1f, 1f);
        }

        private static void Row(VertexHelper mesh, UIVertex bl, UIVertex tl, UIVertex br,
            UIVertex tr, float height, float uvHeight)
        {
            int index = mesh.currentVertCount;
            bl.position = Vector3.Lerp(bl.position, tl.position, height);
            br.position = Vector3.Lerp(br.position, tr.position, height);
            bl.uv0 = Vector4.Lerp(bl.uv0, tl.uv0, uvHeight);
            br.uv0 = Vector4.Lerp(br.uv0, tr.uv0, uvHeight);
            mesh.AddVert(bl);
            mesh.AddVert(br);
            if (index == 0) return;
            mesh.AddTriangle(index - 2, index, index + 1);
            mesh.AddTriangle(index + 1, index - 1, index - 2);
        }
    }
}
