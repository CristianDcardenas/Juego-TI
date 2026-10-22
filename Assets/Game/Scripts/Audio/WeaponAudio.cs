using JuegoTI.Combat;
using UnityEngine;

namespace JuegoTI.Audio
{
    /// <summary>
    /// Turns the weapon's existing events into sound. It listens only: it never calls TryFire, never reloads,
    /// never reads or writes ammunition and never touches the muzzle flash. The three cues it plays are the
    /// only trace it leaves, which is why the ammunition model stays exactly as validated.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeaponAudio : MonoBehaviour
    {
        [SerializeField] private HitscanWeapon weapon;

        [Tooltip("Where the shot is heard from. The muzzle sits slightly in front of the listener, which is what gives the shot its direction.")]
        [SerializeField] private Transform muzzleAnchor;

        [SerializeField] private GameAudioDirector director;

        private bool subscribed;

        public int ShotSoundCount { get; private set; }
        public int ReloadStartSoundCount { get; private set; }
        public int ReloadCompleteSoundCount { get; private set; }
        public HitscanWeapon Weapon => weapon;
        public Transform MuzzleAnchor => muzzleAnchor;
        public Vector3 LastSoundPosition { get; private set; }

        /// <summary>Length of the single report cut out of the authored clip, for diagnostics.</summary>
        public float SingleShotLength => SingleShotClip.CachedSliceLength;

        public string SingleShotSourceName => SingleShotClip.CachedSourceName;

        private void Awake() { Resolve(); }
        private void OnEnable() { Resolve(); Subscribe(); }
        private void OnDisable() { Unsubscribe(); }

        /// <summary>Authoring entry point used by the installer and the harness.</summary>
        public void Configure(HitscanWeapon target, Transform muzzle, GameAudioDirector audioDirector)
        {
            Unsubscribe();
            weapon = target;
            muzzleAnchor = muzzle;
            director = audioDirector;
            if (isActiveAndEnabled) { Resolve(); Subscribe(); }
        }

        private void Resolve()
        {
            if (weapon == null) weapon = GetComponentInParent<HitscanWeapon>();
            if (director == null) director = GetComponentInParent<GameAudioDirector>();
            if (director == null) director = GameAudioDirector.Instance;
        }

        private void Subscribe()
        {
            if (subscribed || weapon == null) return;
            weapon.ShotFired += HandleShotFired;
            weapon.ReloadStarted += HandleReloadStarted;
            weapon.ReloadCompleted += HandleReloadCompleted;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (weapon != null)
            {
                weapon.ShotFired -= HandleShotFired;
                weapon.ReloadStarted -= HandleReloadStarted;
                weapon.ReloadCompleted -= HandleReloadCompleted;
            }
            subscribed = false;
        }

        /// <summary>The muzzle is preferred; without it the weapon body still gives a usable position.</summary>
        public Vector3 SoundPosition
        {
            get
            {
                if (muzzleAnchor != null) return muzzleAnchor.position;
                if (weapon != null) return weapon.transform.position;
                return transform.position;
            }
        }

        private void HandleShotFired(double time)
        {
            ShotSoundCount++;
            PlayShot();
        }

        private void HandleReloadStarted()
        {
            ReloadStartSoundCount++;
            if (director == null) return;
            director.SetCaller(nameof(WeaponAudio));
            director.PlayCue(GameAudioLibrary.WeaponReloadStart, AudioGroup.Weapons, SoundPosition);
        }

        private void HandleReloadCompleted()
        {
            ReloadCompleteSoundCount++;
            if (director == null) return;
            director.SetCaller(nameof(WeaponAudio));
            director.PlayCue(GameAudioLibrary.WeaponReloadComplete, AudioGroup.Weapons, SoundPosition);
        }

        private void PlayShot()
        {
            LastSoundPosition = SoundPosition;
            if (director == null)
            {
                Resolve();
                if (director == null) return;
            }
            director.SetCaller(nameof(WeaponAudio));

            // The authored clip is a burst recording (eight reports with silence between them), so one
            // report is cut out of it once, in memory, and reused by every shot. That keeps one audible
            // report per round. With no authored clip the normal cue path — synth fallback included — runs.
            AudioCue cue = director.FindCue(GameAudioLibrary.WeaponShot);
            AudioClip singleReport = SingleShotClip.Resolve(cue);
            if (singleReport != null)
            {
                director.PlayCue(cue, AudioGroup.Weapons, LastSoundPosition, 1f, singleReport);
                return;
            }

            director.PlayCue(GameAudioLibrary.WeaponShot, AudioGroup.Weapons, LastSoundPosition);
        }
    }
}
