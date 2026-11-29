using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// 화살 피해 규칙 (사용자 지정)
    ///  - 머리: 모든 괴물/플레이어 즉사
    ///  - 몸: 최대 체력의 딱 절반 -> 두 대 맞으면 죽는다 (플레이어 = 50, 체력 50 이하에서 맞으면 사망)
    ///  - Yangmonster 가 쏜 화살도, 플레이어가 쏜 화살도 같은 규칙. 플레이어끼리도 맞출 수 있다.
    /// </summary>
    internal static class ArrowDamage
    {
        public const int PlayerBodyDamage = 50;

        /// <summary>서버: 괴물별 몸통 명중 횟수 (두 번째면 무조건 죽임 - 괴물마다 다른 체력 처리와 상관없이 "두 대에 사망" 보장)</summary>
        private static readonly Dictionary<ulong, int> BodyHits = new Dictionary<ulong, int>();

        public static void ResetRound() => BodyHits.Clear();

        // ================================================================ 플레이어 (맞은 사람 본인의 클라이언트)

        /// <summary>
        /// 화살이 이번 프레임에 지나간 선분(a ~ a+dir*len)이 플레이어 몸(세운 캡슐)에 닿는지.
        /// head = 닿은 높이가 눈(카메라)보다 약간 아래(목)보다 위인지.
        /// </summary>
        public static bool SegmentHitsPlayer(PlayerControllerB p, Vector3 a, Vector3 dir, float len,
                                             out float t, out Vector3 point, out bool head)
        {
            t = 0f;
            point = a;
            head = false;
            if (p == null || p.gameplayCamera == null) return false;
            Transform pt = p.transform;
            float camY = p.gameplayCamera.transform.position.y;
            CharacterController cc = p.thisController;
            float r = cc != null ? Mathf.Clamp(cc.radius * Mathf.Abs(pt.lossyScale.x), 0.2f, 0.6f) : 0.4f;
            r *= 0.85f;
            Vector3 bottom = pt.position + Vector3.up * 0.1f;
            Vector3 top = new Vector3(pt.position.x, camY + 0.25f, pt.position.z);
            ClosestPoints(a, a + dir * len, bottom, top, out Vector3 pa, out Vector3 pb, out float s);
            if ((pa - pb).sqrMagnitude > (r + Radius) * (r + Radius)) return false;
            // 캡슐 표면에 처음 닿는 지점 쪽으로 조금 당김
            t = Mathf.Max(0f, s * len - r * 0.5f);
            point = a + dir * t;
            head = pb.y >= camY - 0.26f;
            return true;
        }

        private const float Radius = 0.035f;

        /// <summary>두 선분 사이 가장 가까운 점 (s = 첫 선분 위 비율 0..1)</summary>
        private static void ClosestPoints(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2, out float s)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float t;
            if (a <= 1e-8f && e <= 1e-8f)
            {
                s = t = 0f;
            }
            else if (a <= 1e-8f)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-8f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > 1e-8f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
        }

        /// <summary>맞은 플레이어 본인의 클라이언트에서: 머리 = 즉사, 몸 = 50 (체력 50 이하면 사망)</summary>
        public static void HitLocalPlayer(PlayerControllerB p, bool head, Vector3 dir)
        {
            if (p == null || p.isPlayerDead) return;
            Vector3 push = dir.normalized * 4f;
            if (head || p.health <= PlayerBodyDamage)
                p.KillPlayer(push * 2f + Vector3.up * 1.5f, true, CauseOfDeath.Stabbing, 0);
            else
                p.DamagePlayer(PlayerBodyDamage, true, true, CauseOfDeath.Stabbing, 0, false, push);
        }

        // ================================================================ 괴물 (서버)

        /// <summary>괴물 머리: 눈 위치 근처(목 위)를 맞았는지. 눈이 없는 괴물은 충돌 상자 꼭대기 근처.</summary>
        public static bool IsEnemyHeadshot(EnemyAI e, Collider col, Vector3 point)
        {
            Bounds b = col != null ? col.bounds : new Bounds(e.transform.position + Vector3.up, Vector3.one * 2f);
            float h = Mathf.Max(0.3f, b.size.y);
            Vector3 headPos = e.eye != null ? e.eye.position : new Vector3(b.center.x, b.max.y - h * 0.1f, b.center.z);
            float r = Mathf.Clamp(h * 0.1f, 0.15f, 0.8f);
            if (point.y < headPos.y - r) return false;
            var dxz = new Vector2(point.x - headPos.x, point.z - headPos.z);
            return dxz.magnitude <= Mathf.Max(r * 2.2f, 0.4f);
        }

        /// <summary>프리팹에 적힌 원래 체력 (= 최대 체력)</summary>
        private static int MaxHP(EnemyAI e)
        {
            int hp = e.enemyHP;
            try
            {
                EnemyAI prefab = e.enemyType != null && e.enemyType.enemyPrefab != null
                    ? e.enemyType.enemyPrefab.GetComponentInChildren<EnemyAI>(true)
                    : null;
                if (prefab != null) hp = Mathf.Max(hp, prefab.enemyHP);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogDebug("MaxHP: " + ex.Message);
            }
            return Mathf.Max(1, hp);
        }

        public static void ServerHitEnemy(EnemyAI e, bool head, Vector3 dir)
        {
            if (e == null || e.isEnemyDead || e.NetworkObject == null || !e.NetworkObject.IsSpawned) return;
            if (!head)
            {
                ulong id = e.NetworkObjectId;
                BodyHits.TryGetValue(id, out int n);
                BodyHits[id] = ++n;
                if (n < 2)
                {
                    // 첫 몸통 명중: 최대 체력의 절반만큼 (바닐라 방식 피격 -> 모든 클라이언트에서 HitEnemy)
                    int dmg = Mathf.Max(1, Mathf.CeilToInt(MaxHP(e) * 0.5f));
                    try
                    {
                        e.HitEnemyOnLocalClient(dmg, dir, null, true);
                    }
                    catch (Exception ex)
                    {
                        Plugin.Log.LogWarning("Arrow hit failed: " + ex.Message);
                    }
                    return;
                }
            }
            ServerKill(e);
        }

        /// <summary>즉사. 원래 못 죽는 괴물(코일헤드 등)은 없애 버린다.</summary>
        private static void ServerKill(EnemyAI e)
        {
            try
            {
                bool destroy = e.enemyType == null || !e.enemyType.canDie;
                if (!e.IsOwner) e.ChangeOwnershipOfEnemy(NetworkManager.Singleton.LocalClientId);
                e.KillEnemyOnOwnerClient(destroy);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("Arrow kill failed: " + ex.Message);
            }
        }
    }
}
