using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace JeongHouse
{
    /// <summary>Night, rain, moonlight, lightning and thunder, room acoustics.</summary>
    internal class Atmosphere : MonoBehaviour
    {
        private static Atmosphere _i;
        private Light _moon;
        private float _moonBase = 0.06f, _nextBolt, _flash;
        private AudioSource _rain, _wind;
        private readonly List<ParticleSystem> _windowRain = new List<ParticleSystem>();
        private ParticleSystem _outsideRain;

        public static void Setup(Level level)
        {
            var go = new GameObject("Atmosphere");
            _i = go.AddComponent<Atmosphere>();
            _i.Build(level);
        }

        private void Build(Level level)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.028f, 0.032f, 0.045f);
            RenderSettings.ambientEquatorColor = new Color(0.02f, 0.019f, 0.02f);
            RenderSettings.ambientGroundColor = new Color(0.012f, 0.011f, 0.011f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.012f, 0.013f, 0.017f);
            RenderSettings.fogDensity = 0.045f;
            RenderSettings.skybox = null;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0.6f;

            var moonGo = new GameObject("Moon");
            moonGo.transform.SetParent(transform, false);
            moonGo.transform.rotation = Quaternion.Euler(38f, 32f, 0f);
            _moon = moonGo.AddComponent<Light>();
            _moon.type = LightType.Directional;
            _moon.color = new Color(0.5f, 0.6f, 0.9f);
            _moon.intensity = _moonBase;
            _moon.shadows = Platform.Mobile ? LightShadows.Hard : LightShadows.Soft;
            _moon.shadowStrength = 1f;
            _moon.shadowBias = 0.05f;

            // one realtime reflection probe for the whole house, rendered once
            var probeGo = new GameObject("Reflections");
            probeGo.transform.SetParent(transform, false);
            probeGo.transform.position = new Vector3(7f, 1.5f, 5f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.size = new Vector3(16f, 10f, 12f);
            probe.boxProjection = false;
            probe.resolution = Platform.Mobile ? 64 : 128;
            probe.intensity = 0.7f;
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = Color.black;
            probe.RenderProbe();

            // acoustics
            Reverb(new Vector3(7f, 1.5f, 5f), 9f, AudioReverbPreset.Livingroom);
            Reverb(new Vector3(7f, -1.3f, 5f), 9f, AudioReverbPreset.StoneCorridor);

            _rain = Sfx.Loop(gameObject, "rain_loop", 0.32f);
            _wind = Sfx.Loop(gameObject, "wind_loop", 0.18f);

            // rain behind every window
            foreach (Vector3 w in WindowSpots(level)) _windowRain.Add(MakeRain(w, new Vector3(3.2f, 0.1f, 3.2f), 700f, transform));
            _outsideRain = MakeRain(Vector3.zero, new Vector3(30f, 0.1f, 30f), 4000f, transform);
            _outsideRain.gameObject.SetActive(false);
            _nextBolt = Time.time + Random.Range(8f, 20f);
        }

        /// <summary>Points just outside the house walls next to the windows (from the window colliders).</summary>
        private static IEnumerable<Vector3> WindowSpots(Level level)
        {
            foreach (Transform t in level.Root.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("windows_") || t.name == "windows_B") continue;
                foreach (BoxCollider bc in t.GetComponents<BoxCollider>())
                {
                    Vector3 c = t.TransformPoint(bc.center);
                    Vector3 outward = c.x < 0.5f ? Vector3.left : c.x > House.Width - 0.5f ? Vector3.right : c.z < 0.5f ? Vector3.back : Vector3.forward;
                    yield return c + outward * 1.9f + Vector3.up * 3.2f;
                }
            }
        }

        private static Material _rainMat;
        private static readonly Color RainColor = new Color(0.55f, 0.6f, 0.7f, 0.28f);

        /// <summary>A soft vertical streak (bright core, faded ends) for the stretched rain particles.</summary>
        private static Texture2D StreakTexture()
        {
            const int W = 8, H = 64;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "rain_streak" };
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f) / W * 2f - 1f, v = (y + 0.5f) / H;
                float a = Mathf.Clamp01(1f - u * u) * Mathf.Sin(v * Mathf.PI) * Mathf.Lerp(0.6f, 1f, v);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            t.Apply();
            return t;
        }

        private static ParticleSystem MakeRain(Vector3 pos, Vector3 box, float rate, Transform parent)
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.6f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.016f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, 0.55f), new Color(1f, 1f, 1f, 1f));
            main.gravityModifier = 0f;
            main.maxParticles = 8000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.prewarm = true;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-1.6f, -1.0f);
            vel.y = new ParticleSystem.MinMaxCurve(-13f, -11f);
            vel.z = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
            var em = ps.emission;
            em.rateOverTime = rate;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = box;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.04f;
            r.lengthScale = 1f;
            r.cameraVelocityScale = 0f;
            if (_rainMat == null)
            {
                Shader shader = Shader.Find("JeongHouse/Particle");
                if (shader == null) shader = Resources.Load<Shader>("Shaders/JHParticle");
                _rainMat = new Material(shader) { name = "Rain" };
                _rainMat.mainTexture = StreakTexture();
                _rainMat.color = RainColor;
            }
            r.sharedMaterial = _rainMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        private static void Reverb(Vector3 pos, float radius, AudioReverbPreset preset)
        {
            var go = new GameObject("Reverb");
            go.transform.position = pos;
            var z = go.AddComponent<AudioReverbZone>();
            z.minDistance = radius * 0.6f;
            z.maxDistance = radius;
            z.reverbPreset = preset;
        }

        public static void Flash()
        {
            if (_i != null) _i._flash = 1f;
        }

        public static void OpenOutside(bool outside)
        {
            if (_i == null) return;
            _i._outsideRain.gameObject.SetActive(outside);
            if (_i._rain != null) _i._rain.volume = outside ? 0.85f : 0.32f;
            if (_i._wind != null) _i._wind.volume = outside ? 0.45f : 0.18f;
        }

        private void Update()
        {
            if (Time.time >= _nextBolt)
            {
                _nextBolt = Time.time + Random.Range(14f, 38f);
                StartCoroutine(Bolt());
            }
            _flash = Mathf.MoveTowards(_flash, 0f, Time.deltaTime * 6f);
            _moon.intensity = _moonBase + _flash * 1.6f;
            if (_rainMat != null)
            {
                Color c = RainColor;
                c.a = Mathf.Clamp01(RainColor.a + _flash * 0.6f);
                _rainMat.color = Color.Lerp(c, new Color(0.85f, 0.9f, 1f, c.a), _flash);
            }
            Material glass = Mats.Get("glass");
            if (glass != null) glass.mainTextureOffset = new Vector2(0f, Time.time * 0.035f);
            if (_outsideRain.gameObject.activeSelf && Player.I != null)
            {
                Vector3 p = Player.I.Cam.transform.position;
                _outsideRain.transform.position = new Vector3(p.x, p.y + 6f, p.z);
            }
        }

        private System.Collections.IEnumerator Bolt()
        {
            int n = Random.Range(1, 4);
            for (int i = 0; i < n; i++)
            {
                _flash = Random.Range(0.6f, 1f);
                yield return new WaitForSeconds(Random.Range(0.06f, 0.18f));
            }
            yield return new WaitForSeconds(Random.Range(0.6f, 2.5f));
            Sfx.Play2D("thunder", Random.Range(0.55f, 0.9f), Random.Range(0.85f, 1.05f));
        }
    }

    /// <summary>Bakes the navigation mesh at startup from the house colliders (doors are left out so monsters walk through doorways).</summary>
    internal static class NavBuilder
    {
        private static NavMeshDataInstance _instance;

        /// <summary>
        /// Nav areas of the two staircases. A monster only gets onto a staircase that joins two floors it lives on,
        /// so the others never wander onto (and clog) the stairs to a floor they cannot use.
        /// </summary>
        public const int MainStairs = 3, CellarStairs = 4;

        public static void Bake(Level level)
        {
            if (_instance.valid) NavMesh.RemoveNavMeshData(_instance);
            var bounds = new Bounds(new Vector3(House.Width / 2f, 1.5f, House.Depth / 2f), new Vector3(House.Width + 3f, 10f, House.Depth + 3f));
            var sources = new List<NavMeshBuildSource>();
            // the front door stays shut for the nav mesh: monsters never walk out of the house
            if (level.FrontDoor != null) Level.SetLayer(level.FrontDoor.transform, Layers.Level);
            NavMeshBuilder.CollectSources(bounds, 1 << Layers.Level, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            if (level.FrontDoor != null) Level.SetLayer(level.FrontDoor.transform, Layers.Dynamic);
            foreach (Transform st in level.Stairs)
            {
                // the first rotated collider of a staircase is its walk ramp: a thick box along it marks the area
                BoxCollider ramp = null;
                foreach (BoxCollider bc in st.GetComponentsInChildren<BoxCollider>())
                    if (bc.transform != st)
                    {
                        ramp = bc;
                        break;
                    }
                if (ramp == null) continue;
                Transform rt = ramp.transform;
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.ModifierBox,
                    transform = Matrix4x4.TRS(rt.TransformPoint(ramp.center), rt.rotation, Vector3.one),
                    size = new Vector3(ramp.size.x + 0.1f, 0.9f, ramp.size.z + 0.1f),
                    area = rt.position.y < -0.3f ? CellarStairs : MainStairs,
                });
            }
            NavMeshBuildSettings s = NavMesh.GetSettingsByID(0);
            s.agentRadius = 0.3f;
            s.agentHeight = 1.7f;
            s.agentSlope = 46f;
            s.agentClimb = 0.3f;
            s.minRegionArea = 1f;
            s.overrideVoxelSize = true;
            s.voxelSize = 0.08f;
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(s, sources, bounds, Vector3.zero, Quaternion.identity);
            if (data == null)
            {
                Debug.LogError("Nav mesh bake failed");
                return;
            }
            _instance = NavMesh.AddNavMeshData(data);
        }
    }
}
