using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// Content-addressed meshes are separate Resources assets: opening one level does
// not load the meshes of every other level. Source hashes are shared per session.
public sealed class PipeMeshBakeKey
{
    public const string ResourceFolder = "NutsAwayPipeMeshes";
    private readonly StringBuilder _text = new StringBuilder("pipe-mesh-v1;");
    private static readonly Dictionary<Mesh, string> SourceHashes = new Dictionary<Mesh, string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetSourceHashes() => SourceHashes.Clear();

    public void Add(float value) => _text.Append(value == 0f ? "0" : value.ToString("R", CultureInfo.InvariantCulture)).Append(';');
    public void Add(int value) => _text.Append(value).Append(';');
    public void Add(bool value) => Add(value ? 1 : 0);
    public void Add(Vector3 value) { Add(value.x); Add(value.y); Add(value.z); }
    public void Add(Vector4 value) { Add(value.x); Add(value.y); Add(value.z); Add(value.w); }
    public void Add(Matrix4x4 value) { for (int i = 0; i < 16; i++) Add(value[i]); }

    public void Add(Mesh mesh)
    {
        if (mesh == null) { _text.Append("null;"); return; }
        if (!SourceHashes.TryGetValue(mesh, out string hash))
        {
            var source = new PipeMeshBakeKey();
            foreach (var v in mesh.vertices) source.Add(v);
            foreach (var v in mesh.normals) source.Add(v);
            foreach (var v in mesh.tangents) source.Add(v);
            // Include all UV channels, so a model reimport cannot reuse stale data.
            var uv = new List<Vector4>();
            for (int channel = 0; channel < 8; channel++)
            {
                mesh.GetUVs(channel, uv);
                source.Add(uv.Count);
                foreach (var v in uv) source.Add(v);
            }
            source.Add(mesh.subMeshCount);
            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                var indices = mesh.GetTriangles(sm);
                source.Add(indices.Length);
                foreach (int index in indices) source.Add(index);
            }
            source.Add(mesh.bounds.center);
            source.Add(mesh.bounds.size);
            hash = source.ToString();
            SourceHashes[mesh] = hash;
        }
        _text.Append(hash).Append(';');
    }

    public override string ToString() => Hash128.Compute(_text.ToString()).ToString();

    // Use the shared hierarchy instead of cancelling two world matrices. This
    // keeps geometry/keys identical when the board moves, fits or changes size.
    public static Matrix4x4 Between(Transform from, Transform to)
    {
        Transform common = from;
        while (common != null && to != common && !to.IsChildOf(common)) common = common.parent;
        if (common == null) return to.worldToLocalMatrix * from.localToWorldMatrix;
        return ToAncestor(to, common).inverse * ToAncestor(from, common);
    }

    private static Matrix4x4 ToAncestor(Transform value, Transform ancestor)
    {
        var matrix = Matrix4x4.identity;
        for (; value != ancestor; value = value.parent)
            matrix = Matrix4x4.TRS(value.localPosition, value.localRotation, value.localScale) * matrix;
        return matrix;
    }
}
