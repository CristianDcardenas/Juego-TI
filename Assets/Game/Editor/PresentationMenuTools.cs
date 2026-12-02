using System.IO;
using JuegoTI.Game;
using JuegoTI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace JuegoTI.EditorTools
{
    /// <summary>
    /// One-click presentation workflow menu items and safe manifest/build-settings verifier.
    /// </summary>
    [InitializeOnLoad]
    public static class PresentationMenuTools
    {
        private const string PrefAlwaysStartInMenu = "JuegoTI_AlwaysStartInMainMenu";
        private const string ToggleMenuPath = "Juego TI/Iniciar siempre en Menú Principal al dar Play";
        private const string ManifestFolder = "Assets/Game/Resources";
        private const string ManifestPath = ManifestFolder + "/PresentationAssetManifest.asset";
        private const string MainMenuPath = GameSettings.MainMenuScenePath;
        private const string Level01Path = GameSettings.Level01ScenePath;
        private const string Level02Path = GameSettings.Level02ScenePath;

        private static bool AlwaysStartInMainMenu
        {
            get => EditorPrefs.GetBool(PrefAlwaysStartInMenu, true);
            set => EditorPrefs.SetBool(PrefAlwaysStartInMenu, value);
        }

        static PresentationMenuTools()
        {
            EditorApplication.delayCall += VerifyManifestAndBuildSettingsQuietly;
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
        }

        private static void HandlePlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                ApplyPlayModeStartScene();
            }
        }

        [MenuItem("Juego TI/1. Abrir Pantalla Principal (MainMenu)", false, 1)]
        public static void OpenMainMenuScene()
        {
            VerifyManifestAndBuildSettings();
            if (!File.Exists(Path.GetFullPath(MainMenuPath)))
            {
                Debug.LogError("[JuegoTI] No se encontró " + MainMenuPath);
                return;
            }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(MainMenuPath, OpenSceneMode.Single);
            }
        }

        [MenuItem("Juego TI/2. Jugar desde Pantalla Principal", false, 2)]
        public static void PlayFromMainMenu()
        {
            if (EditorApplication.isPlaying)
            {
                EditorApplication.isPlaying = false;
                return;
            }
            VerifyManifestAndBuildSettings();
            ApplyPlayModeStartScene(forceMainMenu: true);
            EditorApplication.isPlaying = true;
        }

        [MenuItem(ToggleMenuPath, false, 15)]
        public static void ToggleAlwaysStartInMainMenu()
        {
            AlwaysStartInMainMenu = !AlwaysStartInMainMenu;
            ApplyPlayModeStartScene();
            Debug.Log(AlwaysStartInMainMenu
                ? "[JuegoTI] Play Mode iniciará siempre en MainMenu.unity."
                : "[JuegoTI] Play Mode iniciará en la escena abierta actualmente.");
        }

        [MenuItem(ToggleMenuPath, true)]
        public static bool ValidateToggleAlwaysStartInMainMenu()
        {
            Menu.SetChecked(ToggleMenuPath, AlwaysStartInMainMenu);
            return true;
        }

        [MenuItem("Juego TI/3. Verificar Escenas de Build y Assets", false, 20)]
        public static void VerifyManifestAndBuildSettings()
        {
            EnsureManifest();
            EnsureBuildSettings();
            EnsureWeaponReflexSight();
            ApplyPlayModeStartScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[JuegoTI] Build Settings (MainMenu -> Level01 -> Level02), arma con mira holográfica y PresentationAssetManifest verificados.");
        }

        private static void VerifyManifestAndBuildSettingsQuietly()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            EnsureManifest();
            EnsureBuildSettings();
            EnsureWeaponReflexSight();
            ApplyPlayModeStartScene();
        }

        private static void EnsureWeaponReflexSight()
        {
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Player/Player.prefab");
            if (playerPrefab == null) return;
            if (playerPrefab.transform.Find("CameraRoot/MainCamera/WeaponRoot/RiflePlaceholder/OpticReticle") != null) return;
            Debug.Log("[JuegoTI] Actualizando modelo del arma a mira holográfica abierta (ADS)...");
            WeaponVisualSetup.Execute();
        }

        private static void ApplyPlayModeStartScene(bool forceMainMenu = false)
        {
            bool useMainMenu = forceMainMenu || AlwaysStartInMainMenu;
            if (!useMainMenu)
            {
                EditorSceneManager.playModeStartScene = null;
                return;
            }

            SceneAsset menuScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MainMenuPath);
            if (menuScene != null)
            {
                EditorSceneManager.playModeStartScene = menuScene;
            }
        }

        private static void EnsureManifest()
        {
            if (!AssetDatabase.IsValidFolder(ManifestFolder))
            {
                Directory.CreateDirectory(Path.GetFullPath(ManifestFolder));
                AssetDatabase.Refresh();
            }

            var manifest = AssetDatabase.LoadAssetAtPath<PresentationAssetManifest>(ManifestPath);
            if (manifest == null)
            {
                manifest = ScriptableObject.CreateInstance<PresentationAssetManifest>();
                AssetDatabase.CreateAsset(manifest, ManifestPath);
            }

            var so = new SerializedObject(manifest);
            bool changed = false;
            changed |= AssignIfNull<AudioClip>(so, "mainSoundtrack", "Assets/Game/Audio/Music/MainSoundtrack/MainSoundtrack.mp3");
            changed |= AssignIfNull<AudioClip>(so, "menuTheme", "Assets/Game/Audio/Music/Eclipse_MenuTheme.wav");
            changed |= AssignIfNull<AudioClip>(so, "combatTheme", "Assets/Game/Audio/Music/Eclipse_CombatTheme.wav");
            changed |= AssignIfNull<AudioClip>(so, "bossTheme", "Assets/Game/Audio/Music/Eclipse_BossTheme.wav");
            changed |= AssignIfNull<DayNightSettings>(so, "dayNightSettings", "Assets/Game/Config/DayNightSettings.asset");
            changed |= AssignIfNull<Material>(so, "skyboxTemplate", "Assets/Game/Materials/GrayboxSky.mat");
            changed |= AssignIfNull<Material>(so, "ruinsStone", "Assets/Game/Materials/Phase7/P7_RuinsStone.mat");
            changed |= AssignIfNull<Material>(so, "ruinsGround", "Assets/Game/Materials/Phase7/P7_RuinsGround.mat");
            changed |= AssignIfNull<Material>(so, "portalRune", "Assets/Game/Materials/Phase7/P7_PortalRune.mat");
            changed |= AssignIfNull<Material>(so, "corruptionCyan", "Assets/Game/Materials/Phase7/P7_CorruptionCyan.mat");
            changed |= AssignIfNull<Material>(so, "portalVortexBackground", "Assets/Game/Materials/Portal/Portal_Vortex_Background.mat");
            changed |= AssignIfNull<Material>(so, "portalVortexSpiral", "Assets/Game/Materials/Portal/Portal_Vortex_Spiral.mat");
            changed |= AssignIfNull<Material>(so, "portalVortexCore", "Assets/Game/Materials/Portal/Portal_Vortex_Core.mat");
            changed |= AssignIfNull<Material>(so, "bark", "Assets/Game/Materials/Phase7/P7_Bark.mat");

            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(manifest);
                AssetDatabase.SaveAssets();
            }
        }

        private static bool AssignIfNull<T>(SerializedObject so, string propName, string assetPath) where T : Object
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null || prop.objectReferenceValue != null) return false;
            T asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (asset == null) return false;
            prop.objectReferenceValue = asset;
            return true;
        }

        private static void EnsureBuildSettings()
        {
            if (!File.Exists(Path.GetFullPath(MainMenuPath))) return;

            var scenes = EditorBuildSettings.scenes;
            bool alreadyOrdered = scenes != null && scenes.Length >= 3
                && scenes[0].path == MainMenuPath && scenes[0].enabled
                && scenes[1].path == Level01Path && scenes[1].enabled
                && scenes[2].path == Level02Path && scenes[2].enabled;

            if (alreadyOrdered) return;

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainMenuPath, true),
                new EditorBuildSettingsScene(Level01Path, true),
                new EditorBuildSettingsScene(Level02Path, true)
            };
        }
    }
}
