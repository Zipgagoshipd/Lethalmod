using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace JeongHouse
{
    /// <summary>
    /// The whole game: title, five days, getting caught, escaping. Everything is built from code
    /// (see Boot), so any empty scene runs it.
    /// </summary>
    internal class Game : MonoBehaviour
    {
        public static Game I;
        public static bool Paused;
        public static float LightScale = 1f;
        public const float DizzySlow = 0.45f;
        public const int Days = 5;

        public enum Phase
        {
            Title,
            Intro,
            Playing,
            Caught,
            Escape,
            Over,
        }

        public Phase Now = Phase.Title;
        public Level Level;
        public Player Player;
        public Ui Ui;
        public int Day = 1;
        public bool MonstersActive;
        public bool Ending => Now == Phase.Caught || Now == Phase.Escape || Now == Phase.Over;

        private readonly List<Monster> _monsters = new List<Monster>();
        private Jeong _jeong;
        private Pig _pig;
        private Vector3 _standPoint;
        private float _bedYaw;
        private Transform _titleCam;
        private Coroutine _flow;
        private float _lastLightProbe;
        private readonly Dictionary<int, float> _lightCache = new Dictionary<int, float>();

        private void Awake()
        {
            I = this;
            Application.targetFrameRate = 120;
            QualitySettings.shadowDistance = 40f;
            QualitySettings.shadowResolution = ShadowResolution.High;
            QualitySettings.shadowCascades = 2;
            QualitySettings.pixelLightCount = 8;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            Platform.Setup();   // phones: lower resolution and cheaper shadows (overrides the lines above)
            Settings.Load();
            Sounds.Load();
            gameObject.AddComponent<Music>();
            if (Platform.Mobile) gameObject.AddComponent<TouchUi>();
            BowMeshes.Build();
            Noise.Clear();
            PostFx.Death = 0f;
            Level = Level.Load();
            Atmosphere.Setup(Level);
            NavBuilder.Bake(Level);
            Transform spawn = Level.Spawns.TryGetValue("player", out Transform sp) ? sp : null;
            _standPoint = spawn != null ? new Vector3(spawn.position.x + 0.95f, spawn.position.y - 0.62f, spawn.position.z - 0.45f) : Vector3.up;
            _bedYaw = spawn != null ? spawn.eulerAngles.y + 180f : 0f;
            Player = Player.Create(_standPoint, _bedYaw);
            Ui = gameObject.AddComponent<Ui>();
            SpawnMonsters();
            SpawnRats();
            LogState();
            ShowTitle();
        }

        // ================================================================ world setup

        private void SpawnMonsters()
        {
            foreach (Monster m in _monsters)
                if (m != null) Destroy(m.gameObject);
            _monsters.Clear();
            _jeong = Spawn<Jeong>(MonsterKind.Jeong, "jeong");
            Spawn<Yang>(MonsterKind.Yang, "yang");
            _pig = Spawn<Pig>(MonsterKind.Pig, "pig");
            Spawn<Chichi>(MonsterKind.Chichi, "chichi");
            Spawn<Jw>(MonsterKind.Jw, "jw");
            // the padlock key starts inside Pigmonster
            Item padkey = Level.Items.Find(i => i != null && i.Kind == "padkey");
            if (_pig != null && padkey != null) _pig.FeedAtStart(padkey);
        }

        private T Spawn<T>(MonsterKind kind, string who) where T : Monster
        {
            if (!Level.Spawns.TryGetValue(who, out Transform at)) return null;
            Vector3 pos = at.position;
            if (NavMesh.SamplePosition(pos, out NavMeshHit hit, 2f, NavMesh.AllAreas)) pos = hit.position;
            T m = Monster.Create<T>(kind, pos, at.eulerAngles.y + 180f);
            m.Home = at;
            _monsters.Add(m);
            return m;
        }

        private void SpawnRats()
        {
            foreach (Transform z in Level.RatZones)
                for (int i = 0; i < 3; i++)
                    Rat.Spawn(z.position + new Vector3(Random.Range(-2f, 2f), 0f, Random.Range(-2f, 2f)));
        }

        /// <summary>One line in the Console that tells whether the nav mesh and the monsters came up.</summary>
        private void LogState()
        {
            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            var parts = new List<string>();
            foreach (Monster m in _monsters)
                if (m != null) parts.Add(m.Kind + (m.Agent != null && m.Agent.isOnNavMesh ? " ok" : " OFF-MESH"));
            Debug.Log($"[Jeongmonster] level objects {Level.Root.childCount}, rooms {Level.Rooms.Count}, items {Level.Items.Count}, " +
                      $"nav mesh {tri.indices.Length / 3} triangles, monsters: {string.Join(", ", parts)}");
        }

        public void SpawnBabyJeong(Vector3 pos, float yaw)
        {
            if (NavMesh.SamplePosition(pos, out NavMeshHit hit, 2f, NavMesh.AllAreas)) pos = hit.position;
            Jeong baby = Monster.Create<Jeong>(MonsterKind.Jeong, pos, yaw);
            baby.Home = _jeong != null ? _jeong.Home : null;
            _monsters.Add(baby);
            baby.BecomeNewborn();
        }

        // ================================================================ flow

        private void ShowTitle()
        {
            Now = Phase.Title;
            MonstersActive = false;
            Paused = false;
            Time.timeScale = 1f;
            Player.State = Player.Mode.Out;
            Player.CC.enabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Ui.Mode = Ui.Screen.Title;
            Ui.FadeTo(0f, 2.5f);
            Music.I.Play("title", 0.5f, 3f);
            // a silhouette at the top of the stairs
            if (_jeong != null) _jeong.ResetForDay(new Vector3(8.35f, 3.05f, 9.1f), 180f);
            if (_flow != null) StopCoroutine(_flow);
            _flow = StartCoroutine(TitleCamera());
        }

        private IEnumerator TitleCamera()
        {
            Transform cam = Player.Cam.transform;
            float t = 0f;
            while (Now == Phase.Title)
            {
                t += Time.deltaTime;
                float k = Mathf.PingPong(t / 40f, 1f);
                Vector3 pos = Vector3.Lerp(new Vector3(6.6f, 1.55f, 0.9f), new Vector3(6.8f, 1.5f, 3.4f), Mathf.SmoothStep(0f, 1f, k));
                Vector3 look = new Vector3(8.2f, 2.6f + Mathf.Sin(t * 0.2f) * 0.2f, 9f);
                cam.SetPositionAndRotation(pos + new Vector3(Mathf.Sin(t * 0.5f) * 0.02f, Mathf.Sin(t * 0.7f) * 0.015f, 0f),
                    Quaternion.LookRotation(look - pos));
                yield return null;
            }
        }

        public void StartNewGame()
        {
            Day = 1;
            Ui.Mode = Ui.Screen.None;
            Ui.FadeTo(1f, 1.0f);
            Music.I.Stop(1.2f);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            if (_flow != null) StopCoroutine(_flow);
            _flow = StartCoroutine(NewGame());
        }

        private IEnumerator NewGame()
        {
            yield return new WaitForSeconds(1.1f);
            Now = Phase.Intro;
            ResetWorld(true);
            _flow = StartCoroutine(DayStart(true));
        }

        /// <summary>Puts the monsters back home for a new day (dead ones stay dead) and shows the day's tally marks.</summary>
        private void ResetWorld(bool newGame)
        {
            Arrows.Clear();
            foreach (Monster m in _monsters)
            {
                if (m == null || m.Dead) continue;
                Transform home = m.Home;
                if (home == null) continue;
                Vector3 pos = home.position;
                if (NavMesh.SamplePosition(pos, out NavMeshHit hit, 2f, NavMesh.AllAreas)) pos = hit.position;
                m.ResetForDay(pos, home.eulerAngles.y + 180f);
            }
            for (int i = 0; i < Level.Tallies.Count; i++)
            {
                string n = Level.Tallies[i].name;
                int k = int.Parse(n.Substring(n.LastIndexOf('_') + 1)) + 1;
                Level.Tallies[i].SetActive(k <= Day);
            }
        }

        private IEnumerator DayStart(bool first)
        {
            Now = Phase.Intro;
            MonstersActive = false;
            PostFx.Death = 0f;
            Music.I.Stop(1f);
            Player.ResetForDay();
            Player.State = Player.Mode.Cutscene;
            Player.CC.enabled = false;
            Player.Flashlight.enabled = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            Ui.FadeTo(1f, 0.01f);
            Transform cam = Player.Cam.transform;
            Transform spawn = Level.Spawns.TryGetValue("player", out Transform sp) ? sp : null;
            // eyes just above the pillow, head towards the headboard (+z)
            Vector3 lieEye = spawn != null ? spawn.position + new Vector3(0f, 0.21f, 0.14f) : _standPoint + Vector3.up;
            Quaternion lieRot = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            cam.SetPositionAndRotation(lieEye, lieRot);

            // 1) "n일차"
            Ui.ShowDay(Day);
            Sfx.Play2D(first ? "wake" : "day", 0.8f);
            yield return new WaitForSeconds(2.8f);
            Ui.HideDay();
            yield return new WaitForSeconds(0.7f);

            // 2) the eyes open (a slow blink), still lying on the back
            Sfx.Play2D("gasp", first ? 0.4f : 0.8f);
            float t = 0f;
            bool blinked = false, opened = false;
            Ui.FadeTo(0.3f, 1.2f);
            Quaternion roomGlance = Quaternion.LookRotation(new Vector3(0.45f, 1f, -0.35f).normalized, Vector3.forward);
            while (t < 2.8f)
            {
                t += Time.deltaTime;
                if (!blinked && t > 1.3f)
                {
                    blinked = true;
                    Ui.FadeTo(0.9f, 0.12f);
                }
                if (!opened && t > 1.5f)
                {
                    opened = true;
                    Ui.FadeTo(0f, 1.1f);
                }
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 1.4f) / 1.4f));
                Vector3 breathe = new Vector3(0f, Mathf.Sin(t * 1.6f) * 0.006f, 0f);
                cam.SetPositionAndRotation(lieEye + breathe, Quaternion.Slerp(lieRot, roomGlance, k * 0.6f));
                yield return null;
            }

            // 3) sit up, looking towards the foot of the bed
            Vector3 sitEye = lieEye + new Vector3(0.1f, 0.45f, -0.45f);
            Quaternion sitRot = Quaternion.LookRotation(new Vector3(0.2f, -0.25f, -1f).normalized, Vector3.up);
            Quaternion from = cam.rotation;
            t = 0f;
            while (t < 1.6f)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 1.6f));
                Vector3 arc = Vector3.Lerp(lieEye, sitEye, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.06f;
                cam.SetPositionAndRotation(arc, Quaternion.Slerp(from, sitRot, k));
                yield return null;
            }
            Sfx.Play2D("cloth_rustle", 0.5f);

            // 4) swing the legs off the bed and stand up beside it
            Vector3 standEye = _standPoint + Vector3.up * 1.62f;
            Vector3 edge = new Vector3(standEye.x - 0.35f, sitEye.y - 0.1f, standEye.z + 0.1f);
            Quaternion standRot = Quaternion.Euler(4f, _bedYaw, 0f);
            from = cam.rotation;
            t = 0f;
            while (t < 1.5f)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 1.5f));
                Vector3 p = k < 0.5f ? Vector3.Lerp(sitEye, edge, k * 2f) : Vector3.Lerp(edge, standEye, (k - 0.5f) * 2f);
                cam.SetPositionAndRotation(p, Quaternion.Slerp(from, standRot, k));
                yield return null;
            }
            Sfx.Play("step_wood", _standPoint, 0.5f);
            Player.Teleport(_standPoint, _bedYaw);
            Player.ResetForDay();
            Player.Flashlight.enabled = true;
            Player.State = Player.Mode.Normal;
            Now = Phase.Playing;
            Music.I.Play("ambient", 0.2f, 8f);
            yield return new WaitForSeconds(first ? 6f : 3f);
            MonstersActive = Now == Phase.Playing;
        }

        public void Caught(string cause, Monster by = null)
        {
            if (Now != Phase.Playing) return;
            Now = Phase.Caught;
            Player.CancelHiding();
            Music.I.Stop(0.6f);
            if (_flow != null) StopCoroutine(_flow);
            _flow = StartCoroutine(CaughtFlow(cause, by));
        }

        private IEnumerator CaughtFlow(string cause, Monster by)
        {
            MonstersActive = false;
            Item held = Player.Held;
            Vector3 where = Player.transform.position;
            if (by == null) by = Player.LastHitBy;
            // dragged out of a hiding place: it finishes you its own way
            bool pulled = cause == "found";
            if (pulled)
                cause = by == null ? "jeong" :
                    by.Kind == MonsterKind.Pig ? "pig" : by.Kind == MonsterKind.Chichi ? "chichi" : by.Kind == MonsterKind.Jw ? "jw" :
                    by.Kind == MonsterKind.Yang ? "arrow" : "jeong";
            if (cause == "eaten")
            {
                yield return StartCoroutine(DeathCam.Eaten(Player));
            }
            else
            {
                Player.State = Player.Mode.Cutscene;
                Player.CC.enabled = false;
                // whatever was in your hands flies off
                if (Player.Held != null) Player.ForceDrop(Player.LastHitDir * 1.6f + Vector3.up * 1.2f);
                yield return StartCoroutine(DeathCam.Fall(Player, cause, by, pulled));
            }
            yield return new WaitForSeconds(0.8f);
            if (held != null && Player.Held == held)
            {
                Player.Held = null;
                held.Drop(where + Vector3.up * 0.4f, Quaternion.identity, Vector3.zero, false);
            }
            Player.State = Player.Mode.Out;
            Day++;
            if (Day > Days)
            {
                // five days gone: all of them, at once
                yield return StartCoroutine(EndingDevoured.Play(this, _monsters));
                Now = Phase.Over;
                UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                yield break;
            }
            ResetWorld(false);
            _flow = StartCoroutine(DayStart(false));
        }

        public void BeginEscape(FrontDoor door)
        {
            if (Now != Phase.Playing) return;
            Now = Phase.Escape;
            if (_flow != null) StopCoroutine(_flow);
            _flow = StartCoroutine(EscapeFlow(door));
        }

        private IEnumerator EscapeFlow(FrontDoor door)
        {
            MonstersActive = false;
            Player.State = Player.Mode.Cutscene;
            Player.CC.enabled = false;
            door.Locked = false;
            door.SetOpen(true, 0.6f, false);
            Sfx.Play2D("door_heavy", 1f);
            Music.I.Play("title", 0.55f, 4f);   // the title piece again, on the way out
            Atmosphere.OpenOutside(true);
            Transform cam = Player.Cam.transform;
            Vector3 a = cam.position;
            Vector3 b = new Vector3(7.0f, 1.3f, -1.2f);
            Vector3 c = new Vector3(7.0f, 1.25f, -7.5f);
            Quaternion r0 = cam.rotation;
            float t = 0f;
            while (t < 2.5f)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / 2.5f);
                cam.SetPositionAndRotation(Vector3.Lerp(a, b, k), Quaternion.Slerp(r0, Quaternion.LookRotation(Vector3.back), k));
                yield return null;
            }
            // the family watches from the door and the windows
            PlaceWatchers();
            t = 0f;
            while (t < 6f)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / 6f);
                Vector3 pos = Vector3.Lerp(b, c, k);
                Quaternion look = k < 0.55f ? Quaternion.LookRotation(Vector3.back) :
                    Quaternion.Slerp(Quaternion.LookRotation(Vector3.back), Quaternion.LookRotation(new Vector3(7f, 2.2f, 0f) - pos), Mathf.SmoothStep(0f, 1f, (k - 0.55f) / 0.45f));
                cam.SetPositionAndRotation(pos + new Vector3(Mathf.Sin(t * 5f) * 0.02f, Mathf.Abs(Mathf.Sin(t * 5f)) * 0.03f, 0f), look);
                yield return null;
            }
            Sfx.Play2D("thunder", 1f);
            Atmosphere.Flash();
            yield return new WaitForSeconds(2.5f);
            Ui.FadeTo(1f, 3f);
            yield return new WaitForSeconds(4f);
            Now = Phase.Over;
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
        }

        private void PlaceWatchers()
        {
            var spots = new[]
            {
                (new Vector3(7.0f, 0f, 0.9f), 180f),          // in the doorway
                (new Vector3(7.0f, 3.05f, 0.6f), 180f),       // upstairs window
                (new Vector3(2.5f, 3.05f, 0.6f), 180f),
                (new Vector3(11.5f, 3.05f, 0.6f), 180f),
                (new Vector3(2.0f, 0f, 0.7f), 180f),
            };
            int i = 0;
            foreach (Monster m in _monsters)
            {
                if (m == null || m.Dead || i >= spots.Length) continue;
                m.ResetForDay(spots[i].Item1, spots[i].Item2);
                i++;
            }
        }

        // ================================================================ events from the world

        public void OnLockRemoved(Lock l)
        {
            Sfx.Play2D("progress", 0.5f);
            if (Level.FrontDoor != null && Level.FrontDoor.LocksLeft == 0) Level.FrontDoor.Locked = false;
        }

        public void OnPickedUp(Item it) { }

        /// <summary>The player is in. Any monster that watched them get in comes to drag them out.</summary>
        public void OnHide(HideSpot spot, List<Monster> witnesses)
        {
            bool seen = false;
            foreach (Monster m in witnesses)
            {
                if (m == null || m.Dead || !m.isActiveAndEnabled) continue;
                m.Discover(spot);
                seen = true;
            }
            if (seen) Sfx.Play2D("stinger", 0.85f);
        }

        public void OnCarryStarted(Monster m)
        {
            Sfx.Play2D("stinger", 1f);
        }

        public void OnMonsterDied(Monster m)
        {
            Sfx.Play2D("stinger_low", 0.6f);
        }

        public void SpitLater(Item it, float delay) => StartCoroutine(Spit(it, delay));

        private IEnumerator Spit(Item it, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (it == null || !it.InStomach) yield break;
            Vector3 at = Level.Nest != null ? Level.Nest.position + Vector3.up * 0.9f : Vector3.up;
            it.SpitOut(at, new Vector3(Random.Range(-0.5f, 0.5f), 1f, Random.Range(-0.5f, 0.5f)));
            Sfx.Play("splat", at, 1f);
        }

        // ================================================================ queries

        public bool RandomPoint(string storeys, out Vector3 p, int areaMask = NavMesh.AllAreas)
        {
            for (int tries = 0; tries < 12; tries++)
            {
                RoomInfo r = Level.Rooms[Random.Range(0, Level.Rooms.Count)];
                if (storeys.IndexOf(r.Level[0]) < 0) continue;
                Bounds b = r.Bounds;
                Vector3 q = new Vector3(Random.Range(b.min.x + 0.5f, b.max.x - 0.5f), b.min.y + 0.1f, Random.Range(b.min.z + 0.5f, b.max.z - 0.5f));
                if (NavMesh.SamplePosition(q, out NavMeshHit hit, 1.5f, areaMask) && Mathf.Abs(hit.position.y - b.min.y) < 0.6f)
                {
                    p = hit.position;
                    return true;
                }
            }
            p = Vector3.zero;
            return false;
        }

        public Vector3 FarPoint(Vector3 from, string storey, float minDist)
        {
            Vector3 best = from;
            float bd = 0f;
            for (int i = 0; i < 10; i++)
            {
                if (!RandomPoint(storey, out Vector3 p)) continue;
                float d = Vector3.Distance(p, from);
                if (d > bd)
                {
                    bd = d;
                    best = p;
                }
                if (bd > minDist) break;
            }
            return best;
        }

        /// <summary>How lit a point is (0 dark .. 1 bright), from the house lights and the player's flashlight.</summary>
        public float LightAt(Vector3 p)
        {
            int key = Mathf.RoundToInt(p.x * 2f) * 73856093 ^ Mathf.RoundToInt(p.y * 2f) * 19349663 ^ Mathf.RoundToInt(p.z * 2f) * 83492791;
            if (Time.time - _lastLightProbe > 0.5f)
            {
                _lightCache.Clear();
                _lastLightProbe = Time.time;
            }
            if (_lightCache.TryGetValue(key, out float cached)) return cached;
            float sum = 0f;
            foreach (FlickerLight f in Level.Lights)
            {
                if (f == null || f.L == null || f.L.intensity < 0.05f) continue;
                float d = Vector3.Distance(f.transform.position, p);
                if (d > f.L.range) continue;
                float a = 1f - d / f.L.range;
                if (Physics.Linecast(f.transform.position, p, Layers.Solid, QueryTriggerInteraction.Ignore)) continue;
                sum += a * a * f.L.intensity;
            }
            Player pl = Player;
            if (pl != null && pl.FlashlightOn && Vector3.Distance(pl.transform.position, p) < 2.5f) sum += 0.6f;
            float v = Mathf.Clamp01(sum * 1.2f);
            _lightCache[key] = v;
            return v;
        }

        private void Update()
        {
            Arrows.Tick(Time.deltaTime);
            Controls.Poll();
            if (Now == Phase.Playing && Controls.Pause) SetPaused(!Paused);
        }

        public void SetPaused(bool p)
        {
            Paused = p;
            Time.timeScale = p ? 0f : 1f;
            AudioListener.pause = p;
            Cursor.lockState = p ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = p;
            Ui.Mode = p ? Ui.Screen.Pause : Ui.Screen.None;
        }

        public void ToTitle()
        {
            SetPaused(false);
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
        }
    }
}
