using System.IO;
using UnityEditor;
using UnityEngine;

namespace JeongHouse.EditorTools
{
    /// <summary>
    /// Import settings for the recorded sounds (GameTools/make_audio.py): effects mono and decompressed for instant
    /// playback, long ambience loops kept compressed in memory, music streamed (it matters on phones).
    /// </summary>
    internal class AudioImport : AssetPostprocessor
    {
        private void OnPreprocessAudio()
        {
            bool music = assetPath.Contains("/Resources/Music/");
            if (!music && !assetPath.Contains("/Resources/Audio/")) return;
            var ai = (AudioImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            bool longClip = name.StartsWith("amb_") || name.EndsWith("_loop") || name.StartsWith("thunder") || name == "final";
            ai.forceToMono = !music;
            ai.loadInBackground = music;
            AudioImporterSampleSettings s = ai.defaultSampleSettings;
            s.loadType = music ? AudioClipLoadType.Streaming : longClip ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = music ? 0.55f : 0.75f;
            s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            ai.defaultSampleSettings = s;
        }
    }
}
