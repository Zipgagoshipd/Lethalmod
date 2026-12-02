using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace JeongmonsterREPO
{
    /// <summary>
    /// R.E.P.O. 판 Jeongmonster 모드: 리썰 컴퍼니 판과 같은 괴물 다섯 (Jeongmonster, Yangmonster, Pigmonster,
    /// Chichimonster, Jwmonster) 과 같은 행동 규칙. 모델/텍스처/소리도 같은 파일을 쓴다.
    ///
    /// 동작 방식
    ///  - 게임이 켜지면(EnemyDirector 가 생기면) 바닐라 적 하나를 틀로 복제해서 (MonsterFactory)
    ///    생김새와 AI 를 이 모드의 것으로 바꾼 괴물 프리팹 다섯 + 플레이어용 활을 만들고 REPOLib 에 등록한다.
    ///  - 레벨마다 호스트가 각 괴물을 한 마리씩 소환한다 (MonsterSpawner). Jeongmonster 는 그 뒤 번식으로 늘어난다.
    ///  - 상태/사건 동기화는 REPOLib NetworkedEvent 하나로 (Net). 플레이어에게 일어나는 일(안기기, 발목 잡힘, 어지러움...)은
    ///    그 플레이어 본인의 게임에서 처리한다 (LocalPlayerFx).
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency("REPOLib", BepInDependency.DependencyFlags.HardDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "jeongmonster.repo";
        public const string Name = "Jeongmonster";
        public const string Version = "1.0.0";

        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static ModConfig Cfg;
        internal static string Dir;

        private readonly Harmony _harmony = new Harmony(Guid);

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Cfg = new ModConfig(Config);
            Dir = Path.GetDirectoryName(Info.Location);
            try
            {
                MonsterAssets.Load(Dir);
                BowMeshes.Build();
            }
            catch (Exception e)
            {
                Log.LogError("Failed to load models/sounds: " + e);
                return;
            }

            Net.Init();
            // 패치마다 따로: 게임 업데이트로 하나가 안 맞아도 나머지는 동작
            foreach (Type t in new[] { typeof(DirectorPatch), typeof(ItemNamePatch), typeof(EnemyNamePatch) })
            {
                try
                {
                    _harmony.PatchAll(t);
                    if (t == typeof(EnemyNamePatch)) EnemyNamePatch.Applied = true;
                }
                catch (Exception e)
                {
                    Log.LogError($"Harmony patch {t.Name} failed (game update?): {e.Message}");
                }
            }

            var go = new GameObject("JeongmonsterREPO");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<ModRunner>();
            Log.LogInfo($"{Name} {Version} loaded (monsters are built when the game is ready).");
        }
    }

    /// <summary>항상 살아 있는 관리 오브젝트: 프리팹 만들기 재시도, 레벨마다 소환, 로컬 플레이어 효과</summary>
    internal class ModRunner : MonoBehaviour
    {
        private void Awake()
        {
            gameObject.AddComponent<LocalPlayerFx>();
        }

        private void Update()
        {
            try
            {
                if (!MonsterFactory.Built) MonsterFactory.TryBuild();
                else if (MonsterFactory.BowPending && Time.frameCount % 120 == 0) MonsterFactory.TryBuildBow();
                MonsterSpawner.Tick();
                ArrowSystem.Tick(Time.deltaTime);
            }
            catch (Exception e)
            {
                MonsterFactory.LogOnce("runner", "ModRunner: " + e);
            }
        }
    }

    [HarmonyPatch]
    internal static class DirectorPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(EnemyDirector), "Awake")]
        private static void EnemyDirectorAwake()
        {
            try
            {
                MonsterFactory.TryBuild();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Building monsters failed: " + e);
            }
        }
    }

    /// <summary>활 아이템은 권총을 틀로 만들었으므로 이름만 바꿔 보여준다 (남은 화살 수 포함)</summary>
    [HarmonyPatch]
    internal static class ItemNamePatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(ItemAttributes), "GetItemNameLocalized")]
        private static void ItemName(ItemAttributes __instance, ref string __result)
        {
            BowItem bow = __instance != null ? __instance.GetComponent<BowItem>() : null;
            if (bow != null) __result = bow.Label;
        }
    }

    /// <summary>괴물 이름 (틀로 쓴 바닐라 적의 이름 대신): 이 모드가 만든 LocalizedAsset 이면 괴물 이름을 그대로</summary>
    [HarmonyPatch]
    internal static class EnemyNamePatch
    {
        internal static readonly System.Collections.Generic.Dictionary<LocalizedAsset, string> Names =
            new System.Collections.Generic.Dictionary<LocalizedAsset, string>();

        /// <summary>패치가 다 붙었을 때만 괴물 이름표를 씀 (안 붙었으면 틀로 쓴 적의 이름표를 그대로 둠)</summary>
        internal static bool Applied;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(LocalizedAsset), "GetLocalizedString", new Type[0])]
        private static bool Plain(LocalizedAsset __instance, ref string __result) => Replace(__instance, ref __result);

        [HarmonyPrefix]
        [HarmonyPatch(typeof(LocalizedAsset), "GetLocalizedString", new[] { typeof(System.Collections.Generic.IList<object>) })]
        private static bool WithArgs(LocalizedAsset __instance, ref string __result) => Replace(__instance, ref __result);

        [HarmonyPrefix]
        [HarmonyPatch(typeof(LocalizedAsset), "IsRightToLeft")]
        private static bool Rtl(LocalizedAsset __instance, ref bool __result)
        {
            if (__instance == null || !Names.ContainsKey(__instance)) return true;
            __result = false;
            return false;
        }

        private static bool Replace(LocalizedAsset a, ref string result)
        {
            if (a == null || !Names.TryGetValue(a, out string n)) return true;
            result = n;
            return false;
        }
    }
}
