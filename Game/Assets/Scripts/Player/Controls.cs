using UnityEngine;

namespace JeongHouse
{
    /// <summary>
    /// What the player wants this frame: from the keyboard and mouse, or on a phone from the touch controls (TouchUi).
    /// Everything that reads it calls <see cref="Poll"/> first; the input is gathered once per frame.
    /// </summary>
    internal static class Controls
    {
        /// <summary>x: right, y: forward. Length at most 1 (a touch stick can be half way).</summary>
        public static Vector2 Move;
        /// <summary>Degrees to turn this frame: x to the right, y up.</summary>
        public static Vector2 Look;
        public static bool Run, Crouch;
        /// <summary>Pressed this frame. (F is the flashlight, or a shove when a monster is right in front; Shove is the
        /// phone's own shove button.)</summary>
        public static bool Interact, Flashlight, Drop, Pause, FireDown, Shove;
        /// <summary>Held down (drawing the bow).</summary>
        public static bool FireHeld;

        private static int _frame = -1;

        public static bool Touch => Platform.Mobile;

        public static void Poll()
        {
            if (_frame == Time.frameCount) return;
            _frame = Time.frameCount;
            if (Touch)
            {
                TouchUi.Read();
                Pause |= Input.GetKeyDown(KeyCode.Escape);   // the phone's back button
                return;
            }
            float s = 2.2f * Settings.Sensitivity;
            Look = new Vector2(Input.GetAxisRaw("Mouse X") * s, Input.GetAxisRaw("Mouse Y") * s);
            var m = new Vector2((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
                (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
            Move = m.sqrMagnitude > 1f ? m.normalized : m;
            Run = Input.GetKey(KeyCode.LeftShift);
            Crouch = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
            Interact = Input.GetKeyDown(KeyCode.E);
            Flashlight = Input.GetKeyDown(KeyCode.F);
            Shove = false;
            Drop = Input.GetKeyDown(KeyCode.Q) || Input.GetMouseButtonDown(1);
            Pause = Input.GetKeyDown(KeyCode.Escape);
            FireDown = Input.GetMouseButtonDown(0);
            FireHeld = Input.GetMouseButton(0);
        }

        /// <summary>Getting out of a hiding place: E (or space), or the hand button.</summary>
        public static bool Leave => Interact || !Touch && Input.GetKeyDown(KeyCode.Space);
    }
}
