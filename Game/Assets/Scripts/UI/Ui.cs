using UnityEngine;

namespace JeongHouse
{
    /// <summary>
    /// Everything drawn over the picture. No explanations, no subtitles: the title, a few menu words
    /// (pre-printed lettering images), a faint dot to aim with, and the scratched day marks.
    /// </summary>
    internal class Ui : MonoBehaviour
    {
        public enum Screen
        {
            None,
            Title,
            Settings,
            Pause,
        }

        public Screen Mode = Screen.Title;
        private Screen _settingsReturn = Screen.Title;
        private Texture2D _dot, _disc, _black, _line;
        private readonly Texture2D[] _days = new Texture2D[6];
        private Texture2D _title, _start, _settings, _quit, _resume, _toTitle, _back, _sens, _vol, _bright;
        private float _fadeFrom, _fadeTo, _fadeT, _fadeDur = 1f;
        private int _day;
        private bool _dayOn;
        private float _dayStart, _dayEnd = -99f;
        private float _titleShown;
        private static readonly Color Ink = new Color(0.86f, 0.80f, 0.70f);
        private int _dragging = -1;

        private void Awake()
        {
            _dot = Dot(32);
            _disc = Disc(64);
            _black = Solid(Color.black);
            _line = Solid(Color.white);
            for (int d = 1; d <= 5; d++) _days[d] = Letter("day" + d);
            _title = Letter("title");
            _start = Letter("start");
            _settings = Letter("settings");
            _quit = Letter("quit");
            _resume = Letter("resume");
            _toTitle = Letter("totitle");
            _back = Letter("back");
            _sens = Letter("sensitivity");
            _vol = Letter("volume");
            _bright = Letter("brightness");
            PostFx.Fade = 1f;
            _fadeFrom = _fadeTo = 1f;
            _titleShown = Time.unscaledTime;
        }

        private static Texture2D Letter(string id) => Res.Tex("UI/" + id, false, true);

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        private static Texture2D Dot(int s)
        {
            var t = new Texture2D(s, s, TextureFormat.RGBA32, false);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s / 2f, s / 2f)) / (s / 2f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d)));
            }
            t.Apply();
            return t;
        }

        public void FadeTo(float target, float seconds)
        {
            _fadeFrom = PostFx.Fade;
            _fadeTo = target;
            _fadeT = 0f;
            _fadeDur = Mathf.Max(0.01f, seconds);
        }

        /// <summary>"n일차" on a black screen until HideDay.</summary>
        public void ShowDay(int day)
        {
            _day = Mathf.Clamp(day, 1, 5);
            _dayOn = true;
            _dayStart = Time.unscaledTime;
            _dayEnd = float.MaxValue;
        }

        public void HideDay()
        {
            if (_dayOn) _dayEnd = Time.unscaledTime;
        }

        private void Update()
        {
            _fadeT += Time.unscaledDeltaTime;
            PostFx.Fade = Mathf.Lerp(_fadeFrom, _fadeTo, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_fadeT / _fadeDur)));
            if (_dayOn && Time.unscaledTime > _dayEnd + 0.7f) _dayOn = false;
        }

        private void OnGUI()
        {
            float W = UnityEngine.Screen.width, H = UnityEngine.Screen.height;
            float u = H / 1080f;
            GUI.depth = 0;
            switch (Mode)
            {
                case Screen.Title:
                    DrawTitle(W, H, u);
                    break;
                case Screen.Settings:
                    DrawSettings(W, H, u);
                    break;
                case Screen.Pause:
                    GUI.color = new Color(0f, 0f, 0f, 0.6f);
                    GUI.DrawTexture(new Rect(0, 0, W, H), _black);
                    GUI.color = Color.white;
                    float y = H * 0.4f;
                    if (Button(_resume, W * 0.5f, y, u, true)) Game.I.SetPaused(false);
                    if (Button(_settings, W * 0.5f, y + 110f * u, u, true))
                    {
                        _settingsReturn = Screen.Pause;
                        Mode = Screen.Settings;
                    }
                    if (Button(_toTitle, W * 0.5f, y + 220f * u, u, true)) Game.I.ToTitle();
                    break;
                case Screen.None:
                    DrawHud(W, H, u);
                    break;
            }
            if (_dayOn) DrawDay(W, H, u);
        }

        /// <summary>
        /// The crosshair: a small dot with a dark rim (seen on any wall), a little bigger on something you can use.
        /// With the shotgun, four ticks mark where the pellets go (they open with each shot and dim while it is not
        /// ready); with the bow, four ticks close in as the string is drawn.
        /// </summary>
        private void DrawHud(float W, float H, float u)
        {
            Player p = Player.I;
            if (p == null || p.State != Player.Mode.Normal || Game.I.Now != Game.Phase.Playing) return;
            var c = new Vector2(W / 2f, H / 2f);
            bool focus = p.HasFocus;
            float s = (focus ? 8f : 5.5f) * u;
            Mark(c, s + 3f * u, new Color(0f, 0f, 0f, 0.5f));
            Mark(c, s, new Color(1f, 0.96f, 0.9f, focus ? 0.95f : 0.75f));
            Item held = p.Held;
            Shotgun gun = held != null ? held.GetComponent<Shotgun>() : null;
            Bow bow = held != null ? held.GetComponent<Bow>() : null;
            float fov = p.Cam != null ? p.Cam.fieldOfView : 72f;
            if (gun != null)
            {
                float r = SpreadPx(Shotgun.SpreadDeg, fov, H) * (1f + 0.7f * gun.Bloom) + 4f * u;
                Ticks(c, r, 10f * u, 2f * u, gun.Ready ? 0.8f : 0.25f);
            }
            else if (bow != null && bow.ArrowCount > 0)
            {
                float r = SpreadPx((1f - bow.Draw) * 2.5f, fov, H) + 9f * u;
                Ticks(c, r, 8f * u, 2f * u, !bow.Nocked ? 0.15f : bow.Draw > 0.3f ? 0.85f : 0.4f);
            }
            GUI.color = Color.white;
        }

        /// <summary>How far from the centre (pixels) a direction this many degrees off the view lands.</summary>
        private static float SpreadPx(float degrees, float fov, float H) =>
            Mathf.Tan(degrees * Mathf.Deg2Rad) / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * H * 0.5f;

        private void Mark(Vector2 c, float size, Color col)
        {
            GUI.color = col;
            GUI.DrawTexture(new Rect(c.x - size / 2f, c.y - size / 2f, size, size), _disc);
        }

        /// <summary>Four short ticks at radius r round the centre, each on a dark shadow.</summary>
        private void Ticks(Vector2 c, float r, float len, float w, float alpha)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                float g = pass == 0 ? 1.5f : 0f;
                GUI.color = pass == 0 ? new Color(0f, 0f, 0f, alpha * 0.55f) : new Color(1f, 0.96f, 0.9f, alpha);
                GUI.DrawTexture(new Rect(c.x - w / 2f - g, c.y - r - len - g, w + 2f * g, len + 2f * g), _line);   // top
                GUI.DrawTexture(new Rect(c.x - w / 2f - g, c.y + r - g, w + 2f * g, len + 2f * g), _line);         // bottom
                GUI.DrawTexture(new Rect(c.x - r - len - g, c.y - w / 2f - g, len + 2f * g, w + 2f * g), _line);   // left
                GUI.DrawTexture(new Rect(c.x + r - g, c.y - w / 2f - g, len + 2f * g, w + 2f * g), _line);         // right
            }
        }

        /// <summary>A crisp round dot (anti-aliased edge).</summary>
        private static Texture2D Disc(int s)
        {
            var t = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s / 2f, s / 2f));
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(s / 2f - d)));
            }
            t.Apply();
            return t;
        }

        private void DrawTitle(float W, float H, float u)
        {
            float age = Time.unscaledTime - _titleShown;
            float a = Mathf.Clamp01((age - 1.2f) / 2.5f);
            if (_title != null)
            {
                float tw = _title.width * 0.62f * u, th = _title.height * 0.62f * u;
                GUI.color = new Color(Ink.r, Ink.g, Ink.b, a * (0.92f + 0.08f * Mathf.PerlinNoise(Time.unscaledTime * 3f, 0f)));
                GUI.DrawTexture(new Rect(W * 0.09f, H * 0.16f, tw, th), _title);
            }
            GUI.color = Color.white;
            if (age < 3f) return;
            float x = W * 0.09f + 10f * u, y = H * 0.56f;
            if (Button(_start, x, y, u, false)) Game.I.StartNewGame();
            if (Button(_settings, x, y + 100f * u, u, false))
            {
                _settingsReturn = Screen.Title;
                Mode = Screen.Settings;
            }
            if (Button(_quit, x, y + 200f * u, u, false))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        private void DrawSettings(float W, float H, float u)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.DrawTexture(new Rect(0, 0, W, H), _black);
            GUI.color = Color.white;
            float x = W * 0.3f, y = H * 0.28f, gap = 120f * u;
            Settings.Sensitivity = Slider(0, _sens, x, y, u, Settings.Sensitivity, 0.2f, 3f);
            Settings.Volume = Slider(1, _vol, x, y + gap, u, Settings.Volume, 0f, 1f);
            Settings.Brightness = Slider(2, _bright, x, y + gap * 2f, u, Settings.Brightness, 0f, 1f);
            if (Event.current.type == EventType.MouseUp && _dragging >= 0)
            {
                _dragging = -1;
                Settings.Save();
            }
            Settings.Apply();
            if (Button(_back, x, y + gap * 3.3f, u, false))
            {
                Settings.Save();
                Mode = _settingsReturn;
            }
        }

        private float Slider(int id, Texture2D label, float x, float y, float u, float v, float min, float max)
        {
            if (label != null)
            {
                GUI.color = new Color(Ink.r, Ink.g, Ink.b, 0.85f);
                GUI.DrawTexture(new Rect(x, y - label.height * 0.5f * u * 0.8f, label.width * 0.8f * u, label.height * 0.8f * u), label);
            }
            float sx = x + 240f * u, sw = 520f * u;
            float k = Mathf.InverseLerp(min, max, v);
            GUI.color = new Color(Ink.r, Ink.g, Ink.b, 0.35f);
            GUI.DrawTexture(new Rect(sx, y - 1f * u, sw, 2f * u), _line);
            GUI.color = new Color(Ink.r, Ink.g, Ink.b, 0.9f);
            GUI.DrawTexture(new Rect(sx, y - 1.5f * u, sw * k, 3f * u), _line);
            float ks = 18f * u;
            GUI.DrawTexture(new Rect(sx + sw * k - ks / 2f, y - ks / 2f, ks, ks), _dot);
            GUI.color = Color.white;
            Event e = Event.current;
            var hit = new Rect(sx - 10f * u, y - 22f * u, sw + 20f * u, 44f * u);
            if (e.type == EventType.MouseDown && hit.Contains(e.mousePosition)) _dragging = id;
            if (_dragging == id && (e.type == EventType.MouseDrag || e.type == EventType.MouseDown))
            {
                k = Mathf.Clamp01((e.mousePosition.x - sx) / sw);
                v = Mathf.Lerp(min, max, k);
                e.Use();
            }
            return v;
        }

        /// <summary>A lettering image that brightens under the mouse; returns true when clicked.</summary>
        private bool Button(Texture2D tex, float x, float y, float u, bool centered)
        {
            if (tex == null) return false;
            float w = tex.width * 0.72f * u, h = tex.height * 0.72f * u;
            var r = new Rect(centered ? x - w / 2f : x, y - h / 2f, w, h);
            bool over = r.Contains(Event.current.mousePosition);
            GUI.color = new Color(Ink.r, Ink.g, Ink.b, over ? 1f : 0.5f);
            if (over) r.x += 6f * u;
            GUI.DrawTexture(r, tex);
            GUI.color = Color.white;
            if (over && Event.current.type == EventType.MouseDown && Event.current.button == 0)
            {
                Event.current.Use();
                Sfx.Ui("ui_click", 0.6f);
                return true;
            }
            return false;
        }

        private void DrawDay(float W, float H, float u)
        {
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, W, H), _black);
            Texture2D tex = _days[_day];
            if (tex != null)
            {
                float now = Time.unscaledTime;
                float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((now - _dayStart - 0.3f) / 0.9f));
                a *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((now - _dayEnd) / 0.6f));
                float tw = tex.width * 0.62f * u, th = tex.height * 0.62f * u;
                GUI.color = new Color(Ink.r, Ink.g, Ink.b, a * (0.9f + 0.1f * Mathf.PerlinNoise(now * 2.5f, 3f)));
                GUI.DrawTexture(new Rect(W / 2f - tw / 2f, H / 2f - th / 2f, tw, th), tex);
            }
            GUI.color = Color.white;
        }
    }
}
