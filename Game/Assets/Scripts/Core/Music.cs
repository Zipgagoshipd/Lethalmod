using UnityEngine;

namespace JeongHouse
{
    /// <summary>
    /// Background music (Resources/Music, see Game/CREDITS.md). The title and the way out play a piano recording;
    /// while you play a faint ambient piece hangs in the house, and a tense track swells under it whenever a
    /// monster is after you. Changes crossfade; the music keeps playing in the pause menu.
    /// </summary>
    internal class Music : MonoBehaviour
    {
        public static Music I;

        private AudioSource _main, _spare, _chase;
        private float _mainTarget, _mainRate = 1f, _spareRate = 1f;
        private string _track;
        private AudioClip _chaseClip;
        private float _chaseVol;
        private const float ChaseVolume = 0.42f;

        private void Awake()
        {
            I = this;
            _main = Make(true);
            _spare = Make(true);
            _chase = Make(false);
            _chaseClip = Resources.Load<AudioClip>("Music/chase");
        }

        private AudioSource Make(bool keepInPause)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = true;
            s.spatialBlend = 0f;
            s.priority = 0;
            s.ignoreListenerPause = keepInPause;
            return s;
        }

        /// <summary>Crossfades to a track (looping) at the given volume over <paramref name="fade"/> seconds.</summary>
        public void Play(string track, float volume, float fade)
        {
            fade = Mathf.Max(0.05f, fade);
            if (_track == track && _main.isPlaying)
            {
                _mainTarget = volume;
                _mainRate = Mathf.Max(volume, 0.05f) / fade;
                return;
            }
            AudioClip clip = Resources.Load<AudioClip>("Music/" + track);
            if (clip == null) return;
            // the old track fades out on the spare source while the new one comes in
            (_main, _spare) = (_spare, _main);
            _spareRate = Mathf.Max(_spare.volume, 0.05f) / fade;
            _main.clip = clip;
            _main.volume = 0f;
            _main.time = 0f;
            _main.Play();
            _track = track;
            _mainTarget = volume;
            _mainRate = Mathf.Max(volume, 0.05f) / fade;
        }

        public void Stop(float fade)
        {
            _track = null;
            _mainTarget = 0f;
            _mainRate = Mathf.Max(_main.volume, 0.05f) / Mathf.Max(0.05f, fade);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Game g = Game.I;
            bool hunted = g != null && g.Now == Game.Phase.Playing && !Game.Paused && Hunted(g.Player);
            // in quickly when something comes for you, out slowly once it has lost you
            _chaseVol = Mathf.MoveTowards(_chaseVol, hunted ? ChaseVolume : 0f, (hunted ? 0.5f : 0.09f) * dt);
            if (_chaseClip != null)
            {
                if (_chaseVol > 0.002f && !_chase.isPlaying && !Game.Paused)
                {
                    _chase.clip = _chaseClip;
                    _chase.Play();
                }
                else if (_chaseVol <= 0.002f && _chase.isPlaying) _chase.Stop();
                _chase.volume = _chaseVol;
            }
            float duck = 1f - 0.75f * (_chaseVol / ChaseVolume);
            _main.volume = Mathf.MoveTowards(_main.volume, _mainTarget * duck, _mainRate * dt);
            if (_mainTarget <= 0f && _main.volume <= 0.001f && _main.isPlaying) _main.Stop();
            if (_spare.isPlaying)
            {
                _spare.volume = Mathf.MoveTowards(_spare.volume, 0f, _spareRate * dt);
                if (_spare.volume <= 0.001f) _spare.Stop();
            }
        }

        private static bool Hunted(Player p)
        {
            if (p == null || p.State == Player.Mode.Out) return false;
            foreach (Monster m in Monster.All)
                if (m != null && !m.Dead && m.isActiveAndEnabled && m.IsHunting && m.Target == p) return true;
            return false;
        }
    }
}
