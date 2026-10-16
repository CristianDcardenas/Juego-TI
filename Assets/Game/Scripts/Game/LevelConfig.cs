using UnityEngine;

namespace JuegoTI.Game
{
    [CreateAssetMenu(fileName = "LevelConfig", menuName = "Juego TI/Level Config")]
    public sealed class LevelConfig : ScriptableObject
    {
        [SerializeField] private string levelId = string.Empty;
        [SerializeField] private string scenePath = string.Empty;

        public string LevelId => levelId;
        public string ScenePath => scenePath;

        public bool IsValid =>
            !string.IsNullOrWhiteSpace(levelId) &&
            !string.IsNullOrWhiteSpace(scenePath) &&
            scenePath.StartsWith("Assets/", System.StringComparison.Ordinal) &&
            scenePath.EndsWith(".unity", System.StringComparison.Ordinal);
    }
}
