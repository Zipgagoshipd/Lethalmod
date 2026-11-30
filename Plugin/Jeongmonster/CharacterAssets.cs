using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// 괴물 한 종류(Jeongmonster, Yangmonster, Pigmonster, Chichimonster, Jwmonster)의 모델/텍스처/머티리얼.
    /// 모두 같은 형식(JMON)의 모델과 같은 뼈 구조를 쓰고, 텍스처만 다르다
    /// (안경을 쓴 괴물은 안경 메쉬가 더 있음: Glasses = 검은 테, GlassesGold = 금색 코다리/다리).
    /// 머티리얼은 게임 셰이더가 준비된 뒤(괴물이 처음 나타날 때) 만든다.
    /// </summary>
    internal class CharacterAssets
    {
        public readonly string Key;
        /// <summary>피부(머리카락 포함) 매끈함. 곱슬머리가 번들거리지 않게 캐릭터마다 다르게.</summary>
        public readonly float SkinSmoothness;
        public JeongmonsterModelData Model;
        public Texture2D SkinTex, ClothesTex, ShoesTex;
        private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();

        public CharacterAssets(string key, float skinSmoothness = 0.32f)
        {
            Key = key;
            SkinSmoothness = skinSmoothness;
        }

        public Material GetMaterial(string name)
        {
            if (_materials.TryGetValue(name, out Material m) && m != null) return m;
            switch (name)
            {
                case "Skin": m = JeongmonsterAssets.NewLit(Key + "_Skin", SkinTex, SkinSmoothness); break;
                case "Glasses": m = JeongmonsterAssets.ColorMaterial(Key + "_Glasses", new Color(0.035f, 0.032f, 0.032f), 0.55f); break;
                // 가는 금속테의 코다리/다리 (Chichimonster, Jwmonster)
                case "GlassesGold": m = JeongmonsterAssets.ColorMaterial(Key + "_GlassesGold", new Color(0.78f, 0.6f, 0.32f), 0.7f, 0.85f); break;
                case "Clothes": m = JeongmonsterAssets.NewLit(Key + "_Clothes", ClothesTex, 0.12f); break;
                case "Shoes": m = JeongmonsterAssets.NewLit(Key + "_Shoes", ShoesTex, 0.25f); break;
                default: m = JeongmonsterAssets.NewLit(Key + "_" + name, Texture2D.grayTexture, 0.2f); break;
            }
            _materials[name] = m;
            return m;
        }

        /// <summary>몸(스킨드 메쉬)과 레이더 점에 머티리얼을 입힌다. 다른 메쉬(예: 활)는 건드리지 않는다.</summary>
        public void ApplyMaterials(GameObject root)
        {
            foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.sharedMaterials = Model.Materials.Select(GetMaterial).ToArray();
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
                if (r.gameObject.name == MonsterPrefabBuilder.RadarDotName)
                    r.sharedMaterial = JeongmonsterAssets.RadarMaterial;
        }
    }
}
