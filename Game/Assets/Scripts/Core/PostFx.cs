using UnityEngine;

namespace JeongHouse
{
    /// <summary>Camera image effect (Resources/Shaders/JHPost.shader).</summary>
    [RequireComponent(typeof(Camera))]
    internal class PostFx : MonoBehaviour
    {
        private Material _mat;
        public static float Fade;
        /// <summary>0 .. 1 while the player dies: the colour drains, the view closes in, the light goes.</summary>
        public static float Death;
        private float _pulse;

        private void Start()
        {
            Shader s = Shader.Find("Hidden/JeongHouse/Post");
            if (s == null) s = Resources.Load<Shader>("Shaders/JHPost");
            if (s != null && s.isSupported) _mat = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
            else Debug.LogWarning("Post effect shader missing; running without it.");
        }

        private void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (_mat == null)
            {
                Graphics.Blit(src, dst);
                return;
            }
            Player p = Player.I;
            // the first build's exposure + 5% (what the player asked for)
            float exposure = Mathf.Lerp(0.75f, 2.1f, Settings.Brightness) * 1.05f;
            _mat.SetFloat("_Exposure", exposure);
            _mat.SetFloat("_Grain", 0.045f);
            _mat.SetFloat("_Vignette", 0.15f);
            _mat.SetFloat("_Aberration", 0.0018f);
            _mat.SetFloat("_Pain", p != null ? p.Pain : 0f);
            _mat.SetFloat("_Hurt", p != null ? p.HurtFlash * 0.7f : 0f);
            _mat.SetFloat("_Dizzy", p != null ? p.Dizziness : 0f);
            _mat.SetFloat("_Fear", p != null ? p.Fear : 0f);
            _mat.SetFloat("_Fade", Fade);
            _mat.SetFloat("_Death", Death);
            // the red edge pulses with the heart: the phase is integrated here so a changing rate never jumps
            float rate = (6f + (p != null ? p.Fear : 0f) * 4f) * (1f - Death * 0.7f);
            _pulse = (_pulse + Time.unscaledDeltaTime * rate) % (Mathf.PI * 2f);
            _mat.SetFloat("_Pulse", _pulse);
            _mat.SetFloat("_T", Time.unscaledTime % 1000f);
            Graphics.Blit(src, dst, _mat);
        }
    }
}
