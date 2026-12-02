using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongmonsterREPO
{
    /// <summary>
    /// 괴물이 플레이어에게 하는 일 중 "그 플레이어 본인의 게임"에서 처리해야 하는 것 (피해, 넘어짐, 들고 있던 것 놓침,
    /// 어지러움/느려짐, 발목 잡혀 못 움직임). 호스트가 Net.Op.PlayerFx 로 보내면 해당 플레이어의 게임에서만 실행된다.
    /// </summary>
    internal class LocalPlayerFx : MonoBehaviour
    {
        internal enum Fx
        {
            Hurt = 1,       // arg = 피해, f = 적 번호
            Kill = 2,       // arg = 적 번호
            Knock = 3,      // v = 밀치는 힘 (넘어짐)
            DropHeld = 4,   // 들고 있던 것 놓침 (arg = 그 물건 id, 0 이면 무엇이든)
            Dizzy = 5,      // f = 시간, v.x = 속도 배율
            Root = 6,       // f = 시간 (0 이면 풀림)
            Shake = 7,      // v.x = 세기, v.y = 시간
            HurtNoGrace = 8, // arg = 피해 (체력이 그 이하면 죽음: 화살)
        }

        private static LocalPlayerFx _inst;

        private float _dizzyStart, _dizzyUntil, _slowMul = 1f, _rootUntil, _nextWobble;
        private Vector3 _wobble;

        private void Awake() => _inst = this;

        public static PlayerAvatar Me
        {
            get
            {
                try
                {
                    return SemiFunc.PlayerAvatarLocal();
                }
                catch
                {
                    return PlayerAvatar.instance;
                }
            }
        }

        public static void Receive(int playerId, int fx, int arg, Vector3 v, float f)
        {
            PlayerAvatar me = Me;
            if (me == null || _inst == null) return;
            if (Net.Multi && Net.PlayerId(me) != playerId) return;
            try
            {
                _inst.Apply(me, (Fx)fx, arg, v, f);
            }
            catch (Exception e)
            {
                MonsterFactory.LogOnce("fx" + fx, $"Player effect {(Fx)fx} failed: {e}");
            }
        }

        private void Apply(PlayerAvatar me, Fx fx, int arg, Vector3 v, float f)
        {
            switch (fx)
            {
                case Fx.Hurt:
                    if (me.playerHealth != null) me.playerHealth.Hurt(arg, true, (int)f);
                    break;
                case Fx.HurtNoGrace:
                    if (me.playerHealth != null) me.playerHealth.Hurt(arg, false, (int)f);
                    break;
                case Fx.Kill:
                    if (me.playerHealth != null) me.playerHealth.Hurt(9999, false, arg);
                    break;
                case Fx.Knock:
                    Knock(me, v);
                    break;
                case Fx.DropHeld:
                    DropHeld(me, arg);
                    break;
                case Fx.Dizzy:
                    _dizzyStart = Time.time;
                    _dizzyUntil = Time.time + f;
                    _slowMul = Mathf.Clamp(v.x, 0f, 1f);
                    break;
                case Fx.Root:
                    _rootUntil = f > 0f ? Time.time + f : 0f;
                    break;
                case Fx.Shake:
                    SemiFunc.CameraShake(v.x, v.y);
                    break;
            }
        }

        public static void Knock(PlayerAvatar me, Vector3 force)
        {
            if (me == null || me.tumble == null) return;
            me.tumble.TumbleRequest(true, false);
            me.tumble.TumbleForce(force);
            SemiFunc.CameraShakeImpact(4f, 0.3f);
        }

        public static void DropHeld(PlayerAvatar me, int objectId)
        {
            PhysGrabber g = me != null ? me.physGrabber : null;
            if (g == null || !g.grabbed) return;
            PhysGrabObject held = g.grabbedPhysGrabObject;
            if (objectId != 0 && held != null && Net.Id(held) != objectId) return;
            int view = held != null && held.photonView != null ? held.photonView.ViewID : -1;
            try
            {
                g.ReleaseObject(view, 1f);
            }
            catch (Exception e)
            {
                MonsterFactory.LogOnce("release", "ReleaseObject failed: " + e.Message);
            }
            try
            {
                g.OverrideGrabDisable(0.8f);
            }
            catch
            {
                // 버전 차이: 무시
            }
        }

        private void Update()
        {
            PlayerController pc = PlayerController.instance;
            if (pc == null) return;
            float now = Time.time;
            try
            {
                if (now < _rootUntil)
                {
                    pc.OverrideSpeed(0f, 0.15f);
                }
                else if (now < _dizzyUntil)
                {
                    float left = (_dizzyUntil - now) / Mathf.Max(0.1f, _dizzyUntil - _dizzyStart);
                    pc.OverrideSpeed(Mathf.Lerp(1f, _slowMul, Mathf.Clamp01(left * 1.5f)), 0.15f);
                    pc.OverrideLookSpeed(0.35f, 0.2f, 0.5f, 0.15f);
                    // 술 취한 것처럼 시선이 이리저리 끌려감 + 가끔 흔들림
                    if (now >= _nextWobble)
                    {
                        _wobble = new Vector3(Random.Range(-1f, 1f), Random.Range(-0.4f, 0.4f), 0f);
                        _nextWobble = now + Random.Range(0.5f, 1.1f);
                        SemiFunc.CameraShake(2.5f * left, 0.4f);
                    }
                    Camera cam = Camera.main;
                    if (cam != null && CameraAim.Instance != null)
                    {
                        Vector3 p = cam.transform.position + cam.transform.forward * 4f +
                                    (cam.transform.right * _wobble.x + Vector3.up * _wobble.y) * 2.5f * left;
                        CameraAim.Instance.AimTargetSoftSet(p, 0.15f, 1.2f * left, 0.6f * left, gameObject, 50);
                    }
                }
            }
            catch (Exception e)
            {
                MonsterFactory.LogOnce("fxupd", "Player effect update failed: " + e.Message);
            }
        }

        public static bool Rooted => _inst != null && Time.time < _inst._rootUntil;
    }
}
