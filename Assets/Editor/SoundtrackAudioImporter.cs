using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public sealed class SoundtrackAudioImporter : AssetPostprocessor
    {
        private const string SoundtrackFolder = "Assets/Resources/";
        private static readonly string[] SoundtrackNames = GameplayMusicPlayer.DefaultSoundtrackNames;

        public override uint GetVersion() => 1;

        private void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(SoundtrackFolder, StringComparison.Ordinal) ||
                assetPath.IndexOf('/', SoundtrackFolder.Length) >= 0 ||
                Array.IndexOf(SoundtrackNames, Path.GetFileNameWithoutExtension(assetPath)) < 0)
                return;

            var importer = (AudioImporter)assetImporter;
            var settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.Streaming;
            settings.preloadAudioData = false;
            importer.defaultSampleSettings = settings;
            importer.loadInBackground = true;
        }
    }
}
