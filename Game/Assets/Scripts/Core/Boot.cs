using UnityEngine;
using UnityEngine.SceneManagement;

namespace JeongHouse
{
    /// <summary>
    /// Starts the game in whatever scene is open: removes the scene's default camera and light and builds
    /// everything from code. Runs again after every scene (re)load (new game / back to the title).
    /// </summary>
    internal static class Boot
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Start();
        }

        private static void OnSceneLoaded(Scene s, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) Start();
        }

        private static void Start()
        {
            if (Object.FindObjectOfType<Game>() != null) return;
            foreach (Camera c in Object.FindObjectsOfType<Camera>()) Object.Destroy(c.gameObject);
            foreach (Light l in Object.FindObjectsOfType<Light>()) Object.Destroy(l.gameObject);
            AudioListener.pause = false;
            Time.timeScale = 1f;
            Game.Paused = false;
            new GameObject("Game").AddComponent<Game>();
        }
    }

    internal static class Settings
    {
        public static float Sensitivity = 1f, Volume = 0.85f, Brightness = 0.5f;

        public static void Load()
        {
            Sensitivity = PlayerPrefs.GetFloat("jh_sens", 1f);
            Volume = PlayerPrefs.GetFloat("jh_vol", 0.85f);
            Brightness = PlayerPrefs.GetFloat("jh_bright", 0.5f);
            Apply();
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat("jh_sens", Sensitivity);
            PlayerPrefs.SetFloat("jh_vol", Volume);
            PlayerPrefs.SetFloat("jh_bright", Brightness);
            PlayerPrefs.Save();
            Apply();
        }

        public static void Apply()
        {
            AudioListener.volume = Volume;
        }
    }
}
