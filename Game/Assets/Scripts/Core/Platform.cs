using UnityEngine;

namespace JeongHouse
{
    /// <summary>
    /// Phones and tablets: touch controls, a lower render resolution, cheaper shadows, smaller textures.
    /// (The Device Simulator in the Unity editor counts as a phone, so the touch controls can be tried there.)
    /// </summary>
    internal static class Platform
    {
        public static bool Mobile => Application.isMobilePlatform;

        /// <summary>Lamps cast shadows. On phones only the flashlight and the moon do.</summary>
        public static bool LampShadows => !Mobile;

        /// <summary>Textures bigger than this are halved on load on phones.</summary>
        public const int MobileMaxTexture = 512;

        /// <summary>Phones with little memory also keep colour textures compressed (slower to load).</summary>
        public static bool CompressTextures => Mobile && SystemInfo.systemMemorySize > 0 && SystemInfo.systemMemorySize < 6000;

        public static void Setup()
        {
            if (!Mobile) return;
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            QualitySettings.shadowDistance = 14f;
            QualitySettings.shadowResolution = ShadowResolution.Medium;
            QualitySettings.shadowCascades = 1;
            QualitySettings.pixelLightCount = 4;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
            QualitySettings.antiAliasing = 0;
            QualitySettings.softParticles = false;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            // a phone has far more pixels than it can light: draw about 720 lines and let the panel scale them up
            int w = Screen.width, h = Screen.height;
            float k = Mathf.Min(1f, 720f / Mathf.Max(1, Mathf.Min(w, h)));
            if (k < 0.98f) Screen.SetResolution(Mathf.RoundToInt(w * k), Mathf.RoundToInt(h * k), FullScreenMode.FullScreenWindow);
        }

        /// <summary>A texture loaded on a phone: halved while it is bigger than <paramref name="max"/> (on the GPU).</summary>
        public static Texture2D Shrink(Texture2D src, bool linear, int max)
        {
            if (!Mobile || src == null || Mathf.Max(src.width, src.height) <= max) return src;
            int w = src.width, h = src.height;
            while (Mathf.Max(w, h) > max)
            {
                w = Mathf.Max(4, w / 2);
                h = Mathf.Max(4, h / 2);
            }
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32,
                linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            FilterMode fm = src.filterMode;
            src.filterMode = FilterMode.Trilinear;
            Graphics.Blit(src, rt);
            src.filterMode = fm;
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear) { name = src.name };
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Object.Destroy(src);
            return t;
        }
    }
}
