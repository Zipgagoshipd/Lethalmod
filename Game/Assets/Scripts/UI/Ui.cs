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
        private Texture2D _dot, _black, _tally, _line;
        private Texture2D _title, _start, _settings, _quit, _resume, _toTitle, _back, _sens, _vol, _bright;
        private float _fadeFrom, _fadeTo, _fadeT, _fadeDur = 1f;
        private int _tallyDays;
        private bool _tallyCross, _tallyOn;
        private float _tallyStart;
        private float _titleShown;
        private static readonly Color Ink = new Color(0.86f, 0.80f, 0.70f);
        private int _dragging = -1;

        private void Awake()
        {
            _dot = Dot(32);
            _black = Solid(Color.black);
            _line = Solid(Color.white);
            _tally = Res.Tex("Tex/decal_tally_a", false, true);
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

        public void ShowTally(int days, bool cross)
        {
            _tallyDays = days;
            _tallyCross = cross;
            _tallyOn = true;
            _tallyStart = Time.unscaledTime;
        }

        public void HideTally() => _tallyOn = false;

        private void Update()
        {
            _fadeT += Time.unscaledDeltaTime;
            PostFx.Fade = Mathf.Lerp(_fadeFrom, _fadeTo, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_fadeT / _fadeDur)));
            if (_tallyOn)
            {
                // a scratch for every new mark as it appears
                float t = Time.unscaledTime - _tallyStart;
                int shown = Mathf.Min(_tallyDays, Mathf.FloorToInt((t - 0.6f) / 0.55f) + 1);
                if (shown > _scratched && shown >= 1)
                {
                    _scratched = shown;
                    if (shown == _tallyDays) Sfx.Ui("scratch", 0.9f);
                }
            }
            else _scratched = 0;
        }

        private int _scratched;

        private void OnGUI()
        {
            float W = UnityEngine.Screen.width, H = UnityEngine.Screen.height;
            float u = H / 1080f;
            GUI.depth = 0;
            if (_tallyOn) DrawTally(W, H, u);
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
        }

        private void DrawHud(float W, float H, float u)
        {
            Player p = Player.I;
            if (p == null || p.State != Player.Mode.Normal || Game.I.Now != Game.Phase.Playing) return;
            float s = (p.HasFocus ? 9f : 5f) * u;
            GUI.color = new Color(1f, 0.96f, 0.9f, p.HasFocus ? 0.7f : 0.22f);
            GUI.DrawTexture(new Rect(W / 2 - s / 2, H / 2 - s / 2, s, s), _dot);
            GUI.color = Color.white;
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

        private void DrawTally(float W, float H, float u)
        {
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, W, H), _black);
            if (_tally == null)
            {
                GUI.color = Color.white;
                return;
            }
            float t = Time.unscaledTime - _tallyStart;
            float cw = 120f * u, ch = 240f * u;
            float total = cw * 4.2f;
            float x0 = W / 2f - total / 2f, y0 = H / 2f - ch / 2f;
            int shown = Mathf.Min(_tallyDays, Mathf.FloorToInt((t - 0.6f) / 0.55f) + 1);
            for (int k = 0; k < shown; k++)
            {
                float a = Mathf.Clamp01((t - 0.6f - k * 0.55f) / 0.25f);
                GUI.color = new Color(Ink.r, Ink.g, Ink.b, a * 0.9f);
                var src = new Rect(k / 5f, 0f, 1f / 5f, 1f);
                float x = k < 4 ? x0 + k * cw * 0.8f : x0;
                float w = k < 4 ? cw : cw * 4.2f;
                GUI.DrawTextureWithTexCoords(new Rect(x, y0, w, ch), _tally, src);
            }
            GUI.color = Color.white;
        }
    }
}
