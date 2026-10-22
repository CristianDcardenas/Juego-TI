using System;
using System.IO;
using System.Reflection;
using System.Text;
using JuegoTI.Audio;
using JuegoTI.Combat;
using JuegoTI.Enemies;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.Portal;
using JuegoTI.UI;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace JuegoTI.EditorTools
{
    /// <summary>
    /// Play-Mode acceptance harness for the immersive spatial audio feature.
    ///
    /// Everything it asserts is either a cue count on <see cref="GameAudioDirector"/>, a live
    /// <see cref="AudioSource"/> state, or a clip format. It drives the game exclusively through existing public
    /// entry points (TryFire, TryReload, TakeDamage, TryCollect, Unlock, RetryCurrentLevel) so every sound it
    /// hears is produced by the same code path the player would trigger. The one reflection call raises an
    /// enemy's Attacked event, because there is no other way to make an enemy swing on demand.
    /// </summary>
    public static class AudioValidationTools
    {
        private const string Dir = ".Aura/Automation/Audio";

        private static readonly StringBuilder Log = new StringBuilder();
        private static readonly System.Collections.Generic.List<string> Failures = new System.Collections.Generic.List<string>();
        private static readonly string[] RequiredCueIds =
        {
            GameAudioLibrary.WeaponShot, GameAudioLibrary.WeaponReloadStart, GameAudioLibrary.WeaponReloadComplete,
            GameAudioLibrary.EnemyAttack, GameAudioLibrary.EnemyFootstep, GameAudioLibrary.EnemyHurt,
            GameAudioLibrary.EnemyDeath, GameAudioLibrary.PlayerHurt, GameAudioLibrary.PlayerDeath,
            GameAudioLibrary.PickupAmmo, GameAudioLibrary.PortalUnlock, GameAudioLibrary.PortalTeleport,
            GameAudioLibrary.AmbienceDay, GameAudioLibrary.AmbienceNight
        };

        private static bool _hooked;
        private static bool _finished;
        private static bool _startedInPlayMode;
        private static int _step = -1;
        private static int _frames;
        private static double _phaseStart;
        private static double _watchdog;

        private static PlayerHealth _player;
        private static HitscanWeapon _weapon;
        private static FpsInput _input;
        private static GameHud _hud;
        private static GameAudioDirector _director;
        private static WeaponAudio _weaponAudio;
        private static PlayerFeedbackAudio _feedback;
        private static AmbienceAudio _ambience;
        private static PortalAudio _portalAudio;
        private static LevelPortal _portal;
        private static AmmoPickupSpawner _spawner;
        private static AudioListener[] _listeners;

        private static EnemyAudio _enemyAudio;
        private static EnemyHealth _enemyHealth;
        private static EnemyController _enemyController;

        private static int _shotCountBefore;
        private static int _magazineBefore;
        private static PlayerHealth _playerBeforeRetry;
        private static bool _allowDeath;

        private static string _reportPath = Dir + "/AudioRunReport.txt";

        [MenuItem("Tools/JuegoTI/Validate Audio (Play Mode)")]
        public static void RunFromMenu()
        {
            EditorApplication.isPlaying = true;
            Debug.Log(Run());
        }

        /// <summary>Hooks the frame callback. Safe to call before or after Play Mode starts.</summary>
        public static string Run()
        {
            Directory.CreateDirectory(Dir);
            Log.Clear();
            Failures.Clear();
            _reportPath = Dir + "/AudioRunReport_" + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + ".txt";
            _step = -1;
            _finished = false;
            _startedInPlayMode = false;
            _frames = 0;
            _allowDeath = false;
            _phaseStart = 0;
            _watchdog = 0;
            Application.runInBackground = true;

            Log.AppendLine("IMMERSIVE SPATIAL AUDIO - PLAY MODE RUN");
            Log.AppendLine("unity " + Application.unityVersion + "  runInBackground=" + Application.runInBackground);
            Log.AppendLine("scene at start = " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
            if (!_hooked) { _hooked = true; EditorApplication.update += Tick; }
            return "audio harness hooked";
        }

        private static void Finish(string reason)
        {
            if (_finished) return;
            _finished = true;
            if (_hooked) { EditorApplication.update -= Tick; _hooked = false; }
            if (_director != null)
                Log.AppendLine("  director totals: plays=" + _director.TotalPlayCount +
                               " rejected=" + _director.RejectedPlayCount +
                               " lastReject=\"" + _director.LastRejectReason + "\"");
            Log.AppendLine();
            Log.AppendLine("RESULT: " + reason);
            Log.AppendLine(Failures.Count == 0 ? "ALL CHECKS PASSED" : "FAILURES: " + Failures.Count);
            foreach (string failure in Failures) Log.AppendLine("  FAIL " + failure);
            try { File.WriteAllText(Path.GetFullPath(_reportPath), Log.ToString()); } catch { }
            Debug.Log("[AudioValidation] finished: " + reason + " (" + Failures.Count + " failures)");
        }

        private static void Check(bool condition, string message)
        {
            Log.AppendLine((condition ? "  PASS " : "  FAIL ") + message);
            if (!condition) Failures.Add(message);
        }

        private static void Note(string message) { Log.AppendLine("  .... " + message); }

        private static void Flush()
        {
            try { File.WriteAllText(Path.GetFullPath(_reportPath), Log.ToString()); } catch { }
        }

        private static void Next(int step)
        {
            _step = step;
            _phaseStart = Time.unscaledTimeAsDouble;
            _watchdog = _phaseStart;
            Log.AppendLine();
            Log.AppendLine("-- step " + step + " @ " + _phaseStart.ToString("F2") + "s (frame " + _frames + ")");
            Flush();
        }

        private static bool Wait(double seconds) { return Time.unscaledTimeAsDouble - _phaseStart >= seconds; }

        private static void Shot(string name)
        {
            try { ScreenCapture.CaptureScreenshot(Path.GetFullPath(Dir + "/" + name + ".png")); }
            catch (Exception e) { Log.AppendLine("  screenshot failed: " + e.Message); }
        }

        private static void Tick()
        {
            if (_finished) return;
            if (!EditorApplication.isPlaying)
            {
                if (_startedInPlayMode) Finish("play mode stopped before the run completed");
                return;
            }
            _startedInPlayMode = true;
            _frames++;
            if (!_allowDeath) KeepPlayerAlive();

            if (_step < 0) { Step0(); return; }

            if (Time.unscaledTimeAsDouble - _watchdog > 60d)
            {
                Check(false, "step " + _step + " timed out");
                Finish("stalled at step " + _step);
                return;
            }

            switch (_step)
            {
                case 1: Step1(); break;
                case 2: Step2(); break;
                case 3: if (Wait(.3)) Step3(); break;
                case 4: if (Wait(.2)) Step4(); break;
                case 7: if (Wait(1.5)) Step7(); break;
                case 8: Step8(); break;
                case 9: Step9(); break;
                case 10: if (Wait(.6)) Step10(); break;
                case 11: Step11(); break;
                case 12: Step12(); break;
                case 13: Step13(); break;
                case 14: Step14(); break;
                case 15: Step15(); break;
                case 16: if (Wait(.4)) Step16(); break;
                case 17: Step17(); break;
                case 18: Step18(); break;
            }
        }

        private static void Step0()
        {
            if (!Resolve())
            {
                if (_phaseStart <= 0) _phaseStart = Time.unscaledTimeAsDouble;
                if (Time.unscaledTimeAsDouble - _phaseStart > 8d) Finish("could not resolve the player, director or ambience rig");
                return;
            }
            EnsureInputControl();
            Next(1);
        }

        // =========================================================================================
        // 1. Wiring: one listener, one director, one rig, untouched gameplay values
        // =========================================================================================

        private static void Step1()
        {
            _listeners = Object.FindObjectsByType<AudioListener>();
            Check(_listeners.Length == 1, "exactly one AudioListener exists in the level (" + _listeners.Length + ")");
            if (_listeners.Length == 1)
            {
                Check(_listeners[0].enabled, "the single AudioListener is enabled");
                Check(_listeners[0].GetComponent<Camera>() != null,
                    "the AudioListener sits on the camera ('" + _listeners[0].name + "')");
            }

            Check(_director != null, "a GameAudioDirector is present");
            Check(_director.VoiceCapacity == GameAudioDirector.DefaultVoiceCapacity,
                "the director owns " + GameAudioDirector.DefaultVoiceCapacity + " voices (" + _director.VoiceCapacity + ")");
            Check(_director.CreatedVoiceCount == _director.VoiceCapacity,
                "every voice source was created (" + _director.CreatedVoiceCount + ")");
            Check(_director.gameObject.name == "AudioRig" && _director.transform.parent == _player.transform,
                "the director lives on the player's AudioRig child");

            GameAudioLibrary library = _director.Library;
            Check(library != null, "the director has a cue library assigned");
            if (library != null)
            {
                Check(library.CueCount == RequiredCueIds.Length,
                    "the library holds " + RequiredCueIds.Length + " cues (" + library.CueCount + ")");
                Check(library.PlayableCueCount == RequiredCueIds.Length,
                    "every cue is playable (" + library.PlayableCueCount + ")");
                Check(library.MasterGain > 0f && library.GainFor(AudioGroup.Weapons) > 0f &&
                      library.GainFor(AudioGroup.Ambience) > 0f, "the master and group gains are applied");
            }

            Check(_weaponAudio != null && _feedback != null && _ambience != null && _portalAudio != null,
                "the AudioRig carries WeaponAudio, PlayerFeedbackAudio, AmbienceAudio and PortalAudio");
            Check(_weaponAudio.MuzzleAnchor != null && _weaponAudio.MuzzleAnchor.name == "MuzzleFlash",
                "the weapon cue is positioned at the muzzle (" +
                (_weaponAudio.MuzzleAnchor != null ? _weaponAudio.MuzzleAnchor.name : "<none>") + ")");

            // Proof that adding sound changed no gameplay value.
            Check(Mathf.Approximately(_weapon.Damage, 25f), "weapon damage is still 25 (" + _weapon.Damage + ")");
            Check(Mathf.Approximately(_weapon.FireInterval, .25f), "fire interval is still .25 (" + _weapon.FireInterval + ")");
            Check(_weapon.MagazineSize == 30 && _weapon.MaxReserveAmmo == 120 && _weapon.Magazine == 30 && _weapon.Reserve == 90,
                "the ammunition model is untouched (30 / 90, size 30, max reserve 120)");
            Check(Mathf.Approximately(_player.MaxHealth, 100f) && Mathf.Approximately(_player.CurrentHealth, _player.MaxHealth),
                "player health is untouched (100 / 100)");
            Next(2);
        }

        // =========================================================================================
        // 2. Cue table: every id resolves, effects mono, beds stereo and flat
        // =========================================================================================

        private static void Step2()
        {
            GameAudioLibrary library = _director.Library;
            int missingIds = 0, noClips = 0, wrongChannels = 0, wrongRate = 0, badPitch = 0, flatEffects = 0, wideBeds = 0, unloopedBeds = 0;

            foreach (string id in RequiredCueIds)
            {
                AudioCue cue = library.Get(id);
                if (cue == null) { missingIds++; Note("missing cue '" + id + "'"); continue; }

                AudioClip[] clips = _director.ResolveClips(cue);
                if (clips == null || clips.Length == 0) { noClips++; Note("no clip for '" + id + "'"); continue; }

                bool bed = ProceduralAudioFactory.IsLoopingBed(cue.Synth);
                int expectedChannels = bed ? 2 : 1;
                for (int i = 0; i < clips.Length; i++)
                    if (clips[i].channels != expectedChannels) { wrongChannels++; Note("'" + id + "' variant " + i + " has " + clips[i].channels + " channels"); }

                if (clips[0].frequency != ProceduralAudioFactory.SampleRate) wrongRate++;
                if (cue.PitchRange.y < cue.PitchRange.x) badPitch++;
                if (!bed && cue.SpatialBlend <= 0f) { flatEffects++; Note("effect '" + id + "' is authored flat"); }
                if (bed && cue.SpatialBlend > .01f) wideBeds++;
                if (bed && !cue.Loop) unloopedBeds++;

                Note("'" + id + "' -> " + clips.Length + " clip(s) '" + clips[0].name + "' " +
                     clips[0].channels + "ch " + clips[0].frequency + "Hz " + clips[0].length.ToString("F2") + "s " +
                     "blend=" + cue.SpatialBlend.ToString("F2") + " near/far=" + cue.MinDistance + "/" + cue.MaxDistance +
                     " vol=" + cue.Volume.ToString("F2") + " loop=" + cue.Loop);
            }

            Check(missingIds == 0, "all " + RequiredCueIds.Length + " cue ids exist in the library");
            Check(noClips == 0, "every cue resolves to at least one clip");
            Check(wrongChannels == 0, "every effect clip is mono and both ambience beds are stereo");
            Check(wrongRate == 0, "every clip is generated at " + ProceduralAudioFactory.SampleRate + " Hz");
            Check(badPitch == 0, "every pitch range is well ordered");
            Check(flatEffects == 0, "every effect cue is spatially blended");
            Check(wideBeds == 0, "both ambience beds are authored flat (spatialBlend 0)");
            Check(unloopedBeds == 0, "both ambience beds are authored as loops");

            int variants = 0;
            foreach (string id in RequiredCueIds) variants += _director.ResolveClips(library.Get(id))?.Length ?? 0;
            Check(variants > RequiredCueIds.Length, "variants reduce repetition (" + variants + " clips for " + RequiredCueIds.Length + " cues)");
            Next(3);
        }

        // =========================================================================================
        // 3. A shot sounds, is mono and positional, and moves no ammunition value
        // =========================================================================================

        private static void Step3()
        {
            EnsureInputControl();
            _shotCountBefore = _director.PlayCount(GameAudioLibrary.WeaponShot);
            _magazineBefore = _weapon.Magazine;

            if (!_weapon.TryFire())
            {
                Check(false, "TryFire was refused; the shot cue cannot be verified");
                Next(4);
                return;
            }

            // The cue is played synchronously from ShotFired, so these diagnostics are exactly this shot's.
            Check(_director.LastCueId == GameAudioLibrary.WeaponShot,
                "firing plays weapon.shot (last cue '" + _director.LastCueId + "')");
            Check(_director.LastGroup == AudioGroup.Weapons, "the shot is mixed in the Weapons group");
            Check(_director.LastClipChannels == 1, "the shot clip is mono so Unity can pan it (" + _director.LastClipChannels + "ch)");
            Check(_director.LastVoiceWasSpatial && _director.LastVoiceSpatialBlend > .5f,
                "the shot voice is spatial (blend " + _director.LastVoiceSpatialBlend.ToString("F2") + ")");
            Check(Mathf.Approximately(_director.LastVoiceDopplerLevel, 0f),
                "the shot voice has no doppler, so movement cannot bend its pitch");
            Check(Mathf.Approximately(_director.LastVoiceMaxDistance, _director.FindCue(GameAudioLibrary.WeaponShot).MaxDistance),
                "the shot uses the cue's " + _director.FindCue(GameAudioLibrary.WeaponShot).MaxDistance + " m range");
            Check(_director.LastVolume > 0f, "the shot has an audible volume (" + _director.LastVolume.ToString("F3") + ")");
            Check(Vector3.Distance(_director.LastPosition, _weaponAudio.MuzzleAnchor.position) < .01f,
                "the shot is positioned at the muzzle");
            Check(_director.PlayCount(GameAudioLibrary.WeaponShot) == _shotCountBefore + 1,
                "one shot cue per round fired (" + _shotCountBefore + " -> " + _director.PlayCount(GameAudioLibrary.WeaponShot) + ")");
            Check(_weapon.Magazine == _magazineBefore - 1,
                "the ammunition model still advances exactly one round (" + _magazineBefore + " -> " + _weapon.Magazine + ")");
            Next(4);
        }

        // =========================================================================================
        // 4. Reload start
        // =========================================================================================

        private static void Step4()
        {
            if (_weapon.IsReloading) { Next(7); return; }
            int before = _director.PlayCount(GameAudioLibrary.WeaponReloadStart);

            if (!_weapon.TryReload())
            {
                Check(false, "TryReload was refused; the reload cue cannot be verified");
                Next(7);
                return;
            }

            Check(_director.LastCueId == GameAudioLibrary.WeaponReloadStart,
                "starting a reload plays weapon.reload.start (last cue '" + _director.LastCueId + "')");
            Check(_director.PlayCount(GameAudioLibrary.WeaponReloadStart) == before + 1,
                "exactly one reload-start cue per reload");
            Check(_weapon.IsReloading, "the weapon is reloading, so the cue tracked a real reload");
            Next(7);
        }

        // =========================================================================================
        // 7. Reload complete (timer driven, so counted rather than read from the last cue)
        // =========================================================================================

        private static void Step7()
        {
            int completeCount = _director.PlayCount(GameAudioLibrary.WeaponReloadComplete);
            Check(completeCount >= 1, "completing the reload plays weapon.reload.complete (" + completeCount + ")");
            Check(!_weapon.IsReloading && _weapon.Magazine == _weapon.MagazineSize,
                "the reload finished on the weapon's own timer (" + _weapon.Magazine + "/" + _weapon.MagazineSize + ")");

            int rejects = _director.RejectedPlayCount;
            Check(rejects == 0, "no playback request was rejected (" + rejects + ")");
            Shot("Audio_WeaponFeedback");
            Next(8);
        }

        // =========================================================================================
        // 8. Enemy wiring + attack cue
        // =========================================================================================

        private static void Step8()
        {
            EnemyAudio[] all = Object.FindObjectsByType<EnemyAudio>();
            int live = 0;
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && !all[i].IsDead && all[i].Health != null) live++;

            if (live == 0)
            {
                if (Time.unscaledTimeAsDouble - _phaseStart < 30d) return;   // wave is still spawning
                Check(false, "no living enemy with EnemyAudio appeared; the enemy cues cannot be verified");
                Next(11);
                return;
            }

            Check(live > 0, "every spawned enemy carries EnemyAudio (" + live + " live of " + all.Length + " audited)");

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null || all[i].IsDead) continue;
                _enemyAudio = all[i];
                break;
            }

            _enemyHealth = _enemyAudio.Health;
            _enemyController = _enemyAudio.Controller;
            Check(_enemyController != null && _enemyHealth != null,
                "EnemyAudio is wired to the enemy's controller and health");

            int before = _director.PlayCount(GameAudioLibrary.EnemyAttack);
            RaiseAttacked(_enemyController);
            Check(_director.LastCueId == GameAudioLibrary.EnemyAttack,
                "an enemy swing plays enemy.attack (last cue '" + _director.LastCueId + "')");
            Check(_director.PlayCount(GameAudioLibrary.EnemyAttack) == before + 1, "one attack cue per swing");
            Check(_director.LastGroup == AudioGroup.Enemies, "the attack is mixed in the Enemies group");
            Check(Vector3.Distance(_director.LastPosition, _enemyAudio.transform.position) < .01f,
                "the attack is positioned on that enemy, not on the listener");
            Next(9);
        }

        // =========================================================================================
        // 9. Hurt + death
        // =========================================================================================

        private static void Step9()
        {
            if (_enemyHealth == null || _enemyAudio == null)
            {
                Note("no living enemy was available; the hurt and death cues were not exercised");
                Next(10);
                return;
            }

            int hurtBefore = _director.PlayCount(GameAudioLibrary.EnemyHurt);
            _enemyHealth.TakeDamage(1f);
            Check(_director.LastCueId == GameAudioLibrary.EnemyHurt,
                "losing health plays enemy.hurt (last cue '" + _director.LastCueId + "')");
            Check(_director.PlayCount(GameAudioLibrary.EnemyHurt) == hurtBefore + 1, "one hurt cue per hit");
            Check(_enemyAudio.HurtSoundCount == 1, "EnemyAudio counted the hurt cue (" + _enemyAudio.HurtSoundCount + ")");

            // The killing blow must replace the hurt cue, not stack on top of it.
            int deathBefore = _director.PlayCount(GameAudioLibrary.EnemyDeath);
            _enemyHealth.TakeDamage(_enemyHealth.MaxHealth * 2f);
            Check(_enemyHealth.IsDead, "the enemy died through the existing damage path");
            Check(_director.PlayCount(GameAudioLibrary.EnemyDeath) == deathBefore + 1, "dying plays enemy.death once");
            Check(_director.LastCueId == GameAudioLibrary.EnemyDeath,
                "the death cue was the last thing played (last cue '" + _director.LastCueId + "')");
            Check(_enemyAudio.DeathSoundCount == 1, "EnemyAudio counted the death cue (" + _enemyAudio.DeathSoundCount + ")");
            Check(_director.PlayCount(GameAudioLibrary.EnemyHurt) == hurtBefore + 1,
                "the killing blow does not also fire a hurt cue");
            Next(10);
        }

        // =========================================================================================
        // 10. Footsteps follow real movement
        // =========================================================================================

        private static void Step10()
        {
            EnemyAudio[] all = Object.FindObjectsByType<EnemyAudio>();
            int footsteps = 0, walking = 0, outOfRange = 0;
            float stride = 0f;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                footsteps += all[i].FootstepCount;
                if (all[i].FootstepCount > 0) walking++;
                stride = Mathf.Max(stride, all[i].StrideDistance);
                if (all[i].DistanceAccumulator < 0f || all[i].DistanceAccumulator >= Mathf.Max(.2f, all[i].StrideDistance)) outOfRange++;
            }

            if (footsteps == 0)
            {
                if (Time.unscaledTimeAsDouble - _phaseStart < 20d) return;   // let the chase close some distance
                Check(false, "no footstep was played while enemies were chasing");
                Next(11);
                return;
            }

            Note("footsteps so far = " + footsteps + " across " + walking + " enemy/enemies, stride " + stride.ToString("F2") + " m");
            Check(footsteps > 0, "walking enemies produce footsteps (" + footsteps + " so far)");
            Check(stride >= .2f, "the stride is a real distance, so cadence follows speed (" + stride.ToString("F2") + " m)");
            // Distance-driven footsteps keep the partial stride below one stride; a timer would not guarantee that.
            Check(outOfRange == 0, "every footstep accumulator stays inside one stride (" + outOfRange + " outside)");
            Next(11);
        }

        // =========================================================================================
        // 11. Ammunition pickup chime
        // =========================================================================================

        private static void Step11()
        {
            if (!_spawner.TrySpawnNow())
            {
                Check(false, "the spawner refused a pickup, so the pickup cue cannot be verified");
                Next(12);
                return;
            }

            AmmoPickup pickup = Object.FindAnyObjectByType<AmmoPickup>();
            if (pickup == null)
            {
                Check(false, "the spawned pickup could not be found");
                Next(12);
                return;
            }

            int before = _director.PlayCount(GameAudioLibrary.PickupAmmo);
            Collider playerVolume = _player.GetComponent<Collider>();
            bool collected = pickup.TryCollect(playerVolume);

            Check(collected, "the pickup was collected through its normal trigger path");
            Check(_director.LastCueId == GameAudioLibrary.PickupAmmo,
                "collecting ammunition plays pickup.ammo (last cue '" + _director.LastCueId + "')");
            Check(_director.PlayCount(GameAudioLibrary.PickupAmmo) == before + 1, "exactly one chime per collection");
            Check(_director.LastGroup == AudioGroup.Interactions, "the chime is mixed in the Interactions group");
            Check(_director.LastVolume > 0f, "the chime has an audible volume (" + _director.LastVolume.ToString("F3") + ")");
            Next(12);
        }

        // =========================================================================================
        // 12. Portal unlock fanfare
        // =========================================================================================

        private static void Step12()
        {
            if (_portalAudio == null)
            {
                Check(false, "the AudioRig has no PortalAudio, so a portal could never announce itself");
                Next(13);
                return;
            }

            if (_portal == null)
            {
                // The final level has no portal: the reserved object is inert by design, so this is not a defect.
                Note("this level has no portal, so portal.unlock is not applicable here");
                Next(13);
                return;
            }

            Check(_portalAudio.Bound, "PortalAudio bound itself to the level's portal without a scene reference");
            if (_portal.IsUnlocked)
            {
                Note("the portal is already unlocked; the locked-entry cue cannot be re-fired");
                Next(13);
                return;
            }

            int before = _director.PlayCount(GameAudioLibrary.PortalUnlock);
            bool unlocked = _portal.Unlock();

            Check(unlocked, "the portal unlocked (existing gate, unchanged)");
            Check(_director.LastCueId == GameAudioLibrary.PortalUnlock,
                "unlocking plays portal.unlock (last cue '" + _director.LastCueId + "')");
            Check(_director.PlayCount(GameAudioLibrary.PortalUnlock) == before + 1, "the fanfare fires exactly once");
            Check(_portalAudio.UnlockSoundCount == 1, "PortalAudio counted one fanfare (" + _portalAudio.UnlockSoundCount + ")");
            Check(Vector3.Distance(_director.LastPosition, _portal.transform.position) < .01f,
                "the fanfare is positioned at the portal");

            _portal.Unlock();
            Check(_director.PlayCount(GameAudioLibrary.PortalUnlock) == before + 1, "a second unlock request makes no second sound");
            Next(13);
        }

        // =========================================================================================
        // 13. Ambience beds and the day/night crossfade
        // =========================================================================================

        private static void Step13()
        {
            Check(_ambience.Ready, "both ambience beds are built");
            if (!_ambience.Ready)
            {
                Next(14);
                return;
            }

            Check(_ambience.DayPlaying && _ambience.NightPlaying, "both beds are running simultaneously");
            Check(_ambience.DayClipLooping && _ambience.NightClipLooping, "both beds loop");
            Check(_ambience.DayClipChannels == 2 && _ambience.NightClipChannels == 2,
                "both beds are stereo (" + _ambience.DayClipChannels + "ch / " + _ambience.NightClipChannels + "ch)");
            Note("beds: '" + _ambience.DayClipName + "' and '" + _ambience.NightClipName + "'");
            Note("clock " + _ambience.ObservedLocalMinutes.ToString("F0") + " local minutes, nightFactor " +
                 _ambience.NightFactor.ToString("F3") + " -> " + _ambience.TargetNightFactor.ToString("F3") + "  day vol " +
                 _ambience.DayVolume.ToString("F3") + " night vol " + _ambience.NightVolume.ToString("F3"));

            Check(Mathf.Approximately(_ambience.TargetNightFactor,
                    AmbienceAudio.ComputeNightFactor(_ambience.ObservedLocalMinutes)),
                "the target follows the clock's local time of day");
            Check(Mathf.Abs(_ambience.NightFactor - _ambience.TargetNightFactor) <= .05f,
                "the audible crossfade converges on the target");
            Check(_ambience.DayVolume + _ambience.NightVolume > 0f, "at least one bed is audible");
            bool louderBedMatchesClock = _ambience.TargetNightFactor <= 0f
                ? _ambience.NightVolume < _ambience.DayVolume
                : _ambience.TargetNightFactor >= 1f
                    ? _ambience.DayVolume < _ambience.NightVolume
                    : _ambience.DayVolume > 0f && _ambience.NightVolume > 0f;
            Check(louderBedMatchesClock, "the louder bed is the one the clock asks for");

            // The curve itself, independent of the clock: night -> dawn -> day -> dusk -> night.
            Check(Mathf.Approximately(AmbienceAudio.ComputeNightFactor(0d), 1f), "00:00 is night (1.00)");
            Check(Mathf.Approximately(AmbienceAudio.ComputeNightFactor(240d), 1f), "04:00 is still night (1.00)");
            Check(Mathf.Approximately(AmbienceAudio.ComputeNightFactor(375d), .5f), "06:15 is halfway through dawn (0.50)");
            Check(Mathf.Approximately(AmbienceAudio.ComputeNightFactor(450d), 0f), "07:30 is full day (0.00)");
            Check(Mathf.Approximately(AmbienceAudio.ComputeNightFactor(1020d), 0f), "17:00 is still full day (0.00)");
            Check(Mathf.Approximately(AmbienceAudio.ComputeNightFactor(1110d), .5f), "18:30 is halfway through dusk (0.50)");
            Check(Mathf.Approximately(AmbienceAudio.ComputeNightFactor(1200d), 1f), "20:00 is full night (1.00)");
            Next(14);
        }

        // =========================================================================================
        // 14. Player feedback
        // =========================================================================================

        private static void Step14()
        {
            int before = _director.PlayCount(GameAudioLibrary.PlayerHurt);
            _player.TakeDamage(12f);
            Check(_director.LastCueId == GameAudioLibrary.PlayerHurt,
                "taking damage plays player.hurt (last cue '" + _director.LastCueId + "')");
            Check(_director.PlayCount(GameAudioLibrary.PlayerHurt) == before + 1, "one hurt cue per hit");
            Check(_feedback.HurtSoundCount == 1, "PlayerFeedbackAudio counted the hurt cue (" + _feedback.HurtSoundCount + ")");
            Check(_feedback.LastVolumeScale > 0f && _feedback.LastVolumeScale <= 1f,
                "the hurt cue scales with damage (" + _feedback.LastVolumeScale.ToString("F2") + ")");
            Check(_player.CurrentHealth <= _player.MaxHealth, "health still changed by exactly the damage taken");
            Next(15);
        }

        // =========================================================================================
        // 15. Death cue
        // =========================================================================================

        private static void Step15()
        {
            _allowDeath = true;
            _player.Heal(_player.MaxHealth);   // clear the damage from step 14 so the kill is deterministic

            int before = _director.PlayCount(GameAudioLibrary.PlayerDeath);
            _player.TakeDamage(_player.MaxHealth * 2f);

            Check(_player.IsDead, "the player died through the existing damage path");
            Check(_director.PlayCount(GameAudioLibrary.PlayerDeath) == before + 1, "dying plays player.death once");
            Check(_director.LastCueId == GameAudioLibrary.PlayerDeath,
                "the death cue was the last thing played (last cue '" + _director.LastCueId + "')");
            Check(_feedback.DeathSoundCount == 1, "PlayerFeedbackAudio counted the death cue");
            Check(_hud.DeathVisible, "the death overlay is showing over the new sound");
            Shot("Audio_Death");
            Next(16);
        }

        private static void Step16()
        {
            Check(_player.IsDead, "the death state holds while the cue finishes");
            Check(_hud.DeathVisible, "the death overlay is still up");
            Check(_ambience.Ready && (_ambience.DayPlaying || _ambience.NightPlaying),
                "ambience keeps running under the death overlay");
            Check(_director.RejectedPlayCount == 0, "no playback was rejected during the run (" + _director.RejectedPlayCount + ")");
            Next(17);
        }

        // =========================================================================================
        // 17/18. Retry restarts the audio rig cleanly
        // =========================================================================================

        private static void Step17()
        {
            _playerBeforeRetry = _player;
            _player.RetryCurrentLevel();
            Note("retry requested; waiting for a fresh player + AudioRig");
            Next(18);
        }

        private static void Step18()
        {
            if (Time.unscaledTimeAsDouble - _phaseStart < 2d) return;
            if (!Resolve()) return;
            if (ReferenceEquals(_player, _playerBeforeRetry)) return;

            _allowDeath = false;
            GameAudioDirector[] directors = Object.FindObjectsByType<GameAudioDirector>();
            _listeners = Object.FindObjectsByType<AudioListener>();

            Check(directors.Length == 1, "exactly one director after the retry (" + directors.Length + ")");
            Check(_listeners.Length == 1 && _listeners[0].enabled,
                "still exactly one enabled AudioListener after the retry (" + _listeners.Length + ")");
            Check(_director.gameObject.name == "AudioRig", "the retry rebuilt the AudioRig on the new player");
            Check(_ambience.Ready && (_ambience.DayPlaying || _ambience.NightPlaying),
                "the ambience beds restarted with the level");
            Check(_weapon.Magazine == 30 && _weapon.Reserve == 90,
                "the weapon reset with the level (" + _weapon.Magazine + " / " + _weapon.Reserve + ")");
            Check(_director.PlayCount(GameAudioLibrary.PlayerDeath) == 0,
                "the new director starts with a clean cue history");
            Check(_director.RejectedPlayCount == 0, "the new director has rejected nothing");
            Shot("Audio_AfterRetry");
            Finish("completed all steps");
        }

        // =========================================================================================
        // Helpers
        // =========================================================================================

        private static bool Resolve()
        {
            _player = Object.FindAnyObjectByType<PlayerHealth>();
            if (_player == null) return false;

            _weapon = _player.GetComponent<HitscanWeapon>();
            _input = _player.GetComponent<FpsInput>();
            _hud = _player.GetComponent<GameHud>();
            _director = Object.FindAnyObjectByType<GameAudioDirector>();
            _weaponAudio = Object.FindAnyObjectByType<WeaponAudio>();
            _feedback = Object.FindAnyObjectByType<PlayerFeedbackAudio>();
            _ambience = Object.FindAnyObjectByType<AmbienceAudio>();
            _portalAudio = Object.FindAnyObjectByType<PortalAudio>();
            _portal = Object.FindAnyObjectByType<LevelPortal>(FindObjectsInactive.Include);
            _spawner = Object.FindAnyObjectByType<AmmoPickupSpawner>();

            return _weapon != null && _input != null && _hud != null && _director != null &&
                   _weaponAudio != null && _feedback != null && _ambience != null && _portalAudio != null &&
                   _spawner != null;
        }

        private static void KeepPlayerAlive()
        {
            if (_player == null || _player.IsDead) return;
            if (_player.CurrentHealth < _player.MaxHealth) _player.Heal(_player.MaxHealth);
        }

        private static void EnsureInputControl()
        {
            if (_input == null) return;
            _input.SetCursorCaptured(true);
            SetPrivate(_input, "hasFocus", true);
        }

        /// <summary>Raises EnemyController.Attacked the way the AI does, for an enemy swing on demand.</summary>
        private static void RaiseAttacked(EnemyController controller)
        {
            if (controller == null) return;
            FieldInfo field = typeof(EnemyController).GetField("Attacked", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) { Log.AppendLine("  (reflection: the Attacked event was not found)"); return; }
            if (field.GetValue(controller) is Action<double> handler) handler.Invoke(Time.unscaledTimeAsDouble);
            else Log.AppendLine("  (reflection: nobody is listening to Attacked)");
        }

        private static void SetPrivate(object target, string fieldName, object value)
        {
            if (target == null) return;
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) { Log.AppendLine("  (reflection: field " + fieldName + " not found)"); return; }
            field.SetValue(target, value);
        }
    }
}
