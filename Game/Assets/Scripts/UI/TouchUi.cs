using System.Collections.Generic;
using UnityEngine;

namespace JeongHouse
{
    /// <summary>
    /// Touch controls on a phone, icons only. A stick appears under the left thumb (push it all the way to run),
    /// dragging anywhere on the right turns the head, and a few round buttons: the hand (take, open, hide, get out),
    /// throw or shoot (hold to draw the bow), put down, crouch, flashlight and pause.
    /// </summary>
    internal class TouchUi : MonoBehaviour
    {
        private enum B
        {
            Hand,
            Fire,
            Drop,
            Crouch,
            Light,
            Pause,
            Shove,
            Count,
        }

        private struct Btn
        {
            public Vector2 C;
            public float R;
            public bool Visible, Lit;
            public float PressedAt;
        }

        private const int StickRole = 100, LookRole = 101;
        private static readonly Btn[] _btn = new Btn[(int)B.Count];
        private static readonly Dictionary<int, int> _roles = new Dictionary<int, int>();
        private static readonly HashSet<int> _alive = new HashSet<int>();
        private static int _stickFinger = -1, _lookFinger = -1;
        private static Vector2 _stickBase, _stickPos, _idleBase;
        private static bool _crouch, _fireHeld;
        private static float _u = 1f;

        private Texture2D _disc, _ring, _knob, _hand, _throw, _shoot, _swing, _gun, _drop, _duck, _light, _pause, _push;
        private static readonly Color Ink = new Color(0.86f, 0.80f, 0.70f);

        private static float StickR => 150f * _u;

        /// <summary>The controls are on screen and read: playing, not paused, walking about or hiding.</summary>
        public static bool Active
        {
            get
            {
                Game g = Game.I;
                Player p = Player.I;
                return Controls.Touch && g != null && g.Now == Game.Phase.Playing && !Game.Paused && p != null &&
                       (p.State == Player.Mode.Normal || p.State == Player.Mode.Hidden);
            }
        }

        // ================================================================ input

        /// <summary>Turns this frame's touches into <see cref="Controls"/>.</summary>
        public static void Read()
        {
            Controls.Move = Controls.Look = Vector2.zero;
            Controls.Interact = Controls.Flashlight = Controls.Drop = Controls.Pause = Controls.FireDown = Controls.Shove = false;
            Layout();
            if (!Active)
            {
                _roles.Clear();
                _stickFinger = _lookFinger = -1;
                _fireHeld = false;
                if (Game.I == null || Game.I.Now != Game.Phase.Playing) _crouch = false;
                Controls.Run = false;
                Controls.Crouch = _crouch;
                Controls.FireHeld = false;
                return;
            }
            float H = Screen.height;
            _alive.Clear();
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch t = Input.GetTouch(i);
                _alive.Add(t.fingerId);
                var g = new Vector2(t.position.x, H - t.position.y);   // GUI space: y down
                switch (t.phase)
                {
                    case TouchPhase.Began:
                        int b = Hit(g);
                        if (b >= 0)
                        {
                            _roles[t.fingerId] = b;
                            Press((B)b);
                        }
                        else if (g.x < Screen.width * 0.42f && _stickFinger < 0)
                        {
                            _roles[t.fingerId] = StickRole;
                            _stickFinger = t.fingerId;
                            _stickBase = ClampBase(g);
                            _stickPos = g;
                        }
                        else if (_lookFinger < 0)
                        {
                            _roles[t.fingerId] = LookRole;
                            _lookFinger = t.fingerId;
                        }
                        break;
                    case TouchPhase.Moved:
                    case TouchPhase.Stationary:
                        if (!_roles.TryGetValue(t.fingerId, out int r)) break;
                        if (r == StickRole) _stickPos = g;
                        else if (r == LookRole) Controls.Look += t.deltaPosition * (120f / H * Settings.Sensitivity);
                        break;
                    case TouchPhase.Ended:
                    case TouchPhase.Canceled:
                        Release(t.fingerId);
                        break;
                }
            }
            // fingers that went away without an end (the app was paused ...)
            if (_roles.Count > _alive.Count)
            {
                var gone = new List<int>();
                foreach (int f in _roles.Keys)
                    if (!_alive.Contains(f)) gone.Add(f);
                foreach (int f in gone) Release(f);
            }
            if (_stickFinger >= 0)
            {
                float R = StickR;
                Vector2 d = _stickPos - _stickBase;
                if (d.magnitude > R)
                {
                    _stickBase = _stickPos - d.normalized * R;   // the stick follows the thumb
                    d = _stickPos - _stickBase;
                }
                Controls.Move = new Vector2(d.x / R, -d.y / R);
            }
            Controls.Run = _stickFinger >= 0 && Controls.Move.magnitude > 0.92f && Controls.Move.y > 0.55f;
            Controls.Crouch = _crouch;
            Controls.FireHeld = _fireHeld;
        }

        private static void Release(int finger)
        {
            if (!_roles.TryGetValue(finger, out int r)) return;
            if (r == (int)B.Fire) _fireHeld = false;
            if (r == StickRole) _stickFinger = -1;
            if (r == LookRole) _lookFinger = -1;
            _roles.Remove(finger);
        }

        private static void Press(B b)
        {
            _btn[(int)b].PressedAt = Time.unscaledTime;
            switch (b)
            {
                case B.Hand:
                    Controls.Interact = true;
                    break;
                case B.Fire:
                    Controls.FireDown = true;
                    _fireHeld = true;
                    break;
                case B.Drop:
                    Controls.Drop = true;
                    break;
                case B.Crouch:
                    _crouch = !_crouch;
                    break;
                case B.Light:
                    Controls.Flashlight = true;
                    break;
                case B.Pause:
                    Controls.Pause = true;
                    break;
                case B.Shove:
                    Controls.Shove = true;
                    break;
            }
        }

        private static int Hit(Vector2 g)
        {
            int best = -1;
            float bd = float.MaxValue;
            for (int i = 0; i < _btn.Length; i++)
            {
                if (!_btn[i].Visible) continue;
                float d = Vector2.Distance(g, _btn[i].C);
                if (d < _btn[i].R * 1.25f && d < bd)
                {
                    bd = d;
                    best = i;
                }
            }
            return best;
        }

        private static Vector2 ClampBase(Vector2 g)
        {
            Rect sa = Screen.safeArea;
            float H = Screen.height, R = StickR;
            float top = H - sa.yMax, bottom = H - sa.yMin;
            return new Vector2(Mathf.Max(g.x, sa.xMin + R + 10f * _u), Mathf.Clamp(g.y, top + R + 10f * _u, bottom - R - 10f * _u));
        }

        /// <summary>Where everything sits: corners of the safe area (clear of notches), sized to the screen height.</summary>
        private static void Layout()
        {
            float H = Screen.height;
            float u = _u = H / 1080f;
            Rect sa = Screen.safeArea;
            float left = sa.xMin, right = sa.xMax, top = H - sa.yMax, bottom = H - sa.yMin;
            Player p = Player.I;
            bool normal = p != null && p.State == Player.Mode.Normal;
            bool hidden = p != null && p.State == Player.Mode.Hidden;
            bool holding = normal && p.Held != null;
            Set(B.Hand, right - 215f * u, bottom - 235f * u, 96f * u, normal || hidden, p != null && (p.HasFocus || hidden));
            Set(B.Fire, right - 440f * u, bottom - 155f * u, 80f * u, holding, _fireHeld);
            Set(B.Drop, right - 455f * u, bottom - 375f * u, 60f * u, holding, false);
            Set(B.Crouch, right - 150f * u, bottom - 480f * u, 64f * u, normal, _crouch);
            Set(B.Light, right - 115f * u, top + 115f * u, 56f * u, normal || hidden, p != null && p.FlashlightOn);
            Set(B.Pause, left + 95f * u, top + 95f * u, 50f * u, true, false);
            // shove: only while a monster is right in front
            Set(B.Shove, right - 300f * u, bottom - 455f * u, 72f * u, normal && p.ShoveTarget() != null, normal && p.CanShove);
            _idleBase = new Vector2(left + 270f * u, bottom - 260f * u);
        }

        private static void Set(B b, float x, float y, float r, bool visible, bool lit)
        {
            _btn[(int)b].C = new Vector2(x, y);
            _btn[(int)b].R = r;
            _btn[(int)b].Visible = visible;
            _btn[(int)b].Lit = lit;
        }

        // ================================================================ drawing

        private void Awake()
        {
            _disc = Disc(96);
            _ring = Icon("ring");
            _knob = Icon("knob");
            _hand = Icon("hand");
            _throw = Icon("throw");
            _shoot = Icon("shoot");
            _swing = Icon("swing");
            _gun = Icon("gun");
            _drop = Icon("drop");
            _duck = Icon("crouch");
            _light = Icon("light");
            _pause = Icon("pause");
            _push = Icon("shove");
        }

        private static Texture2D Icon(string id) => Res.Tex("UI/touch_" + id, false, true);

        private static Texture2D Disc(int s)
        {
            var t = new Texture2D(s, s, TextureFormat.RGBA32, false);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s / 2f, s / 2f)) / (s / 2f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * 24f)));
            }
            t.Apply();
            return t;
        }

        private void OnGUI()
        {
            if (!Active || Event.current.type != EventType.Repaint) return;
            GUI.depth = 1;
            Layout();
            float now = Time.unscaledTime;
            // the stick: faint where it waits, under the thumb when in use (not while hiding)
            Player p = Player.I;
            bool held = _stickFinger >= 0;
            if (p != null && p.State == Player.Mode.Normal)
            {
                Vector2 b = held ? _stickBase : _idleBase;
                float R = StickR;
                Draw(_disc, b, R, new Color(0f, 0f, 0f, held ? 0.22f : 0.1f));
                Draw(_ring != null ? _ring : _disc, b, R, Tint(held ? 0.42f : 0.16f));
                Vector2 k = held ? _stickBase + Vector2.ClampMagnitude(_stickPos - _stickBase, R) : b;
                Draw(_knob != null ? _knob : _disc, k, 62f * _u, Tint(held ? (Controls.Run ? 0.8f : 0.55f) : 0.2f));
            }
            Item heldItem = p != null ? p.Held : null;
            bool bow = heldItem != null && heldItem.GetComponent<Bow>() != null;
            bool gun = heldItem != null && heldItem.GetComponent<Shotgun>() != null;
            bool hammer = heldItem != null && heldItem.GetComponent<Hammer>() != null;
            for (int i = 0; i < _btn.Length; i++)
            {
                Btn btn = _btn[i];
                if (!btn.Visible) continue;
                float flash = Mathf.Clamp01(1f - (now - btn.PressedAt) / 0.18f);
                float a = (btn.Lit ? 0.75f : 0.34f) + flash * 0.25f;
                Draw(_disc, btn.C, btn.R, new Color(0f, 0f, 0f, 0.28f + flash * 0.1f));
                Texture2D icon = (B)i switch
                {
                    B.Hand => _hand,
                    B.Fire => bow ? _shoot : gun ? (_gun != null ? _gun : _shoot) : hammer ? (_swing != null ? _swing : _throw) : _throw,
                    B.Drop => _drop,
                    B.Crouch => _duck,
                    B.Light => _light,
                    B.Shove => _push,
                    _ => _pause,
                };
                if (icon != null) Draw(icon, btn.C, btn.R * 0.82f, Tint(a));
                else Draw(_disc, btn.C, btn.R * 0.35f, Tint(a));
            }
            GUI.color = Color.white;
        }

        private static Color Tint(float a) => new Color(Ink.r, Ink.g, Ink.b, a);

        private static void Draw(Texture2D tex, Vector2 c, float r, Color col)
        {
            if (tex == null) return;
            GUI.color = col;
            GUI.DrawTexture(new Rect(c.x - r, c.y - r, r * 2f, r * 2f), tex);
        }
    }
}
