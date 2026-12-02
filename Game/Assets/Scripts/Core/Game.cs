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
            Settings.Load();
            Sounds.Load();
            BowMeshes.Build();
            Noise.Clear();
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
            ResetWorld(true);
            Ui.Mode = Ui.Screen.None;
            if (_flow != null) StopCoroutine(_flow);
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
            Player.ResetForDay();
            Player.State = Player.Mode.Cutscene;
            Player.CC.enabled = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            Transform spawn = Level.Spawns.TryGetValue("player", out Transform sp) ? sp : null;
            Vector3 lie = spawn != null ? spawn.position : _standPoint + Vector3.up;
            Transform cam = Player.Cam.transform;
            Vector3 tally = new Vector3(0.16f, lie.y + 0.5f, 8.85f);
            Ui.FadeTo(0f, first ? 4f : 3f);
            Sfx.Play2D(first ? "wake" : "gasp", first ? 0.6f : 0.9f);
            float t = 0f, dur = 5.5f;
            Vector3 sit = lie + new Vector3(0.25f, 0.45f, -0.6f);
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                Vector3 pos;
                Quaternion rot;
                if (k < 0.35f)
                {
                    float a = k / 0.35f;
                    pos = lie + new Vector3(0f, 0.02f * Mathf.Sin(t * 1.3f), 0f);
                    rot = Quaternion.LookRotation(Vector3.Lerp(Vector3.up + Vector3.back * 0.25f, Vector3.left + Vector3.up * 0.3f, Mathf.SmoothStep(0f, 1f, a)));
                }
                else if (k < 0.7f)
                {
                    float a = Mathf.SmoothStep(0f, 1f, (k - 0.35f) / 0.35f);
                    pos = Vector3.Lerp(lie, sit, a);
                    rot = Quaternion.LookRotation(tally - pos);
                }
                else
                {
                    float a = Mathf.SmoothStep(0f, 1f, (k - 0.7f) / 0.3f);
                    pos = Vector3.Lerp(sit, _standPoint + Vector3.up * 1.62f, a);
                    rot = Quaternion.Slerp(Quaternion.LookRotation(tally - sit), Quaternion.Euler(0f, _bedYaw, 0f), a);
                }
                cam.SetPositionAndRotation(pos, rot);
                yield return null;
            }
            Player.Teleport(_standPoint, _bedYaw);
            Player.ResetForDay();
            Player.State = Player.Mode.Normal;
            Now = Phase.Playing;
            yield return new WaitForSeconds(first ? 6f : 3f);
            MonstersActive = Now == Phase.Playing;
        }

        public void Caught(string cause)
        {
            if (Now != Phase.Playing) return;
            Now = Phase.Caught;
            if (_flow != null) StopCoroutine(_flow);
            _flow = StartCoroutine(CaughtFlow(cause));
        }

        private IEnumerator CaughtFlow(string cause)
        {
            MonstersActive = false;
            Item held = Player.Held;
            Vector3 where = Player.transform.position;
            if (cause != "eaten")
            {
                Player.State = Player.Mode.Cutscene;
                Sfx.Play2D("body_fall", 1f);
                // fall to the floor
                Transform cam = Player.Cam.transform;
                Vector3 from = cam.position;
                Quaternion r0 = cam.rotation;
                float t = 0f;
                while (t < 1.2f)
                {
                    t += Time.deltaTime;
                    float k = Mathf.SmoothStep(0f, 1f, t / 1.2f);
                    cam.SetPositionAndRotation(Vector3.Lerp(from, new Vector3(from.x, where.y + 0.25f, from.z), k), r0 * Quaternion.Euler(-20f * k, 0f, 75f * k));
                    yield return null;
                }
            }
            Ui.FadeTo(1f, cause == "eaten" ? 0.15f : 1.2f);
            if (cause == "eaten")
            {
                for (int i = 0; i < 4; i++)
                {
                    Sfx.Play2D("crunch", 1f, Random.Range(0.85f, 1.1f));
                    yield return new WaitForSeconds(0.32f);
                }
            }
            yield return new WaitForSeconds(1.5f);
            if (held != null && Player.Held == held)
            {
                Player.Held = null;
                held.Drop(where + Vector3.up * 0.4f, Quaternion.identity, Vector3.zero, false);
            }
            Player.State = Player.Mode.Out;
            Day++;
            if (Day > Days)
            {
                Ui.ShowTally(Days, true);
                Sfx.Play2D("final", 1f);
                yield return new WaitForSeconds(7f);
                Now = Phase.Over;
                Ui.HideTally();
                yield return new WaitForSeconds(1f);
                UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                yield break;
            }
            Ui.ShowTally(Day, false);
            yield return new WaitForSeconds(4.2f);
            Ui.HideTally();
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

        public void OnHide(HideSpot spot)
        {
            // monsters that are looking right now notice where you went
            foreach (Monster m in _monsters)
                if (m != null && !m.Dead && m.IsHunting && Vector3.Distance(m.transform.position, spot.transform.position) < 14f)
                    spot.SeenEnterAt = Time.time;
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

        public bool RandomPoint(string storeys, out Vector3 p)
        {
            for (int tries = 0; tries < 12; tries++)
            {
                RoomInfo r = Level.Rooms[Random.Range(0, Level.Rooms.Count)];
                if (storeys.IndexOf(r.Level[0]) < 0) continue;
                Bounds b = r.Bounds;
                Vector3 q = new Vector3(Random.Range(b.min.x + 0.5f, b.max.x - 0.5f), b.min.y + 0.1f, Random.Range(b.min.z + 0.5f, b.max.z - 0.5f));
                if (NavMesh.SamplePosition(q, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - b.min.y) < 0.6f)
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
            if (Now == Phase.Playing && Input.GetKeyDown(KeyCode.Escape)) SetPaused(!Paused);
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
