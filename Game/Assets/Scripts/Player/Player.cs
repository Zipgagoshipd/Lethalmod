using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace JeongHouse
{
    /// <summary>
    /// First-person player. WASD move, mouse look, Shift run, Ctrl/C crouch, E use / pick up,
    /// left mouse throw (or draw and shoot the bow), right mouse / Q put down, F flashlight, Esc pause.
    /// Health is never shown as a number: pain shows on the screen and in the breathing.
    /// </summary>
    internal class Player : MonoBehaviour
    {
        public static Player I;

        public enum Mode
        {
            Normal,
            Hidden,
            Hiding,      // climbing in or out of a hiding place
            Knocked,
            Carried,
            Cutscene,
            Out,
        }

        public CharacterController CC;
        public Camera Cam;
        public Transform Head, Hand;
        public Light Flashlight;
        public Mode State = Mode.Cutscene;
        public float Health = 100f;
        public Item Held;
        public HideSpot HiddenIn;
        public bool Crouching, Running;
        public float Fear;                 // 0..1, set by the monsters each frame
        public Monster CarriedBy;
        /// <summary>The last hit: where it came from, which way it pushed, who did it (the death camera uses them).</summary>
        public Vector3 LastHitFrom, LastHitDir = Vector3.forward;
        public Monster LastHitBy;
        /// <summary>0 alive .. 1 gone: the heart slows and stops, the breath gives out (set by the death sequence).</summary>
        public float Dying;

        private float _yaw, _pitch, _vy, _stepDist, _bob, _lastHurt = -99f, _knockUntil, _rootUntil, _dizzyUntil, _dizzyLen;
        private float _shakeAmp, _shakeUntil, _stamina = 1f, _exhaustedUntil, _nextBreath, _throwCooldown, _flashT;
        private float _eye = 1.62f, _hideT;
        private Vector3 _hidePos;
        private Quaternion _hideRot;
        private bool _wasInCreak;
        private IInteractable _focus;
        private Item _focusItem;
        private AudioSource _breath, _heart;
        private Vector3 _knockDir, _knockVel, _safePos;
        private bool _hasSafe;

        public bool CanAct => State == Mode.Normal && !Game.Paused;
        public Vector3 HeadPos => Head.position;
        public Vector3 ChestPos => Vector3.Lerp(transform.position, Head.position, 0.72f);
        public bool Hidden => State == Mode.Hidden;
        public bool FlashlightOn => Flashlight != null && Flashlight.enabled;
        public bool HasFocus => _focus != null || _focusItem != null;
        public bool Rooted => Time.time < _rootUntil;
        public bool Dizzy => Time.time < _dizzyUntil;
        public float Dizziness => Dizzy ? Mathf.Clamp01((_dizzyUntil - Time.time) / Mathf.Max(0.5f, _dizzyLen)) : 0f;
        public float Pain => Mathf.Clamp01(1f - Health / 100f);
        public float HurtFlash => Mathf.Clamp01(1f - (Time.time - _lastHurt) / 0.6f);

        public static Player Create(Vector3 pos, float yaw)
        {
            var go = new GameObject("Player");
            go.layer = Layers.Player;
            var p = go.AddComponent<Player>();
            p.CC = go.AddComponent<CharacterController>();
            p.CC.height = 1.75f;
            p.CC.radius = 0.27f;
            p.CC.center = new Vector3(0f, 0.875f, 0f);
            p.CC.stepOffset = 0.32f;
            p.CC.slopeLimit = 50f;
            p.CC.skinWidth = 0.03f;
            p.Head = new GameObject("Head").transform;
            p.Head.SetParent(go.transform, false);
            p.Head.localPosition = new Vector3(0f, p._eye, 0f);
            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(p.Head, false);
            p.Cam = camGo.AddComponent<Camera>();
            p.Cam.fieldOfView = 72f;
            p.Cam.nearClipPlane = 0.04f;
            p.Cam.farClipPlane = 140f;
            p.Cam.allowHDR = true;
            p.Cam.allowMSAA = false;
            p.Cam.renderingPath = RenderingPath.DeferredShading;
            p.Cam.depthTextureMode = DepthTextureMode.Depth;
            p.Cam.backgroundColor = Color.black;
            p.Cam.clearFlags = CameraClearFlags.SolidColor;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<PostFx>();
            p.Hand = new GameObject("Hand").transform;
            p.Hand.SetParent(camGo.transform, false);
            p.Hand.localPosition = new Vector3(0.24f, -0.22f, 0.42f);
            var fl = new GameObject("Flashlight");
            fl.transform.SetParent(camGo.transform, false);
            fl.transform.localPosition = new Vector3(0.18f, -0.12f, 0.1f);
            p.Flashlight = fl.AddComponent<Light>();
            p.Flashlight.type = LightType.Spot;
            p.Flashlight.spotAngle = 58f;
            p.Flashlight.innerSpotAngle = 22f;
            p.Flashlight.range = 16f;
            p.Flashlight.intensity = 2.2f;
            p.Flashlight.color = new Color(1f, 0.93f, 0.8f);
            p.Flashlight.shadows = Platform.Mobile ? LightShadows.Hard : LightShadows.Soft;
            p.Flashlight.shadowStrength = 0.95f;
            p.Flashlight.shadowBias = 0.02f;
            p.Flashlight.cookie = FlashCookie();
            p.Flashlight.enabled = false;
            p._breath = Sfx.Loop(go, "breath_loop", 0f);
            p._heart = Sfx.Loop(go, "heartbeat_loop", 0f);
            p.Teleport(pos, yaw);
            I = p;
            return p;
        }

        /// <summary>A flashlight beam cookie: hot centre, soft ring, faint dirty-lens blotches.</summary>
        private static Texture2D FlashCookie()
        {
            const int S = 128;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, name = "flash_cookie" };
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float a = Mathf.Clamp01(1f - Mathf.SmoothStep(0.55f, 1f, r));
                a *= 0.8f + 0.2f * Mathf.Clamp01(1f - r * 1.6f);
                a += Mathf.Exp(-Mathf.Pow((r - 0.62f) / 0.05f, 2f)) * 0.12f;
                a *= 0.9f + 0.1f * Mathf.PerlinNoise(u * 4f + 3f, v * 4f + 7f);
                px[y * S + x] = new Color(a, a, a, a);
            }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        public void Teleport(Vector3 pos, float yaw)
        {
            CC.enabled = false;
            transform.position = pos;
            CC.enabled = true;
            _yaw = yaw;
            _pitch = 0f;
            _vy = 0f;
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            Head.localRotation = Quaternion.identity;
        }

        public void ResetForDay()
        {
            _knockVel = Vector3.zero;
            _hasSafe = false;
            Health = 100f;
            StopHideRoutine();
            HiddenIn = null;
            _hidingInto = null;
            HideWitnesses.Clear();
            Dying = 0f;
            LastHitBy = null;
            CarriedBy = null;
            Crouching = false;
            _rootUntil = _dizzyUntil = _knockUntil = 0f;
            _stamina = 1f;
            Head.localPosition = new Vector3(0f, _eye, 0f);
            Head.localRotation = Quaternion.identity;
            Cam.transform.localPosition = Vector3.zero;
            Cam.transform.localRotation = Quaternion.identity;
            CC.enabled = true;
            CC.height = 1.75f;
            CC.center = new Vector3(0f, 0.875f, 0f);
        }

        // ================================================================ frame

        private void Update()
        {
            float dt = Time.deltaTime;
            UpdateAudio(dt);
            if (Game.Paused || State == Mode.Out) return;
            Controls.Poll();
            switch (State)
            {
                case Mode.Normal:
                    Look(dt);
                    Move(dt);
                    Interact();
                    Regenerate(dt);
                    break;
                case Mode.Hidden:
                    HiddenLook(dt);
                    if (Controls.Leave) ExitHide();
                    Regenerate(dt);
                    break;
                case Mode.Knocked:
                    if (Time.time >= _knockUntil) State = Mode.Normal;
                    if (CC.enabled && _knockVel.sqrMagnitude > 1e-4f)
                    {
                        CC.Move(_knockVel * dt);   // thrown back in small steps: a wall stops it
                        _knockVel = Vector3.MoveTowards(_knockVel, Vector3.zero, KnockDecel * dt);
                    }
                    Gravity(dt);
                    break;
                case Mode.Hiding:
                    break;   // the motion plays by itself
            }
            // F: a shove when a monster is right in front, the flashlight otherwise (the phone has its own shove button)
            if ((Controls.Flashlight || Controls.Shove) && State == Mode.Normal && ShoveTarget() is Monster target)
            {
                if (Time.time >= _nextShove) Shove(target);
            }
            else if (Controls.Flashlight && (State == Mode.Normal || State == Mode.Hidden)) ToggleFlashlight();
            if (_shoveT >= 0f)
            {
                _shoveT += dt;
                if (_shoveT > 0.35f) _shoveT = -1f;
            }
            KeepInside();
            Fear = Mathf.MoveTowards(Fear, 0f, dt * 0.5f);
        }

        private void LateUpdate()
        {
            if (State == Mode.Carried || State == Mode.Cutscene || State == Mode.Out || State == Mode.Hiding) return;
            float dt = Time.deltaTime;
            Transform cam = Cam.transform;
            Vector3 shake = Vector3.zero;
            if (Time.time < _shakeUntil) shake = Random.insideUnitSphere * _shakeAmp * Mathf.Clamp01((_shakeUntil - Time.time) * 3f);
            float dz = Dizziness;
            float roll = dz > 0f ? Mathf.Sin(Time.time * 2.1f) * 9f * dz : 0f;
            float yawWob = dz > 0f ? Mathf.Sin(Time.time * 1.3f) * 6f * dz : 0f;
            if (State == Mode.Knocked)
            {
                float k = Mathf.Clamp01((_knockUntil - Time.time) / 1.6f);
                float fall = Mathf.Sin(Mathf.Clamp01(k * 1.2f) * Mathf.PI * 0.5f);
                cam.localPosition = new Vector3(0f, -1.25f * fall, 0f) + shake;
                cam.localRotation = Quaternion.Euler(-25f * fall, 0f, 70f * fall * Mathf.Sign(_knockDir.x + 0.01f));
                return;
            }
            float bobY = Mathf.Sin(_bob * 2f) * 0.035f, bobX = Mathf.Cos(_bob) * 0.025f;
            if (State == Mode.Hidden) bobX = bobY = 0f;
            float lunge = _shoveT >= 0f ? Mathf.Sin(Mathf.Clamp01(_shoveT / 0.35f) * Mathf.PI) : 0f;   // the body goes into the shove
            cam.localPosition = Vector3.Lerp(cam.localPosition, new Vector3(bobX, bobY - 0.03f * lunge, 0.14f * lunge), 1f - Mathf.Exp(-12f * dt)) + shake;
            cam.localRotation = Quaternion.Euler(0f, yawWob, roll + bobX * 30f);
            // held item sway (smoothed rest pose), plus the weapon's own motion on top (a swing, a kick, a reload)
            if (Held != null)
            {
                Vector3 hp = HeldPose(out Quaternion hr);
                _handPos = Vector3.Lerp(_handPos, hp + new Vector3(bobX * 0.6f, bobY * 0.8f, 0f), 1f - Mathf.Exp(-14f * dt));
                _handRot = Quaternion.Slerp(_handRot, hr, 1f - Mathf.Exp(-14f * dt));
                Vector3 dp = Vector3.zero;
                Quaternion dr = Quaternion.identity;
                Shotgun gun = Held.GetComponent<Shotgun>();
                Hammer hammer = Held.GetComponent<Hammer>();
                Bow heldBow = Held.GetComponent<Bow>();
                if (gun != null) gun.Pose(out dp, out dr);
                else if (hammer != null) hammer.Pose(out dp, out dr);
                else if (heldBow != null) heldBow.Pose(out dp, out dr);
                Hand.localPosition = _handPos + dp;
                Hand.localRotation = dr * _handRot;
            }
        }

        private Vector3 _handPos;
        private Quaternion _handRot = Quaternion.identity;

        private Vector3 HeldPose(out Quaternion rot)
        {
            Bow bow = Held != null ? Held.GetComponent<Bow>() : null;
            if (bow != null)
            {
                rot = Quaternion.Euler(0f, 0f, 12f);
                return new Vector3(0.05f, -0.12f - bow.Draw * 0.02f, 0.5f - bow.Draw * 0.06f);
            }
            if (Held != null && Held.GetComponent<Shotgun>() != null)
            {
                // low at the right, the barrel straight ahead (the gun's length is its local +X)
                rot = Quaternion.Euler(0f, -91f, 0f);
                return new Vector3(0.13f, -0.2f, 0.3f);
            }
            if (Held != null && Held.GetComponent<Hammer>() != null)
            {
                // the handle up and forward, the striking face forward and down, ready to come down
                rot = Quaternion.LookRotation(Vector3.right, new Vector3(0f, -0.6f, 0.8f));
                return new Vector3(0.2f, -0.27f, 0.38f);
            }
            rot = Quaternion.Euler(-8f, -12f, 0f);
            return new Vector3(0.24f, -0.22f, 0.42f);
        }

        /// <summary>A gun's kick: the view jumps up a little and shakes.</summary>
        public void Recoil(float degrees)
        {
            _pitch = Mathf.Clamp(_pitch - degrees, -85f, 85f);
            Head.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
            Shake(0.05f, 0.14f);
        }

        // ================================================================ movement

        private void Look(float dt)
        {
            _yaw += Controls.Look.x;
            _pitch = Mathf.Clamp(_pitch - Controls.Look.y, -85f, 85f);
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            Head.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }

        private void Move(float dt)
        {
            bool wantCrouch = Controls.Crouch;
            if (!wantCrouch && Crouching && Physics.SphereCast(transform.position + Vector3.up * 0.6f, 0.25f, Vector3.up, out _, 1.0f, Layers.Solid,
                    QueryTriggerInteraction.Ignore))
                wantCrouch = true;   // no room to stand up
            Crouching = wantCrouch;
            float targetH = Crouching ? 1.0f : 1.75f;
            CC.height = Mathf.MoveTowards(CC.height, targetH, dt * 4f);
            CC.center = new Vector3(0f, CC.height * 0.5f, 0f);
            float eye = Crouching ? 0.88f : _eye;
            Head.localPosition = new Vector3(0f, Mathf.MoveTowards(Head.localPosition.y, eye, dt * 3.5f), 0f);

            var input = new Vector3(Controls.Move.x, 0f, Controls.Move.y);
            if (input.sqrMagnitude > 1f) input.Normalize();
            bool exhausted = Time.time < _exhaustedUntil;
            Running = Controls.Run && !Crouching && input.z > 0.1f && !exhausted && !Dizzy;
            float speed = Crouching ? 1.25f : Running ? 4.4f : 2.35f;
            if (Dizzy) speed *= Mathf.Lerp(1f, Game.DizzySlow, Dizziness);
            if (Pain > 0.6f) speed *= 0.85f;
            if (Rooted) speed = 0f;
            if (Running)
            {
                _stamina -= dt / 6.5f;
                if (_stamina <= 0f)
                {
                    _exhaustedUntil = Time.time + 3.5f;
                    Sfx.Play2D("gasp", 0.7f);
                }
            }
            else _stamina = Mathf.Min(1f, _stamina + dt / (exhausted ? 9f : 5f));
            Vector3 v = transform.TransformDirection(input) * speed;
            Gravity(dt);
            CollisionFlags f = CC.Move((v + Vector3.up * _vy) * dt);
            if ((f & CollisionFlags.Below) != 0 && _vy < -6f)
            {
                Sfx.Play("land", transform.position, 0.9f);
                Noise.Make(transform.position, 9f, NoiseKind.Drop);
            }
            if ((f & CollisionFlags.Below) != 0) _vy = -1f;

            // footsteps
            Vector3 hv = CC.velocity;
            hv.y = 0f;
            float sp = hv.magnitude;
            if (sp > 0.2f && CC.isGrounded)
            {
                _bob += dt * sp * (Running ? 2.4f : 2.9f);
                _stepDist += sp * dt;
                float stride = Running ? 0.95f : Crouching ? 0.55f : 0.72f;
                if (_stepDist >= stride)
                {
                    _stepDist = 0f;
                    Footstep();
                }
            }
            CreakCheck();
        }

        private void Gravity(float dt)
        {
            _vy -= 18f * dt;
            if (State != Mode.Normal && CC.enabled) CC.Move(Vector3.up * _vy * dt);
            if (CC.isGrounded && _vy < -1f) _vy = -1f;
        }

        private void Footstep()
        {
            string surface = Surface();
            float vol = Running ? 0.85f : Crouching ? 0.25f : 0.5f;
            Sfx.Play("step_" + surface, transform.position, vol, Random.Range(0.9f, 1.1f), 16f);
            float radius = Running ? 11f : Crouching ? 0f : 4f;
            if (surface == "carpet") radius *= 0.5f;
            Noise.Make(transform.position, radius, Running ? NoiseKind.Run : NoiseKind.Step);
        }

        private string Surface()
        {
            if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, out RaycastHit hit, 0.5f, Layers.Solid, QueryTriggerInteraction.Ignore))
            {
                SurfaceTag tag = hit.collider.GetComponentInParent<SurfaceTag>();
                if (tag != null) return tag.Surface;
            }
            RoomInfo r = Game.I.Level.RoomAt(transform.position);
            return r != null ? r.Surface : "wood";
        }

        private void CreakCheck()
        {
            bool inCreak = false;
            Vector3 feet = transform.position;
            foreach (Bounds b in Game.I.Level.Creaks)
                if (b.Contains(feet + Vector3.up * 0.1f))
                {
                    inCreak = true;
                    break;
                }
            if (inCreak && !_wasInCreak)
            {
                Sfx.Play("creak", feet, Crouching ? 0.45f : 0.9f, Random.Range(0.85f, 1.1f));
                Noise.Make(feet, Crouching ? 4f : 9f, NoiseKind.Creak);
            }
            _wasInCreak = inCreak;
        }

        private void Regenerate(float dt)
        {
            if (Time.time - _lastHurt > 8f && Health < 100f) Health = Mathf.Min(100f, Health + dt * 3f);
        }

        // ================================================================ interaction

        private void Interact()
        {
            _focus = null;
            _focusItem = null;
            Ray ray = new Ray(Cam.transform.position, Cam.transform.forward);
            if (Physics.Raycast(ray, out RaycastHit hit, 2.3f, Layers.Interact, QueryTriggerInteraction.Ignore))
            {
                Item it = hit.collider.GetComponentInParent<Item>();
                if (it != null && !it.Held) _focusItem = it;
                else
                {
                    foreach (MonoBehaviour mb in hit.collider.GetComponentsInParent<MonoBehaviour>())
                        if (mb is IInteractable ia && ia.CanInteract(this))
                        {
                            _focus = ia;
                            break;
                        }
                }
            }
            if (Controls.Interact)
            {
                if (_focusItem != null) Take(_focusItem);
                else _focus?.Interact(this);
            }
            _throwCooldown -= Time.deltaTime;
            Bow bow = Held != null ? Held.GetComponent<Bow>() : null;
            Shotgun gun = Held != null ? Held.GetComponent<Shotgun>() : null;
            Hammer hammer = Held != null ? Held.GetComponent<Hammer>() : null;
            if (bow != null)
            {
                bow.Tick(Controls.FireHeld, this);
            }
            else if (gun != null)
            {
                gun.Tick(Controls.FireDown, this);   // a click fires
            }
            else if (hammer != null)
            {
                hammer.Tick(Controls.FireDown, this);   // a click swings it
            }
            else if (Held != null && Controls.FireDown && _throwCooldown <= 0f)
            {
                Throw();
            }
            if (Held != null && Controls.Drop && (bow == null || bow.Draw < 0.05f) && (hammer == null || !hammer.Swinging))
                PutDown();
        }

        public void Take(Item it)
        {
            if (it.Kind == "arrow" && Held != null && Held.GetComponent<Bow>() != null)
            {
                Held.GetComponent<Bow>().AddArrow();
                it.gameObject.SetActive(false);
                Sfx.Play2D("arrow_nock", 0.7f);
                return;
            }
            ShellBox shells = it.GetComponent<ShellBox>();
            Shotgun gun = Held != null ? Held.GetComponent<Shotgun>() : null;
            if (shells != null && gun != null)
            {
                // shells picked up with the shotgun in hand go into it
                gun.AddShells(shells.Count);
                it.gameObject.SetActive(false);
                return;
            }
            if (it.Hanging && it.transform.parent != null && it.transform.parent.GetComponent<Chandelier>() != null) return;   // out of reach
            // taking the shotgun with a box of shells in hand: the shells go into it
            ShellBox heldShells = Held != null ? Held.GetComponent<ShellBox>() : null;
            Shotgun newGun = it.GetComponent<Shotgun>();
            if (heldShells != null && newGun != null)
            {
                newGun.AddShells(heldShells.Count);
                Held.Held = false;
                Held.gameObject.SetActive(false);
                Held = null;
            }
            if (Held != null) PutDown(it.transform.position + Vector3.up * 0.05f);
            Held = it;
            it.PickUp(Hand);
            it.transform.localPosition = Vector3.zero;
            it.transform.localRotation = it.Kind == "arrow" ? Quaternion.Euler(0f, 0f, 0f) : Quaternion.identity;
            _handPos = HeldPose(out Quaternion r) + new Vector3(0f, -0.25f, 0f);
            _handRot = r;
            Hand.localPosition = _handPos;
            Hand.localRotation = r;
            Sfx.Play2D("pickup", 0.6f, Random.Range(0.95f, 1.05f));
            Game.I.OnPickedUp(it);
        }

        private void Throw()
        {
            Item it = Held;
            Held = null;
            _throwCooldown = 0.4f;
            Vector3 pos = Cam.transform.position + Cam.transform.forward * 0.45f + Cam.transform.right * 0.12f;
            if (Physics.Linecast(Cam.transform.position, pos, Layers.Solid, QueryTriggerInteraction.Ignore)) pos = Cam.transform.position;
            it.Drop(pos, it.transform.rotation, Cam.transform.forward * 10f + Vector3.up * 1.2f + CC.velocity * 0.5f, true);
            Sfx.Play2D("whoosh", 0.45f, Random.Range(0.9f, 1.15f));
        }

        public void PutDown() => PutDown(null);

        private void PutDown(Vector3? at)
        {
            Item it = Held;
            if (it == null) return;
            Held = null;
            Vector3 pos;
            if (at.HasValue) pos = at.Value;
            else
            {
                Vector3 fwd = Cam.transform.forward;
                fwd.y = Mathf.Min(fwd.y, -0.3f);
                pos = Physics.Raycast(Cam.transform.position, fwd.normalized, out RaycastHit h, 1.6f, Layers.Solid, QueryTriggerInteraction.Ignore)
                    ? h.point + h.normal * 0.12f
                    : Cam.transform.position + fwd.normalized * 0.9f;
            }
            it.Drop(pos, Quaternion.Euler(0f, _yaw, 0f), Vector3.zero, false);
            Sfx.Play("put_down", pos, 0.5f);
            Noise.Make(pos, 2.5f, NoiseKind.Drop);
        }

        /// <summary>The held item is used up (a key left in its lock).</summary>
        public void ConsumeHeld()
        {
            if (Held == null) return;
            Item it = Held;
            Held = null;
            it.Held = false;
            it.gameObject.SetActive(false);
        }

        /// <summary>Drops the held item where the player stands (being caught, a dance that is contagious ...).</summary>
        public Item ForceDrop(Vector3 push)
        {
            Item it = Held;
            if (it == null) return null;
            Held = null;
            it.Drop(Cam.transform.position + Cam.transform.forward * 0.3f, it.transform.rotation, push, true);
            return it;
        }

        /// <summary>Taken out of the player's hand (a monster steals it).</summary>
        public Item Snatch()
        {
            Item it = Held;
            if (it == null) return null;
            Held = null;
            it.Held = false;
            it.transform.SetParent(null, true);
            return it;
        }

        private void ToggleFlashlight()
        {
            Flashlight.enabled = !Flashlight.enabled;
            Sfx.Play2D("flash_click", 0.5f);
        }

        // ================================================================ shove (F with a monster right in front)

        private float _nextShove, _shoveT = -1f;
        private static readonly Collider[] _near = new Collider[8];

        /// <summary>The monster a shove would reach now: up close, in front, nothing between (null if none).</summary>
        public Monster ShoveTarget()
        {
            Vector3 me = transform.position;
            Vector3 f = Cam.transform.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = transform.forward;
            f.Normalize();
            int n = Physics.OverlapSphereNonAlloc(me + Vector3.up * 0.9f + f * 0.75f, 0.9f, _near, 1 << Layers.Monster, QueryTriggerInteraction.Ignore);
            Monster best = null;
            float bd = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Monster m = _near[i].GetComponentInParent<Monster>();
                if (m == null || m.Dead || m.KnockedDown || !m.isActiveAndEnabled) continue;
                Vector3 d = m.transform.position - me;
                if (Mathf.Abs(d.y) > 1f) continue;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist > 1.6f || dist > 0.05f && Vector3.Dot(d / dist, f) < 0.35f) continue;
                if (Physics.Linecast(Cam.transform.position, m.transform.position + Vector3.up * 0.9f, Layers.Solid, QueryTriggerInteraction.Ignore)) continue;
                if (dist < bd)
                {
                    bd = dist;
                    best = m;
                }
            }
            return best;
        }

        /// <summary>Both hands into it: it goes over backwards and you can step past (once every few seconds).</summary>
        private void Shove(Monster m)
        {
            Vector3 d = m.transform.position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude < 1e-4f) d = transform.forward;
            if (!m.KnockDown(d.normalized, this)) return;
            _nextShove = Time.time + 3f;
            _shoveT = 0f;
            Sfx.Play2D("gasp", 0.4f, Random.Range(1.05f, 1.2f));
            Sfx.Play("body_fall", m.transform.position + Vector3.up, 0.85f, Random.Range(1.05f, 1.15f));
            Noise.Make(m.transform.position, 8f, NoiseKind.Crash);
            Shake(0.18f, 0.12f);
        }

        /// <summary>Ready to shove again.</summary>
        public bool CanShove => Time.time >= _nextShove;

        // ================================================================ hiding
        // One press of E in front of a wardrobe, a locker or a bed and the whole motion plays: the doors swing open,
        // you step in, turn round and pull them to (a crack stays open to peek through); or you kneel by the bed,
        // lie down and slide in underneath. Any monster that watches you do it knows where you are.

        private Coroutine _hideRoutine;
        private HideSpot _hidingInto;
        /// <summary>Monsters that saw the player getting into the hiding place.</summary>
        public readonly List<Monster> HideWitnesses = new List<Monster>();
        public HideSpot HidingInto => _hidingInto;

        private static float Smooth(float k)
        {
            k = Mathf.Clamp01(k);
            return k * k * (3f - 2f * k);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        private static float YawOf(Vector3 dir) => Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;

        private static float FlatDist(Vector3 a, Vector3 b)
        {
            a.y = b.y = 0f;
            return Vector3.Distance(a, b);
        }

        /// <summary>Yaw and pitch of what the camera looks at now.</summary>
        private void ViewAngles(out float yaw, out float pitch)
        {
            Vector3 f = Cam.transform.forward;
            yaw = YawOf(f);
            pitch = -Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        public void EnterHide(HideSpot spot)
        {
            if (spot == null || State != Mode.Normal || Game.I.Now != Game.Phase.Playing) return;
            StopHideRoutine();
            _hideRoutine = StartCoroutine(spot.IsBed ? GetUnderBed(spot) : GetIntoWardrobe(spot));
        }

        private void StopHideRoutine()
        {
            if (_hideRoutine != null) StopCoroutine(_hideRoutine);
            _hideRoutine = null;
        }

        /// <summary>Stops a hiding motion half way (caught, a new day).</summary>
        public void CancelHiding()
        {
            StopHideRoutine();
            _hidingInto = null;
        }

        private void BeginHideMotion(HideSpot spot)
        {
            State = Mode.Hiding;
            _hidingInto = spot;
            HiddenIn = null;
            CC.enabled = false;
            Crouching = Running = false;
            _vy = 0f;
            _focus = null;
            _focusItem = null;
            HideWitnesses.Clear();
            NoteWitnesses(spot);
        }

        /// <summary>Every monster that can see the player while they get in remembers where they went.</summary>
        private void NoteWitnesses(HideSpot spot)
        {
            foreach (Monster m in Monster.All)
                if (m != null && !HideWitnesses.Contains(m) && m.Witnesses(this, spot)) HideWitnesses.Add(m);
        }

        /// <summary>Body and camera during a motion: the eyes at eye looking along rot, the feet on the floor at floorY.</summary>
        private void PoseBody(Vector3 eye, Quaternion rot, float floorY)
        {
            float h = Mathf.Max(0.1f, eye.y - floorY);
            float yaw = YawOf(Flat(rot * Vector3.forward));
            transform.SetPositionAndRotation(eye - Vector3.up * h, Quaternion.Euler(0f, yaw, 0f));
            Head.localPosition = new Vector3(0f, h, 0f);
            Head.rotation = rot;
            Cam.transform.localPosition = Vector3.zero;
            Cam.transform.localRotation = Quaternion.identity;
        }

        private IEnumerator GetIntoWardrobe(HideSpot spot)
        {
            BeginHideMotion(spot);
            Vector3 outDir = Flat(spot.Front);
            float yawOut = YawOf(outDir);
            float floorY = spot.Exit.y;
            Vector3 inside = spot.transform.position;
            Vector3 front = spot.Exit + Vector3.up * _eye;
            Vector3 eye0 = Cam.transform.position;
            ViewAngles(out float yaw0, out float pitch0);
            float toIn = Mathf.DeltaAngle(yaw0, yawOut + 180f);
            float yawIn = yaw0 + toIn;
            float turnSign = toIn >= 0f ? 1f : -1f;   // keep turning the way you were turning
            foreach (Door d in spot.Doors) d.SetOpen(true, 5.5f, false);

            // 1) up to it while the doors swing open
            float t1 = Mathf.Clamp(FlatDist(eye0, front) / 3.2f, 0.22f, 0.5f);
            for (float t = 0f; t < t1; t += Time.deltaTime)
            {
                if (State != Mode.Hiding) yield break;
                float k = Smooth(t / t1);
                PoseBody(Vector3.Lerp(eye0, front, k), Quaternion.Euler(Mathf.Lerp(pitch0, 10f, k), Mathf.Lerp(yaw0, yawIn, k), 0f), floorY);
                NoteWitnesses(spot);
                yield return null;
            }

            // 2) in, ducking under the top, turning round to face the doors
            Sfx.Play("cloth_rustle", inside, 0.55f);
            const float t2 = 0.55f;
            for (float t = 0f; t < t2; t += Time.deltaTime)
            {
                if (State != Mode.Hiding) yield break;
                float k = Smooth(t / t2);
                float turn = Smooth((t / t2 - 0.2f) / 0.8f);
                Vector3 eye = Vector3.Lerp(front, inside, k) + Vector3.down * (Mathf.Sin(k * Mathf.PI) * 0.08f);
                PoseBody(eye, Quaternion.Euler(Mathf.Lerp(10f, 2f, k), yawIn + turnSign * 180f * turn, Mathf.Sin(turn * Mathf.PI) * 4f * turnSign), floorY);
                NoteWitnesses(spot);
                yield return null;
            }

            // 3) pull the doors to; they stay a crack open to peek through
            foreach (Door d in spot.Doors) d.SetTarget(0.1f, 3.4f);
            float yawEnd = yawIn + turnSign * 180f;
            const float t3 = 0.42f;
            for (float t = 0f; t < t3; t += Time.deltaTime)
            {
                if (State != Mode.Hiding) yield break;
                float k = t / t3;
                float reach = Mathf.Sin(Smooth(k) * Mathf.PI);
                PoseBody(inside + outDir * (reach * 0.1f), Quaternion.Euler(2f * (1f - k) + reach * 7f, yawEnd, 0f), floorY);
                if (k < 0.5f) NoteWitnesses(spot);
                yield return null;
            }
            FinishHide(spot, inside, yawOut, 0f);
        }

        private IEnumerator GetUnderBed(HideSpot spot)
        {
            BeginHideMotion(spot);
            Vector3 outDir = Flat(spot.Front);
            float yawOut = YawOf(outDir);
            float floorY = spot.Exit.y;
            Vector3 under = spot.transform.position;
            Vector3 kneel = spot.Exit + Vector3.up * 0.95f;
            Vector3 prone = spot.Exit - outDir * 0.1f;
            prone.y = floorY + 0.24f;
            Vector3 eye0 = Cam.transform.position;
            ViewAngles(out float yaw0, out float pitch0);
            float toIn = Mathf.DeltaAngle(yaw0, yawOut + 180f);
            float yawIn = yaw0 + toIn;
            float turnSign = toIn >= 0f ? 1f : -1f;

            // 1) beside the bed, down on one knee, looking at the gap underneath
            float t1 = Mathf.Clamp(FlatDist(eye0, kneel) / 3f, 0.3f, 0.55f);
            for (float t = 0f; t < t1; t += Time.deltaTime)
            {
                if (State != Mode.Hiding) yield break;
                float k = Smooth(t / t1);
                PoseBody(Vector3.Lerp(eye0, kneel, k), Quaternion.Euler(Mathf.Lerp(pitch0, 32f, k), Mathf.Lerp(yaw0, yawIn, k), 0f), floorY);
                NoteWitnesses(spot);
                yield return null;
            }

            // 2) down onto the floor, rolling round to face out
            Sfx.Play("cloth_rustle", kneel, 0.6f);
            const float t2 = 0.5f;
            for (float t = 0f; t < t2; t += Time.deltaTime)
            {
                if (State != Mode.Hiding) yield break;
                float k = Smooth(t / t2);
                float turn = Smooth((t / t2 - 0.1f) / 0.9f);
                PoseBody(Vector3.Lerp(kneel, prone, k),
                    Quaternion.Euler(Mathf.Lerp(32f, -2f, turn), yawIn + turnSign * 180f * turn, Mathf.Sin(turn * Mathf.PI) * 24f * turnSign), floorY);
                NoteWitnesses(spot);
                yield return null;
            }

            // 3) slide in backwards under the frame, two shoves
            Sfx.Play("slide_under", under, 0.7f);
            float yawEnd = yawIn + turnSign * 180f;
            const float t3 = 0.55f;
            for (float t = 0f; t < t3; t += Time.deltaTime)
            {
                if (State != Mode.Hiding) yield break;
                float k = t / t3;
                float pull = Smooth(k) + Mathf.Sin(k * Mathf.PI * 4f) * 0.04f * (1f - k);
                PoseBody(Vector3.LerpUnclamped(prone, under, pull), Quaternion.Euler(Mathf.Lerp(-2f, -4f, k) + Mathf.Sin(k * Mathf.PI * 2f) * 1.5f, yawEnd, 0f), floorY);
                if (k < 0.4f) NoteWitnesses(spot);
                yield return null;
            }
            FinishHide(spot, under, yawOut, -4f);
        }

        private void FinishHide(HideSpot spot, Vector3 eye, float yaw, float pitch)
        {
            _hideRoutine = null;
            _hidingInto = null;
            HiddenIn = spot;
            State = Mode.Hidden;
            float h = spot.IsBed ? 0.15f : _eye;
            transform.SetPositionAndRotation(eye - Vector3.up * h, Quaternion.Euler(0f, yaw, 0f));
            Head.localPosition = new Vector3(0f, h, 0f);
            _yaw = 0f;
            _pitch = pitch;
            Head.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
            Cam.transform.localPosition = Vector3.zero;
            Cam.transform.localRotation = Quaternion.identity;
            Noise.Make(spot.transform.position, 2f, NoiseKind.Step);
            Game.I.OnHide(spot, HideWitnesses);
        }

        private void HiddenLook(float dt)
        {
            float lim = HiddenIn != null && HiddenIn.IsBed ? 55f : 40f;
            _yaw = Mathf.Clamp(_yaw + Controls.Look.x, -lim, lim);
            _pitch = Mathf.Clamp(_pitch - Controls.Look.y, -20f, 25f);
            Head.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        public void ExitHide()
        {
            HideSpot spot = HiddenIn;
            if (spot == null || State != Mode.Hidden) return;
            StopHideRoutine();
            _hideRoutine = StartCoroutine(spot.IsBed ? OutFromUnderBed(spot) : OutOfWardrobe(spot));
        }

        private IEnumerator OutOfWardrobe(HideSpot spot)
        {
            HiddenIn = null;
            State = Mode.Hiding;
            Vector3 outDir = Flat(spot.Front);
            float yawOut = YawOf(outDir);
            float floorY = spot.Exit.y;
            Vector3 eye0 = Cam.transform.position;
            ViewAngles(out float yaw0, out float pitch0);
            float yawA = yaw0 + Mathf.DeltaAngle(yaw0, yawOut);
            Vector3 front = spot.Exit + Vector3.up * _eye;
            foreach (Door d in spot.Doors) d.SetOpen(true, 4.5f, false);
            Sfx.Play("cloth_rustle", eye0, 0.5f);
            const float t0 = 0.12f;   // a push on the doors first
            for (float t = 0f; t < t0; t += Time.deltaTime)
            {
                if (State != Mode.Hiding) yield break;
                PoseBody(eye0 + outDir * (Mathf.Sin(t / t0 * Mathf.PI * 0.5f) * 0.05f), Quaternion.Euler(pitch0, yaw0, 0f), floorY);
                yield return null;
            }
            eye0 += outDir * 0.05f;
            const float t1 = 0.6f;
            for (float t = 0f; t < t1; t += Time.deltaTime)
            {
                if (State != Mode.Hiding) yield break;
                float k = Smooth(t / t1);
                Vector3 eye = Vector3.Lerp(eye0, front, k) + Vector3.down * (Mathf.Sin(k * Mathf.PI) * 0.07f);
                PoseBody(eye, Quaternion.Euler(Mathf.Lerp(pitch0, 0f, k) + Mathf.Sin(k * Mathf.PI) * 6f, Mathf.Lerp(yaw0, yawA, k), 0f), floorY);
                yield return null;
            }
            EndExit(spot.Exit, yawOut);
        }

        private IEnumerator OutFromUnderBed(HideSpot spot)
        {
            HiddenIn = null;
            State = Mode.Hiding;
            Vector3 outDir = Flat(spot.Front);
            float yawOut = YawOf(outDir);
            float floorY = spot.Exit.y;
            Vector3 eye0 = Cam.transform.position;
            ViewAngles(out float yaw0, out float pitch0);
            float yawA = yaw0 + Mathf.DeltaAngle(yaw0, yawOut);
            Vector3 edge = spot.Exit - outDir * 0.15f;
            edge.y = floorY + 0.22f;
            Vector3 stand = spot.Exit + Vector3.up * _eye;
            Sfx.Play("slide_under", eye0, 0.6f);

            // 1) pull yourself out, two heaves
            const float t1 = 0.55f;
            for (float t = 0f; t < t1; t += Time.deltaTime)
            {
                if (State != Mode.Hiding) yield break;
                float k = t / t1;
                float pull = Smooth(k) + Mathf.Sin(k * Mathf.PI * 4f) * 0.035f * (1f - k);
                PoseBody(Vector3.LerpUnclamped(eye0, edge, pull), Quaternion.Euler(Mathf.Lerp(pitch0, -8f, Smooth(k)), Mathf.Lerp(yaw0, yawA, Smooth(k)), 0f), floorY);
                yield return null;
            }

            // 2) up onto your feet
            Sfx.Play("cloth_rustle", edge, 0.5f);
            const float t2 = 0.6f;
            for (float t = 0f; t < t2; t += Time.deltaTime)
            {
                if (State != Mode.Hiding) yield break;
                float k = Smooth(t / t2);
                float rise = Smooth((t / t2 - 0.15f) / 0.85f);
                Vector3 eye = Vector3.Lerp(edge, stand, rise) + outDir * (Mathf.Sin(k * Mathf.PI) * 0.1f);
                PoseBody(eye, Quaternion.Euler(Mathf.Lerp(-8f, 0f, k) + Mathf.Sin(k * Mathf.PI) * 24f, yawA, 0f), floorY);
                yield return null;
            }
            EndExit(spot.Exit, yawOut);
        }

        private void EndExit(Vector3 at, float yaw)
        {
            _hideRoutine = null;
            Head.localPosition = new Vector3(0f, _eye, 0f);
            Teleport(at, yaw);
            Cam.transform.localPosition = Vector3.zero;
            Cam.transform.localRotation = Quaternion.identity;
            State = Mode.Normal;
            Noise.Make(at, 2.5f, NoiseKind.Step);
        }

        /// <summary>A monster that saw the player get in yanks them out (what happens next is up to it).</summary>
        public void PulledOut(Monster by)
        {
            HideSpot spot = HiddenIn != null ? HiddenIn : _hidingInto;
            StopHideRoutine();
            HiddenIn = null;
            _hidingInto = null;
            CC.enabled = false;
            State = Mode.Cutscene;
            Sfx.Play2D("pulled_out", 1f);
            Shake(0.4f, 0.16f);
            _lastHurt = Time.time;
            if (by != null)
            {
                LastHitBy = by;
                LastHitFrom = by.transform.position;
            }
            if (spot == null) return;
            foreach (Door d in spot.Doors) d.SetOpen(true, 7f, false);
            Vector3 outDir = Flat(spot.Front);
            float floorY = spot.Exit.y;
            Vector3 eye = spot.IsBed ? spot.Exit - outDir * 0.3f : spot.transform.position + outDir * 0.3f;
            if (spot.IsBed) eye.y = floorY + 0.3f;
            Vector3 look = (by != null ? by.HeadPos : eye + outDir) - eye;
            PoseBody(eye, Quaternion.LookRotation(look.sqrMagnitude > 1e-4f ? look : outDir), floorY);
            // flung out and down beside it
            Vector3 sideways = Vector3.Cross(Vector3.up, outDir) * (Random.value < 0.5f ? -1f : 1f);
            LastHitDir = (outDir * 0.6f + sideways).normalized;
        }

        // ================================================================ harm

        public void Hurt(float amount, Vector3 from, string cause, Monster by = null)
        {
            if (State == Mode.Out || State == Mode.Cutscene || Game.I.Ending) return;
            Health -= amount;
            _lastHurt = Time.time;
            LastHitFrom = from;
            LastHitBy = by;
            Vector3 push = transform.position - from;
            push.y = 0f;
            LastHitDir = push.sqrMagnitude > 1e-4f ? push.normalized : -transform.forward;
            Shake(0.35f, 0.12f + amount * 0.004f);
            Sfx.Play2D("hurt", 0.8f, Random.Range(0.92f, 1.06f));
            if (Health <= 0f) Game.I.Caught(cause, by);
        }

        /// <summary>A red flash at the edges of the view (a bite).</summary>
        public void FlashHurt() => _lastHurt = Time.time;

        public void Knock(Vector3 push, float time = 1.6f)
        {
            if (State == Mode.Hidden || State == Mode.Hiding || State == Mode.Out || State == Mode.Cutscene || State == Mode.Carried) return;
            if (Game.I.Now != Game.Phase.Playing) return;
            State = Mode.Knocked;
            _knockUntil = Time.time + time;
            _knockDir = transform.InverseTransformDirection(push);
            // as far as before (0.35 s worth of the push) but slid over a few frames instead of one jump
            push.y = 0f;
            float dist = push.magnitude * 0.35f;
            _knockVel = dist > 1e-3f ? push.normalized * Mathf.Sqrt(2f * KnockDecel * dist) : Vector3.zero;
            Sfx.Play2D("body_fall", 0.9f);
        }

        private const float KnockDecel = 14f;

        public void Root(float seconds) => _rootUntil = seconds <= 0f ? 0f : Time.time + seconds;

        /// <summary>Inside the outer walls of the house (stairs and basement included).</summary>
        public static bool InsideHouse(Vector3 p) => p.x > 0.16f && p.x < House.Width - 0.16f && p.z > 0.16f && p.z < House.Depth - 0.16f && p.y > -3.2f && p.y < 6.2f;

        /// <summary>
        /// Whatever happens, the player never ends up outside the house: if a shove or a glitch puts them through a
        /// wall they are back where they last stood inside.
        /// </summary>
        private void KeepInside()
        {
            if (State != Mode.Normal && State != Mode.Knocked) return;
            Vector3 pos = transform.position;
            if (InsideHouse(pos))
            {
                if (CC.isGrounded || !_hasSafe)
                {
                    _safePos = pos;
                    _hasSafe = true;
                }
                return;
            }
            if (!_hasSafe) return;
            _knockVel = Vector3.zero;
            Teleport(_safePos, _yaw);
        }

        public void MakeDizzy(float seconds)
        {
            _dizzyUntil = Time.time + seconds;
            _dizzyLen = seconds;
        }

        public void Shake(float time, float amp)
        {
            _shakeUntil = Mathf.Max(_shakeUntil, Time.time + time);
            _shakeAmp = Mathf.Max(amp, Time.time < _shakeUntil ? _shakeAmp : 0f);
        }

        public void SetFear(float f) => Fear = Mathf.Max(Fear, f);

        /// <summary>Camera placed by a cutscene or a monster (carry).</summary>
        public void SetCamera(Vector3 pos, Quaternion rot)
        {
            Cam.transform.SetPositionAndRotation(pos, rot);
        }

        private void UpdateAudio(float dt)
        {
            if (_heart != null)
            {
                float target = State == Mode.Out ? 0f : Mathf.Clamp01(Fear * 0.9f + Pain * 0.3f);
                float pitch = 0.9f + Fear * 0.45f;
                if (Dying > 0f)
                {
                    // pounding, then slower and slower until it stops
                    target = Mathf.Lerp(0.95f, 0f, Mathf.SmoothStep(0.55f, 1f, Dying));
                    pitch = Mathf.Lerp(1.2f, 0.42f, Dying);
                }
                _heart.volume = Mathf.MoveTowards(_heart.volume, target, dt * (Dying > 0f ? 2f : 0.8f));
                _heart.pitch = pitch;
            }
            if (_breath != null)
            {
                bool tired = Time.time < _exhaustedUntil || _stamina < 0.35f;
                float target = State == Mode.Out ? 0f : Mathf.Clamp01((tired ? 0.55f : 0f) + Pain * 0.35f + (Hidden ? Fear * 0.3f : 0f));
                if (Dying > 0f) target = Mathf.Lerp(0.6f, 0f, Mathf.Clamp01(Dying * 1.6f));
                _breath.volume = Mathf.MoveTowards(_breath.volume, target, dt * (Dying > 0f ? 1.5f : 0.6f));
            }
        }
    }
}
