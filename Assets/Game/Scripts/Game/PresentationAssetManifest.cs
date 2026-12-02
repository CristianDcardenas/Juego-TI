using JuegoTI.World;
using UnityEngine;

namespace JuegoTI.Game
{
    /// <summary>
    /// Small Resources-loaded manifest holding references to project art and audio assets
    /// used by the live Main Menu 3D diorama and presentation screens in both Editor and Builds.
    /// </summary>
    [CreateAssetMenu(fileName = "PresentationAssetManifest", menuName = "Juego TI/Presentation Asset Manifest")]
    public sealed class PresentationAssetManifest : ScriptableObject
    {
        public const string ResourcePath = "PresentationAssetManifest";

        [Header("Audio")]
        [SerializeField] private AudioClip mainSoundtrack;
        [SerializeField] private AudioClip menuTheme;
        [SerializeField] private AudioClip combatTheme;
        [SerializeField] private AudioClip bossTheme;

        [Header("Atmosphere")]
        [SerializeField] private DayNightSettings dayNightSettings;
        [SerializeField] private Material skyboxTemplate;

        [Header("Diorama Materials")]
        [SerializeField] private Material ruinsStone;
        [SerializeField] private Material ruinsGround;
        [SerializeField] private Material portalRune;
        [SerializeField] private Material corruptionCyan;
        [SerializeField] private Material portalVortexBackground;
        [SerializeField] private Material portalVortexSpiral;
        [SerializeField] private Material portalVortexCore;
        [SerializeField] private Material bark;

        public AudioClip MainSoundtrack => mainSoundtrack;
        public AudioClip MenuTheme => menuTheme;
        public AudioClip CombatTheme => combatTheme;
        public AudioClip BossTheme => bossTheme;
        public DayNightSettings DayNightSettings => dayNightSettings;
        public Material SkyboxTemplate => skyboxTemplate;
        public Material RuinsStone => ruinsStone;
        public Material RuinsGround => ruinsGround;
        public Material PortalRune => portalRune;
        public Material CorruptionCyan => corruptionCyan;
        public Material PortalVortexBackground => portalVortexBackground;
        public Material PortalVortexSpiral => portalVortexSpiral;
        public Material PortalVortexCore => portalVortexCore;
        public Material Bark => bark;

        public static PresentationAssetManifest Load()
        {
            return Resources.Load<PresentationAssetManifest>(ResourcePath);
        }
    }
}
