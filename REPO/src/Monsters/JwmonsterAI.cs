using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongmonsterREPO
{
    /// <summary>
    /// Jwmonster (리썰 판과 같은 규칙). 사용자 지정: 바닥을 기어 다니며 플레이어를 공격. "거미처럼 무섭게 기어오는 것".
    ///  - 절대 일어서지 않고 거미처럼 손발 네 개로 낮게 기어 다님. 멈칫 섰다가 확 튀어나오는 식으로 끊어서 움직이고,
    ///    가까워지면 확 덮침.
    ///  - 누가 쳐다보고 있으면 천천히, 아무도 안 보면 엄청 빠르게 기어 옴.
    ///  - 닿으면 발목을 붙잡음: 그동안은 걸어서 벗어날 수 없고 몇 번 물림. 때리면 바로 놓음.
    ///  - 놓은 뒤에는 잠깐 멀리 기어서 도망갔다가 다시 사냥.
    /// </summary>
    internal partial class JwmonsterAI : MonsterAI
    {
        internal const int Roaming = 0, Stalking = 1, Grabbing = 2, Retreating = 3;
        private static ModConfig Cfg => Plugin.Cfg;

        // 호스트
        private float _lostSight, _nextGrab, _burstSwitch;
        private bool _burstOn = true, _watched;
        private int _bitesDone;
        private Vector3 _retreatTo;

        protected override bool HoldSpawn => State == Grabbing;

        private float GrabTime => Mathf.Clamp(Cfg.JwGrabTime.Value, 0.5f, 10f);
        private int Bites => Mathf.Clamp(Cfg.JwBites.Value, 0, 10);
        private float BiteGap => Mathf.Max(0.35f, (GrabTime - 0.6f) / Mathf.Max(1, Bites));

        protected override void ResetLife()
        {
            base.ResetLife();
            _snapPose = true;   // 처음부터 엎드린 자세 (서 있다가 눕지 않게)
        }

        private bool SeesTarget(PlayerAvatar p) => CanSee(p, Cfg.JwSightRange.Value + 10f);

        private void BackToRoaming()
        {
            _lostSight = 0f;
            StopRoam();
            GoState(Roaming);
        }

        /// <summary>누군가 지금 이 괴물을 쳐다보고 있나 (바닐라 화면 판정 + 시선 방향 확인)</summary>
        private bool AnyoneWatching()
        {
            try
            {
                if (enemy != null && enemy.HasOnScreen && enemy.OnScreen != null && enemy.OnScreen.OnScreenAny) return true;
            }
            catch
            {
                // 버전 차이: 아래 방식으로
            }
            Vector3 body = Feet + Vector3.up * 0.35f;
            foreach (PlayerAvatar p in Players)
            {
                if (!Alive(p)) continue;
                Vector3 eye = PlayerHead(p);
                Vector3 d = body - eye;
                float dist = d.magnitude;
                if (dist > 40f) continue;
                Vector3 look = p.localCamera != null ? p.localCamera.transform.forward : p.transform.forward;
                if (Vector3.Dot(look, d / Mathf.Max(0.01f, dist)) < 0.55f) continue;
                if (!Physics.Linecast(eye, body, SemiFunc.LayerMaskGetVisionObstruct(), QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        protected override void UpdateHost(float dt)
        {
            if (Stunned || Grabbed)
            {
                Halt();
                if (State == Grabbing) Release(true);
                return;
            }
            float now = Time.time;
            switch (State)
            {
                case Roaming:
                {
                    Roam(Cfg.JwRoamSpeed.Value);
                    PlayerAvatar seen = ClosestVisible(Cfg.JwSightRange.Value, -0.5f);
                    if (Alive(seen))
                    {
                        _lostSight = 0f;
                        GoState(Stalking, seen);
                    }
                    break;
                }
                case Stalking:
                    Stalk(now, dt);
                    break;
                case Grabbing:
                    Halt();
                    if (Alive(Target)) FaceTowards(Target.transform.position, 240f);
                    if (!Alive(Target) || StateTime >= GrabTime || FlatDist(Feet, Target.transform.position) > 3.5f)
                    {
                        Release(true);
                        break;
                    }
                    // 무는 시간표 (호스트가 피해를 보냄)
                    if (_bitesDone < Bites && StateTime >= 0.45f + _bitesDone * BiteGap)
                    {
                        _bitesDone++;
                        PlayerFx(Target, LocalPlayerFx.Fx.Hurt, Mathf.Max(0, Cfg.JwBiteDamage.Value), Vector3.zero, EnemyIndex());
                        PlayerFx(Target, LocalPlayerFx.Fx.Shake, 0, new Vector3(3f, 0.25f, 0f));
                        SendEvent(EvBite);
                    }
                    break;
                case Retreating:
                    MoveTo(_retreatTo, Cfg.JwUnwatchedSpeed.Value * 0.85f);
                    if (StateTime >= Mathf.Max(0.5f, Cfg.JwRetreatTime.Value) || FlatDist(Pos, _retreatTo) < 0.8f)
                    {
                        PlayerAvatar seen = ClosestVisible(Cfg.JwSightRange.Value, -0.5f);
                        if (Alive(seen) && now >= _nextGrab - 2f) GoState(Stalking, seen);
                        else BackToRoaming();
                    }
                    break;
            }
        }

        private void Stalk(float now, float dt)
        {
            if (!Alive(Target))
            {
                PlayerAvatar other = ClosestVisible(Cfg.JwSightRange.Value, -0.5f);
                if (Alive(other)) GoState(Stalking, other);
                else BackToRoaming();
                return;
            }
            bool sees = SeesTarget(Target);
            _lostSight = sees ? 0f : _lostSight + dt;
            if (_lostSight > Cfg.JwLoseInterestTime.Value)
            {
                BackToRoaming();
                return;
            }
            Vector3 tp = Target.transform.position;
            if (Touching(Target, Cfg.JwGrabRange.Value + 0.3f) && now >= _nextGrab && !AnyGrabbing(Target))
            {
                Grab(Target);
                return;
            }
            if (Time.frameCount % 10 == 0) _watched = AnyoneWatching();
            // 거미처럼 끊어서: 0.45~1.1초 확 튀어나왔다가 0.12~0.38초 멈칫. 쳐다보면 느리게, 안 보면 빠르게. 3m 안이면 덮침.
            if (now >= _burstSwitch)
            {
                _burstOn = !_burstOn;
                _burstSwitch = now + (_burstOn ? Random.Range(0.45f, 1.1f) : Random.Range(0.12f, 0.38f));
            }
            float speed = _watched ? Cfg.JwWatchedSpeed.Value : Cfg.JwUnwatchedSpeed.Value;
            bool lunge = FlatDist(Feet, tp) < 3f;
            float v = lunge ? Mathf.Max(speed, Cfg.JwLungeSpeed.Value) : _burstOn ? speed * 1.2f : speed * 0.05f;
            MoveTo(tp, v, lunge ? 40f : 30f);
        }

        private static bool AnyGrabbing(PlayerAvatar p) =>
            All.Exists(m => m is JwmonsterAI j && j.State == Grabbing && j.Target == p);

        private void Grab(PlayerAvatar p)
        {
            Halt();
            _bitesDone = 0;
            _nextGrab = Time.time + GrabTime + Mathf.Max(1f, Cfg.JwGrabCooldown.Value);
            FaceTowards(p.transform.position, 9999f);
            PlayerFx(p, LocalPlayerFx.Fx.Root, 0, Vector3.zero, GrabTime + 0.5f);
            PlayerFx(p, LocalPlayerFx.Fx.Shake, 0, new Vector3(6f, 0.4f, 0f));
            GoState(Grabbing, p);
        }

        /// <summary>(호스트) 놓기. retreat = 멀리 기어서 도망</summary>
        private void Release(bool retreat)
        {
            if (Alive(Target)) PlayerFx(Target, LocalPlayerFx.Fx.Root, 0, Vector3.zero, 0f);
            Vector3 from = Alive(Target) ? Target.transform.position : Pos;
            if (!retreat || Dead)
            {
                BackToRoaming();
                return;
            }
            LevelPoint far = null;
            try
            {
                far = SemiFunc.LevelPointGetFurthestFromPlayer(from, 8f);
            }
            catch
            {
                // 버전 차이
            }
            if (far == null) far = SemiFunc.LevelPointGet(Pos, 8f, 30f);
            _retreatTo = far != null ? far.transform.position : Pos - NavT.forward * 8f;
            GoState(Retreating, Target);
        }

        protected override void OnHurt()
        {
            if (!IsHost) return;
            if (State == Grabbing)
            {
                Release(true);   // 맞으면 바로 놓고 도망
                return;
            }
            if (State == Retreating) return;
            PlayerAvatar p = ClosestVisible(Cfg.JwSightRange.Value, -1f);
            if (Alive(p)) GoState(Stalking, p);
        }

        protected override void OnDeath()
        {
            if (IsHost && State == Grabbing && Alive(Target)) PlayerFx(Target, LocalPlayerFx.Fx.Root, 0, Vector3.zero, 0f);
        }

        protected override void OnLifeEnd()
        {
            if (IsHost && State == Grabbing && Alive(Target)) PlayerFx(Target, LocalPlayerFx.Fx.Root, 0, Vector3.zero, 0f);
        }

        // ================================================================ 사건 (모두)

        private const int EvBite = 1;

        protected override void OnEvent(int ev, int arg, Vector3 v, float f)
        {
            if (ev == EvBite)
            {
                _biteAt = Time.time;
                PlaySfx(MonsterAssets.RandomCrunch(), 0.8f, Random.Range(1.2f, 1.4f));
            }
        }
    }
}
