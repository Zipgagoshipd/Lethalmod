using UnityEngine;

namespace JeongmonsterREPO
{
    /// <summary>
    /// 괴물 모델 조립 (모든 괴물 공통): ModelRoot 아래에 뼈 20개 + SkinnedMeshRenderer + 소리 위치.
    ///   ModelRoot (크기 조절 / 바닥에 발)
    ///    ├ Body (SkinnedMeshRenderer)
    ///    └ Hips ─ Spine ─ Chest ─ Neck ─ Head ─ Jaw ...  (기본 회전 0: 리썰 판과 같은 뼈 축)
    ///                                     └ Head ─ Eye, Voice(반복 소리), VoiceFx(순간 비명)
    /// </summary>
    internal static class MonsterModel
    {
        /// <summary>내보낸 모델의 키 (모델 단위 = m)</summary>
        public const float ModelHeight = 1.35f;
        /// <summary>실제 사람 키 (m): R.E.P.O. 플레이어(로봇)보다 조금 큼</summary>
        public const float HumanHeight = 1.8f;

        internal class Parts
        {
            public Transform ModelRoot;
            public Transform[] Bones;
            public Transform Eye;
            public AudioSource Voice, VoiceFx, Sfx;
            public SkinnedMeshRenderer Renderer;
        }

        public static Parts Build(CharacterAssets ch, Transform parent, Vector3 localPos, float scale, int layer)
        {
            JeongmonsterModelData model = ch.Model;
            var parts = new Parts();
            var root = new GameObject("ModelRoot");
            root.layer = layer;
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one * scale;
            parts.ModelRoot = root.transform;

            var bones = new Transform[model.BoneNames.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                var b = new GameObject(model.BoneNames[i]);
                b.layer = layer;
                int p = model.BoneParents[i];
                b.transform.SetParent(p < 0 ? root.transform : bones[p], false);
                b.transform.localPosition = model.BonePositions[i] - (p < 0 ? Vector3.zero : model.BonePositions[p]);
                bones[i] = b.transform;
            }
            parts.Bones = bones;

            var body = new GameObject("Body");
            body.layer = layer;
            body.transform.SetParent(root.transform, false);
            var smr = body.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = model.Mesh;
            smr.bones = bones;
            smr.rootBone = bones[model.BoneIndex("Hips")];
            smr.quality = SkinQuality.Bone4;
            smr.updateWhenOffscreen = true;   // 물리로 던져지거나 크게 움직여도 안 사라지게
            smr.localBounds = new Bounds(Vector3.zero, new Vector3(3f, 3f, 3f));
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            smr.sharedMaterials = ch.Materials();
            parts.Renderer = smr;

            Transform head = bones[model.BoneIndex("Head")];
            var eye = new GameObject("Eye").transform;
            eye.SetParent(head, false);
            eye.localPosition = new Vector3(0f, 0.033f, 0.08f);
            parts.Eye = eye;

            parts.Voice = AddAudio(head, "Voice", 40f);
            parts.VoiceFx = AddAudio(head, "VoiceFx", 40f);
            parts.Sfx = AddAudio(root.transform, "Sfx", 25f);
            return parts;
        }

        private static AudioSource AddAudio(Transform parent, string name, float maxDistance)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, -0.03f, 0.08f);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 1f;
            src.dopplerLevel = 0f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 3f;
            src.maxDistance = maxDistance;
            src.volume = 1f;
            return src;
        }

        public static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                Transform r = FindDeep(c, name);
                if (r != null) return r;
            }
            return null;
        }
    }
}
