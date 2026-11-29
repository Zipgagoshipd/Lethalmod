using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using LethalLib.Modules;
using Unity.Netcode;
using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// 활(Bow)과 화살(Arrow) 아이템. 바닥 폐품으로는 절대 나오지 않고(상점에도 없음), Yangmonster 가 죽을 때만 떨어진다.
    ///
    /// - 활: 왼쪽 클릭으로 쏜다. 화살은 활 안에 장전된 개수(Ammo)만큼 쏠 수 있다.
    /// - 화살: 주우면 인벤토리의 활에 자동으로 장전된다 (활이 없으면 일반 아이템처럼 칸을 차지하고,
    ///         나중에 활을 주우면 그때 들어간다).
    ///
    /// 프리팹 구조 (에셋번들 없이 코드로 조립):
    ///  [Bow/Arrow] (NetworkObject, BoxCollider 트리거, Rigidbody, AudioSource, BowItem/ArrowItem, 레이어 Props, 태그 PhysicsProp)
    ///   ├ Model (MeshRenderer) [+ String]
    ///   └ ScanNode
    /// </summary>
    internal static class BowItems
    {
        public static Item BowProps, ArrowProps;

        private static bool _vanillaCopied;

        public static void Build()
        {
            BowMeshes.Build();
            BowProps = MakeItem("JeongmonsterBowItemData", "Bow", JeongmonsterAssets.BowIcon, 1.03f, true,
                                new[] { "Shoot : [LMB]" }, new Vector3(0f, 0f, 90f), 0.07f);
            ArrowProps = MakeItem("JeongmonsterArrowItemData", "Arrow", JeongmonsterAssets.ArrowIcon, 1.0f, false,
                                  new[] { "Pick up a bow to load it" }, Vector3.zero, 0.03f);

            BowProps.spawnPrefab = BuildBowPrefab(BowProps);
            ArrowProps.spawnPrefab = BuildArrowPrefab(ArrowProps);

            // 게임에 등록만 하고 어디서도 나오지 않게 (폐품/상점 X) -> 저장/불러오기, 네트워크 스폰용
            Items.RegisterItem(BowProps);
            Items.RegisterItem(ArrowProps);
        }

        private static Item MakeItem(string assetName, string itemName, Sprite icon, float weight, bool isWeapon,
                                     string[] tips, Vector3 resting, float verticalOffset)
        {
            var item = ScriptableObject.CreateInstance<Item>();
            item.name = assetName;
            item.itemName = itemName;
            item.itemId = 0;
            item.spawnPositionTypes = new List<ItemGroup>();
            item.twoHanded = false;
            item.twoHandedAnimation = false;
            item.canBeGrabbedBeforeGameStart = true;
            item.weight = weight;
            item.itemSpawnsOnGround = true;       // 떨어뜨린 자리에서 바닥으로 떨어짐
            item.isConductiveMetal = false;
            item.isScrap = false;
            item.creditsWorth = 0;
            item.minValue = 0;
            item.maxValue = 0;
            item.highestSalePercentage = 80;
            item.requiresBattery = false;
            item.itemIcon = icon;
            item.grabAnim = "";
            item.useAnim = "";
            item.pocketAnim = "";
            item.throwAnim = "";
            item.grabAnimationTime = 0f;
            item.syncGrabFunction = false;
            item.syncUseFunction = false;       // 쏘기는 직접 만든 네트워크 메시지로 동기화
            item.syncDiscardFunction = false;
            item.syncInteractLRFunction = false;
            item.holdButtonUse = false;
            item.saveItemVariable = isWeapon;   // 활: 장전된 화살 수 저장
            item.isDefensiveWeapon = isWeapon;
            item.toolTips = tips;
            item.verticalOffset = verticalOffset;
            item.floorYOffset = 0;
            item.restingRotation = resting;
            item.rotationOffset = Vector3.zero;
            item.positionOffset = Vector3.zero;
            item.allowDroppingAheadOfPlayer = true;
            item.meshVariants = new Mesh[0];
            item.materialVariants = new Material[0];
            item.clinkAudios = new[] { JeongmonsterAssets.ArrowHit };
            item.dropSFX = JeongmonsterAssets.ArrowHit;
            item.usableInSpecialAnimations = false;
            item.canBeInspected = false;
            return item;
        }

        private static GameObject NewItemRoot(string prefabName, Item props, Bounds grabBox, string scanSub, out ScanNodeProperties scan)
        {
            int propsLayer = MonsterPrefabBuilder.Layer("Props", 6);
            int scanLayer = MonsterPrefabBuilder.Layer("ScanNode", 22);

            GameObject prefab = LethalLib.Modules.NetworkPrefabs.CreateNetworkPrefab(prefabName);
            prefab.layer = propsLayer;
            prefab.tag = "PhysicsProp";
            var box = prefab.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = grabBox.center;
            box.size = grabBox.size;
            var rb = prefab.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var audio = prefab.AddComponent<AudioSource>();
            MonsterPrefabBuilder.Setup3DAudio(audio, 1f, 25f);

            var scanObj = new GameObject("ScanNode");
            scanObj.layer = scanLayer;
            scanObj.transform.SetParent(prefab.transform, false);
            var scanBox = scanObj.AddComponent<BoxCollider>();
            scanBox.isTrigger = true;
            scanBox.size = Vector3.one * 0.3f;
            scan = scanObj.AddComponent<ScanNodeProperties>();
            scan.headerText = props.itemName;
            scan.subText = scanSub;
            scan.maxRange = 13;
            scan.minRange = 1;
            scan.requiresLineOfSight = true;
            scan.nodeType = 0;
            scan.creatureScanID = -1;
            scan.scrapValue = 0;
            return prefab;
        }

        private static GameObject BuildBowPrefab(Item props)
        {
            var bounds = new Bounds(new Vector3(0f, 0f, -0.06f), new Vector3(0.12f, BowMeshes.HalfLength * 2f + 0.06f, 0.24f));
            GameObject prefab = NewItemRoot("JeongmonsterBowItem", props, bounds, "Arrows: 0", out _);
            // 시위는 두 토막(가운데를 당길 수 있게) + 시위에 건 화살 (장전 모션은 BowItem 이 그림)
            Transform model = CreateBowVisual(prefab.transform, true).transform;
            PlaceSegmentLocal(model.Find("StringTop"), BowMeshes.TopTip, BowMeshes.RestNock);
            PlaceSegmentLocal(model.Find("StringBottom"), BowMeshes.RestNock, BowMeshes.BottomTip);
            var nocked = new GameObject(BowItem.NockedName) { layer = prefab.layer };
            nocked.transform.SetParent(model, false);
            foreach (Renderer r in CreateArrowVisual(nocked.transform).GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = false;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var bow = prefab.AddComponent<BowItem>();
            bow.itemProperties = props;
            bow.grabbable = true;
            bow.grabbableToEnemies = true;
            bow.mainObjectRenderer = model.GetComponent<MeshRenderer>();
            bow.useCooldown = 0f;
            return prefab;
        }

        private static GameObject BuildArrowPrefab(Item props)
        {
            var bounds = new Bounds(Vector3.zero, new Vector3(0.1f, 0.1f, BowMeshes.ArrowHalf * 2f + 0.04f));
            GameObject prefab = NewItemRoot("JeongmonsterArrowItem", props, bounds, "Load it into a bow", out _);
            GameObject model = CreateArrowVisual(prefab.transform);
            var arrow = prefab.AddComponent<ArrowItem>();
            arrow.itemProperties = props;
            arrow.grabbable = true;
            arrow.grabbableToEnemies = true;
            arrow.mainObjectRenderer = model.GetComponent<MeshRenderer>();
            arrow.useCooldown = 0f;
            return prefab;
        }

        // ================================================================ 모양 (아이템, 괴물 손의 활, 날아가는 화살 공용)

        /// <summary>
        /// 활 모양을 만든다. drawable=true 면 시위를 두 토막(위/아래)으로 만들어 당길 수 있게 한다 (Yangmonster 용).
        /// 자식: "Model"(활대), "StringTop"/"StringBottom" 또는 "String"
        /// </summary>
        public static GameObject CreateBowVisual(Transform parent, bool drawable)
        {
            int layer = parent != null ? parent.gameObject.layer : 0;
            var model = new GameObject("Model") { layer = layer };
            model.transform.SetParent(parent, false);
            model.AddComponent<MeshFilter>().sharedMesh = BowMeshes.Bow;
            model.AddComponent<MeshRenderer>();
            if (drawable)
            {
                NewSegment(model.transform, "StringTop", layer);
                NewSegment(model.transform, "StringBottom", layer);
            }
            else
            {
                Transform s = NewSegment(model.transform, "String", layer);
                // 활 로컬 좌표에서 위 끝 -> 아래 끝 (부모 크기 1 기준)
                Vector3 a = BowMeshes.BottomTip, b = BowMeshes.TopTip;
                s.localPosition = a;
                s.localRotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
                s.localScale = new Vector3(BowMeshes.StringRadius, (b - a).magnitude, BowMeshes.StringRadius);
            }
            return model;
        }

        /// <summary>시위 한 토막을 부모(활 Model) 로컬 좌표 a 에서 b 까지 걸친다</summary>
        public static void PlaceSegmentLocal(Transform seg, Vector3 a, Vector3 b, float radius = BowMeshes.StringRadius)
        {
            if (seg == null) return;
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f)
            {
                seg.localScale = Vector3.zero;
                return;
            }
            seg.localPosition = a;
            seg.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
            seg.localScale = new Vector3(radius, len, radius);
        }

        private static Transform NewSegment(Transform parent, string name, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = BowMeshes.StringSegment;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        public static GameObject CreateArrowVisual(Transform parent)
        {
            int layer = parent != null ? parent.gameObject.layer : 0;
            var model = new GameObject("Model") { layer = layer };
            model.transform.SetParent(parent, false);
            model.AddComponent<MeshFilter>().sharedMesh = BowMeshes.Arrow;
            model.AddComponent<MeshRenderer>();
            return model;
        }

        // ---------------------------------------------------------------- 머티리얼 (게임 셰이더가 준비된 뒤)

        private static Material Wood => JeongmonsterAssets.ColorMaterial("BowWood", new Color(0.30f, 0.17f, 0.08f), 0.38f);
        private static Material Leather => JeongmonsterAssets.ColorMaterial("BowGrip", new Color(0.06f, 0.05f, 0.05f), 0.22f);
        private static Material StringMat => JeongmonsterAssets.ColorMaterial("BowString", new Color(0.86f, 0.83f, 0.74f), 0.1f);
        private static Material Shaft => JeongmonsterAssets.ColorMaterial("ArrowShaft", new Color(0.62f, 0.47f, 0.28f), 0.3f);
        private static Material Steel => JeongmonsterAssets.ColorMaterial("ArrowHead", new Color(0.55f, 0.57f, 0.6f), 0.65f, 0.9f);
        private static Material Feather => JeongmonsterAssets.ColorMaterial("ArrowFletch", new Color(0.72f, 0.07f, 0.05f), 0.15f);

        /// <summary>활/화살 모양의 MeshRenderer 에 머티리얼을 입힌다 (메쉬 종류로 구분)</summary>
        public static void ApplyMaterials(GameObject root)
        {
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter f = r.GetComponent<MeshFilter>();
                if (f == null) continue;
                if (f.sharedMesh == BowMeshes.Bow) r.sharedMaterials = new[] { Wood, Leather };
                else if (f.sharedMesh == BowMeshes.Arrow) r.sharedMaterials = new[] { Shaft, Steel, Feather };
                else if (f.sharedMesh == BowMeshes.StringSegment) r.sharedMaterial = StringMat;
            }
        }

        /// <summary>
        /// 아이템이 처음 나타날 때: 머티리얼, 오디오 믹서, 그리고 바닐라 손전등의 줍기/떨어뜨리기 소리를 빌려옴.
        /// </summary>
        public static void RuntimeSetup(GameObject item)
        {
            ApplyMaterials(item);
            JeongmonsterAssets.ApplyMixer(item);
            if (_vanillaCopied || StartOfRound.Instance == null || StartOfRound.Instance.allItemsList == null) return;
            _vanillaCopied = true;
            Item vanilla = StartOfRound.Instance.allItemsList.itemsList.FirstOrDefault(i => i != null && i.itemName == "Flashlight")
                           ?? StartOfRound.Instance.allItemsList.itemsList.FirstOrDefault(i => i != null && i.itemName == "Shovel");
            if (vanilla == null) return;
            foreach (Item it in new[] { BowProps, ArrowProps })
            {
                if (vanilla.grabSFX != null) it.grabSFX = vanilla.grabSFX;
                if (vanilla.dropSFX != null) it.dropSFX = vanilla.dropSFX;
                if (vanilla.pocketSFX != null) it.pocketSFX = vanilla.pocketSFX;
                if (vanilla.throwSFX != null) it.throwSFX = vanilla.throwSFX;
                if (vanilla.clinkAudios != null && vanilla.clinkAudios.Length > 0) it.clinkAudios = vanilla.clinkAudios;
            }
        }

        // ================================================================ 인벤토리 / 스폰

        public static bool IsLocal(PlayerControllerB p) =>
            p != null && GameNetworkManager.Instance != null && p == GameNetworkManager.Instance.localPlayerController;

        /// <summary>이 플레이어 인벤토리의 활 (손에 든 활 우선)</summary>
        public static BowItem FindBow(PlayerControllerB p)
        {
            if (p == null || p.ItemSlots == null) return null;
            if (p.currentlyHeldObjectServer is BowItem held) return held;
            return p.ItemSlots.OfType<BowItem>().FirstOrDefault();
        }

        /// <summary>
        /// (화살을 가진 플레이어 본인의 클라이언트에서) 화살 아이템 하나를 활에 장전: 서버에 알리고 인벤토리에서 없앤다.
        /// </summary>
        public static void LoadArrowIntoBow(PlayerControllerB p, BowItem bow, ArrowItem arrow)
        {
            if (p == null || bow == null || arrow == null || !IsLocal(p)) return;
            int slot = System.Array.IndexOf(p.ItemSlots, arrow);
            if (slot < 0) return;
            bow.SetAmmo(bow.Ammo + 1);        // 화면 표시용 예측 (서버가 확정값을 다시 보냄). 빈 활이면 화살을 거는 모션
            ArrowNet.SendMerge(bow);
            p.DestroyItemInSlotAndSync(slot);
        }

        /// <summary>서버: 아이템을 이 위치에 떨어뜨린다 (바닥으로 떨어지는 연출 포함)</summary>
        public static GrabbableObject ServerSpawn(Item props, Vector3 pos, float yRot, bool inFactory)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || props == null || props.spawnPrefab == null) return null;
            Transform parent = RoundManager.Instance != null ? RoundManager.Instance.spawnedScrapContainer : null;
            GameObject go = Object.Instantiate(props.spawnPrefab, pos, Quaternion.Euler(0f, yRot, 0f), parent);
            var g = go.GetComponent<GrabbableObject>();
            if (g != null)
            {
                g.fallTime = 0f;
                g.isInFactory = inFactory;
            }
            go.GetComponent<NetworkObject>().Spawn();
            return g;
        }
    }
}
