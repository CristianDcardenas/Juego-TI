using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using JuegoTI.Audio;
using JuegoTI.Combat;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.Portal;
using JuegoTI.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Phase 7 audio prototype run. Proves the two imported clips are wired and behave, that the soundtrack
// survives a portal transition and a death/retry reload without restarting or duplicating, that exactly one
// Gun_shot report plays per round, and that none of it disturbs the clock, Time.timeScale or gameplay values.
public static class Phase7AudioPrototypeValidate
{
    private const string ReportRelPath = ".Aura/Automation/Phase7AudioPrototypeValidation.txt";
    private const string Level02Name = "Level02_CorruptedRuins";

    private static readonly StringBuilder Log = new StringBuilder();
    private static readonly List<string> Fails = new List<string>();
    private static readonly List<double> Rapids = new List<double>();

    private static bool hooked, finished, startedInPlayMode, deathRequested;
    private static int step = -1, frames;
    private static double phaseStart, watchdog;

    private static PlayerHealth player;
    private static HitscanWeapon weapon;
    private static FpsInput input;
    private static GameAudioDirector director;
    private static WeaponAudio weaponAudio;
    private static DayNightCycle clock;
    private static LevelPortal portal;
    private static GameSession session;
    private static MusicAudio music;

    private static AudioListener[] listeners;

    private static float musicPosBefore;
    private static ulong musicSourceId, playerIdBeforePortal, playerIdBeforeRetry;
    private static double rapidNextAt;
    private static int rapidPlayCountBefore, rapidSoundCountBefore;
    private static bool rapidStarted;
    private static float accelPosBefore, accelPitchBefore;
    private static double accelClockBefore, accelRealBefore;
    private static int accelPhase;
    private static bool sawAccelerating;

    public static string Execute()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FullReportPath));
        Log.Clear(); Fails.Clear(); Rapids.Clear();
        step = -1; finished = false; startedInPlayMode = false; frames = 0;
        deathRequested = false; accelPhase = 0; rapidStarted = false; sawAccelerating = false;
        Application.runInBackground = true;

        Log.AppendLine("PHASE 7 AUDIO PROTOTYPE - PLAY MODE RUN");
        Log.AppendLine("unity " + Application.unityVersion + "   scene at start = " + SceneManager.GetActiveScene().name);
        Log.AppendLine("runInBackground = " + Application.runInBackground);
        if (!hooked) { hooked = true; EditorApplication.update += Tick; }
        return "phase7 audio harness hooked -> " + ReportRelPath;
    }

    public static string Abort()
    {
        if (hooked) { EditorApplication.update -= Tick; hooked = false; }
        finished = true;
        Flush();
        return "phase7 audio harness unhooked";
    }

    private static string FullReportPath
    {
        get { return Path.Combine(Path.GetDirectoryName(Application.dataPath), ReportRelPath); }
    }

    private static void Flush()
    {
        try { File.WriteAllText(FullReportPath, Log.ToString()); } catch { }
    }

    private static void Check(bool condition, string message)
    {
        Log.AppendLine((condition ? "  PASS " : "  FAIL ") + message);
        if (!condition) Fails.Add(message);
    }

    private static void Note(string message) { Log.AppendLine("  .... " + message); }

    private static void Next(int nextStep)
    {
        step = nextStep;
        phaseStart = Time.unscaledTimeAsDouble;
        watchdog = phaseStart;
        Log.AppendLine();
        Log.AppendLine("-- step " + nextStep + " @ " + phaseStart.ToString("F2") + "s (frame " + frames + ")");
        Flush();
    }

    private static bool Wait(double seconds) { return Time.unscaledTimeAsDouble - phaseStart >= seconds; }

    private static void Finish(string reason)
    {
        if (finished) return;
        finished = true;
        if (hooked) { EditorApplication.update -= Tick; hooked = false; }
        Log.AppendLine();
        Log.AppendLine("RESULT: " + reason);
        Log.AppendLine(Fails.Count == 0 ? "ALL CHECKS PASSED" : "FAILURES: " + Fails.Count);
        foreach (string failure in Fails) Log.AppendLine("  FAIL " + failure);
        Flush();
        Debug.Log("[Phase7Audio] finished: " + reason + " (" + Fails.Count + " failures)");
    }

    private static void Tick()
    {
        if (finished) return;
        if (!EditorApplication.isPlaying)
        {
            if (startedInPlayMode) Finish("play mode stopped before the run completed");
            return;
        }
        startedInPlayMode = true;
        frames++;
        KeepPlayerAlive();

        if (step < 0) { Start0(); return; }

        if (Time.unscaledTimeAsDouble - watchdog > 45d)
        {
            Check(false, "step " + step + " timed out");
            Finish("stalled at step " + step);
            return;
        }

        switch (step)
        {
            case 1: Step1(); break;
            case 2: if (Wait(2.0)) Step2(); break;
            case 3: Step3(); break;
            case 4: Step4(); break;
            case 5: Step5(); break;
            case 6: Step6(); break;
            case 7: Step7(); break;
            case 8: Step8(); break;
            case 9: Step9(); break;
        }
    }

    private static void KeepPlayerAlive()
    {
        if (player == null || player.IsDead || deathRequested) return;
        player.Heal(player.MaxHealth);
        if (input != null)
        {
            SetPrivate(input, "hasFocus", true);
            // Re-capturing every frame would reset the input component's release latches; only take it once.
            // While the component is parked for step 5 it must not be asked to capture either: capturing clears
            // the clock's acceleration hold (FpsInput.SetCursorCaptured), which would undo the hold every frame.
            if (input.enabled && !input.CursorCaptured) input.SetCursorCaptured(true);
        }
    }

    private static void Start0()
    {
        if (phaseStart <= 0) phaseStart = Time.unscaledTimeAsDouble;
        if (!Resolve()) return;
        Next(1);
    }

    // =============================================================================
    // 1. Level 01 wiring: one listener, one music owner, music config, gameplay values
    // =============================================================================
    private static void Step1()
    {
        listeners = Object.FindObjectsByType<AudioListener>();
        Check(listeners.Length == 1, "exactly one AudioListener exists in Level01 (" + listeners.Length + ")");
        if (listeners.Length == 1)
        {
            Check(listeners[0].enabled, "the single AudioListener is enabled");
            Check(listeners[0].GetComponent<Camera>() != null,
                "the AudioListener sits on the gameplay camera ('" + listeners[0].name + "')");
        }

        GameAudioDirector[] directors = Object.FindObjectsByType<GameAudioDirector>();
        Check(directors.Length == 1, "exactly one GameAudioDirector exists in Level01 (" + directors.Length + ")");

        MusicAudio[] owners = Object.FindObjectsByType<MusicAudio>(FindObjectsInactive.Include);
        Check(owners.Length == 1, "exactly one MusicAudio owner exists in Level01 (" + owners.Length + ")");
        Check(MusicAudio.AcceptedCount == 1 && MusicAudio.RejectedCount == 0,
            "the first music owner was accepted and nothing was rejected yet (accepted " +
            MusicAudio.AcceptedCount + " / rejected " + MusicAudio.RejectedCount + ")");

        music = MusicAudio.Instance;
        Check(music != null, "a persistent music owner exists");
        if (music != null)
        {
            Check(music.IsOwner, "it reports itself as the owner");
            Check(music.Source != null, "it built an AudioSource");
            Check(music.IsPlaying, "MAINSOUNDTRACK IS PLAYING");
            Check(music.IsLooping, "the bed loops");
            Check(Mathf.Approximately(music.SpatialBlend, 0f), "the bed is 2D (spatialBlend " + music.SpatialBlend + ")");
            Check(Mathf.Approximately(music.Pitch, 1f), "the bed pitch is pinned to 1 (" + music.Pitch + ")");
            Check(music.Source != null && Mathf.Approximately(music.Source.dopplerLevel, 0f),
                "the bed has no doppler, so movement cannot bend it");
            Check(Mathf.Approximately(music.EffectiveVolume, .35f),
                "the bed volume is the authored 0.35 (" + music.EffectiveVolume.ToString("F3") + ")");
            Check(music.ClipName == "MainSoundtrack", "the bed plays 'MainSoundtrack' (clip '" + music.ClipName + "')");
            Note("soundtrack length = " + music.ClipLength.ToString("F2") + " s");
            Check(music.Source != null && music.Source.loop, "AudioSource.loop is true");
            Check(music.Source != null && music.Source.playOnAwake == false, "the source is driven by code, not playOnAwake");
        }

        AudioCue shot = director != null ? director.FindCue(GameAudioLibrary.WeaponShot) : null;
        if (shot != null)
        {
            Check(shot.HasAuthoredClips, "the weapon.shot cue has an authored clip");
            Check(shot.Clips != null && shot.Clips.Length == 1 && shot.Clips[0] != null && shot.Clips[0].name == "Gun_shot",
                "the cue's authored clip is Gun_shot (" +
                (shot.Clips != null && shot.Clips.Length > 0 && shot.Clips[0] != null ? shot.Clips[0].name : "<none>") + ")");
            Check(Mathf.Approximately(shot.Volume, .8f), "the cue volume is 0.80 (" + shot.Volume.ToString("F2") + ")");
            Check(Mathf.Approximately(shot.SpatialBlend, 0f), "the cue is 2D (spatialBlend " + shot.SpatialBlend.ToString("F2") + ")");
            Check(!shot.Loop, "the cue does not loop");
        }
        else Check(false, "the weapon.shot cue is missing from the library");

        Check(weapon != null && Mathf.Approximately(weapon.Damage, 25f), "weapon damage is still 25 (" + (weapon != null ? weapon.Damage : -1f) + ")");
        Check(weapon != null && Mathf.Approximately(weapon.FireInterval, .25f), "fire interval is still 0.25 (" + (weapon != null ? weapon.FireInterval : -1f) + ")");
        Check(Mathf.Approximately(Time.timeScale, 1f), "Time.timeScale is 1 (" + Time.timeScale + ")");
        Check(session != null, "the persistent GameSession exists");

        if (music != null && music.Source != null)
        {
            musicPosBefore = music.PlaybackPosition;
            musicSourceId = Id(music.Source);
            Note("music position at boot = " + musicPosBefore.ToString("F2") + " s, source id " + musicSourceId);
        }
        Next(2);
    }

    // =============================================================================
    // 2. The bed keeps running and advancing on its own
    // =============================================================================
    private static void Step2()
    {
        if (music == null) { Finish("the music owner disappeared before step 2"); return; }
        float now = music.PlaybackPosition;
        Check(music.IsPlaying, "the bed is still playing 2 s later");
        Check(now > musicPosBefore + 1.5f, "the bed advanced with real time (" + musicPosBefore.ToString("F2") + " -> " + now.ToString("F2") + " s)");
        Check(music.Source != null && Id(music.Source) == musicSourceId,
            "the same AudioSource is still playing (no restart)");
        Next(3);
    }

    // =============================================================================
    // 3. One shot: exactly one Gun_shot playback, and no gameplay drift
    // =============================================================================
    private static void Step3()
    {
        if (weapon == null || weapon.IsReloading) return;
        int cueBefore = director.PlayCount(GameAudioLibrary.WeaponShot);
        int soundBefore = weaponAudio.ShotSoundCount;
        int magBefore = weapon.Magazine;

        bool fired = weapon.TryFire();
        Check(fired, "the weapon fired through its own TryFire path");
        if (!fired) { Finish("the weapon refused to fire; the shot cue cannot be verified"); return; }

        Check(director.PlayCount(GameAudioLibrary.WeaponShot) == cueBefore + 1,
            "exactly ONE weapon.shot playback for one round (" + cueBefore + " -> " + director.PlayCount(GameAudioLibrary.WeaponShot) + ")");
        Check(weaponAudio.ShotSoundCount == soundBefore + 1,
            "WeaponAudio counted exactly one shot sound (" + soundBefore + " -> " + weaponAudio.ShotSoundCount + ")");
        Check(director.LastCueId == GameAudioLibrary.WeaponShot, "the last cue was weapon.shot ('" + director.LastCueId + "')");
        Check(director.LastGroup == AudioGroup.Weapons, "the shot is mixed in the Weapons group");
        Check(Mathf.Approximately(director.LastVoiceSpatialBlend, 0f),
            "the shot voice is 2D (blend " + director.LastVoiceSpatialBlend.ToString("F2") + ")");
        Check(director.LastClipName == "Gun_shot_SingleReport",
            "the shot plays the single-report slice cut from Gun_shot ('" + director.LastClipName + "')");
        Check(weaponAudio.SingleShotLength > .2f && weaponAudio.SingleShotLength < 1.5f,
            "one report per shot, not the whole 8.52 s burst (" + weaponAudio.SingleShotLength.ToString("F2") + " s)");
        Check(director.LastClipChannels == 2, "the slice keeps the source's stereo (" + director.LastClipChannels + "ch)");
        Note("gun effective volume = " + director.LastVolume.ToString("F3") + " (cue 0.80 x weapons 0.80 x master 0.85)");
        if (music != null)
        {
            Check(director.LastVolume > music.EffectiveVolume,
                "the shot is louder than the bed (gun " + director.LastVolume.ToString("F3") + " vs music " +
                music.EffectiveVolume.ToString("F3") + ", " +
                (20 * Math.Log10(director.LastVolume / Mathf.Max(.0001f, music.EffectiveVolume))).ToString("F1") + " dB above it)");
        }
        Check(weapon.Magazine == magBefore - 1, "one round was consumed (" + magBefore + " -> " + weapon.Magazine + ")");
        Check(Mathf.Approximately(weapon.Damage, 25f), "damage unchanged at 25");
        Check(Mathf.Approximately(weapon.FireInterval, .25f), "fire interval unchanged at 0.25");
        Check(Mathf.Approximately(Time.timeScale, 1f), "Time.timeScale is still 1 after firing");
        Next(4);
    }

    // =============================================================================
    // 4. Rapid fire: one playback per round, overlapping tails, no per-frame retrigger
    // =============================================================================
    private static void Step4()
    {
        if (!rapidStarted)
        {
            rapidStarted = true;
            rapidPlayCountBefore = director.PlayCount(GameAudioLibrary.WeaponShot);
            rapidSoundCountBefore = weaponAudio.ShotSoundCount;
            rapidNextAt = Time.timeAsDouble;
        }

        if (Rapids.Count < 5)
        {
            if (Time.timeAsDouble >= rapidNextAt)
            {
                if (weapon.TryFire()) Rapids.Add(weapon.LastShotTime);
                rapidNextAt = Time.timeAsDouble + .02;
            }
            return;
        }

        Check(Rapids.Count == 5, "five rounds were fired (" + Rapids.Count + ")");
        int played = director.PlayCount(GameAudioLibrary.WeaponShot) - rapidPlayCountBefore;
        Check(played == 5, "exactly one playback per round across rapid fire (" + rapidPlayCountBefore + " -> " +
                           director.PlayCount(GameAudioLibrary.WeaponShot) + ", delta " + played + ")");
        Check(weaponAudio.ShotSoundCount - rapidSoundCountBefore == 5,
            "WeaponAudio counted exactly five shot sounds (" + (weaponAudio.ShotSoundCount - rapidSoundCountBefore) + ")");

        double minGap = double.MaxValue, maxGap = 0;
        for (int i = 1; i < Rapids.Count; i++)
        {
            double gap = Rapids[i] - Rapids[i - 1];
            if (gap < minGap) minGap = gap;
            if (gap > maxGap) maxGap = gap;
        }
        Note("shot gaps: min " + minGap.ToString("F3") + " s, max " + maxGap.ToString("F3") + " s");
        Check(minGap >= .24d, "audio never drove the cadence: the 0.25 s interval held (min gap " + minGap.ToString("F3") + " s)");
        Check(director.ActiveVoiceCount >= 2,
            "shot tails overlap on the voice pool (" + director.ActiveVoiceCount + " voices sounding)");
        Next(5);
    }

    // =============================================================================
    // 5. Day/night acceleration (the T key path) must not touch audio or timeScale
    // =============================================================================
    private static void Step5()
    {
        // The player input component forwards the T key into this clock on every frame, so it is parked for
        // the test and the clock's own public hooks are driven instead - the same path it feeds.
        if (accelPhase == 0)
        {
            input.enabled = false;
            accelPhase = 1;
            return;
        }
        if (accelPhase == 1)
        {
            clock.UseExternalAccelerationInput(true);
            accelPhase = 2;
            return;
        }
        if (accelPhase == 2)
        {
            // One Update with nothing held clears the release latch, so the hold below can take effect.
            accelPhase = 3;
            return;
        }
        if (accelPhase == 3)
        {
            accelClockBefore = session != null ? session.CurrentTime : 0d;
            accelPosBefore = music != null ? music.PlaybackPosition : 0f;
            accelPitchBefore = music != null ? music.Pitch : 0f;
            accelRealBefore = Time.unscaledTimeAsDouble;
            sawAccelerating = false;
            clock.SetAccelerationHeld(true);
            accelPhase = 4;
            phaseStart = Time.unscaledTimeAsDouble;
            Note("acceleration held; clock " + accelClockBefore.ToString("F2") + " min, music " + accelPosBefore.ToString("F2") + " s");
            return;
        }

        // A held key re-asserts the hold on every frame in the production path (FpsInput.Update), so the hold is
        // driven the same way here instead of once - the clock's release latch and a focus blip both drop a
        // single-shot hold, and this is what a real keyboard hold looks like to the clock.
        if (!Wait(2.0))
        {
            clock.SetAccelerationHeld(true);
            if (clock.IsAccelerating) sawAccelerating = true;
            return;
        }

        double accelClockAfter = session != null ? session.CurrentTime : 0d;
        if (clock.IsAccelerating) sawAccelerating = true;
        string stateWhileHeld = "externalInput=" + ReadPrivate(clock, "externalInput") + " externalHeld=" + ReadPrivate(clock, "externalHeld") +
             " requireRelease=" + ReadPrivate(clock, "requireRelease") + " suspended=" + ReadPrivate(clock, "suspended") +
             " hasFocus=" + ReadPrivate(clock, "hasFocus");
        float posAfter = music != null ? music.PlaybackPosition : 0f;
        float pitchAfter = music != null ? music.Pitch : 0f;
        double realElapsed = Time.unscaledTimeAsDouble - accelRealBefore;
        clock.SetAccelerationHeld(false);
        clock.UseExternalAccelerationInput(false);   // hand the action back to the player input component
        input.enabled = true;
        // Parking the component dropped its captured cursor, and the weapon refuses to fire without CanControl,
        // so gameplay control has to be handed back before the shot below is attempted.
        SetPrivate(input, "hasFocus", true);
        input.SetCursorCaptured(true);

        Check(sawAccelerating, "the clock really was accelerating (IsAccelerating observed = " + sawAccelerating + ")");
        Note("clock state while held: " + stateWhileHeld + ", rate " + clock.MinutesPerRealSecond + " min/s at " + clock.AccelerationMultiplier + "x");
        // The accelerated rate, not an absolute minute count: 2 s of real time is 2 x 4.25 x 8 at the default 8x.
        double baseDelta = realElapsed * clock.MinutesPerRealSecond;
        double accelDelta = accelClockAfter - accelClockBefore;
        Check(accelDelta > baseDelta * clock.AccelerationMultiplier * .8d,
            "acceleration advanced the global clock only, at the accelerated rate (" + accelClockBefore.ToString("F2") +
            " -> " + accelClockAfter.ToString("F2") + " min, delta " + accelDelta.ToString("F2") + " min vs " +
            baseDelta.ToString("F2") + " min unaccelerated, in " + realElapsed.ToString("F2") + " s)");
        Check(Mathf.Approximately(pitchAfter, accelPitchBefore), "the soundtrack pitch did not change (" + pitchAfter + ")");
        float musicDelta = posAfter - accelPosBefore;
        Check(musicDelta > 0f && Math.Abs(musicDelta - realElapsed) < .6d,
            "the soundtrack advanced with real time, not with the accelerated clock (" + musicDelta.ToString("F2") +
            " s of audio for " + realElapsed.ToString("F2") + " s of real time)");
        Check(Mathf.Approximately(Time.timeScale, 1f), "Time.timeScale stayed 1 during acceleration (" + Time.timeScale + ")");

        // A shot fired while the clock is accelerated must still be exactly one playback at the same cadence.
        int before = director.PlayCount(GameAudioLibrary.WeaponShot);
        bool fired = weapon.TryFire();
        Check(fired && director.PlayCount(GameAudioLibrary.WeaponShot) == before + 1,
            "a shot under acceleration still plays exactly one report (" + before + " -> " + director.PlayCount(GameAudioLibrary.WeaponShot) + ")");
        Check(Mathf.Approximately(weapon.FireInterval, .25f), "the fire interval is untouched by acceleration");
        Next(6);
    }

    // =============================================================================
    // 6. Portal transition into Level02
    // =============================================================================
    private static void Step6()
    {
        if (music != null && music.Source != null)
        {
            musicPosBefore = music.PlaybackPosition;
            musicSourceId = Id(music.Source);
        }
        playerIdBeforePortal = player != null ? Id(player) : 0UL;
        Note("before the portal: music " + musicPosBefore.ToString("F2") + " s, source id " + musicSourceId +
             ", scene " + SceneManager.GetActiveScene().name);

        Check(portal != null, "a LevelPortal exists in Level01");
        if (portal != null && !portal.IsUnlocked) portal.Unlock();

        SceneTransitionService service = SceneTransitionService.GetOrCreate();
        bool begun = service != null && portal != null &&
                     service.BeginTransition(portal.DestinationScene, portal.HandoffLocalMinutes, "Phase7AudioPrototype");
        Check(begun, "the portal's own transition service accepted the load request");
        Next(7);
    }

    // =============================================================================
    // 7. Level 02: the bed continued, it did not restart and did not duplicate
    // =============================================================================
    private static void Step7()
    {
        if (SceneManager.GetActiveScene().name != Level02Name) return;
        if (!Wait(1.5)) return;
        if (!Resolve()) return;
        if (Id(player) == playerIdBeforePortal) return;

        listeners = Object.FindObjectsByType<AudioListener>();
        Check(listeners.Length == 1, "still exactly one AudioListener in Level02 (" + listeners.Length + ")");

        GameAudioDirector[] directors = Object.FindObjectsByType<GameAudioDirector>();
        Check(directors.Length == 1, "exactly one GameAudioDirector in Level02 (" + directors.Length + ")");

        MusicAudio[] owners = Object.FindObjectsByType<MusicAudio>(FindObjectsInactive.Include);
        Check(owners.Length == 1, "exactly one MusicAudio survives the level change (" + owners.Length + ")");
        Check(MusicAudio.AcceptedCount == 1, "the bed was never re-owned (accepted " + MusicAudio.AcceptedCount + ")");
        Check(MusicAudio.RejectedCount == 1,
            "Level02's own copy rejected itself instead of starting a second bed (rejected " + MusicAudio.RejectedCount + ")");

        music = MusicAudio.Instance;
        Check(music != null && music.IsPlaying, "the soundtrack is still playing in Level02");
        if (music != null && music.Source != null)
        {
            Check(Id(music.Source) == musicSourceId,
                "it is the very same AudioSource (" + musicSourceId + " -> " + Id(music.Source) + ")");
            float now = music.PlaybackPosition;
            Check(now > musicPosBefore + 1f,
                "it continued from where it was instead of restarting (" + musicPosBefore.ToString("F2") + " -> " + now.ToString("F2") + " s)");
            Check(now > 3f, "the position is nowhere near zero, so nothing restarted it (" + now.ToString("F2") + " s)");
            Check(Mathf.Approximately(music.EffectiveVolume, .35f), "the volume is unchanged (" + music.EffectiveVolume.ToString("F3") + ")");
            Check(Mathf.Approximately(music.SpatialBlend, 0f) && Mathf.Approximately(music.Pitch, 1f), "still 2D at pitch 1");
        }

        // The fresh level already reset the weapon; check that before the test shot spends a round.
        Check(weapon.MagazineSize == 30 && weapon.Magazine == 30 && weapon.Reserve == 90,
            "the weapon reset with the new level (" + weapon.Magazine + " / " + weapon.Reserve + ")");
        int before = director.PlayCount(GameAudioLibrary.WeaponShot);
        bool fired = weapon.TryFire();
        Check(fired && director.PlayCount(GameAudioLibrary.WeaponShot) == before + 1,
            "Gun_shot still plays exactly once per round in Level02 (" + before + " -> " + director.PlayCount(GameAudioLibrary.WeaponShot) + ")");
        Check(director.LastClipName == "Gun_shot_SingleReport", "Level02 plays the same single-report slice ('" + director.LastClipName + "')");
        Check(Mathf.Approximately(weapon.Damage, 25f) && Mathf.Approximately(weapon.FireInterval, .25f), "damage 25 / interval 0.25 in Level02");
        Check(Mathf.Approximately(Time.timeScale, 1f), "Time.timeScale is 1 in Level02");
        Next(8);
    }

    // =============================================================================
    // 8. Death and retry in Level02
    // =============================================================================
    private static void Step8()
    {
        deathRequested = true;
        playerIdBeforeRetry = Id(player);
        musicPosBefore = music != null ? music.PlaybackPosition : 0f;
        musicSourceId = music != null && music.Source != null ? Id(music.Source) : 0UL;

        player.TakeDamage(player.MaxHealth * 2f);
        Check(player.IsDead, "the player died through the existing damage path");
        Note("retrying from music position " + musicPosBefore.ToString("F2") + " s, source id " + musicSourceId);
        player.RetryCurrentLevel();
        Next(9);
    }

    // =============================================================================
    // 9. After the reload: still one bed, still continuous, gun still works
    // =============================================================================
    private static void Step9()
    {
        if (!Wait(1.5)) return;
        if (!Resolve()) return;
        if (Id(player) == playerIdBeforeRetry) return;
        if (player.IsDead) return;
        deathRequested = false;

        listeners = Object.FindObjectsByType<AudioListener>();
        Check(listeners.Length == 1, "still exactly one AudioListener after the retry (" + listeners.Length + ")");

        MusicAudio[] owners = Object.FindObjectsByType<MusicAudio>(FindObjectsInactive.Include);
        Check(owners.Length == 1, "exactly one MusicAudio after the retry (" + owners.Length + ")");
        Check(MusicAudio.AcceptedCount == 1, "the bed was never re-owned after the retry (accepted " + MusicAudio.AcceptedCount + ")");
        Check(MusicAudio.RejectedCount == 2,
            "the reload's copy rejected itself too (rejected " + MusicAudio.RejectedCount + ")");

        music = MusicAudio.Instance;
        Check(music != null && music.IsPlaying, "the soundtrack is still playing after the retry");
        if (music != null && music.Source != null)
        {
            Check(Id(music.Source) == musicSourceId,
                "the retry did not replace the AudioSource (" + musicSourceId + " -> " + Id(music.Source) + ")");
            float now = music.PlaybackPosition;
            Check(now > musicPosBefore + .5f,
                "it resumed from its current position, not from the start (" + musicPosBefore.ToString("F2") + " -> " + now.ToString("F2") + " s)");
            Check(now > 3f, "no restart happened during the reload (" + now.ToString("F2") + " s)");
        }

        // The reload already reset the weapon; check that before the test shot spends a round.
        Check(weapon.Magazine == 30 && weapon.Reserve == 90, "the weapon reset with the retried level (" + weapon.Magazine + " / " + weapon.Reserve + ")");
        int before = director.PlayCount(GameAudioLibrary.WeaponShot);
        bool fired = weapon.TryFire();
        Check(fired && director.PlayCount(GameAudioLibrary.WeaponShot) == before + 1,
            "weapon audio still works after the retry (" + before + " -> " + director.PlayCount(GameAudioLibrary.WeaponShot) + ")");
        Check(Mathf.Approximately(weapon.Damage, 25f) && Mathf.Approximately(weapon.FireInterval, .25f), "damage 25 / interval 0.25 after the retry");
        Check(Mathf.Approximately(Time.timeScale, 1f), "Time.timeScale is 1 after the retry (" + Time.timeScale + ")");

        // The clock must never have gone backwards across portal + retry.
        Check(session != null && session.CurrentTime >= GameSession.DayStartTime && session.CurrentLevel == Level02Name,
            "the persistent session still owns the clock and the level ('" + (session != null ? session.CurrentLevel : "?") + "', " +
            (session != null ? session.CurrentTime.ToString("F2") : "?") + " min)");
        Finish("completed all steps");
    }

    // =============================================================================
    // Helpers
    // =============================================================================
    private static bool Resolve()
    {
        player = Object.FindAnyObjectByType<PlayerHealth>();
        if (player == null) return false;
        weapon = player.GetComponent<HitscanWeapon>();
        input = player.GetComponent<FpsInput>();
        director = Object.FindAnyObjectByType<GameAudioDirector>();
        weaponAudio = Object.FindAnyObjectByType<WeaponAudio>();
        clock = Object.FindAnyObjectByType<DayNightCycle>();
        portal = Object.FindAnyObjectByType<LevelPortal>(FindObjectsInactive.Include);
        session = GameSession.Instance;
        music = MusicAudio.Instance;
        return weapon != null && input != null && director != null && weaponAudio != null && clock != null;
    }

    private static void SetPrivate(object target, string fieldName, object value)
    {
        if (target == null) return;
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field != null) field.SetValue(target, value);
    }

    // Stable identity for a scene object across a scene load (GetInstanceID is retired in this editor).
    private static ulong Id(Object obj)
    {
        return obj == null ? 0UL : EntityId.ToULong(obj.GetEntityId());
    }

    private static object ReadPrivate(object target, string fieldName)
    {
        if (target == null) return "<null>";
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        return field != null ? field.GetValue(target) : "<missing>";
    }
}
