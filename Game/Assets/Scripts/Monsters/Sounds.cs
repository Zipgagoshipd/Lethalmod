using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace JeongHouse
{
    /// <summary>Monster voices (the user's recordings from the mods) and a few derived sounds.</summary>
    internal static class Sounds
    {
        public static AudioClip Scream, LoudestVoice, Birth, Silence;
        public static List<AudioClip> Voices = new List<AudioClip>();
        public static List<AudioClip> Crunches = new List<AudioClip>();
        public static List<AudioClip> YangVoices = new List<AudioClip>();
        public static AudioClip PigVoice, PigSnort, PigSlam, BowTwang, BowDraw, ArrowHit, ArrowNock;
        private static bool _loaded;

        public static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            Silence = AudioLoader.CreateSilence();
            Scream = Res.Clip("scream");
            if (Scream != null)
            {
                AudioLoader.Amplify(Scream, 1.6f);
                Voices = AudioLoader.SplitBySilence(Scream);
                if (Voices.Count == 0) Voices.Add(Scream);
                LoudestVoice = Voices.OrderByDescending(Loudness).First();
            }
            for (int i = 0; i < 3; i++) Crunches.Add(AudioLoader.CreateCrunch(11 + i * 7));
            Birth = Res.Clip("birth");
            if (Birth != null) AudioLoader.Amplify(Birth, 1.6f);
            for (int i = 1; i <= 3; i++)
            {
                AudioClip v = Res.Clip("yang_voice_" + i);
                if (v == null) continue;
                AudioLoader.Amplify(v, 1.6f);
                YangVoices.Add(v);
            }
            PigVoice = Res.Clip("pig_voice");
            if (PigVoice != null) AudioLoader.Amplify(PigVoice, 1.6f);
            PigSnort = Res.Clip("pig_snort");
            PigSlam = Res.Clip("pig_slam");
            BowTwang = Res.Clip("bow_twang");
            BowDraw = Res.Clip("bow_draw");
            ArrowHit = Res.Clip("arrow_hit");
            ArrowNock = Res.Clip("arrow_nock");
        }

        private static float Loudness(AudioClip c)
        {
            var d = new float[c.samples * c.channels];
            c.GetData(d, 0);
            double acc = 0;
            foreach (float s in d) acc += s * s;
            return (float)(acc / Mathf.Max(1, d.Length)) * Mathf.Min(c.length, 2f);
        }

        public static AudioClip RandomVoice() => Voices.Count > 0 ? Voices[Random.Range(0, Voices.Count)] : null;
        public static AudioClip RandomCrunch() => Crunches.Count > 0 ? Crunches[Random.Range(0, Crunches.Count)] : null;
    }
}
