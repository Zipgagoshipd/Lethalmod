using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace JeongmonsterREPO
{
    /// <summary>
    /// Chichimonster (리썰 판과 같은 규칙)
    /// 사용자 지정: 두 손은 항복하듯 뒷머리에 손바닥을 올리고, 게다리춤을 추면서 쫓아옴. 소리는 나중에 (지금은 없음).
    ///  - 플레이어를 보면 박자에 맞춰 좌우로 지그재그하며 옆걸음으로 다가옴 (늘 플레이어 쪽을 봄).
    ///  - 닿으면 "춤 전염": 작은 피해 + 들고 있던 것을 놓침 + 몇 초 동안 어지럽고(시선이 이리저리) 느려짐.
    ///    그 옆에서 잠깐 승리의 춤을 춘 뒤 다시 쫓아옴.
    /// </summary>
    internal partial class ChichimonsterAI : MonsterAI
    {
        internal const int Roaming = 0, Chasing = 1, Dancing = 2;
        /// <summary>춤 박자 (초당 박). 지그재그 방향은 두 박마다 바뀜.</summary>
        internal const float Bps = 2.2f;
        private static ModConfig Cfg => Plugin.Cfg;

        // 호스트
        private float _lostSight, _nextCatch, _nextZig;
        private int _zigSide = 1;

        private bool SeesTarget(PlayerAvatar p) => CanSee(p, Cfg.ChichiSightRange.Value + 10f);

        protected override void ResetLife()
        {
            base.ResetLife();
            _beat0 = Random.Range(0f, 10f);
        }

        private void BackToRoaming()
        {
            _lostSight = 0f;
            StopRoam();
            GoState(Roaming);
        }

        protected override void UpdateHost(float dt)
        {
            if (Stunned || Grabbed)
            {
                Halt();
                return;
            }
            switch (State)
            {
                case Roaming:
                {
                    Roam(Cfg.ChichiRoamSpeed.Value);
                    PlayerAvatar seen = ClosestVisible(Cfg.ChichiSightRange.Value, -0.3f);
                    if (Alive(seen))
                    {
                        _lostSight = 0f;
                        GoState(Chasing, seen);
                    }
                    break;
                }
                case Chasing:
                    Chase(dt);
                    break;
                case Dancing:
                    Halt();
                    if (Alive(Target)) FaceTowards(Target.transform.position, 200f);
                    if (StateTime >= Mathf.Max(0.3f, Cfg.ChichiVictoryDanceTime.Value))
                    {
                        if (Alive(Target) && SeesTarget(Target))
                        {
                            _lostSight = 0f;
                            GoState(Chasing, Target);
                        }
                        else BackToRoaming();
                    }
                    break;
            }
        }

        private void Chase(float dt)
        {
            if (!Alive(Target))
            {
                PlayerAvatar other = ClosestVisible(Cfg.ChichiSightRange.Value, -0.3f);
                if (Alive(other)) GoState(Chasing, other);
                else BackToRoaming();
                return;
            }
            bool sees = SeesTarget(Target);
            _lostSight = sees ? 0f : _lostSight + dt;
            if (_lostSight > Cfg.ChichiLoseInterestTime.Value)
            {
                BackToRoaming();
                return;
            }
            Vector3 me = Pos, tp = Target.transform.position;
            Vector3 d = tp - me;
            d.y = 0f;
            float dist = d.magnitude;
            if (Touching(Target, 0.85f) && Time.time >= _nextCatch)
            {
                Catch(Target);
                return;
            }
            // 게다리춤 지그재그: 두 박마다 좌우를 바꿔 대상 옆쪽 지점으로 (가까우면 곧장)
            if (Time.time >= _nextZig)
            {
                _nextZig = Time.time + 2f / Bps;
                _zigSide = -_zigSide;
            }
            float width = Mathf.Max(0f, Cfg.ChichiZigzagWidth.Value) * Mathf.Clamp01((dist - 2.5f) / 4f);
            Vector3 dest = tp;
            if (width > 0.05f && dist > 0.1f)
            {
                Vector3 side = Vector3.Cross(Vector3.up, d / dist) * (_zigSide * width);
                Vector3 want = me + d * Mathf.Min(1f, 3f / dist) + side;   // 앞으로 3m 쯤 + 옆으로
                if (NavMesh.SamplePosition(want, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) dest = hit.position;
            }
            MoveTo(dest, Cfg.ChichiChaseSpeed.Value);
        }

        private void Catch(PlayerAvatar p)
        {
            Halt();
            _nextCatch = Time.time + Mathf.Max(0.5f, Cfg.ChichiCooldown.Value) + Mathf.Max(0.3f, Cfg.ChichiVictoryDanceTime.Value);
            FaceTowards(p.transform.position, 9999f);
            Vector3 push = p.transform.position - Feet;
            push.y = 0f;
            push = push.sqrMagnitude > 0.001f ? push.normalized : Forward;
            PlayerFx(p, LocalPlayerFx.Fx.Hurt, Mathf.Max(0, Cfg.ChichiDamage.Value), Vector3.zero, EnemyIndex());
            if (Cfg.ChichiDropHeld.Value) PlayerFx(p, LocalPlayerFx.Fx.DropHeld);
            PlayerFx(p, LocalPlayerFx.Fx.Dizzy, 0, new Vector3(Mathf.Clamp(Cfg.ChichiSlowdown.Value, 0.05f, 1f), 0f, 0f), Mathf.Max(0f, Cfg.ChichiDizzyTime.Value));
            GoState(Dancing, p);
        }

        protected override void OnHurt()
        {
            if (!IsHost || State == Dancing) return;
            PlayerAvatar p = ClosestVisible(Cfg.ChichiSightRange.Value, -1f);
            if (Alive(p)) GoState(Chasing, p);
        }

        protected override void OnGrabbedBy(PlayerAvatar p)
        {
            if (State != Dancing) GoState(Chasing, p);
        }

        protected override void OnStateChanged(int oldState, int newState)
        {
            if (newState == Dancing && IsLocal(Target)) SemiFunc.CameraShake(3f, 0.4f);
        }
    }
}
