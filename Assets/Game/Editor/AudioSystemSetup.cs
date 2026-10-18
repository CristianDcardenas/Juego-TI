using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using JuegoTI.Audio;
using JuegoTI.Combat;
using JuegoTI.Enemies;
using JuegoTI.Game;
using JuegoTI.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace JuegoTI.EditorTools
{
    /// <summary>
    /// One-shot installer for the audio feature. It creates the cue library and puts the audio components on the
    /// four existing prefabs. It edits NO scene file, adds no AudioListener, and changes no gameplay serialized
    /// value other than the components it owns.
    /// </summary>
    public static class AudioSystemSetup
    {
        private const string Dir = ".Aura/Automation/Audio";
        private const string LibraryFolder = "Assets/Game/Config";
        private const string LibraryPath = LibraryFolder + "/GameAudioLibrary.asset";
        private const string PlayerPrefab = "Assets/Game/Prefabs/Player/Player.prefab";
        private const string PickupPrefab = "Assets/Game/Prefabs/Pickups/AmmoPickup.prefab";
        private static readonly string[] EnemyPrefabs =
        {
            "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab",
            "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab"
        };

        [MenuItem("Tools/JuegoTI/Install Audio System")]
        public static void InstallFromMenu()
        {
            var report = new StringBuilder();
            report.AppendLine("IMMERSIVE SPATIAL AUDIO - INSTALL");
            report.AppendLine("unity " + Application.unityVersion);

            GameAudioLibrary library = EnsureLibrary(report);
            if (library == null) { Finish(report, "library creation failed"); return; }

            InstallPlayerPrefab(library, report);
            foreach (string path in EnemyPrefabs) InstallEnemyPrefab(library, path, report);
            InstallPickupPrefab(library, report);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            VerifyInstall(report);
            Finish(report, "install complete");
        }

        // =========================================================================================
        // Library
        // =========================================================================================

        private static GameAudioLibrary EnsureLibrary(StringBuilder report)
        {
            if (!AssetDatabase.IsValidFolder(LibraryFolder))
            {
                Directory.CreateDirectory(Path.GetFullPath(LibraryFolder));
                AssetDatabase.Refresh();
            }

            var library = AssetDatabase.LoadAssetAtPath<GameAudioLibrary>(LibraryPath);
            bool created = library == null;
            if (created)
            {
                library = ScriptableObject.CreateInstance<GameAudioLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            AudioCue[] cues = BuildCues();
            library.Configure(.85f, .80f, .75f, .85f, .70f, .45f, cues);
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();

            report.AppendLine((created ? "created " : "updated ") + LibraryPath +
                              " with " + cues.Length + " cues, playable=" + library.PlayableCueCount);
            report.AppendLine(string.Format("  gains master={0:F2} weapons={1:F2} enemies={2:F2} player={3:F2} interactions={4:F2} ambience={5:F2}",
                library.MasterGain, GainOf(library, AudioGroup.Weapons), GainOf(library, AudioGroup.Enemies),
                GainOf(library, AudioGroup.PlayerFeedback), GainOf(library, AudioGroup.Interactions),
                GainOf(library, AudioGroup.Ambience)));
            return library;
        }

        /// <summary>Separates one group's own gain from the master multiply the library returns.</summary>
        private static float GainOf(GameAudioLibrary library, AudioGroup group)
        {
            float master = Mathf.Max(.0001f, library.MasterGain);
            return library.GainFor(group) / master;
        }

        private static AudioCue[] BuildCues()
        {
            var cues = new AudioCue[13];
            int i = 0;

            cues[i] = Cue(GameAudioLibrary.WeaponShot, .90f, new Vector2(.95f, 1.05f), 4f, 60f,
                AudioRolloffMode.Logarithmic, .80f, AudioSynth.Gunshot, 3);
            cues[++i] = Cue(GameAudioLibrary.WeaponReloadStart, .60f, new Vector2(.95f, 1.05f), 3f, 25f,
                AudioRolloffMode.Logarithmic, .55f, AudioSynth.ReloadStart, 2);
            cues[++i] = Cue(GameAudioLibrary.WeaponReloadComplete, .62f, new Vector2(.97f, 1.03f), 3f, 25f,
                AudioRolloffMode.Logarithmic, .55f, AudioSynth.ReloadComplete, 2);

            cues[++i] = Cue(GameAudioLibrary.EnemyAttack, .85f, new Vector2(.90f, 1.10f), 3f, 45f,
                AudioRolloffMode.Logarithmic, 1f, AudioSynth.EnemyAttack, 3);
            cues[++i] = Cue(GameAudioLibrary.EnemyFootstep, .50f, new Vector2(.85f, 1.15f), 2f, 28f,
                AudioRolloffMode.Logarithmic, 1f, AudioSynth.EnemyFootstep, 3);
            cues[++i] = Cue(GameAudioLibrary.EnemyHurt, .80f, new Vector2(.92f, 1.08f), 3f, 40f,
                AudioRolloffMode.Logarithmic, 1f, AudioSynth.EnemyHurt, 2);
            cues[++i] = Cue(GameAudioLibrary.EnemyDeath, .90f, new Vector2(.92f, 1.06f), 4f, 55f,
                AudioRolloffMode.Logarithmic, 1f, AudioSynth.EnemyDeath, 2);

            cues[++i] = Cue(GameAudioLibrary.PlayerHurt, .80f, new Vector2(.95f, 1.05f), 2f, 12f,
                AudioRolloffMode.Linear, .25f, AudioSynth.PlayerHurt, 2);
            cues[++i] = Cue(GameAudioLibrary.PlayerDeath, .90f, new Vector2(.98f, 1.02f), 2f, 15f,
                AudioRolloffMode.Linear, .30f, AudioSynth.PlayerDeath, 1);

            cues[++i] = Cue(GameAudioLibrary.PickupAmmo, .80f, new Vector2(.96f, 1.08f), 3f, 30f,
                AudioRolloffMode.Logarithmic, .90f, AudioSynth.AmmoPickup, 2);
            cues[++i] = Cue(GameAudioLibrary.PortalUnlock, .85f, new Vector2(.98f, 1.02f), 6f, 70f,
                AudioRolloffMode.Logarithmic, 1f, AudioSynth.PortalUnlock, 1);

            cues[++i] = Cue(GameAudioLibrary.AmbienceDay, .55f, Vector2.one, 1f, 500f,
                AudioRolloffMode.Linear, 0f, AudioSynth.AmbienceDay, 1, true);
            cues[++i] = Cue(GameAudioLibrary.AmbienceNight, .55f, Vector2.one, 1f, 500f,
                AudioRolloffMode.Linear, 0f, AudioSynth.AmbienceNight, 1, true);

            return cues;
        }

        private static AudioCue Cue(string id, float volume, Vector2 pitch, float near, float far,
            AudioRolloffMode rolloff, float spatialBlend, AudioSynth synth, int variants, bool loop = false)
        {
            var cue = new AudioCue();
            cue.Configure(id, volume, pitch, near, far, rolloff, spatialBlend, synth, variants, loop);
            return cue;
        }

        // =========================================================================================
        // Prefabs
        // =========================================================================================

        private static void InstallPlayerPrefab(GameAudioLibrary library, StringBuilder report)
        {
            if (!File.Exists(PlayerPrefab)) { report.AppendLine("MISSING " + PlayerPrefab); return; }

            EditPrefab(PlayerPrefab, root =>
            {
                var director = root.GetComponentInChildren<GameAudioDirector>(true);
                Transform rigTransform;
                if (director == null)
                {
                    // A child, so the player's own transform/scale and every existing child stay untouched.
                    rigTransform = root.transform.Find("AudioRig");
                    if (rigTransform == null)
                    {
                        var rig = new GameObject("AudioRig");
                        rigTransform = rig.transform;
                        rigTransform.SetParent(root.transform, false);
                        rigTransform.localPosition = Vector3.zero;
                        rigTransform.localRotation = Quaternion.identity;
                        rigTransform.localScale = Vector3.one;
                    }
                    director = rigTransform.gameObject.AddComponent<GameAudioDirector>();
                }
                else
                {
                    rigTransform = director.transform;
                }

                director.Configure(library);

                var weapon = root.GetComponent<HitscanWeapon>();
                var health = root.GetComponent<PlayerHealth>();
                Transform muzzle = FindDeep(root.transform, "MuzzleFlash");

                var rigObject = rigTransform.gameObject;
                var weaponAudio = EnsureComponent<WeaponAudio>(rigObject);
                weaponAudio.Configure(weapon, muzzle, director);

                var feedback = EnsureComponent<PlayerFeedbackAudio>(rigObject);
                feedback.Configure(health, director);

                var ambience = EnsureComponent<AmbienceAudio>(rigObject);
                ambience.Configure(director, null);      // the day/night cycle lives in the scene and is found at runtime

                var portal = EnsureComponent<PortalAudio>(rigObject);
                portal.Configure(null, director);        // the portal lives in the scene and is found at runtime

                report.AppendLine("player prefab: AudioRig at '" + PathOf(root.transform, rigTransform) + "'" +
                                  " director+weaponAudio+playerFeedback+ambience+portal" +
                                  " weapon=" + (weapon != null) + " health=" + (health != null) +
                                  " muzzle=" + (muzzle != null ? PathOf(root.transform, muzzle) : "<none>"));
            });
        }

        private static void InstallEnemyPrefab(GameAudioLibrary library, string path, StringBuilder report)
        {
            if (!File.Exists(path)) { report.AppendLine("MISSING " + path); return; }

            EditPrefab(path, root =>
            {
                var controller = root.GetComponent<EnemyController>();
                var health = root.GetComponent<EnemyHealth>();
                var enemyAudio = EnsureComponent<EnemyAudio>(root);
                enemyAudio.Configure(controller, health, null);   // resolved to the player's director at runtime
                report.AppendLine(Path.GetFileName(path) + ": EnemyAudio controller=" + (controller != null) +
                                  " health=" + (health != null));
            });
        }

        private static void InstallPickupPrefab(GameAudioLibrary library, StringBuilder report)
        {
            if (!File.Exists(PickupPrefab)) { report.AppendLine("MISSING " + PickupPrefab); return; }

            EditPrefab(PickupPrefab, root =>
            {
                var pickup = root.GetComponent<AmmoPickup>();
                var pickupAudio = EnsureComponent<PickupAudio>(root);
                pickupAudio.Configure(pickup, null);
                report.AppendLine(Path.GetFileName(PickupPrefab) + ": PickupAudio pickup=" + (pickup != null));
            });
        }

        private static T EnsureComponent<T>(GameObject host) where T : Component
        {
            T existing = host.GetComponent<T>();
            return existing != null ? existing : host.AddComponent<T>();
        }

        private static Transform FindDeep(Transform root, string name)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i].name == name) return all[i];
            return null;
        }

        private static string PathOf(Transform root, Transform target)
        {
            if (target == null) return "<null>";
            var parts = new List<string>();
            Transform current = target;
            while (current != null && current != root)
            {
                parts.Insert(0, current.name);
                current = current.parent;
            }
            return string.Join("/", parts);
        }

        private static void EditPrefab(string path, Action<GameObject> edit)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                edit(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // =========================================================================================
        // Verification + report
        // =========================================================================================

        private static void VerifyInstall(StringBuilder report)
        {
            report.AppendLine();
            report.AppendLine("VERIFY");

            var library = AssetDatabase.LoadAssetAtPath<GameAudioLibrary>(LibraryPath);
            report.AppendLine("  library present = " + (library != null) +
                              "  cues = " + (library != null ? library.CueCount : 0) +
                              "  playable = " + (library != null ? library.PlayableCueCount : 0));

            GameObject player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab);
            var director = player != null ? player.GetComponentInChildren<GameAudioDirector>(true) : null;
            report.AppendLine("  player AudioRig = " + (director != null ? PathOf(player.transform, director.transform) : "<missing>"));
            report.AppendLine("  player WeaponAudio = " + (player != null && player.GetComponentInChildren<WeaponAudio>(true) != null));
            report.AppendLine("  player PlayerFeedbackAudio = " + (player != null && player.GetComponentInChildren<PlayerFeedbackAudio>(true) != null));
            report.AppendLine("  player AmbienceAudio = " + (player != null && player.GetComponentInChildren<AmbienceAudio>(true) != null));
            report.AppendLine("  player PortalAudio = " + (player != null && player.GetComponentInChildren<PortalAudio>(true) != null));
            report.AppendLine("  player AudioListener count (must be 1, already on the camera) = " +
                              (player != null ? player.GetComponentsInChildren<AudioListener>(true).Length : -1));

            foreach (string path in EnemyPrefabs)
            {
                GameObject enemy = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                report.AppendLine("  " + Path.GetFileName(path) + " EnemyAudio = " +
                                  (enemy != null && enemy.GetComponent<EnemyAudio>() != null));
            }

            GameObject pickup = AssetDatabase.LoadAssetAtPath<GameObject>(PickupPrefab);
            report.AppendLine("  " + Path.GetFileName(PickupPrefab) + " PickupAudio = " +
                              (pickup != null && pickup.GetComponent<PickupAudio>() != null));
        }

        private static void Finish(StringBuilder report, string reason)
        {
            report.AppendLine();
            report.AppendLine("RESULT: " + reason);
            Directory.CreateDirectory(Dir);
            try { File.WriteAllText(Path.GetFullPath(Dir + "/InstallReport.txt"), report.ToString()); }
            catch (Exception e) { Debug.LogWarning("[Audio] could not write the install report: " + e.Message); }
            Debug.Log("[Audio] " + report.ToString());
        }
    }
}
