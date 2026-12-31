// Draws many copies of one mesh with GPU instancing (at most 1023 per call).
using UnityEngine;
using UnityEngine.Rendering;

namespace PortSimulator
{
    public sealed class InstanceBatch
    {
        const int Chunk = 1023;
        static readonly int TintId = Shader.PropertyToID("_Tint");
        static readonly int InfoId = Shader.PropertyToID("_Info");

        readonly Mesh mesh;
        readonly Material material;
        readonly bool shadows;
        Matrix4x4[] matrices = new Matrix4x4[64];
        Vector4[] tints = new Vector4[64];
        Vector4[] infos = new Vector4[64];
        public int Count { get; private set; }

        readonly Matrix4x4[] chunkMatrices = new Matrix4x4[Chunk];
        readonly Vector4[] chunkTints = new Vector4[Chunk];
        readonly Vector4[] chunkInfos = new Vector4[Chunk];
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        public InstanceBatch(Mesh mesh, Material material, bool shadows = true)
        {
            this.mesh = mesh;
            this.material = material;
            this.shadows = shadows;
        }

        public void Clear() => Count = 0;

        public void Add(Matrix4x4 matrix, Vector4 tint, Vector4 info = default(Vector4))
        {
            if (Count == matrices.Length)
            {
                System.Array.Resize(ref matrices, Count * 2);
                System.Array.Resize(ref tints, Count * 2);
                System.Array.Resize(ref infos, Count * 2);
            }
            matrices[Count] = matrix;
            tints[Count] = tint;
            infos[Count] = info;
            Count++;
        }

        public void Draw()
        {
            for (int start = 0; start < Count; start += Chunk)
            {
                int n = Mathf.Min(Chunk, Count - start);
                System.Array.Copy(matrices, start, chunkMatrices, 0, n);
                System.Array.Copy(tints, start, chunkTints, 0, n);
                System.Array.Copy(infos, start, chunkInfos, 0, n);
                block.SetVectorArray(TintId, chunkTints);
                block.SetVectorArray(InfoId, chunkInfos);
                Graphics.DrawMeshInstanced(mesh, 0, material, chunkMatrices, n, block,
                    shadows ? ShadowCastingMode.On : ShadowCastingMode.Off, shadows);
            }
        }
    }
}
