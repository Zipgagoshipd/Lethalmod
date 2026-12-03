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

        private float _yaw, _pitch, _vy, _stepDist, _bob, _lastHurt = -99f, _knockUntil, _rootUntil, _dizzyUntil, _dizzyLen;
        private float _shakeAmp, _shakeUntil, _stamina = 1f, _exhaustedUntil, _nextBreath, _throwCooldown, _flashT;
        private float _eye = 1.62f, _hideT;
        private Vector3 _hidePos;
        private Quaternion _hideRot;
        private bool _wasInCreak;
        private IInteractable _focus;
        private Item _focusItem;
        private AudioSource _breath, _heart;
        private Vector3 _knockDir;

        public bool CanAct => State == Mode.Normal && !Game.Paused;
        public Vector3 HeadPos => Head.position;
        public Vector3 ChestPos => transform.position + Vector3.up * (Crouching ? 0.6f : 1.2f);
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
            p.Flashlight.spotAngle = 62f;
            p.Flashlight.innerSpotAngle = 26f;
            p.Flashlight.range = 22f;
            p.Flashlight.intensity = 3.4f;
            p.Flashlight.color = new Color(1f, 0.93f, 0.8f);
            p.Flashlight.shadows = LightShadows.Soft;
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
            Health = 100f;
            HiddenIn = null;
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
                    if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space)) ExitHide();
                    Regenerate(dt);
                    break;
                case Mode.Knocked:
                    if (Time.time >= _knockUntil) State = Mode.Normal;
                    Gravity(dt);
                    break;
            }
            if (Input.GetKeyDown(KeyCode.F) && (State == Mode.Normal || State == Mode.Hidden)) ToggleFlashlight();
            Fear = Mathf.MoveTowards(Fear, 0f, dt * 0.5f);
        }

        private void LateUpdate()
        {
            if (State == Mode.Carried || State == Mode.Cutscene || State == Mode.Out) return;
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
            cam.localPosition = Vector3.Lerp(cam.localPosition, new Vector3(bobX, bobY, 0f), 1f - Mathf.Exp(-12f * dt)) + shake;
            cam.localRotation = Quaternion.Euler(0f, yawWob, roll + bobX * 30f);
            // held item sway
            if (Held != null)
            {
                Vector3 hp = HeldPose(out Quaternion hr);
                Hand.localPosition = Vector3.Lerp(Hand.localPosition, hp + new Vector3(bobX * 0.6f, bobY * 0.8f, 0f), 1f - Mathf.Exp(-14f * dt));
                Hand.localRotation = Quaternion.Slerp(Hand.localRotation, hr, 1f - Mathf.Exp(-14f * dt));
            }
        }

        private Vector3 HeldPose(out Quaternion rot)
        {
            Bow bow = Held != null ? Held.GetComponent<Bow>() : null;
            if (bow != null)
            {
                rot = Quaternion.Euler(0f, 0f, 12f);
                return new Vector3(0.05f, -0.12f - bow.Draw * 0.02f, 0.5f - bow.Draw * 0.06f);
            }
            rot = Quaternion.Euler(-8f, -12f, 0f);
            return new Vector3(0.24f, -0.22f, 0.42f);
        }

        // ================================================================ movement

        private void Look(float dt)
        {
            float s = 2.2f * Settings.Sensitivity;
            _yaw += Input.GetAxisRaw("Mouse X") * s;
            _pitch = Mathf.Clamp(_pitch - Input.GetAxisRaw("Mouse Y") * s, -85f, 85f);
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            Head.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }

        private void Move(float dt)
        {
            bool wantCrouch = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
            if (!wantCrouch && Crouching && Physics.SphereCast(transform.position + Vector3.up * 0.6f, 0.25f, Vector3.up, out _, 1.0f, Layers.Solid,
                    QueryTriggerInteraction.Ignore))
                wantCrouch = true;   // no room to stand up
            Crouching = wantCrouch;
            float targetH = Crouching ? 1.0f : 1.75f;
            CC.height = Mathf.MoveTowards(CC.height, targetH, dt * 4f);
            CC.center = new Vector3(0f, CC.height * 0.5f, 0f);
            float eye = Crouching ? 0.88f : _eye;
            Head.localPosition = new Vector3(0f, Mathf.MoveTowards(Head.localPosition.y, eye, dt * 3.5f), 0f);

            var input = new Vector3((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0), 0f,
                (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
            if (input.sqrMagnitude > 1f) input.Normalize();
            bool exhausted = Time.time < _exhaustedUntil;
            Running = Input.GetKey(KeyCode.LeftShift) && !Crouching && input.z > 0.1f && !exhausted && !Dizzy;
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
            if (Input.GetKeyDown(KeyCode.E))
            {
                if (_focusItem != null) Take(_focusItem);
                else _focus?.Interact(this);
            }
            _throwCooldown -= Time.deltaTime;
            Bow bow = Held != null ? Held.GetComponent<Bow>() : null;
            if (bow != null)
            {
                bow.Tick(Input.GetMouseButton(0), this);
            }
            else if (Held != null && Input.GetMouseButtonDown(0) && _throwCooldown <= 0f)
            {
                Throw();
            }
            if (Held != null && (Input.GetKeyDown(KeyCode.Q) || Input.GetMouseButtonDown(1)) && (bow == null || bow.Draw < 0.05f))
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
            if (it.Hanging && it.transform.parent != null && it.transform.parent.GetComponent<Chandelier>() != null) return;   // out of reach
            if (Held != null) PutDown(it.transform.position + Vector3.up * 0.05f);
            Held = it;
            it.PickUp(Hand);
            it.transform.localPosition = Vector3.zero;
            it.transform.localRotation = it.Kind == "arrow" ? Quaternion.Euler(0f, 0f, 0f) : Quaternion.identity;
            Hand.localPosition = HeldPose(out Quaternion r) + new Vector3(0f, -0.25f, 0f);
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

        // ================================================================ hiding

        public void EnterHide(HideSpot spot)
        {
            if (State != Mode.Normal) return;
            HiddenIn = spot;
            State = Mode.Hidden;
            CC.enabled = false;
            _hidePos = spot.transform.position;
            _hideRot = Quaternion.LookRotation(spot.Front, Vector3.up);
            _hideT = 0f;
            transform.position = new Vector3(_hidePos.x, _hidePos.y - (spot.Type == "bed" ? 0.15f : _eye), _hidePos.z);
            transform.rotation = Quaternion.Euler(0f, _hideRot.eulerAngles.y, 0f);
            Head.localPosition = new Vector3(0f, spot.Type == "bed" ? 0.15f : _eye, 0f);
            _yaw = 0f;
            _pitch = spot.Type == "bed" ? -4f : 0f;
            foreach (Door d in spot.Doors) d.SetOpen(false, 2.2f, false);
            Sfx.Play2D(spot.Type == "bed" ? "slide_under" : "cloth_rustle", 0.6f);
            Noise.Make(spot.transform.position, 2f, NoiseKind.Step);
            Game.I.OnHide(spot);
        }

        private void HiddenLook(float dt)
        {
            float s = 2.2f * Settings.Sensitivity;
            float lim = HiddenIn != null && HiddenIn.Type == "bed" ? 55f : 40f;
            _yaw = Mathf.Clamp(_yaw + Input.GetAxisRaw("Mouse X") * s, -lim, lim);
            _pitch = Mathf.Clamp(_pitch - Input.GetAxisRaw("Mouse Y") * s, -20f, 25f);
            Head.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        public void ExitHide()
        {
            HideSpot spot = HiddenIn;
            if (spot == null) return;
            foreach (Door d in spot.Doors) d.SetOpen(true, 2.2f, false);
            HiddenIn = null;
            Vector3 exit = spot.Exit;
            float yaw = Quaternion.LookRotation(spot.Front, Vector3.up).eulerAngles.y;
            Head.localPosition = new Vector3(0f, _eye, 0f);
            Teleport(exit, yaw);
            State = Mode.Normal;
            Sfx.Play2D("cloth_rustle", 0.5f);
            Noise.Make(exit, 2.5f, NoiseKind.Step);
        }

        /// <summary>A monster drags the player out of a hiding place.</summary>
        public void PulledOut()
        {
            HideSpot spot = HiddenIn;
            HiddenIn = null;
            if (spot != null)
            {
                foreach (Door d in spot.Doors) d.SetOpen(true, 5f, false);
                Head.localPosition = new Vector3(0f, _eye, 0f);
                Teleport(spot.Exit, Quaternion.LookRotation(-spot.Front, Vector3.up).eulerAngles.y);
            }
            State = Mode.Normal;
        }

        // ================================================================ harm

        public void Hurt(float amount, Vector3 from, string cause)
        {
            if (State == Mode.Out || State == Mode.Cutscene || Game.I.Ending) return;
            Health -= amount;
            _lastHurt = Time.time;
            Shake(0.35f, 0.12f + amount * 0.004f);
            Sfx.Play2D("hurt", 0.8f, Random.Range(0.92f, 1.06f));
            if (Health <= 0f) Game.I.Caught(cause);
        }

        public void Knock(Vector3 push, float time = 1.6f)
        {
            if (State == Mode.Hidden || State == Mode.Out || State == Mode.Cutscene || State == Mode.Carried) return;
            if (Game.I.Now != Game.Phase.Playing) return;
            State = Mode.Knocked;
            _knockUntil = Time.time + time;
            _knockDir = transform.InverseTransformDirection(push);
            if (CC.enabled) CC.Move(push * 0.35f);
            Sfx.Play2D("body_fall", 0.9f);
        }

        public void Root(float seconds) => _rootUntil = seconds <= 0f ? 0f : Time.time + seconds;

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
                _heart.volume = Mathf.MoveTowards(_heart.volume, target, dt * 0.8f);
                _heart.pitch = 0.9f + Fear * 0.45f;
            }
            if (_breath != null)
            {
                bool tired = Time.time < _exhaustedUntil || _stamina < 0.35f;
                float target = State == Mode.Out ? 0f : Mathf.Clamp01((tired ? 0.55f : 0f) + Pain * 0.35f + (Hidden ? Fear * 0.3f : 0f));
                _breath.volume = Mathf.MoveTowards(_breath.volume, target, dt * 0.6f);
            }
        }
    }
}
