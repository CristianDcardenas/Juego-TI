using UnityEngine.SceneManagement;

namespace JuegoTI.Enemies
{
    // The melee attack a basic enemy performs. The pattern changes how the strike is *presented* and timed by
    // EnemyVisualRig; the damage itself is still applied exactly once, inside EnemyController.Strike, on the
    // authored EnemyConfig cooldown, so two levels never diverge in balance.
    public enum EnemyAttackPattern
    {
        // Body-first lunge: the torso and helmet drive forward. The original Level 01 attack.
        Headbutt = 0,
        // Upright torso with the right arm cocked overhead and swung down through the strike. Level 02.
        OverheadSmash = 1
    }

    // Maps the project's existing level identity onto an attack pattern.
    //
    // LevelConfig.LevelId is the authority: LevelController writes it into the persistent GameSession from Awake
    // at execution order -900, so it is already populated when WaveManager spawns the first enemy. Each
    // LevelConfig asset names its scene after its own level id, so the same table also resolves a scene name -
    // which is the non-stale fallback for an enemy that wakes before a session exists (a hand-placed soldier, or
    // a test scene). An unidentified level falls back to Headbutt, so adding a scene can never leave an enemy
    // without an attack.
    public static class EnemyAttackPatterns
    {
        public const string Level01Id = "Level01_CursedForest";
        public const string Level02Id = "Level02_CorruptedRuins";
        public const EnemyAttackPattern Fallback = EnemyAttackPattern.Headbutt;

        public static bool TryForLevel(string levelId, out EnemyAttackPattern pattern)
        {
            switch (levelId)
            {
                case Level01Id: pattern = EnemyAttackPattern.Headbutt; return true;
                case Level02Id: pattern = EnemyAttackPattern.OverheadSmash; return true;
                // A null or unrecognised id falls through here and never throws.
                default: pattern = Fallback; return false;
            }
        }

        public static EnemyAttackPattern ForLevel(string levelId)
        {
            return TryForLevel(levelId, out EnemyAttackPattern pattern) ? pattern : Fallback;
        }

        // The session level wins, because it is the level system's own record, but only when it agrees with the
        // scene the enemy actually lives in. They always agree in normal play (LevelController writes the session
        // before any enemy spawns), so a disagreement means the session still describes the previous level - which
        // is only reachable if a scene is entered without its LevelController - and then the scene is the truth.
        public static EnemyAttackPattern Resolve(Scene scene, string sessionLevelId)
        {
            string sceneLevelId = scene.IsValid() ? scene.name : null;
            bool sceneKnown = TryForLevel(sceneLevelId, out EnemyAttackPattern fromScene);
            bool sessionKnown = TryForLevel(sessionLevelId, out EnemyAttackPattern fromSession);

            if (sceneKnown && sessionKnown && !string.Equals(sceneLevelId, sessionLevelId)) return fromScene;
            if (sessionKnown) return fromSession;
            return fromScene;
        }
    }
}
