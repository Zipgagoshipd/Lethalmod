using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// 날아가는 화살 (네트워크 오브젝트가 아님). 쏠 때 ArrowNet 이 모든 클라이언트에 같은 출발점/방향/속도를 보내고,
    /// 각 클라이언트가 똑같이 날려서 보여준다.
    ///
    /// 맞았는지 판단하는 곳
    ///  - 벽/바닥: 모든 클라이언트가 각자 (똑같은 궤적이라 같은 곳에 박힘)
    ///  - 플레이어: 맞은 플레이어 본인의 클라이언트 (자기 화면 기준으로 정확하게) -> 피해 적용 후 모두에게 알림
    ///  - 괴물: 쏜 사람의 클라이언트 (Yangmonster 가 쏜 화살은 서버) -> 서버가 피해 적용 후 모두에게 알림
    /// </summary>
    internal class ArrowProjectile : MonoBehaviour
    {
        internal static readonly Dictionary<ulong, ArrowProjectile> Active = new Dictionary<ulong, ArrowProjectile>();

        private const float Radius = 0.035f;
        private const float MaxLife = 6f;
        private const float Embed = 0.12f;      // 박힐 때 촉이 들어가는 깊이

        public ulong Id;
        private Vector3 _tip, _vel;
        private float _gravity;
        private float _age;
        private bool _stopped;
        private float _removeAt;
        private int _shooterPlayer = -1;
        private EnemyAI _shooterEnemy;
        private bool _enemyAuthority;
        private PlayerControllerB _stuckPlayer;
        private AudioSource _audio;
        private Renderer[] _renderers;

        private static int _envMask = -1;
        private static int EnemyMask => 1 << MonsterPrefabBuilder.Layer("Enemies", 19);

        private static int EnvMask
        {
            get
            {
                if (_envMask != -1) return _envMask;
                int mask = StartOfRound.Instance != null ? StartOfRound.Instance.collidersAndRoomMaskAndDefault : (1 << 0) | (1 << 8) | (1 << 11);
                int terrain = LayerMask.NameToLayer("Terrain");
                if (terrain >= 0) mask |= 1 << terrain;
                if (StartOfRound.Instance != null) _envMask = mask;
                return mask;
            }
        }

        /// <param name="shooterPlayer">쏜 플레이어 번호 (괴물이 쐈으면 -1)</param>
        /// <param name="enemyAuthority">이 클라이언트가 괴물 명중을 판단하는가 (쏜 사람 / 괴물 화살은 서버)</param>
        public static ArrowProjectile Launch(ulong id, Vector3 origin, Vector3 dir, float speed, float gravity,
                                             int shooterPlayer, EnemyAI shooterEnemy, bool enemyAuthority)
        {
            if (Active.TryGetValue(id, out ArrowProjectile existing) && existing != null) return existing;
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
            dir.Normalize();

            var go = new GameObject("JeongmonsterArrowProjectile");
            BowItems.CreateArrowVisual(go.transform);
            BowItems.ApplyMaterials(go);
            var a = go.AddComponent<ArrowProjectile>();
            a._audio = go.AddComponent<AudioSource>();
            MonsterPrefabBuilder.Setup3DAudio(a._audio, 1f, 30f);
            JeongmonsterAssets.ApplyMixer(go);
            a._renderers = go.GetComponentsInChildren<Renderer>();
            a.Id = id;
            a._tip = origin;
            a._vel = dir * Mathf.Max(1f, speed);
            a._gravity = Mathf.Max(0f, gravity);
            a._shooterPlayer = shooterPlayer;
            a._shooterEnemy = shooterEnemy;
            a._enemyAuthority = enemyAuthority;
            a.PlaceVisual(dir);
            Active[id] = a;
            return a;
        }

        private void OnDestroy()
        {
            if (Active.TryGetValue(Id, out ArrowProjectile a) && a == this) Active.Remove(Id);
        }

        private void PlaceVisual(Vector3 dir)
        {
            transform.rotation = Quaternion.LookRotation(dir);
            transform.position = _tip - dir * BowMeshes.ArrowHalf;
        }

        private void Update()
        {
            if (_stopped)
            {
                if (Time.time >= _removeAt || (_stuckPlayer != null && _stuckPlayer.isPlayerDead)) Destroy(gameObject);
                return;
            }

            float dt = Time.deltaTime;
            _age += dt;
            if (_age > MaxLife)
            {
                Destroy(gameObject);
                return;
            }
            Vector3 v0 = _vel;
            _vel += Vector3.down * (_gravity * dt);
            Vector3 step = (v0 + _vel) * (0.5f * dt);
            float len = step.magnitude;
            if (len < 1e-6f) return;
            Vector3 d = step / len;

            float best = len;
            int kind = 0; // 0 없음, 1 벽, 2 괴물, 3 나
            Vector3 point = _tip + step;
            EnemyAI enemy = null;
            bool head = false;

            if (Physics.SphereCast(_tip, Radius, d, out RaycastHit env, len, EnvMask, QueryTriggerInteraction.Ignore))
            {
                best = env.distance;
                kind = 1;
                point = env.distance > 0f ? env.point : _tip;
            }

            if (_enemyAuthority)
            {
                RaycastHit[] hits = Physics.SphereCastAll(_tip, 0.07f, d, best, EnemyMask, QueryTriggerInteraction.Collide);
                float bd = best;
                Collider hitCol = null;
                foreach (RaycastHit h in hits)
                {
                    if (h.distance > bd || h.collider == null) continue;
                    var det = h.collider.GetComponent<EnemyAICollisionDetect>();
                    EnemyAI e = det != null ? det.mainScript : null;
                    if (e == null || e.isEnemyDead || e == _shooterEnemy) continue;
                    // 괴물(Yangmonster)이 쏜 화살은 Jeongmonster/Yangmonster 를 그냥 지나간다 (두 괴물은 서로 공격하지 않음)
                    if (_shooterEnemy != null && (e is JeongmonsterAI || e is YangmonsterAI)) continue;
                    bd = h.distance;
                    enemy = e;
                    hitCol = h.collider;
                    point = h.distance > 0f ? h.point : _tip;
                }
                if (enemy != null)
                {
                    best = bd;
                    kind = 2;
                    head = ArrowDamage.IsEnemyHeadshot(enemy, hitCol, point);
                }
            }

            PlayerControllerB me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (me != null && me.isPlayerControlled && !me.isPlayerDead && JeongmonsterAI.PlayerIndex(me) != _shooterPlayer &&
                ArrowDamage.SegmentHitsPlayer(me, _tip, d, best, out float t, out Vector3 p, out bool h2))
            {
                best = t;
                kind = 3;
                point = p;
                head = h2;
            }

            _tip += d * best;
            PlaceVisual(_vel.sqrMagnitude > 1e-6f ? _vel.normalized : d);

            switch (kind)
            {
                case 1:
                    StickAt(point, d, null);
                    PlayHit(0.8f);
                    break;
                case 2:
                    StickAt(point, d, enemy.transform);
                    PlayHit(1f);
                    ArrowNet.ReportEnemyHit(Id, enemy, head, point, d);
                    break;
                case 3:
                    // 내가 맞음: 내 화면에서는 화살을 바로 숨기고 피해를 받는다
                    PlayHit(1f);
                    Hide();
                    ArrowDamage.HitLocalPlayer(me, head, d);
                    ArrowNet.ReportHitMe(Id, point, me);
                    break;
            }
        }

        private void StickAt(Vector3 point, Vector3 dir, Transform parent)
        {
            if (dir.sqrMagnitude < 1e-6f) dir = transform.forward;
            dir.Normalize();
            transform.SetParent(null, true);
            _tip = point + dir * Embed;
            PlaceVisual(dir);
            if (parent != null) transform.SetParent(parent, true);
            _stopped = true;
            _removeAt = Time.time + (parent != null ? 8f : 15f);
        }

        private void Hide()
        {
            _stopped = true;
            _removeAt = Time.time + 1f; // 소리가 끝날 때까지만 남김
            if (_renderers != null)
                foreach (Renderer r in _renderers)
                    if (r != null) r.enabled = false;
        }

        private void PlayHit(float volume)
        {
            if (_audio == null) return;
            _audio.pitch = Random.Range(0.92f, 1.08f);
            _audio.PlayOneShot(JeongmonsterAssets.ArrowHit, volume);
        }

        /// <summary>
        /// 다른 클라이언트가 판단한 명중 결과로 화살을 멈춘다.
        /// attachKind: 0 벽/바닥, 1 플레이어(attachId = 플레이어 번호), 2 괴물(attachId = NetworkObjectId), 3 그냥 없앰
        /// </summary>
        public static void RemoteStop(ulong id, Vector3 point, byte attachKind, ulong attachId)
        {
            if (!Active.TryGetValue(id, out ArrowProjectile a) || a == null) return;
            if (attachKind == ArrowNet.StopVanish)
            {
                Destroy(a.gameObject);
                return;
            }
            Vector3 dir = a._vel.sqrMagnitude > 1e-6f ? a._vel.normalized : a.transform.forward;
            Transform parent = null;
            if (attachKind == ArrowNet.StopPlayer)
            {
                PlayerControllerB p = JeongmonsterNet.Player((int)attachId);
                if (p != null && BowItems.IsLocal(p))
                {
                    a.Hide();
                    return;
                }
                if (p != null)
                {
                    parent = p.transform;
                    a._stuckPlayer = p;
                }
            }
            else if (attachKind == ArrowNet.StopEnemy)
            {
                EnemyAI e = JeongmonsterNet.FindEnemy(attachId);
                if (e != null) parent = e.transform;
            }
            a.StickAt(point, dir, parent);
            a.PlayHit(1f);
        }
    }
}
