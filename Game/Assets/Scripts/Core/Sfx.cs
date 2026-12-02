using System.Collections.Generic;
using UnityEngine;

namespace JeongHouse
{
    /// <summary>
    /// One-shot sounds. A name like "door_open" picks a random variant door_open_0, door_open_1 ... if they exist.
    /// </summary>
    internal static class Sfx
    {
        private static readonly Dictionary<string, AudioClip[]> _variants = new Dictionary<string, AudioClip[]>();
        private static readonly List<AudioSource> _pool = new List<AudioSource>();
        private static Transform _root;
        private static AudioSource _ui;

        public static AudioClip Pick(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (!_variants.TryGetValue(name, out AudioClip[] v))
            {
                var list = Res.Clips(name + "_", 16);
                AudioClip single = Res.Clip(name);
                if (single != null) list.Add(single);
                v = list.ToArray();
                _variants[name] = v;
            }
            return v.Length == 0 ? null : v[Random.Range(0, v.Length)];
        }

        private static AudioSource Free()
        {
            if (_root == null)
            {
                _root = new GameObject("Sfx").transform;
                _pool.Clear();
            }
            foreach (AudioSource s in _pool)
                if (s != null && !s.isPlaying) return s;
            var go = new GameObject("sfx");
            go.transform.SetParent(_root, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.dopplerLevel = 0f;
            src.rolloffMode = AudioRolloffMode.Linear;
            _pool.Add(src);
            return src;
        }

        public static AudioSource Play(string name, Vector3 pos, float volume = 1f, float pitch = 1f, float maxDistance = 20f)
        {
            AudioClip c = Pick(name);
            if (c == null) return null;
            AudioSource s = Free();
            s.transform.position = pos;
            s.clip = c;
            s.volume = volume;
            s.pitch = pitch;
            s.spatialBlend = 1f;
            s.minDistance = 1f;
            s.maxDistance = maxDistance;
            s.loop = false;
            s.Play();
            return s;
        }

        public static AudioSource Play2D(string name, float volume = 1f, float pitch = 1f)
        {
            AudioClip c = Pick(name);
            if (c == null) return null;
            AudioSource s = Free();
            s.clip = c;
            s.volume = volume;
            s.pitch = pitch;
            s.spatialBlend = 0f;
            s.loop = false;
            s.Play();
            return s;
        }

        /// <summary>A dedicated 3D source on an object (doors, monsters).</summary>
        public static AudioSource Attach(GameObject go, float maxDistance)
        {
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.dopplerLevel = 0f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 1f;
            src.maxDistance = maxDistance;
            return src;
        }

        public static void PlayOn(AudioSource s, string name, float volume = 1f, float pitch = 1f)
        {
            if (s == null) return;
            AudioClip c = Pick(name);
            if (c == null) return;
            s.pitch = pitch;
            s.PlayOneShot(c, volume);
        }

        public static void Ui(string name, float volume = 0.6f)
        {
            if (_ui == null)
            {
                var go = new GameObject("UiAudio");
                Object.DontDestroyOnLoad(go);
                _ui = go.AddComponent<AudioSource>();
                _ui.spatialBlend = 0f;
                _ui.ignoreListenerPause = true;
            }
            AudioClip c = Pick(name);
            if (c != null) _ui.PlayOneShot(c, volume);
        }

        /// <summary>A looping 2D or 3D source (ambience, heartbeat, music).</summary>
        public static AudioSource Loop(GameObject owner, string name, float volume, bool spatial = false, float maxDistance = 15f)
        {
            AudioClip c = Pick(name);
            var s = owner.AddComponent<AudioSource>();
            s.clip = c;
            s.loop = true;
            s.volume = volume;
            s.spatialBlend = spatial ? 1f : 0f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.maxDistance = maxDistance;
            s.dopplerLevel = 0f;
            s.playOnAwake = false;
            if (c != null) s.Play();
            return s;
        }
    }
}
