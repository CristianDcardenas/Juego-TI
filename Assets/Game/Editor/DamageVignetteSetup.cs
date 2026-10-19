using System;
using System.Text;
using JuegoTI.Combat;
using JuegoTI.Player;
using JuegoTI.UI;
using UnityEditor;
using UnityEngine;

namespace JuegoTI.EditorTools
{
    /// <summary>
    /// Installs the DamageVignette presentation component on Player.prefab and re-verifies that the
    /// validated player/weapon wiring survived the edit. Idempotent: running it twice is a no-op
    /// beyond re-wiring the serialized health reference.
    /// </summary>
    public static class DamageVignetteSetup
    {
        private const string PlayerPrefab = "Assets/Game/Prefabs/Player/Player.prefab";
        private const float ExpectedDamage = 25f;
        private const float ExpectedFireInterval = .25f;
        private const int ExpectedWeaponRenderers = 13;

        [MenuItem("Tools/JuegoTI/Install Damage Vignette")]
        public static string Execute()
        {
            var report = new StringBuilder();
            report.AppendLine("DAMAGE VIGNETTE SETUP");

            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            try
            {
                PlayerHealth health = root.GetComponent<PlayerHealth>();
                Require(health != null, "PlayerHealth is missing from Player.prefab");

                GameHud hud = root.GetComponent<GameHud>();
                Require(hud != null, "GameHud is missing from Player.prefab");

                DamageVignette vignette = root.GetComponent<DamageVignette>();
                if (vignette == null)
                {
                    vignette = root.AddComponent<DamageVignette>();
                    report.AppendLine("  added DamageVignette to the Player root");
                }
                else
                {
                    report.AppendLine("  DamageVignette already present; re-wiring references");
                }

                var so = new SerializedObject(vignette);
                SerializedProperty healthField = so.FindProperty("health");
                Require(healthField != null, "DamageVignette.health serialized field not found");
                healthField.objectReferenceValue = health;
                so.ApplyModifiedPropertiesWithoutUndo();
                report.AppendLine("  wired DamageVignette.health -> PlayerHealth");

                Require(VerifyWeapon(root, report, "pre-save"), "Weapon wiring changed before save");

                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);
                report.AppendLine("  prefab saved");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            // Reload from disk: the assertions below run against the asset exactly as the scenes will see it.
            GameObject saved = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            try
            {
                DamageVignette vignette = saved.GetComponent<DamageVignette>();
                Require(vignette != null, "DamageVignette lost after save");
                Require(vignette.Health != null, "DamageVignette.health is null after save");
                Require(VerifyWeapon(saved, report, "post-save"), "Weapon wiring changed after save");

                PlayerHealth health = saved.GetComponent<PlayerHealth>();
                report.AppendLine($"  health max = {health.MaxHealth:F0}, current = {health.CurrentHealth:F0}");
                report.AppendLine($"  components on root: {saved.GetComponents<Component>().Length}");
                report.AppendLine("DONE: damage vignette installed, weapon and HUD wiring intact.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(saved);
            }

            return report.ToString();
        }

        private static bool VerifyWeapon(GameObject root, StringBuilder report, string stage)
        {
            var weapon = root.GetComponent<HitscanWeapon>();
            if (weapon == null) { report.AppendLine("  FAIL [" + stage + "]: HitscanWeapon missing"); return false; }

            var so = new SerializedObject(weapon);
            float damage = so.FindProperty("damage").floatValue;
            float interval = so.FindProperty("fireInterval").floatValue;
            float range = so.FindProperty("range").floatValue;
            UnityEngine.Object flash = so.FindProperty("muzzleFlash").objectReferenceValue;
            UnityEngine.Object camera = so.FindProperty("gameplayCamera").objectReferenceValue;
            UnityEngine.Object input = so.FindProperty("input").objectReferenceValue;
            UnityEngine.Object health = so.FindProperty("health").objectReferenceValue;
            UnityEngine.Object impact = so.FindProperty("impactMaterial").objectReferenceValue;

            bool ok = Mathf.Approximately(damage, ExpectedDamage)
                      && Mathf.Approximately(interval, ExpectedFireInterval)
                      && flash != null && camera != null && input != null && health != null && impact != null;

            var weaponRoot = root.transform.Find("CameraRoot/MainCamera/WeaponRoot");
            int renderers = weaponRoot != null ? weaponRoot.GetComponentsInChildren<Renderer>(true).Length : 0;
            int colliders = weaponRoot != null ? weaponRoot.GetComponentsInChildren<Collider>(true).Length : 0;

            report.AppendLine($"  [{stage}] damage={damage} fireInterval={interval} range={range} " +
                              $"muzzleFlash={(flash != null ? flash.name : "NULL")} weaponRenderers={renderers} colliders={colliders}");

            if (renderers != ExpectedWeaponRenderers) { report.AppendLine("  FAIL [" + stage + "]: unexpected weapon renderer count"); ok = false; }
            if (colliders != 0) { report.AppendLine("  FAIL [" + stage + "]: weapon gained colliders"); ok = false; }
            if (flash != null && flash.name != "MuzzleFlash") { report.AppendLine("  FAIL [" + stage + "]: muzzle flash reference changed"); ok = false; }
            return ok;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
