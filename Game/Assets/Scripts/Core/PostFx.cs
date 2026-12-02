using UnityEngine;

namespace JeongHouse
{
    /// <summary>Camera image effect (Resources/Shaders/JHPost.shader).</summary>
    [RequireComponent(typeof(Camera))]
    internal class PostFx : MonoBehaviour
    {
        private Material _mat;
        public static float Fade;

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
            float exposure = Mathf.Lerp(0.75f, 2.1f, Settings.Brightness);
            _mat.SetFloat("_Exposure", exposure);
            _mat.SetFloat("_Grain", 0.085f);
            _mat.SetFloat("_Vignette", 0.15f);
            _mat.SetFloat("_Aberration", 0.0018f);
            _mat.SetFloat("_Pain", p != null ? p.Pain : 0f);
            _mat.SetFloat("_Hurt", p != null ? p.HurtFlash * 0.7f : 0f);
            _mat.SetFloat("_Dizzy", p != null ? p.Dizziness : 0f);
            _mat.SetFloat("_Fear", p != null ? p.Fear : 0f);
            _mat.SetFloat("_Fade", Fade);
            _mat.SetFloat("_T", Time.unscaledTime % 1000f);
            Graphics.Blit(src, dst, _mat);
        }
    }
}
