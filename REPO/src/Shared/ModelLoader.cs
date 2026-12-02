using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace JeongmonsterREPO
{
    /// <summary>
    /// build_monster.py 가 만든 jeongmonster_model.bin 을 읽어서 스키닝 메쉬 + 뼈 정보로 만든다.
    /// 좌표는 이미 Unity 기준(Y 위, +Z 정면)이고 단위는 미터.
    /// 모든 뼈의 기본 회전은 0(모델 축과 같음)이라서, 코드에서 뼈를 돌릴 때 X=앞뒤 끄덕임, Y=좌우 돌림, Z=옆 기울임 으로 생각하면 된다.
    /// </summary>
    internal class JeongmonsterModelData
    {
        public string[] BoneNames;
        public int[] BoneParents;
        public Vector3[] BonePositions;
        public string[] Materials;
        public Mesh Mesh;

        public int BoneIndex(string name) => System.Array.IndexOf(BoneNames, name);
    }

    internal static class ModelLoader
    {
        private static string ReadString(BinaryReader r)
        {
            int n = r.ReadInt32();
            return Encoding.UTF8.GetString(r.ReadBytes(n));
        }

        private static Vector3 ReadVec3(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        public static JeongmonsterModelData Load(Stream stream)
        {
            using (var r = new BinaryReader(stream))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "JMON")
                    throw new InvalidDataException("jeongmonster_model.bin: bad magic");
                int version = r.ReadInt32();
                if (version != 1) throw new InvalidDataException("jeongmonster_model.bin: unsupported version " + version);

                var data = new JeongmonsterModelData();
                int boneCount = r.ReadInt32();
                data.BoneNames = new string[boneCount];
                data.BoneParents = new int[boneCount];
                data.BonePositions = new Vector3[boneCount];
                for (int i = 0; i < boneCount; i++)
                {
                    data.BoneNames[i] = ReadString(r);
                    data.BoneParents[i] = r.ReadInt32();
                    data.BonePositions[i] = ReadVec3(r);
                }

                int vertexCount = r.ReadInt32();
                var pos = new Vector3[vertexCount];
                var nrm = new Vector3[vertexCount];
                var uv = new Vector2[vertexCount];
                var weights = new BoneWeight[vertexCount];
                for (int i = 0; i < vertexCount; i++)
                {
                    pos[i] = ReadVec3(r);
                    nrm[i] = ReadVec3(r);
                    uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    int b0 = r.ReadInt32(), b1 = r.ReadInt32(), b2 = r.ReadInt32(), b3 = r.ReadInt32();
                    float w0 = r.ReadSingle(), w1 = r.ReadSingle(), w2 = r.ReadSingle(), w3 = r.ReadSingle();
                    weights[i] = new BoneWeight
                    {
                        boneIndex0 = b0, boneIndex1 = b1, boneIndex2 = b2, boneIndex3 = b3,
                        weight0 = w0, weight1 = w1, weight2 = w2, weight3 = w3,
                    };
                }

                int subCount = r.ReadInt32();
                data.Materials = new string[subCount];
                var subs = new int[subCount][];
                for (int s = 0; s < subCount; s++)
                {
                    data.Materials[s] = ReadString(r);
                    int n = r.ReadInt32();
                    var idx = new int[n];
                    for (int k = 0; k < n; k++) idx[k] = r.ReadInt32();
                    subs[s] = idx;
                }

                var mesh = new Mesh { name = "JeongmonsterBody" };
                if (vertexCount > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.vertices = pos;
                mesh.normals = nrm;
                mesh.uv = uv;
                mesh.boneWeights = weights;
                mesh.subMeshCount = subCount;
                for (int s = 0; s < subCount; s++) mesh.SetTriangles(subs[s], s);

                // 뼈의 기본 회전이 0 이므로 바인드포즈 = 뼈 위치만큼 되돌리는 이동
                var bind = new Matrix4x4[boneCount];
                for (int i = 0; i < boneCount; i++) bind[i] = Matrix4x4.Translate(-data.BonePositions[i]);
                mesh.bindposes = bind;
                mesh.RecalculateBounds();
                data.Mesh = mesh;
                return data;
            }
        }
    }
}
