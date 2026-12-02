using JuegoTI.Combat;
using JuegoTI.Player;
using JuegoTI.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JuegoTI.Game
{
    /// <summary>
    /// Zero-configuration runtime installer so every presentation enhancement works automatically
    /// in MainMenu, Level01 and Level02 without needing manual prefab or scene edits.
    /// Completely idempotent and safe when Domain Reload is disabled.
    /// </summary>
    public static class GameplayEnhancementsBootstrap
    {
        private static bool initialized;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (initialized) SceneManager.sceneLoaded -= HandleSceneLoaded;
            initialized = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            if (!initialized)
            {
                initialized = true;
                SceneManager.sceneLoaded += HandleSceneLoaded;
            }
            InstallForScene(SceneManager.GetActiveScene());
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            InstallForScene(scene);
        }

        private static void InstallForScene(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;

            GameSettings.EnsureLoaded();
            GamePauseState.Reset();

            if (scene.name == "MainMenu" || scene.name == "SampleScene")
            {
                if (Object.FindAnyObjectByType<MainMenuController>() == null)
                {
                    var menuHost = new GameObject("MainMenuController");
                    menuHost.AddComponent<MainMenuController>();
                }
                return;
            }

            // Playable level: attach additive gameplay, feel, FX, radar and pause components to the Player.
            PlayerHealth player = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                player = root.GetComponentInChildren<PlayerHealth>(true);
                if (player != null) break;
            }

            if (player == null) return;
            GameObject playerGo = player.gameObject;

            if (playerGo.GetComponent<WeaponFeelController>() == null)
                playerGo.AddComponent<WeaponFeelController>();
            if (playerGo.GetComponent<CombatEffectsController>() == null)
                playerGo.AddComponent<CombatEffectsController>();
            if (playerGo.GetComponent<CombatSupplyDirector>() == null)
                playerGo.AddComponent<CombatSupplyDirector>();
            if (playerGo.GetComponent<TacticalRadarHud>() == null)
                playerGo.AddComponent<TacticalRadarHud>();
            if (playerGo.GetComponent<PauseMenuController>() == null)
                playerGo.AddComponent<PauseMenuController>();
        }
    }
}
