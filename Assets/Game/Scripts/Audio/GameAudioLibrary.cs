using UnityEngine;

namespace JuegoTI.Audio
{
    /// <summary>
    /// Data-only description of every sound in the game: the sixteen cues plus one gain per mixing group.
    /// It produces nothing and changes nothing on its own; <see cref="GameAudioDirector"/> reads it and
    /// <see cref="ProceduralAudioFactory"/> only fills in clips whose authored slot is left empty.
    ///
    /// Balance is therefore tuned in one place, at runtime, without recompiling: open the
    /// GameAudioLibrary asset, adjust a cue's Volume, and the next playback uses it.
    /// </summary>
    [CreateAssetMenu(menuName = "JuegoTI/Game Audio Library", fileName = "GameAudioLibrary")]
    public sealed class GameAudioLibrary : ScriptableObject
    {
        public const string WeaponShot = "weapon.shot";
        public const string WeaponReloadStart = "weapon.reload.start";
        public const string WeaponReloadComplete = "weapon.reload.complete";
        public const string EnemyAttack = "enemy.attack";
        public const string EnemyFootstep = "enemy.footstep";
        public const string EnemyHurt = "enemy.hurt";
        public const string EnemyDeath = "enemy.death";
        public const string PlayerHurt = "player.hurt";
        public const string PlayerDeath = "player.death";
        public const string PickupAmmo = "pickup.ammo";
        public const string PortalUnlock = "portal.unlock";
        public const string PortalTeleport = "portal.teleport";
        public const string AmbienceDay = "ambience.day";
        public const string AmbienceNight = "ambience.night";

        [Header("Gains")]
        [SerializeField, Range(0f, 1f)] private float masterGain = .85f;
        [SerializeField, Range(0f, 1f)] private float weaponGain = .8f;
        [SerializeField, Range(0f, 1f)] private float enemyGain = .75f;
        [SerializeField, Range(0f, 1f)] private float playerGain = .85f;
        [SerializeField, Range(0f, 1f)] private float interactionGain = .7f;
        [SerializeField, Range(0f, 1f)] private float ambienceGain = .45f;

        [Header("Cues")]
        [SerializeField] private AudioCue[] cues;

        public float MasterGain => Mathf.Clamp01(masterGain);
        public AudioCue[] Cues => cues;
        public int CueCount => cues != null ? cues.Length : 0;

        /// <summary>Group gain already multiplied by the master gain, so a voice only needs one multiply.</summary>
        public float GainFor(AudioGroup group)
        {
            float groupGain;
            switch (group)
            {
                case AudioGroup.Weapons: groupGain = weaponGain; break;
                case AudioGroup.Enemies: groupGain = enemyGain; break;
                case AudioGroup.PlayerFeedback: groupGain = playerGain; break;
                case AudioGroup.Interactions: groupGain = interactionGain; break;
                case AudioGroup.Ambience: groupGain = ambienceGain; break;
                default: groupGain = 1f; break;
            }
            return Mathf.Clamp01(groupGain) * Mathf.Clamp01(masterGain);
        }

        public AudioCue Get(string cueId)
        {
            if (cues == null || string.IsNullOrEmpty(cueId)) return null;
            for (int i = 0; i < cues.Length; i++)
            {
                AudioCue cue = cues[i];
                if (cue != null && cue.Id == cueId) return cue;
            }
            return null;
        }

        public bool TryGet(string cueId, out AudioCue cue)
        {
            cue = Get(cueId);
            return cue != null;
        }

        /// <summary>Number of cues that would actually make a sound (authored clip or a synthesiser).</summary>
        public int PlayableCueCount
        {
            get
            {
                if (cues == null) return 0;
                int count = 0;
                for (int i = 0; i < cues.Length; i++)
                    if (cues[i] != null && cues[i].IsConfigured) count++;
                return count;
            }
        }

        /// <summary>Authoring entry point used by the installer and the harness; never called by gameplay.</summary>
        public void Configure(float master, float weapons, float enemies, float player, float interactions,
            float ambience, AudioCue[] authoredCues)
        {
            masterGain = Mathf.Clamp01(master);
            weaponGain = Mathf.Clamp01(weapons);
            enemyGain = Mathf.Clamp01(enemies);
            playerGain = Mathf.Clamp01(player);
            interactionGain = Mathf.Clamp01(interactions);
            ambienceGain = Mathf.Clamp01(ambience);
            cues = authoredCues;
        }
    }
}
