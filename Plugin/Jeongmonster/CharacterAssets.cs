using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// 괴물 한 종류(Jeongmonster, Yangmonster)의 모델/텍스처/머티리얼.
    /// 두 괴물 모두 같은 형식(JMON)의 모델과 같은 뼈 구조를 쓰고, 텍스처만 다르다.
    /// 머티리얼은 게임 셰이더가 준비된 뒤(괴물이 처음 나타날 때) 만든다.
    /// </summary>
    internal class CharacterAssets
    {
        public readonly string Key;
        public JeongmonsterModelData Model;
        public Texture2D SkinTex, ClothesTex, ShoesTex;
        private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();

        public CharacterAssets(string key)
        {
            Key = key;
        }

        public Material GetMaterial(string name)
        {
            if (_materials.TryGetValue(name, out Material m) && m != null) return m;
            switch (name)
            {
                case "Skin": m = JeongmonsterAssets.NewLit(Key + "_Skin", SkinTex, 0.32f); break;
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
