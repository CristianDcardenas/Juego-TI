using System;
using UnityEngine;

namespace JuegoTI.Game
{
    [DefaultExecutionOrder(-900)]
    [DisallowMultipleComponent]
    public sealed class LevelController : MonoBehaviour
    {
        [SerializeField] private LevelConfig levelConfig;

        public LevelConfig Configuration => levelConfig;

        private void Awake()
        {
            if (levelConfig == null || !levelConfig.IsValid)
            {
                Debug.LogError("[Level] A valid LevelConfig must be assigned.", this);
                enabled = false;
                return;
            }

            if (!string.Equals(gameObject.scene.path, levelConfig.ScenePath, StringComparison.Ordinal))
            {
                Debug.LogError($"[Level] Config scene '{levelConfig.ScenePath}' does not match " +
                    $"loaded scene '{gameObject.scene.path}'.", this);
                enabled = false;
                return;
            }

            // The scene registers its identity; it never initializes or resets the clock.
            GameSession.GetOrCreate().SetCurrentLevel(levelConfig.LevelId);
        }
    }
}
