using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

namespace JeongmonsterREPO
{
    /// <summary>
    /// 소리 불러오기. WAV 는 직접 파싱(파일/임베드 둘 다), OGG/MP3 는 Unity 디코더(UnityWebRequest) 사용.
    /// </summary>
    internal static class AudioLoader
    {
        private static readonly string[] Extensions = { ".ogg", ".wav", ".mp3" };

        /// <summary>dir (하위 폴더 포함) 에서 baseName.ogg/.wav/.mp3 중 처음 찾은 파일을 읽는다. 없으면 null.</summary>
        public static AudioClip LoadFirst(string dir, string baseName)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            string[] files;
            try
            {
                files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Could not search {dir} for sounds: {e.Message}");
                return null;
            }

            foreach (string ext in Extensions)
            {
                string match = files.FirstOrDefault(f =>
                    string.Equals(Path.GetFileNameWithoutExtension(f), baseName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetExtension(f), ext, StringComparison.OrdinalIgnoreCase));
                if (match == null) continue;
                try
                {
                    AudioClip clip = ext == ".wav"
                        ? LoadWav(File.ReadAllBytes(match), Path.GetFileNameWithoutExtension(match))
                        : LoadWithUnity(match, ext == ".mp3" ? AudioType.MPEG : AudioType.OGGVORBIS);
                    if (clip != null) return clip;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"Failed to load sound {match}: {e}");
                }
            }
            return null;
        }

        private static AudioClip LoadWithUnity(string path, AudioType type)
        {
            string uri = new Uri(Path.GetFullPath(path)).AbsoluteUri;
            using (UnityWebRequest req = UnityWebRequestMultimedia.GetAudioClip(uri, type))
            {
                var handler = (DownloadHandlerAudioClip)req.downloadHandler;
                handler.streamAudio = false;
                handler.compressed = false;
                req.SendWebRequest();
                var sw = Stopwatch.StartNew();
                while (!req.isDone)
                {
                    if (sw.ElapsedMilliseconds > 15000)
                    {
                        Plugin.Log.LogError($"Timed out loading {path}");
                        return null;
                    }
                    Thread.Sleep(1);
                }
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Plugin.Log.LogError($"Failed to load {path}: {req.error}");
                    return null;
                }
                AudioClip clip = DownloadHandlerAudioClip.GetContent(req);
                if (clip == null || clip.length <= 0f) return null;
                clip.name = Path.GetFileNameWithoutExtension(path);
                return clip;
            }
        }

        /// <summary>PCM(8/16/24/32bit) 및 32bit float WAV 파서.</summary>
        public static AudioClip LoadWav(byte[] d, string name)
        {
            if (d.Length < 44 || Encoding.ASCII.GetString(d, 0, 4) != "RIFF" || Encoding.ASCII.GetString(d, 8, 4) != "WAVE")
                throw new InvalidDataException("not a RIFF/WAVE file");

            int format = 0, channels = 0, rate = 0, bits = 0;
            int dataPos = -1, dataLen = 0;
            int pos = 12;
            while (pos + 8 <= d.Length)
            {
                string id = Encoding.ASCII.GetString(d, pos, 4);
                int size = BitConverter.ToInt32(d, pos + 4);
                int body = pos + 8;
                if (id == "fmt ")
                {
                    format = BitConverter.ToUInt16(d, body);
                    channels = BitConverter.ToUInt16(d, body + 2);
                    rate = BitConverter.ToInt32(d, body + 4);
                    bits = BitConverter.ToUInt16(d, body + 14);
                    if (format == 0xFFFE && size >= 26) format = BitConverter.ToUInt16(d, body + 24);
                }
                else if (id == "data")
                {
                    dataPos = body;
                    dataLen = Math.Min(size, d.Length - body);
                    break;
                }
                pos = body + size + (size & 1);
            }
            if (dataPos < 0 || channels <= 0 || rate <= 0) throw new InvalidDataException("missing fmt/data chunk");
            if (format != 1 && format != 3) throw new InvalidDataException($"unsupported WAV format {format} (use PCM, or convert to .ogg)");

            int bytesPer = bits / 8;
            int count = dataLen / bytesPer;
            var samples = new float[count];
            for (int i = 0; i < count; i++)
            {
                int o = dataPos + i * bytesPer;
                switch (bits)
                {
                    case 8: samples[i] = (d[o] - 128) / 128f; break;
                    case 16: samples[i] = BitConverter.ToInt16(d, o) / 32768f; break;
                    case 24: samples[i] = (d[o] | (d[o + 1] << 8) | ((sbyte)d[o + 2] << 16)) / 8388608f; break;
                    case 32: samples[i] = format == 3 ? BitConverter.ToSingle(d, o) : BitConverter.ToInt32(d, o) / 2147483648f; break;
                    default: throw new InvalidDataException($"unsupported bit depth {bits}");
                }
            }

            var clip = AudioClip.Create(name, count / channels, channels, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>
        /// 무음 구간을 기준으로 소리를 여러 조각으로 나눈다 (괴성 파일 하나에서 여러 가지 비명을 뽑아 쓰기 위해).
        /// </summary>
        public static List<AudioClip> SplitBySilence(AudioClip clip, float minLength = 0.35f)
        {
            var result = new List<AudioClip>();
            if (clip == null) return result;
            int ch = clip.channels, rate = clip.frequency, frames = clip.samples;
            var data = new float[frames * ch];
            if (!clip.GetData(data, 0)) return result;

            int win = Mathf.Max(1, rate / 20); // 50ms
            int wins = frames / win;
            var env = new float[wins];
            float peak = 0f;
            for (int w = 0; w < wins; w++)
            {
                double acc = 0;
                for (int f = w * win; f < (w + 1) * win; f++)
                for (int c = 0; c < ch; c++)
                {
                    float s = data[f * ch + c];
                    acc += s * s;
                }
                env[w] = (float)Math.Sqrt(acc / (win * ch));
                peak = Mathf.Max(peak, env[w]);
            }
            float th = peak * 0.12f;
            int start = -1;
            for (int w = 0; w <= wins; w++)
            {
                bool loud = w < wins && env[w] > th;
                if (loud && start < 0) start = w;
                if (!loud && start >= 0)
                {
                    if ((w - start) * win >= minLength * rate)
                    {
                        int s0 = Mathf.Max(0, start - 1) * win, s1 = Mathf.Min(wins, w + 1) * win;
                        var seg = new float[(s1 - s0) * ch];
                        Array.Copy(data, s0 * ch, seg, 0, seg.Length);
                        // 끝을 살짝 페이드
                        int fade = Mathf.Min(seg.Length / ch, rate / 50);
                        for (int f = 0; f < fade; f++)
                        for (int c = 0; c < ch; c++)
                        {
                            float k = f / (float)fade;
                            seg[f * ch + c] *= k;
                            seg[seg.Length - (f + 1) * ch + c] *= k;
                        }
                        var part = AudioClip.Create($"{clip.name}_{result.Count}", s1 - s0, ch, rate, false);
                        part.SetData(seg, 0);
                        result.Add(part);
                    }
                    start = -1;
                }
            }
            return result;
        }

        /// <summary>뼈 씹는 듯한 "우적" 소리를 코드로 합성 (바닐라 소리를 못 찾았을 때 대비).</summary>
        public static AudioClip CreateCrunch(int seed)
        {
            const int rate = 44100;
            int n = (int)(rate * 0.32f);
            var rng = new System.Random(seed);
            var s = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Exp(-t * 11f);
                float noise = (float)(rng.NextDouble() * 2 - 1);
                lp += (noise - lp) * 0.35f; // 저역 통과 -> 둔탁한 소리
                float crackle = rng.NextDouble() < 0.012 ? (float)(rng.NextDouble() * 2 - 1) * 0.9f : 0f;
                float thump = Mathf.Sin(2 * Mathf.PI * 70f * t) * Mathf.Exp(-t * 25f);
                s[i] = Mathf.Clamp((lp * 0.8f + crackle) * env + thump * 0.6f, -1f, 1f);
            }
            var clip = AudioClip.Create("JeongmonsterCrunch" + seed, n, 1, rate, false);
            clip.SetData(s, 0);
            return clip;
        }

        /// <summary>
        /// 소리를 gain 배로 키운다 (1 = 그대로). 1 을 넘는 부분은 부드럽게 눌러서(리미터) 심하게 찢어지지 않게 한다.
        /// </summary>
        public static void Amplify(AudioClip clip, float gain)
        {
            if (clip == null || Mathf.Approximately(gain, 1f)) return;
            var d = new float[clip.samples * clip.channels];
            if (!clip.GetData(d, 0)) return;
            const float knee = 0.75f;
            for (int i = 0; i < d.Length; i++)
            {
                float y = d[i] * gain;
                float a = Mathf.Abs(y);
                if (a > knee) y = Mathf.Sign(y) * (knee + (1f - knee) * (float)Math.Tanh((a - knee) / (1f - knee)));
                d[i] = y;
            }
            clip.SetData(d, 0);
        }

        /// <summary>null AudioClip 경고를 피하려고 쓰는 아주 짧은 무음 클립.</summary>
        public static AudioClip CreateSilence()
        {
            var clip = AudioClip.Create("JeongmonsterSilence", 256, 1, 44100, false);
            clip.SetData(new float[256], 0);
            return clip;
        }
    }
}
