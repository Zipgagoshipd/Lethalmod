using System.Collections;
using GameNetcodeStuff;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Jeongmonster
{
    /// <summary>폐품 빼앗아 먹기 / 공주님 안기 후 잡아먹기</summary>
    public partial class JeongmonsterAI
    {
        // ================================================================ 폐품: 피해자 클라이언트

        /// <summary>폐품을 든 플레이어와 닿았을 때 (피해자 본인 클라이언트): 20 피해 + 밀치기 + 폐품 떨굼 -> 서버에 "먹겠다" 요청</summary>
        private void StealScrapFrom(PlayerControllerB player)
        {
            GrabbableObject item = player.currentlyHeldObjectServer;
            Vector3 push = player.transform.position - transform.position;
            push.y = 0f;
            push = push.sqrMagnitude > 0.001f ? push.normalized : -player.transform.forward;

            player.DamagePlayer(Cfg.ScrapDamage.Value, true, true, CauseOfDeath.Mauling, 0, false, push * 6f + Vector3.up * 2f);
            HUDManager.Instance.ShakeCamera(ScreenShakeType.Big);
            player.JumpToFearLevel(0.8f);
            if (!player.isPlayerDead && player.currentlyHeldObjectServer == item)
                player.DiscardHeldObject();
            if (!player.isPlayerDead)
                StartCoroutine(Knockback(player, push));
            if (item != null && item.NetworkObject != null)
                JeongmonsterNet.SendToServer(JeongmonsterNet.Op.TakeScrap, this, PlayerIndex(player), item.NetworkObjectId);
        }

        private IEnumerator Knockback(PlayerControllerB player, Vector3 dir)
        {
            float speed = Cfg.Knockback.Value;
            float t = 0f;
            while (t < 0.35f && player != null && !player.isPlayerDead && player.thisController != null && player.thisController.enabled)
            {
                float k = 1f - t / 0.35f;
                player.thisController.Move((dir * speed * k + Vector3.up * 2.5f * k) * Time.deltaTime);
                t += Time.deltaTime;
                yield return null;
            }
        }

        // ================================================================ 서버 판정

        internal void ServerTryBeginEatScrap(PlayerControllerB player, GrabbableObject item)
        {
            if (isEnemyDead || item == null || item.NetworkObject == null || !item.NetworkObject.IsSpawned) return;
            int s = currentBehaviourStateIndex;
            if (s == EatingScrap || s == Carrying || s == Fed || _carryActive) return;
            if (item.isHeldByEnemy) return;
            if (item.isHeld && item.playerHeldBy != null && item.playerHeldBy != player) return; // 다른 사람이 이미 주웠음

            StopSearch(_roam);
            StopMoving();
            targetPlayer = player;
            _serverEatItem = item;
            _serverEatEnd = Time.time + Mathf.Max(1.5f, Cfg.EatScrapTime.Value);
            GoState(EatingScrap);
            JeongmonsterNet.Broadcast(JeongmonsterNet.Op.BeginEatScrap, this, PlayerIndex(player), item.NetworkObjectId);
        }

        internal void ServerTryBeginCarry(PlayerControllerB player)
        {
            if (isEnemyDead || stunNormalizedTimer > 0f || player == null) return;
            int s = currentBehaviourStateIndex;
            if (s == EatingScrap || s == Carrying || _carryActive) return;
            if (s == Fed) return;
            if (player.isPlayerDead || !player.isPlayerControlled || player.inAnimationWithEnemy != null) return;
            if (HasScrap(player)) return; // 그새 폐품을 들었으면 폐품 쪽 규칙을 따른다
            float scale = Mathf.Max(0.1f, Cfg.ModelScale.Value);
            if (Vector3.Distance(player.transform.position, transform.position) > 3.5f * scale + 1f) return;

            StopSearch(_roam);
            StopMoving();
            targetPlayer = player;
            _carryTargetServer = player;
            _serverCarryStart = Time.time;
            Vector3 d = player.transform.position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
            GoState(Carrying);
            JeongmonsterNet.Broadcast(JeongmonsterNet.Op.BeginCarry, this, PlayerIndex(player));
        }

        /// <summary>서버: 먹기/안기 끝나는 시점 처리</summary>
        private void ServerUpdateBusyStates(float now)
        {
            if (!IsServer) return;
            int s = currentBehaviourStateIndex;
            if (s == EatingScrap && now >= _serverEatEnd)
            {
                if (_serverEatItem != null && _serverEatItem.NetworkObject != null && _serverEatItem.NetworkObject.IsSpawned)
                    _serverEatItem.NetworkObject.Despawn(true);
                _serverEatItem = null;
                BackToRoaming(true);
            }
            else if (s == Carrying)
            {
                float t = now - _serverCarryStart;
                bool victimGone = _carryTargetServer == null || _carryTargetServer.isPlayerDead || !_carryTargetServer.isPlayerControlled;
                if ((victimGone && t >= CarryKill) || t >= CarryEnd + 2.5f)
                {
                    _carryTargetServer = null;
                    BackToRoaming(true);
                }
                else if (victimGone && t < CarryKill)
                {
                    // 연출 도중 피해자가 사라짐 (접속 종료 등)
                    _carryTargetServer = null;
                    JeongmonsterNet.Broadcast(JeongmonsterNet.Op.CancelCarry, this, -1);
                    BackToRoaming();
                }
                else if (stunNormalizedTimer > 0f && t < CarryKill)
                {
                    // 기절하면 놓친다
                    _carryTargetServer = null;
                    JeongmonsterNet.Broadcast(JeongmonsterNet.Op.CancelCarry, this, -1);
                    BackToRoaming();
                }
            }
        }

        // ================================================================ 폐품 먹기 (모든 클라이언트)

        internal void BeginEatScrapLocal(PlayerControllerB victim, GrabbableObject item)
        {
            if (item == null) return;
            EndEatLocal(true);
            _eatItem = item;
            _eatVictim = victim;
            _eatStart = Time.time;
            _eatItemScale = item.transform.localScale;
            _nextCrunch = Time.time + 0.9f;

            item.parentObject = _itemHold;
            item.isHeldByEnemy = true;
            item.grabbable = false;
            item.grabbableToEnemies = false;
            item.hasHitGround = false;
            item.EnablePhysics(false);
            try { item.GrabItemFromEnemy(this); }
            catch (System.Exception e) { Plugin.Log.LogDebug("GrabItemFromEnemy: " + e.Message); }

            PlayVoice(JeongmonsterAssets.RandomVoice(), 0.8f, 1.15f, true);
        }

        private void UpdateEatLocal(float now)
        {
            if (_eatItem == null) return;
            float dur = Mathf.Max(1.5f, Cfg.EatScrapTime.Value);
            float t = now - _eatStart;
            float progress = Mathf.Clamp01((t - 0.8f) / (dur - 1.2f));
            _eatItem.transform.localScale = _eatItemScale * Mathf.Lerp(1f, 0.08f, progress);
            if (t > 0.8f && t < dur - 0.25f && now >= _nextCrunch)
            {
                PlaySfx(JeongmonsterAssets.RandomCrunch(), 0.9f);
                _nextCrunch = now + Random.Range(0.32f, 0.55f);
            }
            if (t > dur + 1.5f) EndEatLocal(false); // 서버가 아이템을 지웠어야 하는 시점 (안전장치)
        }

        /// <summary>폐품 먹기 정리. dropItem=true 면 (괴물이 죽었을 때) 먹던 폐품을 바닥에 떨군다.</summary>
        private void EndEatLocal(bool dropItem)
        {
            GrabbableObject item = _eatItem;
            _eatItem = null;
            _eatVictim = null;
            if (item == null) return;
            if (dropItem)
            {
                item.transform.localScale = _eatItemScale;
                item.parentObject = null;
                item.isHeldByEnemy = false;
                item.grabbable = true;
                item.grabbableToEnemies = true;
                item.EnablePhysics(true);
                try
                {
                    item.DiscardItemFromEnemy();
                    item.FallToGround();
                }
                catch (System.Exception e) { Plugin.Log.LogDebug("Drop eaten item: " + e.Message); }
            }
            else
            {
                // 다 먹었음: 서버가 곧 아이템을 삭제한다. 그 전까지는 안 보이게.
                try { item.EnableItemMeshes(false); }
                catch { /* ignored */ }
            }
        }

        // ================================================================ 공주님 안기 (모든 클라이언트)

        internal void BeginCarryLocal(PlayerControllerB player)
        {
            if (player == null || player.isPlayerDead) return;
            ReleaseCarriedPlayer(true);

            carriedPlayer = player;
            _carryActive = true;
            _carryStart = Time.time;
            _carryKilled = _carryScreamed = _carryGiggled = false;
            _carryBites = 0;
            inSpecialAnimationWithPlayer = player;
            player.inAnimationWithEnemy = this;
            player.inSpecialInteractAnimation = true;
            _victimStartPos = player.transform.position;
            _victimStartRot = player.transform.rotation;
            float eye = player.gameplayCamera != null ? player.gameplayCamera.transform.position.y - player.transform.position.y : 2f;
            _victimEye = Mathf.Clamp(eye, 1.0f, 3.2f);

            if (IsLocal(player))
            {
                player.disableLookInput = true;
                _camStartRot = player.gameplayCamera.transform.rotation;
                HookCamera();
                HUDManager.Instance.ShakeCamera(ScreenShakeType.Big);
                player.JumpToFearLevel(1f);
            }
        }

        private void UpdateCarryLocal(float now)
        {
            if (!_carryActive) return;
            float t = now - _carryStart;
            PlayerControllerB p = carriedPlayer;

            if (p != null && !_carryKilled && (stunNormalizedTimer > 0f || isEnemyDead))
            {
                ReleaseCarriedPlayer(true);
                return;
            }

            if (!_carryGiggled && t >= CarryGiggle)
            {
                _carryGiggled = true;
                PlayVoice(JeongmonsterAssets.RandomVoice(), 0.55f, 0.78f, true); // 낮고 느린 웃음
            }
            if (!_carryScreamed && t >= CarryScream)
            {
                _carryScreamed = true;
                PlayVoice(JeongmonsterAssets.LoudestVoice, 1f, 1f, true);
                if (IsLocal(p))
                {
                    HUDManager.Instance.ShakeCamera(ScreenShakeType.VeryStrong);
                    p.JumpToFearLevel(1f);
                }
            }
            if (_carryBites < 3 && t >= CarryBite1 + _carryBites * CarryBiteGap)
            {
                _carryBites++;
                PlaySfx(JeongmonsterAssets.RandomCrunch(), 1f);
                if (IsLocal(p)) HUDManager.Instance.ShakeCamera(ScreenShakeType.Big);
            }
            if (!_carryKilled && t >= CarryKill)
            {
                _carryKilled = true;
                if (p != null && IsLocal(p) && !p.isPlayerDead)
                {
                    // 잡아먹힘: 시체를 남기지 않는다
                    p.inSpecialInteractAnimation = false;
                    if (p.inAnimationWithEnemy == this) p.inAnimationWithEnemy = null;
                    p.KillPlayer(Vector3.zero, false, CauseOfDeath.Mauling, 0);
                }
            }
            if (_carryKilled && p != null && (p.isPlayerDead || t > CarryKill + 1.5f))
                ReleaseCarriedPlayer(false);
            if (t >= CarryEnd && carriedPlayer == null)
                _carryActive = false;
        }

        /// <summary>안고 있던 플레이어를 놓는다. cancelled=true 면 연출도 즉시 끝냄 (기절/사망 등).</summary>
        internal void ReleaseCarriedPlayer(bool cancelled)
        {
            if (cancelled) _carryActive = false;
            PlayerControllerB p = carriedPlayer;
            if (p == null)
            {
                if (cancelled) UnhookCamera();
                return;
            }
            carriedPlayer = null;
            if (inSpecialAnimationWithPlayer == p) inSpecialAnimationWithPlayer = null;
            if (p.inAnimationWithEnemy == this) p.inAnimationWithEnemy = null;
            p.inSpecialInteractAnimation = false;

            if (IsLocal(p))
            {
                p.disableLookInput = false;
                UnhookCamera();
                if (!p.isPlayerDead && !_carryKilled)
                {
                    // (잡아먹히기 전에 풀려난 경우) 괴물 앞 바닥에 똑바로 세워서 내려놓는다
                    Vector3 ground = transform.position + transform.forward * 1.0f * Mathf.Max(0.1f, Cfg.ModelScale.Value);
                    p.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y + 180f, 0f);
                    p.TeleportPlayer(ground + Vector3.up * 0.1f);
                    p.ResetFallGravity();
                    p.cameraUp = 0f;
                    p.gameplayCamera.transform.localEulerAngles = Vector3.zero;
                }
            }
            else if (!p.isPlayerDead)
            {
                p.transform.rotation = Quaternion.Euler(0f, p.transform.eulerAngles.y, 0f);
            }
        }

        /// <summary>
        /// 안긴 플레이어를 괴물 팔 위에 눕힌다 (모든 클라이언트에서 매 프레임).
        /// 플레이어의 눈이 CarryPoint 에 오도록 놓고, 몸은 괴물 오른쪽으로 뻗게 한다 (머리는 괴물 왼쪽 가슴 앞).
        /// 물어뜯을 때는 머리를 괴물 입 쪽으로 끌어올린다.
        /// </summary>
        private void PoseCarriedPlayer()
        {
            PlayerControllerB p = carriedPlayer;
            float t = Time.time - _carryStart;
            float grab = Mathf.Clamp01(t / CarryGrab);
            grab = grab * grab * (3f - 2f * grab);
            float bite = t >= CarryBite1 - 0.35f ? Mathf.Clamp01((t - (CarryBite1 - 0.35f)) / 0.35f) : 0f;

            Vector3 right = transform.right, fwd = transform.forward;
            Vector3 bodyUp = (-right + Vector3.up * (0.12f + 0.25f * bite)).normalized;          // 머리 쪽 = 괴물 왼쪽
            Vector3 faceDir = Vector3.ProjectOnPlane(Vector3.up * 0.9f - fwd * 0.45f, bodyUp).normalized; // 얼굴은 위(괴물 얼굴 쪽)
            Quaternion rot = Quaternion.LookRotation(faceDir, bodyUp);
            Vector3 eyePos = _modelRoot.TransformPoint(Vector3.Lerp(CarryHeadStare, CarryHeadBite, bite));
            Vector3 feet = eyePos - bodyUp * _victimEye;

            p.transform.position = Vector3.Lerp(_victimStartPos, feet, grab);
            p.transform.rotation = Quaternion.Slerp(_victimStartRot, rot, grab);
        }
    }
}
