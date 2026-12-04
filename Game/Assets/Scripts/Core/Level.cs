using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace JeongHouse
{
    internal static class Layers
    {
        public const int Level = 0;          // static house + furniture (walkable, in the nav mesh)
        public const int IgnoreRaycast = 2;
        public const int Dynamic = 8;        // doors, drawers, locks: solid but not in the nav mesh
        public const int Item = 9;
        public const int Player = 10;
        public const int Monster = 11;
        public const int Held = 12;          // the item in the player's hand (no collisions)

        public const int Solid = (1 << Level) | (1 << Dynamic);
        public const int Interact = (1 << Level) | (1 << Dynamic) | (1 << Item);
        public const int Shot = (1 << Level) | (1 << Dynamic) | (1 << Monster) | (1 << Player) | (1 << Item);
    }

    /// <summary>A room of the house (from the level's room markers): bounds, floor surface, storey.</summary>
    internal class RoomInfo
    {
        public string Name, Level, Surface;
        public Bounds Bounds;
        public bool Contains(Vector3 p) => Bounds.Contains(p + Vector3.up * 0.1f);
    }

    /// <summary>
    /// Reads Resources/Level/house.bytes (written by GameTools/build_house.py) and builds the house:
    /// meshes, colliders and the behaviour named by each object's tags.
    /// </summary>
    internal class Level
    {
        public Transform Root;
        public readonly List<RoomInfo> Rooms = new List<RoomInfo>();
        public readonly Dictionary<string, Transform> Spawns = new Dictionary<string, Transform>();
        public readonly List<Transform> Points = new List<Transform>();
        public readonly List<Item> Items = new List<Item>();
        public readonly List<Door> Doors = new List<Door>();
        /// <summary>The main stair and the cellar stair (their walk ramps mark nav areas, see NavBuilder).</summary>
        public readonly List<Transform> Stairs = new List<Transform>();
        public readonly List<HideSpot> HideSpots = new List<HideSpot>();
        public readonly List<Bounds> Creaks = new List<Bounds>();
        public readonly List<GameObject> Tallies = new List<GameObject>();
        public readonly List<FlickerLight> Lights = new List<FlickerLight>();
        public readonly List<Transform> RatZones = new List<Transform>();
        public FrontDoor FrontDoor;
        private List<GameObject> _static = new List<GameObject>();
        public Chandelier Chandelier;
        public Transform Nest, PigHome, Gate;
        public readonly List<Lock> Locks = new List<Lock>();

        private static Vector3 V3(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        private static Quaternion Q(BinaryReader r) => new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        private static string S(BinaryReader r)
        {
            int n = r.ReadInt32();
            return Encoding.UTF8.GetString(r.ReadBytes(n));
        }

        public static Dictionary<string, string> Tags(string tags)
        {
            var d = new Dictionary<string, string>();
            string[] parts = tags.Split(';');
            if (parts.Length > 0) d["_"] = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                int k = parts[i].IndexOf('=');
                if (k > 0) d[parts[i].Substring(0, k)] = parts[i].Substring(k + 1);
                else if (parts[i].Length > 0) d[parts[i]] = "1";
            }
            return d;
        }

        public static float F(Dictionary<string, string> t, string key, float def = 0f) =>
            t.TryGetValue(key, out string s) && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : def;

        public static Vector3 Vec(Dictionary<string, string> t, string key, Vector3 def)
        {
            if (!t.TryGetValue(key, out string s)) return def;
            string[] p = s.Split(',');
            var v = new float[3];
            for (int i = 0; i < 3 && i < p.Length; i++) float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]);
            return new Vector3(v[0], v[1], v[2]);
        }

        public static Level Load()
        {
            byte[] bytes = Res.Bytes("Level/house");
            if (bytes == null) throw new Exception("Resources/Level/house.bytes is missing (run GameTools/build_house.py)");
            var lv = new Level();
            lv.Root = new GameObject("House").transform;
            var statics = new GameObject("Static").transform;
            statics.SetParent(lv.Root, false);
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "JHLV") throw new Exception("bad level file");
                r.ReadInt32();
                int mc = r.ReadInt32();
                var mats = new Material[mc];
                var matNames = new string[mc];
                for (int i = 0; i < mc; i++) matNames[i] = S(r);
                Mats.AddTints(S(r));
                for (int i = 0; i < mc; i++) mats[i] = Mats.Get(matNames[i]);
                int oc = r.ReadInt32();
                var objs = new Transform[oc];
                var staticMeshes = new List<GameObject>();
                var tags = new string[oc];
                for (int i = 0; i < oc; i++)
                {
                    string name = S(r);
                    tags[i] = S(r);
                    int parent = r.ReadInt32();
                    bool isStatic = r.ReadInt32() != 0;
                    var go = new GameObject(name);
                    Transform t = go.transform;
                    t.SetParent(parent >= 0 ? objs[parent] : (isStatic ? statics : lv.Root), false);
                    t.localPosition = V3(r);
                    t.localRotation = Q(r);
                    objs[i] = t;
                    if (r.ReadInt32() != 0)
                    {
                        int vc = r.ReadInt32();
                        var pos = new Vector3[vc];
                        var nrm = new Vector3[vc];
                        var uv = new Vector2[vc];
                        for (int k = 0; k < vc; k++)
                        {
                            pos[k] = V3(r);
                            nrm[k] = V3(r);
                            uv[k] = new Vector2(r.ReadSingle(), r.ReadSingle());
                        }
                        int sc = r.ReadInt32();
                        var mesh = new Mesh { name = name };
                        if (vc > 65000) mesh.indexFormat = IndexFormat.UInt32;
                        mesh.vertices = pos;
                        mesh.normals = nrm;
                        mesh.uv = uv;
                        mesh.subMeshCount = sc;
                        var sm = new Material[sc];
                        for (int s = 0; s < sc; s++)
                        {
                            int mi = r.ReadInt32();
                            int ic = r.ReadInt32();
                            var idx = new int[ic];
                            for (int k = 0; k < ic; k++) idx[k] = r.ReadInt32();
                            mesh.SetTriangles(idx, s, false);
                            sm[s] = mi >= 0 && mi < mats.Length ? mats[mi] : mats[0];
                        }
                        mesh.RecalculateBounds();
                        mesh.RecalculateTangents();
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var mr = go.AddComponent<MeshRenderer>();
                        mr.sharedMaterials = sm;
                        mr.shadowCastingMode = tags[i].StartsWith("decal") ? ShadowCastingMode.Off : ShadowCastingMode.On;
                        mr.receiveShadows = true;
                        mr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                    }
                    int cc = r.ReadInt32();
                    for (int c = 0; c < cc; c++)
                    {
                        Vector3 center = V3(r);
                        Vector3 size = V3(r);
                        Quaternion rot = Q(r);
                        if (Quaternion.Angle(rot, Quaternion.identity) < 0.01f)
                        {
                            var bc = go.AddComponent<BoxCollider>();
                            bc.center = center;
                            bc.size = size;
                        }
                        else
                        {
                            var cg = new GameObject("col");
                            cg.transform.SetParent(t, false);
                            cg.transform.localPosition = center;
                            cg.transform.localRotation = rot;
                            cg.AddComponent<BoxCollider>().size = size;
                        }
                    }
                    if (isStatic && go.GetComponent<MeshFilter>() != null) staticMeshes.Add(go);
                }
                foreach (Transform t in statics) SetLayer(t, Layers.Level);
                for (int i = 0; i < oc; i++) lv.Setup(objs[i], tags[i]);
                lv._static = staticMeshes;
            }
            try
            {
                // only objects that never move (drawers, cabinet doors, clock parts are children of static furniture)
                StaticBatchingUtility.Combine(lv._static.ToArray(), statics.gameObject);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Static batching skipped: " + e.Message);
            }
            foreach (Lock l in lv.Locks) l.Door = lv.FrontDoor;
            if (lv.FrontDoor != null) lv.FrontDoor.Locks.AddRange(lv.Locks);
            return lv;
        }

        public static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            foreach (Transform c in t) SetLayer(c, layer);
        }

        private void Setup(Transform t, string tagString)
        {
            Dictionary<string, string> tg = Tags(tagString);
            string kind = tg["_"];
            GameObject go = t.gameObject;
            switch (kind)
            {
                case "door":
                {
                    SetLayer(t, Layers.Dynamic);
                    var d = go.AddComponent<Door>();
                    d.Sign = F(tg, "sign", 1f);
                    d.Angle = F(tg, "angle", 95f);
                    d.Small = tg.ContainsKey("small");
                    d.StartRoomDoor = tg.ContainsKey("start");
                    Doors.Add(d);
                    break;
                }
                case "frontdoor":
                {
                    SetLayer(t, Layers.Dynamic);
                    var d = go.AddComponent<FrontDoor>();
                    d.Sign = F(tg, "sign", -1f);
                    d.Angle = F(tg, "angle", 100f);
                    FrontDoor = d;
                    Doors.Add(d);
                    break;
                }
                case "lock":
                {
                    SetLayer(t, Layers.Dynamic);
                    var l = go.AddComponent<Lock>();
                    l.Kind = tg.TryGetValue("kind", out string lk) ? lk : "padlock";
                    Locks.Add(l);
                    break;
                }
                case "drawer":
                {
                    SetLayer(t, Layers.Dynamic);
                    var d = go.AddComponent<Drawer>();
                    d.Slide = F(tg, "slide", 0.35f);
                    break;
                }
                case "item":
                {
                    var it = go.AddComponent<Item>();
                    it.Setup(tg.TryGetValue("kind", out string ik) ? ik : "book", tg.ContainsKey("hanging") || tg.ContainsKey("stuck"));
                    // the weapons
                    if (it.Kind == "shotgun") go.AddComponent<Shotgun>().Loaded = Mathf.Clamp((int)F(tg, "loaded", 2f), 0, Shotgun.Capacity);
                    else if (it.Kind == "shells") go.AddComponent<ShellBox>().Count = Mathf.Max(1, (int)F(tg, "count", 4f));
                    else if (it.Kind == "hammer") go.AddComponent<Hammer>();
                    Items.Add(it);
                    break;
                }
                case "hide":
                {
                    var h = go.AddComponent<HideSpot>();
                    h.Type = tg.TryGetValue("type", out string ht) ? ht : "wardrobe";
                    if (tg.TryGetValue("exit", out string ex))
                    {
                        string[] p = ex.Split(',');
                        // exit given in house (Blender) x,y; the floor height is the marker's storey
                        float x = float.Parse(p[0], CultureInfo.InvariantCulture), z = float.Parse(p[1], CultureInfo.InvariantCulture);
                        h.Exit = new Vector3(x, t.position.y - 0.17f, z);
                        h.HasExit = true;
                    }
                    if (tg.TryGetValue("exitlocal", out string el))
                    {
                        // in the furniture's own space (house x, y): the floor next to it
                        string[] p = el.Split(',');
                        float x = float.Parse(p[0], CultureInfo.InvariantCulture), z = float.Parse(p[1], CultureInfo.InvariantCulture);
                        h.ExitLocal = new Vector3(x, 0f, z);
                        h.HasExitLocal = true;
                    }
                    HideSpots.Add(h);
                    break;
                }
                case "light":
                    Lights.Add(FlickerLight.Create(t, tg));
                    break;
                case "sound":
                    AmbientSound.Create(t, tg.TryGetValue("kind", out string sk) ? sk : "hum");
                    break;
                case "spawn":
                    Spawns[tg.TryGetValue("who", out string who) ? who : "?"] = t;
                    break;
                case "nest":
                    Nest = t;
                    break;
                case "home":
                    PigHome = t;
                    break;
                case "room":
                {
                    Vector3 size = Vec(tg, "size", Vector3.one);   // x, depth(z), height(y) in house terms
                    var ri = new RoomInfo
                    {
                        Name = tg.TryGetValue("name", out string rn) ? rn : "?",
                        Level = tg.TryGetValue("level", out string rl) ? rl : "G",
                        Surface = tg.TryGetValue("surface", out string rs) ? rs : "wood",
                        Bounds = new Bounds(t.position + Vector3.up * size.z * 0.5f, new Vector3(size.x, size.z, size.y)),
                    };
                    Rooms.Add(ri);
                    break;
                }
                case "creak":
                {
                    Vector3 s = Vec(tg, "size", new Vector3(0.7f, 0.7f, 0f));
                    Creaks.Add(new Bounds(t.position + Vector3.up * 0.3f, new Vector3(s.x, 0.8f, s.y)));
                    break;
                }
                case "ratzone":
                    RatZones.Add(t);
                    break;
                case "decal":
                    if (tg.ContainsKey("tally")) Tallies.Add(go);
                    break;
                case "tvscreen":
                    go.AddComponent<TvScreen>();
                    break;
                case "pendulum":
                case "clockhands":
                    go.AddComponent<ClockPart>().Pendulum = kind == "pendulum";
                    break;
                case "chandelier":
                    Chandelier = go.AddComponent<Chandelier>();
                    break;
                case "furniture":
                    if (tg.ContainsKey("rocker")) go.AddComponent<Rocker>();
                    if (tg.ContainsKey("piano")) go.AddComponent<Piano>();
                    break;
                case "gate":
                    Gate = t;
                    break;
                case "rug":
                    go.AddComponent<SurfaceTag>().Surface = "carpet";
                    break;
                case "stairs":
                    go.AddComponent<SurfaceTag>().Surface = "wood";
                    Stairs.Add(t);
                    break;
            }
        }

        // ------------------------------------------------------------------ queries

        public RoomInfo RoomAt(Vector3 p)
        {
            foreach (RoomInfo r in Rooms)
                if (r.Contains(p)) return r;
            return null;
        }

        public string Storey(Vector3 p)
        {
            if (p.y < -0.6f) return "B";
            return p.y < 2.9f ? "G" : "U";
        }

        public RoomInfo Room(string name) => Rooms.Find(r => r.Name == name);
    }

    /// <summary>Overrides the footstep surface of a collider (rugs, stairs).</summary>
    internal class SurfaceTag : MonoBehaviour
    {
        public string Surface = "wood";
    }
}
