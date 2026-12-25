using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Aseprite;
using UnityEngine;

namespace CandyCruisers.Editor
{
    [InitializeOnLoad]
    public static class AsepriteAutoImportChecks
    {
        private const string Source = "Assets/Art/Bumbus.aseprite";
        private const string Metadata = "Assets/Resources/BumbusShooting/Frames.json";
        [Serializable] private sealed class Clip { public string sourceSha256; public Pose[] frames; }
        [Serializable] private sealed class Pose { public float duration; }
        private static byte[] original, changed;
        private static string folder, animated, single, originalHash, changedHash, guid, bodyGuid;
        private static float originalLength, expectedDuration;
        private static double began;
        private static int stage;
        private static bool running;
        private static bool playCheck;
        private static float originalFlutter;
        private const string PlayPending = "CandyCruisers.AsepriteImportPlayCheck";
        static AsepriteAutoImportChecks() => EditorApplication.update += Poll;

        public static void RunInPlayMode()
        {
            AsepriteArtAutoImport.RebuildBumbus();
            EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            SessionState.SetBool(PlayPending, true);
            EditorApplication.EnterPlaymode();
        }

        public static void Run()
        {
            original = File.ReadAllBytes(Source);
            originalHash = Hash(original);
            bodyGuid = AssetDatabase.AssetPathToGUID("Assets/Resources/BumbusShooting/Shot1_0.png");
            folder = "Assets/Art/AutoImportCheck_" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(folder + "/Nested");
            animated = folder + "/Nested/Animated.ase";
            single = folder + "/Single.aseprite";
            File.WriteAllBytes(animated, original);
            File.Copy("Assets/Art/Bumbus16.aseprite", single);
            running = true;
            began = EditorApplication.timeSinceStartup;
        }

        private static void Poll()
        {
            if (SessionState.GetBool(PlayPending, false) && EditorApplication.isPlaying)
            {
                SessionState.SetBool(PlayPending, false);
                playCheck = true;
                originalFlutter = JsonUtility.FromJson<Clip>(File.ReadAllText(Metadata)).frames[^2].duration;
                Run();
            }
            if (!running || EditorApplication.isUpdating || EditorApplication.isCompiling) return;
            try
            {
                if (EditorApplication.timeSinceStartup - began > 45) throw new Exception("Automatic import timed out at stage " + stage);
                if (stage == 0)
                {
                    if (!(AssetImporter.GetAtPath(animated) is AsepriteImporter) ||
                        !(AssetImporter.GetAtPath(single) is AsepriteImporter)) return;
                    Require(AssetDatabase.LoadAllAssetsAtPath(single).OfType<Sprite>().Any(), "A new .aseprite file imports as sprites");
                    var assets = AssetDatabase.LoadAllAssetsAtPath(animated);
                    Require(assets.OfType<Sprite>().Any() && assets.OfType<AnimationClip>().Any(),
                        "A nested .ase file imports sprites and animation clips");
                    guid = AssetDatabase.AssetPathToGUID(animated);
                    originalLength = assets.OfType<AnimationClip>().Sum(clip => clip.length);
                    if (playCheck)
                    {
                        var player = GameObject.Find("Player").GetComponent<PlayerMovement>();
                        player.GetComponent<PlayerArtwork>().Apply(PlayerArtwork.Style.Bumbus32);
                        player.Tongue.TryFire(EnemyColor.Green, 14);
                        player.Tongue.Tick(2.5f / 14);
                        player.GetComponent<PlayerShootingAnimation>().Tick(0);
                    }
                    var resaved = (byte[])original.Clone();
                    SetDuration(resaved, 128, GetDuration(resaved, 128) + 100);
                    File.WriteAllBytes(animated, resaved);
                    changed = (byte[])original.Clone();
                    int offset = 128 + BitConverter.ToInt32(changed, 128);
                    expectedDuration = (GetDuration(changed, offset) + 100) / 1000f;
                    while (offset < changed.Length)
                    {
                        SetDuration(changed, offset, GetDuration(changed, offset) + 100);
                        offset += BitConverter.ToInt32(changed, offset);
                    }
                    changedHash = Hash(changed);
                    File.WriteAllBytes(Source, changed);
                    stage++;
                }
                else if (stage == 1)
                {
                    if (AsepriteArtAutoImport.IsExporting) return;
                    var clip = JsonUtility.FromJson<Clip>(File.ReadAllText(Metadata));
                    if (clip.sourceSha256 != changedHash) return;
                    if (AssetDatabase.LoadAllAssetsAtPath(animated).OfType<AnimationClip>().Sum(c => c.length) <= originalLength) return;
                    Require(AssetDatabase.AssetPathToGUID(animated) == guid, "Saving preserves imported asset references");
                    Require(Mathf.Abs(clip.frames[0].duration - expectedDuration) < .0001f,
                        "Saving Bumbus automatically rebuilds shooting metadata");
                    Require(AssetDatabase.AssetPathToGUID("Assets/Resources/BumbusShooting/Shot1_0.png") == bodyGuid,
                        "Shooting exports preserve sprite references");
                    if (playCheck)
                    {
                        var player = GameObject.Find("Player").GetComponent<PlayerMovement>();
                        UnityEngine.Object.FindFirstObjectByType<GameSession>().Resume();
                        player.GetComponent<PlayerArtwork>().Apply(PlayerArtwork.Style.Bumbus32);
                        player.Tongue.Cancel();
                        player.Tongue.TryFire(EnemyColor.Green, 14);
                        player.Tongue.Tick(2.5f / 14);
                        var animation = player.GetComponent<PlayerShootingAnimation>();
                        animation.Tick(0);
                        animation.Tick(originalFlutter + .02f);
                        Require(animation.FrameIndex == 3, "Play mode uses the edited flutter duration without restarting, frame=" + animation.FrameIndex);
                        player.Tongue.Cancel();
                    }
                    File.WriteAllBytes(Source, original);
                    stage++;
                }
                else if (stage == 2)
                {
                    if (JsonUtility.FromJson<Clip>(File.ReadAllText(Metadata)).sourceSha256 != originalHash) return;
                    Require(File.ReadAllBytes(Source).SequenceEqual(original), "The fixture restores the original source");
                    Debug.Log("Aseprite automatic import checks passed: new files, nested .ase files, save detection, animation updates, Bumbus regeneration and stable references. Live Play mode=" + playCheck);
                    Finish(0);
                }
            }
            catch (Exception error) { Debug.LogException(error); Finish(1); }
        }

        private static void Finish(int code)
        {
            running = false;
            if (original != null && !File.ReadAllBytes(Source).SequenceEqual(original))
            {
                File.WriteAllBytes(Source, original);
                AsepriteArtAutoImport.RebuildBumbus();
            }
            if (folder != null) AssetDatabase.DeleteAsset(folder);
            EditorApplication.Exit(code);
        }
        private static int GetDuration(byte[] bytes, int frame) => BitConverter.ToUInt16(bytes, frame + 8);
        private static void SetDuration(byte[] bytes, int frame, int value)
        { bytes[frame + 8] = (byte)value; bytes[frame + 9] = (byte)(value >> 8); }
        private static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
        private static void Require(bool ok, string message)
        { if (!ok) throw new Exception("Aseprite auto import check failed: " + message); }
    }
}
