using System.Collections.Generic;
using UnityEngine;

namespace JeongmonsterREPO
{
    /// <summary>
    /// 화살 (Yangmonster 가 쏜 것 / 플레이어 활로 쏜 것 공통).
    /// 호스트가 쏘면(Fire) 모두의 게임에 같은 화살이 같은 궤적(중력 포함)으로 날아가고, 명중 판정은 호스트만 해서
    /// 피해를 주고 "여기 꽂힘"을 모두에게 알린다.
    ///
    /// 피해 규칙 (리썰 판과 같음, 사용자 지정)
    ///  - 머리: 모든 괴물/플레이어 즉사
    ///  - 몸: 최대 체력의 절반 -> 두 대 맞으면 죽음 (플레이어 = 50, 체력이 50 이하면 사망)
    ///  - 사선에 있는 것은 무엇이든 맞음 (다른 괴물도, 다른 플레이어도)
    /// </summary>
    internal static class ArrowSystem
    {
        public const float Gravity = 5f;
        private const float MaxLife = 6f, StuckLife = 10f, Radius = 0.035f, Embed = 0.1f;
        public const int PlayerBodyDamage = 50;

        private class Arrow
        {
            public int Id, Shooter, IgnorePlayer;
            public Vector3 Pos, Vel;
            public float Age, StuckAge;
            public bool Stuck;
            public GameObject Go;
            public Transform StuckTo;
            public Vector3 LocalPos;
            public Quaternion LocalRot;
            public Transform ShooterRoot;
        }

        private static readonly Dictionary<int, Arrow> _arrows = new Dictionary<int, Arrow>();
        private static readonly Dictionary<int, int> _bodyHits = new Dictionary<int, int>();
        private static int _nextId = 1;

        public static void Clear()
        {
            foreach (Arrow a in _arrows.Values)
                if (a.Go != null) Object.Destroy(a.Go);
            _arrows.Clear();
            _bodyHits.Clear();
        }

        /// <summary>(호스트) 화살 발사. shooter = 쏜 괴물/활의 Net id, ignorePlayer = 쏜 플레이어(잠깐 자기 몸은 안 맞게)</summary>
        public static void Fire(int shooter, Vector3 origin, Vector3 dir, float speed, PlayerAvatar ignorePlayer = null)
        {
            if (!Net.IsHost) return;
            int id = _nextId++;
            Net.Send(Net.Op.ArrowSpawn, shooter, id, Net.PlayerId(ignorePlayer), origin, speed, dir.normalized);
        }

        /// <summary>(모두) 화살 생성</summary>
        public static void Spawn(int id, int shooter, Vector3 origin, Vector3 dir, float speed)
        {
            Spawn(id, shooter, origin, dir, speed, 0);
        }

        public static void Spawn(int id, int shooter, Vector3 origin, Vector3 dir, float speed, int ignorePlayer)
        {
            if (_arrows.ContainsKey(id)) return;
            var go = new GameObject("JeongmonsterArrow");
            go.transform.localScale = Vector3.one * BowVisuals.UnitScale;
            BowVisuals.CreateArrow(go.transform);
            BowVisuals.ApplyMaterials(go);
            go.transform.position = origin;
            go.transform.rotation = Quaternion.LookRotation(dir);
            var a = new Arrow { Id = id, Shooter = shooter, IgnorePlayer = ignorePlayer, Pos = origin, Vel = dir * speed, Go = go };

            MonsterAI m = Net.Find<MonsterAI>(shooter);
            if (m != null)
            {
                EnemyParent ep = m.GetComponentInParent<EnemyParent>();
                a.ShooterRoot = ep != null ? ep.transform : m.transform.root;
                if (m is YangmonsterAI y) y.OnShotLocal();
            }
            else
            {
                BowItem bow = Net.Find<BowItem>(shooter);
                if (bow != null)
                {
                    a.ShooterRoot = bow.transform;
                    bow.OnShotLocal();
                }
            }
            _arrows[id] = a;
        }

        /// <summary>(모두) 화살이 꽂힘 (kind: 0 벽/바닥, 1 플레이어, 2 적, 3 사라짐)</summary>
        public static void Stick(int id, Vector3 pos, Vector3 dir, int kind)
        {
            if (!_arrows.TryGetValue(id, out Arrow a)) return;
            if (kind == 3)
            {
                if (a.Go != null) Object.Destroy(a.Go);
                _arrows.Remove(id);
                return;
            }
            a.Stuck = true;
            a.StuckAge = 0f;
            a.Pos = pos;
            if (a.Go != null)
            {
                a.Go.transform.position = pos - dir.normalized * (BowMeshes.ArrowHalf * BowVisuals.UnitScale - Embed);
                a.Go.transform.rotation = Quaternion.LookRotation(dir);
                // 맞은 것에 붙어서 같이 움직이게 (가장 가까운 충돌체)
                Collider[] near = Physics.OverlapSphere(pos, 0.15f, ~0, QueryTriggerInteraction.Ignore);
                if (near.Length > 0)
                {
                    a.StuckTo = near[0].transform;
                    a.LocalPos = a.StuckTo.InverseTransformPoint(a.Go.transform.position);
                    a.LocalRot = Quaternion.Inverse(a.StuckTo.rotation) * a.Go.transform.rotation;
                }
            }
            AudioSource.PlayClipAtPoint(MonsterAssets.ArrowHit, pos, 0.8f);
        }

        public static void Tick(float dt)
        {
            if (_arrows.Count == 0 || dt <= 0f) return;
            List<int> dead = null;
            foreach (Arrow a in _arrows.Values)
            {
                if (a.Go == null)
                {
                    (dead ??= new List<int>()).Add(a.Id);
                    continue;
                }
                if (a.Stuck)
                {
                    a.StuckAge += dt;
                    if (a.StuckTo != null)
                    {
                        a.Go.transform.position = a.StuckTo.TransformPoint(a.LocalPos);
                        a.Go.transform.rotation = a.StuckTo.rotation * a.LocalRot;
                    }
                    if (a.StuckAge > StuckLife) (dead ??= new List<int>()).Add(a.Id);
                    continue;
                }
                a.Age += dt;
                Vector3 from = a.Pos;
                a.Vel += Vector3.down * Gravity * dt;
                Vector3 to = from + a.Vel * dt;
                if (Net.IsHost && HostHitCheck(a, from, to)) continue;
                a.Pos = to;
                a.Go.transform.position = to;
                if (a.Vel.sqrMagnitude > 0.01f) a.Go.transform.rotation = Quaternion.LookRotation(a.Vel);
                if (a.Age > MaxLife)
                {
                    if (Net.IsHost) Net.Send(Net.Op.ArrowStick, 0, a.Id, 3, to, 0f, a.Vel);
                    else (dead ??= new List<int>()).Add(a.Id);
                }
            }
            if (dead == null) return;
            foreach (int id in dead)
            {
                if (_arrows.TryGetValue(id, out Arrow a) && a.Go != null) Object.Destroy(a.Go);
                _arrows.Remove(id);
            }
        }

        // ================================================================ 명중 판정 (호스트)

        private static bool HostHitCheck(Arrow a, Vector3 from, Vector3 to)
        {
            Vector3 seg = to - from;
            float len = seg.magnitude;
            if (len < 1e-5f) return false;
            Vector3 dir = seg / len;

            // 1) 플레이어 (세운 캡슐: 발 ~ 머리 위)
            float bestT = float.MaxValue;
            PlayerAvatar hitPlayer = null;
            bool hitHead = false;
            foreach (PlayerAvatar p in SemiFunc.PlayerGetList() ?? new List<PlayerAvatar>())
            {
                if (p == null || p.isDisabled || p.deadSet) continue;
                if (a.IgnorePlayer != 0 && a.Age < 0.35f && Net.PlayerId(p) == a.IgnorePlayer) continue;
                if (SegmentHitsPlayer(p, from, dir, len, out float t, out bool head) && t < bestT)
                {
                    bestT = t;
                    hitPlayer = p;
                    hitHead = head;
                }
            }

            // 2) 벽/바닥/적/물건
            RaycastHit[] hits = Physics.SphereCastAll(from, Radius, dir, len, ~0, QueryTriggerInteraction.Ignore);
            RaycastHit? world = null;
            foreach (RaycastHit h in hits)
            {
                if (h.collider == null || h.distance >= bestT) continue;
                Transform ht = h.collider.transform;
                if (a.ShooterRoot != null && ht.IsChildOf(a.ShooterRoot)) continue;
                if (ht.GetComponentInParent<PlayerAvatar>() != null || ht.GetComponentInParent<PlayerTumble>() != null) continue; // 플레이어는 위에서
                if (world == null || h.distance < world.Value.distance) world = h;
            }

            if (hitPlayer != null && (world == null || bestT <= world.Value.distance))
            {
                Vector3 point = from + dir * bestT;
                if (hitHead) Net.Send(Net.Op.PlayerFx, Net.PlayerId(hitPlayer), (int)LocalPlayerFx.Fx.Kill, -1);
                else Net.Send(Net.Op.PlayerFx, Net.PlayerId(hitPlayer), (int)LocalPlayerFx.Fx.HurtNoGrace, PlayerBodyDamage, default, -1f);
                Net.Send(Net.Op.ArrowStick, 0, a.Id, 1, point, 0f, dir);
                return true;
            }
            if (world == null) return false;

            RaycastHit w = world.Value;
            Vector3 hp = w.point == Vector3.zero ? from : w.point;
            EnemyParent ep = w.collider.GetComponentInParent<EnemyParent>();
            if (ep != null)
            {
                HurtEnemy(ep, w.collider, hp, dir);
                Net.Send(Net.Op.ArrowStick, 0, a.Id, 2, hp, 0f, dir);
                return true;
            }
            PhysGrabObject pgo = w.collider.GetComponentInParent<PhysGrabObject>();
            if (pgo != null && pgo.rb != null && !pgo.rb.isKinematic) pgo.rb.AddForceAtPosition(dir * 2.5f, hp, ForceMode.Impulse);
            Net.Send(Net.Op.ArrowStick, 0, a.Id, 0, hp, 0f, dir);
            return true;
        }

        /// <summary>(호스트) 적 명중: 머리 = 즉사, 몸 = 최대 체력의 절반 (두 번째 몸 명중은 무조건 죽임)</summary>
        private static void HurtEnemy(EnemyParent ep, Collider col, Vector3 point, Vector3 dir)
        {
            EnemyHealth h = ep.GetComponentInChildren<EnemyHealth>(true);
            if (h == null || h.dead) return;
            bool head;
            MonsterAI ours = ep.GetComponentInChildren<MonsterAI>(true);
            if (ours != null) head = ours.IsHeadHit(point);
            else
            {
                Bounds b = col.bounds;
                head = point.y > b.max.y - b.size.y * 0.22f;
            }
            int key = ep.GetInstanceID();
            int hitsSoFar = _bodyHits.TryGetValue(key, out int n) ? n : 0;
            int damage;
            if (head || hitsSoFar >= 1) damage = Mathf.Max(h.healthCurrent, h.health) + 10;
            else damage = Mathf.Max(1, Mathf.CeilToInt(h.health * 0.5f));
            if (!head) _bodyHits[key] = hitsSoFar + 1;
            h.Hurt(damage, dir);
        }

        /// <summary>선분이 플레이어 몸(세운 캡슐)에 닿는지. head = 닿은 높이가 눈 높이 근처 이상</summary>
        private static bool SegmentHitsPlayer(PlayerAvatar p, Vector3 a, Vector3 dir, float len, out float t, out bool head)
        {
            t = 0f;
            head = false;
            Vector3 feet = p.transform.position;
            Vector3 eye;
            try
            {
                Transform e = SemiFunc.PlayerGetFaceEyeTransform(p);
                eye = e != null ? e.position : feet + Vector3.up * 1.3f;
            }
            catch
            {
                eye = feet + Vector3.up * 1.3f;
            }
            if (p.isTumbling && p.tumble != null && p.tumble.rb != null)
            {
                // 넘어져 굴러다니는 몸: 공 하나로
                Vector3 c = p.tumble.rb.position;
                if (!SegmentSphere(a, dir, len, c, 0.45f, out t)) return false;
                head = Vector3.Distance(a + dir * t, eye) < 0.3f;
                return true;
            }
            const float r = 0.32f;
            Vector3 bottom = feet + Vector3.up * 0.1f;
            Vector3 top = new Vector3(feet.x, eye.y + 0.2f, feet.z);
            ClosestPoints(a, a + dir * len, bottom, top, out Vector3 pa, out Vector3 pb, out float s);
            if ((pa - pb).sqrMagnitude > (r + Radius) * (r + Radius)) return false;
            t = Mathf.Max(0f, s * len - r * 0.5f);
            head = pb.y >= eye.y - 0.2f;
            return true;
        }

        private static bool SegmentSphere(Vector3 a, Vector3 dir, float len, Vector3 c, float r, out float t)
        {
            t = Mathf.Clamp(Vector3.Dot(c - a, dir), 0f, len);
            return (a + dir * t - c).sqrMagnitude <= r * r;
        }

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
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Mathf.Clamp01(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Mathf.Clamp01((b - c) / a);
                    }
                }
            }
            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
        }
    }
}
