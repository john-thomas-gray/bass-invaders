using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace CandyCruisers.Editor
{
    // Unity's Aseprite package supplies the general importer. Watch saves made while the
    // Editor is in the background too, and refresh the game's existing Bumbus exports.
    [InitializeOnLoad]
    public sealed class AsepriteArtAutoImport : AssetPostprocessor, IPreprocessBuildWithReport
    {
        private const string Source = "Assets/Art/Bumbus.aseprite";
        private const string Frames = "Assets/Resources/BumbusShooting/Frames.json";
        private static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, DateTime> Saves = new Dictionary<string, DateTime>();
        private static FileSystemWatcher watcher;
        private static Task<ExportResult> export;
        internal static bool IsExporting => export != null;
        private static bool pending = true;
        private static string candidate, failed;
        private static double stableAfter;
        [Serializable] private sealed class Stamp { public string sourceSha256; }
        private sealed class ExportResult { public bool success; public string message, hash; }
        public int callbackOrder => 0;

        static AsepriteArtAutoImport()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            string folder = Path.Combine(Root, "Assets/Art");
            if (Directory.Exists(folder))
            {
                watcher = new FileSystemWatcher(folder)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                    EnableRaisingEvents = true
                };
                watcher.Changed += Saved;
                watcher.Created += Saved;
                watcher.Renamed += Saved;
            }
            EditorApplication.update += Poll;
            AssemblyReloadEvents.beforeAssemblyReload += Dispose;
            EditorApplication.quitting += Dispose;
        }

        private static void Dispose() { watcher?.Dispose(); watcher = null; }
        private static void Saved(object sender, FileSystemEventArgs change)
        {
            string extension = Path.GetExtension(change.FullPath);
            if (!extension.Equals(".aseprite", StringComparison.OrdinalIgnoreCase) &&
                !extension.Equals(".ase", StringComparison.OrdinalIgnoreCase)) return;
            lock (Gate) Saves[change.FullPath] = DateTime.UtcNow;
        }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] oldPaths)
        {
            if (imported.Contains(Source) || moved.Contains(Source)) pending = true;
        }

        private static string HashSource() => Hash(File.ReadAllBytes(Path.Combine(Root, Source)));
        private static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
        private static string GeneratedHash()
        {
            string path = Path.Combine(Root, Frames);
            return File.Exists(path) ? JsonUtility.FromJson<Stamp>(File.ReadAllText(path))?.sourceSha256 : null;
        }

        private static void Poll()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            string[] ready;
            lock (Gate)
            {
                ready = Saves.Where(save => (DateTime.UtcNow - save.Value).TotalSeconds >= .75)
                    .Select(save => save.Key).ToArray();
                foreach (var path in ready) Saves.Remove(path);
            }
            foreach (var path in ready)
                if (File.Exists(path)) AssetDatabase.ImportAsset(path.Substring(Root.Length + 1).Replace('\\', '/'),
                    ImportAssetOptions.ForceUpdate);
            if (export != null)
            {
                if (!export.IsCompleted) return;
                Finish(export.GetAwaiter().GetResult());
                export = null;
                pending = true;
            }
            if (!pending || !File.Exists(Path.Combine(Root, Source))) return;
            try
            {
                string hash = HashSource();
                if (hash == GeneratedHash() || hash == failed) { pending = false; return; }
                if (candidate != hash) { candidate = hash; stableAfter = EditorApplication.timeSinceStartup + .75; return; }
                if (EditorApplication.timeSinceStartup < stableAfter) return;
                pending = false;
                export = Task.Run(() => RunExporter(hash));
            }
            catch (IOException) { } // Aseprite may still be replacing the saved file.
        }

        private static ExportResult RunExporter(string hash)
        {
            try
            {
                string python = new[] { "/opt/homebrew/bin/python3", "/usr/local/bin/python3", "/usr/bin/python3" }
                    .FirstOrDefault(File.Exists) ?? "python3";
                using var process = new Process { StartInfo = new ProcessStartInfo
                {
                    FileName = python,
                    Arguments = "\"" + Path.Combine(Root, "tools/export_bumbus_shooting.py").Replace("\"", "\\\"") + "\"",
                    WorkingDirectory = Root,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }};
                process.Start();
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(15000))
                {
                    process.Kill();
                    return new ExportResult { hash = hash, message = "Bumbus export timed out." };
                }
                return new ExportResult { hash = hash, success = process.ExitCode == 0,
                    message = output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult() };
            }
            catch (Exception error)
            {
                return new ExportResult { hash = hash, message = "Bumbus export needs Python 3. " + error.Message };
            }
        }

        private static void Finish(ExportResult result)
        {
            if (!result.success)
            {
                failed = result.hash;
                Debug.LogError("Aseprite auto import could not regenerate Bumbus shooting sprites. " + result.message);
                return;
            }
            failed = null;
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            PlayerShootingAnimation.ReloadArtwork();
            Debug.Log("Aseprite auto import updated Bumbus shooting sprites.");
        }

        [MenuItem("Candy Cruisers/Art/Rebuild Bumbus Shooting Sprites")]
        public static void RebuildBumbus()
        {
            if (export != null) { Finish(export.GetAwaiter().GetResult()); export = null; }
            var result = RunExporter(HashSource());
            Finish(result);
            if (!result.success) throw new BuildFailedException(result.message);
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (export != null || File.Exists(Path.Combine(Root, Source)) && HashSource() != GeneratedHash()) RebuildBumbus();
        }
    }
}
