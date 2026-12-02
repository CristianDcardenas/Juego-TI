using System;
using UnityEngine;

namespace JuegoTI.Game
{
    public enum GameDifficulty
    {
        Easy = 0,
        Normal = 1,
        Hard = 2
    }

    /// <summary>
    /// Persistent player settings, difficulty presets, high scores and central pause/overlay state.
    /// Every setting defaults to the project's validated baseline so existing behaviour is preserved
    /// until the player adjusts a slider or chooses another difficulty.
    /// </summary>
    public static class GameSettings
    {
        public const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
        public const string Level01ScenePath = "Assets/Scenes/Level01_CursedForest.unity";
        public const string Level02ScenePath = "Assets/Scenes/Level02_CorruptedRuins.unity";

        private const string PrefPrefix = "JuegoTI_";
        private const string KeyMusic = PrefPrefix + "MusicVol";
        private const string KeySfx = PrefPrefix + "SfxVol";
        private const string KeyMouseSens = PrefPrefix + "MouseSens";
        private const string KeyStickSens = PrefPrefix + "StickSens";
        private const string KeyFov = PrefPrefix + "Fov";
        private const string KeyDifficulty = PrefPrefix + "Difficulty";
        private const string KeyShowFps = PrefPrefix + "ShowFps";
        private const string KeyHighScore = PrefPrefix + "HighScore";

        public const float DefaultMusicVolume = 0.35f;
        public const float DefaultSfxVolume = 1.0f;
        public const float DefaultMouseSensitivity = 0.10f;
        public const float DefaultStickSensitivity = 190f;
        public const float DefaultFieldOfView = 68f;

        private static bool loaded;
        private static float musicVolume = DefaultMusicVolume;
        private static float sfxVolume = DefaultSfxVolume;
        private static float mouseSensitivity = DefaultMouseSensitivity;
        private static float stickSensitivity = DefaultStickSensitivity;
        private static float fieldOfView = DefaultFieldOfView;
        private static GameDifficulty difficulty = GameDifficulty.Normal;
        private static bool showFps;
        private static int highScore;

        public static event Action SettingsChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            loaded = false;
            SettingsChanged = null;
            GamePauseState.Reset();
        }

        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyMusic, DefaultMusicVolume));
            sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeySfx, DefaultSfxVolume));
            mouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(KeyMouseSens, DefaultMouseSensitivity), 0.02f, 0.35f);
            stickSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(KeyStickSens, DefaultStickSensitivity), 80f, 360f);
            fieldOfView = Mathf.Clamp(PlayerPrefs.GetFloat(KeyFov, DefaultFieldOfView), 60f, 95f);
            difficulty = (GameDifficulty)Mathf.Clamp(PlayerPrefs.GetInt(KeyDifficulty, (int)GameDifficulty.Normal), 0, 2);
            showFps = PlayerPrefs.GetInt(KeyShowFps, 0) != 0;
            highScore = Mathf.Max(0, PlayerPrefs.GetInt(KeyHighScore, 0));
        }

        public static float MusicVolume
        {
            get { EnsureLoaded(); return musicVolume; }
            set
            {
                EnsureLoaded();
                float clamped = Mathf.Clamp01(value);
                if (Mathf.Approximately(musicVolume, clamped)) return;
                musicVolume = clamped;
                PlayerPrefs.SetFloat(KeyMusic, musicVolume);
                PlayerPrefs.Save();
                NotifyChanged();
            }
        }

        public static float SfxVolume
        {
            get { EnsureLoaded(); return sfxVolume; }
            set
            {
                EnsureLoaded();
                float clamped = Mathf.Clamp01(value);
                if (Mathf.Approximately(sfxVolume, clamped)) return;
                sfxVolume = clamped;
                PlayerPrefs.SetFloat(KeySfx, sfxVolume);
                PlayerPrefs.Save();
                NotifyChanged();
            }
        }

        public static float MouseSensitivity
        {
            get { EnsureLoaded(); return mouseSensitivity; }
            set
            {
                EnsureLoaded();
                float clamped = Mathf.Clamp(value, 0.02f, 0.35f);
                if (Mathf.Approximately(mouseSensitivity, clamped)) return;
                mouseSensitivity = clamped;
                PlayerPrefs.SetFloat(KeyMouseSens, mouseSensitivity);
                PlayerPrefs.Save();
                NotifyChanged();
            }
        }

        public static float StickSensitivity
        {
            get { EnsureLoaded(); return stickSensitivity; }
            set
            {
                EnsureLoaded();
                float clamped = Mathf.Clamp(value, 80f, 360f);
                if (Mathf.Approximately(stickSensitivity, clamped)) return;
                stickSensitivity = clamped;
                PlayerPrefs.SetFloat(KeyStickSens, stickSensitivity);
                PlayerPrefs.Save();
                NotifyChanged();
            }
        }

        public static float FieldOfView
        {
            get { EnsureLoaded(); return fieldOfView; }
            set
            {
                EnsureLoaded();
                float clamped = Mathf.Clamp(value, 60f, 95f);
                if (Mathf.Approximately(fieldOfView, clamped)) return;
                fieldOfView = clamped;
                PlayerPrefs.SetFloat(KeyFov, fieldOfView);
                PlayerPrefs.Save();
                NotifyChanged();
            }
        }

        public static GameDifficulty Difficulty
        {
            get { EnsureLoaded(); return difficulty; }
            set
            {
                EnsureLoaded();
                if (difficulty == value) return;
                difficulty = value;
                PlayerPrefs.SetInt(KeyDifficulty, (int)difficulty);
                PlayerPrefs.Save();
                NotifyChanged();
            }
        }

        public static bool ShowFps
        {
            get { EnsureLoaded(); return showFps; }
            set
            {
                EnsureLoaded();
                if (showFps == value) return;
                showFps = value;
                PlayerPrefs.SetInt(KeyShowFps, showFps ? 1 : 0);
                PlayerPrefs.Save();
                NotifyChanged();
            }
        }

        public static int HighScore
        {
            get { EnsureLoaded(); return highScore; }
        }

        public static bool TryRecordHighScore(int score)
        {
            EnsureLoaded();
            if (score <= highScore) return false;
            highScore = score;
            PlayerPrefs.SetInt(KeyHighScore, highScore);
            PlayerPrefs.Save();
            NotifyChanged();
            return true;
        }

        public static void ResetDefaults()
        {
            EnsureLoaded();
            musicVolume = DefaultMusicVolume;
            sfxVolume = DefaultSfxVolume;
            mouseSensitivity = DefaultMouseSensitivity;
            stickSensitivity = DefaultStickSensitivity;
            fieldOfView = DefaultFieldOfView;
            difficulty = GameDifficulty.Normal;
            showFps = false;

            PlayerPrefs.SetFloat(KeyMusic, musicVolume);
            PlayerPrefs.SetFloat(KeySfx, sfxVolume);
            PlayerPrefs.SetFloat(KeyMouseSens, mouseSensitivity);
            PlayerPrefs.SetFloat(KeyStickSens, stickSensitivity);
            PlayerPrefs.SetFloat(KeyFov, fieldOfView);
            PlayerPrefs.SetInt(KeyDifficulty, (int)difficulty);
            PlayerPrefs.SetInt(KeyShowFps, 0);
            PlayerPrefs.Save();
            NotifyChanged();
        }

        // ---- Difficulty multipliers ----------------------------------------------------------

        public static float EnemyHealthMultiplier => Difficulty switch
        {
            GameDifficulty.Easy => 0.80f,
            GameDifficulty.Hard => 1.25f,
            _ => 1.0f
        };

        public static float EnemyDamageMultiplier => Difficulty switch
        {
            GameDifficulty.Easy => 0.70f,
            GameDifficulty.Hard => 1.35f,
            _ => 1.0f
        };

        public static float EnemySpeedMultiplier => Difficulty switch
        {
            GameDifficulty.Easy => 0.92f,
            GameDifficulty.Hard => 1.12f,
            _ => 1.0f
        };

        public static float ScoreMultiplier => Difficulty switch
        {
            GameDifficulty.Easy => 0.80f,
            GameDifficulty.Hard => 1.50f,
            _ => 1.0f
        };

        public static float HealthPickupBonusMultiplier => Difficulty switch
        {
            GameDifficulty.Easy => 1.25f,
            GameDifficulty.Hard => 0.85f,
            _ => 1.0f
        };

        public static string DifficultyDisplayName(GameDifficulty value) => value switch
        {
            GameDifficulty.Easy => "FÁCIL",
            GameDifficulty.Hard => "DIFÍCIL",
            _ => "NORMAL"
        };

        public static string DifficultyDescription(GameDifficulty value) => value switch
        {
            GameDifficulty.Easy => "Combate accesible con menor daño enemigo y mayor recuperación.",
            GameDifficulty.Hard => "Enemigos más rápidos, resistentes y letales. Puntuación x1.5.",
            _ => "La experiencia estándar equilibrada."
        };

        private static void NotifyChanged()
        {
            SettingsChanged?.Invoke();
        }
    }

    /// <summary>
    /// Shared lightweight gate so FpsInput, PauseMenuController, and Victory/Death overlays
    /// agree on when UI owns the cursor and when gameplay is paused.
    /// </summary>
    public static class GamePauseState
    {
        public static bool IsPaused { get; private set; }
        public static bool IsCursorOverlayActive { get; private set; }

        public static bool BlocksGameplayInput => IsPaused || IsCursorOverlayActive;

        public static event Action<bool> PauseChanged;

        public static void SetPaused(bool paused)
        {
            if (IsPaused == paused) return;
            IsPaused = paused;
            Time.timeScale = paused ? 0f : 1f;
            PauseChanged?.Invoke(paused);
        }

        public static void SetCursorOverlayActive(bool active)
        {
            IsCursorOverlayActive = active;
        }

        public static void Reset()
        {
            bool wasPaused = IsPaused;
            IsPaused = false;
            IsCursorOverlayActive = false;
            Time.timeScale = 1f;
            if (wasPaused) PauseChanged?.Invoke(false);
        }
    }
}
