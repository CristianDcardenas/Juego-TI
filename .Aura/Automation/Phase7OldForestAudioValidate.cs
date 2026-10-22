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

// Proves the obsolete Level01 ambience bed (the procedural "forest" loop) is gone from normal gameplay while
// MainSoundtrack and the Gun_shot single report keep working across a Level01 retry, the portal and a Level02
// retry. Read-only with respect to gameplay: nothing here fires that the player could not fire.
public static class Phase7OldForestAudioValidate
{
    private const string ReportRelPath = ".Aura/Automation/Phase7OldForestAudioValidate.txt";
    private const string Level01Name = "Level01_CursedForest";
    private const string Level02Name = "Level02_CorruptedRuins";

    private static readonly StringBuilder Log = new StringBuilder();
    private static readonly List<string> Fails = new List<string>();

    private static bool hooked, finished, startedInPlayMode, deathRequested;
    private static int step = -1, frames;
    private static double phaseStart, watchdog;

    private static PlayerHealth player;
    private static HitscanWeapon weapon;
    private static FpsInput input;
    private static GameAudioDirector director;
    private static WeaponAudio weaponAudio;
    private static GameSession session;
    private static MusicAudio music;

    private static ulong musicSourceId, playerIdBefore;
    private static float musicPosBefore;
    private static int rejectedBefore;

    public static string Execute()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FullReportPath));
        Log.Clear(); Fails.Clear();
        step = -1; finished = false; startedInPlayMode = false; frames = 0; deathRequested = false;
        Application.runInBackground = true;

        Log.AppendLine("PHASE 7 - OLD LEVEL01 FOREST AUDIO REMOVAL - PLAY MODE RUN");
        Log.AppendLine("unity " + Application.unityVersion + "   scene at start = " + SceneManager.GetActiveScene().name);
        if (!hooked) { hooked = true; EditorApplication.update += Tick; }
        return "old forest audio harness hooked -> " + ReportRelPath;
    }

    public static string Abort()
    {
        if (hooked) { EditorApplication.update -= Tick; hooked = false; }
        finished = true;
        Flush();
        return "old forest audio harness unhooked";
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
        Debug.Log("[OldForestAudio] finished: " + reason + " (" + Fails.Count + " failures)");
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
            if (!input.CursorCaptured) input.SetCursorCaptured(true);
        }
    }

    private static void Start0()
    {
        if (phaseStart <= 0) phaseStart = Time.unscaledTimeAsDouble;
        if (!Resolve()) return;
        Next(1);
    }

    // =============================================================================
    // 1. Level 01: the old ambience bed is gone, MainSoundtrack is the only continuous bed
    // =============================================================================
    private static void Step1()
    {
        Check(SceneManager.GetActiveScene().name == Level01Name, "the run starts in Level01 (" + SceneManager.GetActiveScene().name + ")");

        AudioListener[] listeners = Object.FindObjectsByType<AudioListener>();
        Check(listeners.Length == 1, "exactly one AudioListener in Level01 (" + listeners.Length + ")");
        Check(Object.FindObjectsByType<GameAudioDirector>().Length == 1,
            "exactly one GameAudioDirector in Level01 (" + Object.FindObjectsByType<GameAudioDirector>().Length + ")");
        Check(Object.FindObjectsByType<MusicAudio>(FindObjectsInactive.Include).Length == 1,
            "exactly one persistent MusicAudio owner in Level01 (" + Object.FindObjectsByType<MusicAudio>(FindObjectsInactive.Include).Length + ")");

        // THE POINT OF THIS RUN: no ambience bed may exist in Level01 at all.
        List<AudioSource> ambience = AmbienceSources();
        Check(ambience.Count == 0,
            "NO old ambience/forest AudioSource exists in Level01 (" + ambience.Count + " found" + Describe(ambience) + ")");

        AmbienceAudio[] ambienceOwners = Object.FindObjectsByType<AmbienceAudio>(FindObjectsInactive.Include);
        Note("AmbienceAudio components present in Level01 = " + ambienceOwners.Length);
        foreach (AmbienceAudio owner in ambienceOwners)
            Check(!owner.enabled, "the Level01 AmbienceAudio component is disabled (enabled = " + owner.enabled + ")");

        music = MusicAudio.Instance;
        Check(music != null, "a persistent music owner exists");
        if (music != null)
        {
            Check(music.IsPlaying, "MAINSOUNDTRACK IS PLAYING");
            Check(music.IsLooping, "the bed loops");
            Check(Mathf.Approximately(music.SpatialBlend, 0f), "the bed is 2D (spatialBlend " + music.SpatialBlend + ")");
            Check(Mathf.Approximately(music.Pitch, 1f), "the bed pitch is 1 (" + music.Pitch + ")");
            Check(Mathf.Approximately(music.EffectiveVolume, .35f), "the bed volume is 0.35 (" + music.EffectiveVolume.ToString("F3") + ")");
            Check(music.ClipName == "MainSoundtrack", "the bed plays 'MainSoundtrack' ('" + music.ClipName + "')");
            musicPosBefore = music.PlaybackPosition;
            musicSourceId = music.Source != null ? Id(music.Source) : 0UL;
            Note("music position at boot = " + musicPosBefore.ToString("F2") + " s, source id " + musicSourceId);
        }

        // Exactly one continuous bed must be sounding, and it must be the soundtrack.
        List<AudioSource> looping = LoopingPlaying();
        Check(looping.Count == 1,
            "exactly one continuous looping source is sounding in Level01 (" + looping.Count + ": " + Names(looping) + ")");
        Check(looping.Count == 1 && looping[0].clip != null && looping[0].clip.name == "MainSoundtrack",
            "that one continuous source is MainSoundtrack");

        Check(Mathf.Approximately(Time.timeScale, 1f), "Time.timeScale is 1 (" + Time.timeScale + ")");
        Check(weapon != null && Mathf.Approximately(weapon.Damage, 25f), "weapon damage is still 25");
        Check(weapon != null && Mathf.Approximately(weapon.FireInterval, .25f), "fire interval is still 0.25");
        Next(2);
    }

    // =============================================================================
    // 2. The bed keeps advancing on the same source, still alone
    // =============================================================================
    private static void Step2()
    {
        if (music == null) { Finish("the music owner disappeared before step 2"); return; }
        float now = music.PlaybackPosition;
        Check(music.IsPlaying, "the bed is still playing 2 s later");
        Check(now > musicPosBefore + 1.5f, "the bed advanced with real time (" + musicPosBefore.ToString("F2") + " -> " + now.ToString("F2") + " s)");
        Check(music.Source != null && Id(music.Source) == musicSourceId, "the same AudioSource is still playing (no restart)");
        Check(AmbienceSources().Count == 0, "still no ambience source 2 s in");
        Next(3);
    }

    // =============================================================================
    // 3. Weapon report still works
    // =============================================================================
    private static void Step3()
    {
        if (weapon == null || weapon.IsReloading) return;
        int cueBefore = director.PlayCount(GameAudioLibrary.WeaponShot);
        int magBefore = weapon.Magazine;

        bool fired = weapon.TryFire();
        Check(fired, "the weapon fired through its own TryFire path");
        if (!fired) { Finish("the weapon refused to fire"); return; }

        Check(director.PlayCount(GameAudioLibrary.WeaponShot) == cueBefore + 1,
            "exactly ONE weapon.shot playback for one round (" + cueBefore + " -> " + director.PlayCount(GameAudioLibrary.WeaponShot) + ")");
        Check(director.LastClipName == "Gun_shot_SingleReport",
            "the shot plays Gun_shot_SingleReport ('" + director.LastClipName + "')");
        Check(Mathf.Approximately(director.LastVoiceSpatialBlend, 0f), "the shot voice is 2D (blend " + director.LastVoiceSpatialBlend.ToString("F2") + ")");
        Check(weaponAudio.SingleShotLength > .2f && weaponAudio.SingleShotLength < 1.5f,
            "one report per shot, not the 8.52 s burst (" + weaponAudio.SingleShotLength.ToString("F2") + " s)");
        Check(weapon.Magazine == magBefore - 1, "one round was consumed (" + magBefore + " -> " + weapon.Magazine + ")");
        Check(Mathf.Approximately(weapon.Damage, 25f) && Mathf.Approximately(weapon.FireInterval, .25f), "damage 25 / interval 0.25 unchanged");
        Check(Mathf.Approximately(Time.timeScale, 1f), "Time.timeScale is 1 after firing");
        Next(4);
    }

    // =============================================================================
    // 4. Die and retry Level01
    // =============================================================================
    private static void Step4()
    {
        deathRequested = true;
        playerIdBefore = Id(player);
        musicPosBefore = music != null ? music.PlaybackPosition : 0f;
        musicSourceId = music != null && music.Source != null ? Id(music.Source) : 0UL;
        rejectedBefore = MusicAudio.RejectedCount;

        player.TakeDamage(player.MaxHealth * 2f);
        Check(player.IsDead, "the player died through the existing damage path");
        Note("retrying Level01 from music position " + musicPosBefore.ToString("F2") + " s, source id " + musicSourceId +
             ", rejected so far " + rejectedBefore);
        player.RetryCurrentLevel();
        Next(5);
    }

    // =============================================================================
    // 5. Level 01 after the retry: the forest bed must not come back
    // =============================================================================
    private static void Step5()
    {
        if (!Wait(1.5)) return;
        if (!Resolve()) return;
        if (Id(player) == playerIdBefore) return;
        if (player.IsDead) return;
        deathRequested = false;

        Check(SceneManager.GetActiveScene().name == Level01Name, "the retry reloaded Level01 (" + SceneManager.GetActiveScene().name + ")");

        List<AudioSource> ambience = AmbienceSources();
        Check(ambience.Count == 0, "THE OLD FOREST SOUND DID NOT COME BACK (" + ambience.Count + " ambience sources" + Describe(ambience) + ")");

        AmbienceAudio[] ambienceOwners = Object.FindObjectsByType<AmbienceAudio>(FindObjectsInactive.Include);
        foreach (AmbienceAudio owner in ambienceOwners)
            Check(!owner.enabled, "the reloaded Level01 AmbienceAudio is still disabled (enabled = " + owner.enabled + ")");

        Check(Object.FindObjectsByType<AudioListener>().Length == 1, "still exactly one AudioListener after the retry");
        Check(Object.FindObjectsByType<GameAudioDirector>().Length == 1, "still exactly one GameAudioDirector after the retry");
        Check(Object.FindObjectsByType<MusicAudio>(FindObjectsInactive.Include).Length == 1, "still exactly one MusicAudio after the retry");
        Check(MusicAudio.AcceptedCount == 1, "the bed was never re-owned (accepted " + MusicAudio.AcceptedCount + ")");
        Check(MusicAudio.RejectedCount == rejectedBefore + 1,
            "the reload's copy rejected itself (rejected " + rejectedBefore + " -> " + MusicAudio.RejectedCount + ")");

        music = MusicAudio.Instance;
        Check(music != null && music.IsPlaying, "the soundtrack is still playing after the retry");
        if (music != null && music.Source != null)
        {
            Check(Id(music.Source) == musicSourceId, "the retry did not replace the AudioSource (" + musicSourceId + " -> " + Id(music.Source) + ")");
            float now = music.PlaybackPosition;
            Check(now > musicPosBefore + .5f, "it resumed from its position, not from the start (" + musicPosBefore.ToString("F2") + " -> " + now.ToString("F2") + " s)");
            Check(now > 3f, "no restart happened during the reload (" + now.ToString("F2") + " s)");
            Check(Mathf.Approximately(music.EffectiveVolume, .35f), "the volume is unchanged (" + music.EffectiveVolume.ToString("F3") + ")");
        }
        Check(LoopingPlaying().Count == 1, "still exactly one continuous bed sounding after the retry");

        Check(weapon.Magazine == 30 && weapon.Reserve == 90, "the weapon reset with the retried level (" + weapon.Magazine + " / " + weapon.Reserve + ")");
        int before = director.PlayCount(GameAudioLibrary.WeaponShot);
        bool fired = weapon.TryFire();
        Check(fired && director.PlayCount(GameAudioLibrary.WeaponShot) == before + 1, "Gun_shot still works after the Level01 retry (" + before + " -> " + director.PlayCount(GameAudioLibrary.WeaponShot) + ")");
        Check(Mathf.Approximately(weapon.Damage, 25f) && Mathf.Approximately(weapon.FireInterval, .25f), "damage 25 / interval 0.25 after the retry");
        Check(Mathf.Approximately(Time.timeScale, 1f), "Time.timeScale is 1 after the retry");
        Next(6);
    }

    // =============================================================================
    // 6. Portal into Level02
    // =============================================================================
    private static void Step6()
    {
        musicPosBefore = music != null ? music.PlaybackPosition : 0f;
        musicSourceId = music != null && music.Source != null ? Id(music.Source) : 0UL;
        playerIdBefore = Id(player);
        rejectedBefore = MusicAudio.RejectedCount;
        Note("before the portal: music " + musicPosBefore.ToString("F2") + " s, source id " + musicSourceId +
             ", scene " + SceneManager.GetActiveScene().name);

        LevelPortal portal = Object.FindAnyObjectByType<LevelPortal>(FindObjectsInactive.Include);
        Check(portal != null, "a LevelPortal exists in Level01");
        if (portal != null && !portal.IsUnlocked) portal.Unlock();

        SceneTransitionService service = SceneTransitionService.GetOrCreate();
        bool begun = service != null && portal != null &&
                     service.BeginTransition(portal.DestinationScene, portal.HandoffLocalMinutes, "OldForestAudioRemoval");
        Check(begun, "the portal's own transition service accepted the load request");
        Next(7);
    }

    // =============================================================================
    // 7. Level 02: the bed continued, and Level02's own audio was left alone
    // =============================================================================
    private static void Step7()
    {
        if (SceneManager.GetActiveScene().name != Level02Name) return;
        if (!Wait(1.5)) return;
        if (!Resolve()) return;
        if (Id(player) == playerIdBefore) return;

        Check(Object.FindObjectsByType<AudioListener>().Length == 1, "exactly one AudioListener in Level02");
        Check(Object.FindObjectsByType<GameAudioDirector>().Length == 1, "exactly one GameAudioDirector in Level02");
        Check(Object.FindObjectsByType<MusicAudio>(FindObjectsInactive.Include).Length == 1, "exactly one MusicAudio survives the level change");
        Check(MusicAudio.AcceptedCount == 1, "the bed was never re-owned (accepted " + MusicAudio.AcceptedCount + ")");
        Check(MusicAudio.RejectedCount == rejectedBefore + 1,
            "Level02's copy rejected itself instead of starting a second bed (rejected " + rejectedBefore + " -> " + MusicAudio.RejectedCount + ")");

        music = MusicAudio.Instance;
        Check(music != null && music.IsPlaying, "the soundtrack is still playing in Level02");
        if (music != null && music.Source != null)
        {
            Check(Id(music.Source) == musicSourceId, "it is the very same AudioSource (" + musicSourceId + " -> " + Id(music.Source) + ")");
            float now = music.PlaybackPosition;
            Check(now > musicPosBefore + .5f, "it continued instead of restarting (" + musicPosBefore.ToString("F2") + " -> " + now.ToString("F2") + " s)");
            Check(now > 3f, "the position is nowhere near zero (" + now.ToString("F2") + " s)");
        }

        // Level02 must be untouched: its own ambience system is still wired and running.
        AmbienceAudio[] level02Ambience = Object.FindObjectsByType<AmbienceAudio>(FindObjectsInactive.Include);
        Check(level02Ambience.Length == 1 && level02Ambience[0].enabled,
            "Level02's ambience component is still enabled, as before (" + (level02Ambience.Length > 0 ? level02Ambience[0].enabled.ToString() : "absent") + ")");
        Check(level02Ambience.Length == 1 && level02Ambience[0].Ready,
            "Level02 still builds its ambience beds (unchanged behaviour)");

        Check(weapon.MagazineSize == 30 && weapon.Magazine == 30 && weapon.Reserve == 90,
            "the weapon reset with the new level (" + weapon.Magazine + " / " + weapon.Reserve + ")");
        int before = director.PlayCount(GameAudioLibrary.WeaponShot);
        bool fired = weapon.TryFire();
        Check(fired && director.PlayCount(GameAudioLibrary.WeaponShot) == before + 1, "Gun_shot still plays exactly once per round in Level02 (" + before + " -> " + director.PlayCount(GameAudioLibrary.WeaponShot) + ")");
        Check(director.LastClipName == "Gun_shot_SingleReport", "Level02 plays the same single-report slice ('" + director.LastClipName + "')");
        Check(Mathf.Approximately(weapon.Damage, 25f) && Mathf.Approximately(weapon.FireInterval, .25f), "damage 25 / interval 0.25 in Level02");
        Check(Mathf.Approximately(Time.timeScale, 1f), "Time.timeScale is 1 in Level02");
        Next(8);
    }

    // =============================================================================
    // 8. Die and retry Level02
    // =============================================================================
    private static void Step8()
    {
        deathRequested = true;
        playerIdBefore = Id(player);
        musicPosBefore = music != null ? music.PlaybackPosition : 0f;
        musicSourceId = music != null && music.Source != null ? Id(music.Source) : 0UL;
        rejectedBefore = MusicAudio.RejectedCount;

        player.TakeDamage(player.MaxHealth * 2f);
        Check(player.IsDead, "the player died in Level02");
        Note("retrying Level02 from music position " + musicPosBefore.ToString("F2") + " s, source id " + musicSourceId);
        player.RetryCurrentLevel();
        Next(9);
    }

    // =============================================================================
    // 9. Level 02 after the retry
    // =============================================================================
    private static void Step9()
    {
        if (!Wait(1.5)) return;
        if (!Resolve()) return;
        if (Id(player) == playerIdBefore) return;
        if (player.IsDead) return;
        deathRequested = false;

        Check(Object.FindObjectsByType<AudioListener>().Length == 1, "exactly one AudioListener after the Level02 retry");
        Check(Object.FindObjectsByType<MusicAudio>(FindObjectsInactive.Include).Length == 1, "exactly one MusicAudio after the Level02 retry");
        Check(MusicAudio.AcceptedCount == 1, "the bed was never re-owned after the retry (accepted " + MusicAudio.AcceptedCount + ")");
        Check(MusicAudio.RejectedCount == rejectedBefore + 1,
            "the reload's copy rejected itself too (rejected " + rejectedBefore + " -> " + MusicAudio.RejectedCount + ")");

        music = MusicAudio.Instance;
        Check(music != null && music.IsPlaying, "the soundtrack is still playing after the Level02 retry");
        if (music != null && music.Source != null)
        {
            Check(Id(music.Source) == musicSourceId, "the retry did not replace the AudioSource (" + musicSourceId + " -> " + Id(music.Source) + ")");
            float now = music.PlaybackPosition;
            Check(now > musicPosBefore + .5f, "it resumed from its position (" + musicPosBefore.ToString("F2") + " -> " + now.ToString("F2") + " s)");
            Check(now > 3f, "no restart happened during the reload (" + now.ToString("F2") + " s)");
        }

        Check(weapon.Magazine == 30 && weapon.Reserve == 90, "the weapon reset with the retried level");
        int before = director.PlayCount(GameAudioLibrary.WeaponShot);
        bool fired = weapon.TryFire();
        Check(fired && director.PlayCount(GameAudioLibrary.WeaponShot) == before + 1, "weapon audio still works after the Level02 retry (" + before + " -> " + director.PlayCount(GameAudioLibrary.WeaponShot) + ")");
        Check(Mathf.Approximately(weapon.Damage, 25f) && Mathf.Approximately(weapon.FireInterval, .25f), "damage 25 / interval 0.25 after the retry");
        Check(Mathf.Approximately(Time.timeScale, 1f), "Time.timeScale is 1 after the retry");

        Check(session != null && session.CurrentLevel == Level02Name,
            "the persistent session still owns the clock and the level ('" + (session != null ? session.CurrentLevel : "?") + "', " +
            (session != null ? session.CurrentTime.ToString("F2") : "?") + " min)");
        Finish("completed all steps");
    }

    // =============================================================================
    // Helpers
    // =============================================================================
    private static bool IsAmbience(AudioSource source)
    {
        if (source == null) return false;
        if (source.name == "AmbienceDay" || source.name == "AmbienceNight") return true;
        return source.clip != null && source.clip.name.ToLowerInvariant().Contains("ambience");
    }

    private static List<AudioSource> AmbienceSources()
    {
        List<AudioSource> found = new List<AudioSource>();
        foreach (AudioSource source in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include))
            if (IsAmbience(source)) found.Add(source);
        return found;
    }

    private static List<AudioSource> LoopingPlaying()
    {
        List<AudioSource> found = new List<AudioSource>();
        foreach (AudioSource source in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include))
            if (source.isPlaying && source.loop && source.volume > .0001f) found.Add(source);
        return found;
    }

    private static string Names(List<AudioSource> sources)
    {
        StringBuilder builder = new StringBuilder();
        foreach (AudioSource source in sources)
        {
            if (builder.Length > 0) builder.Append(", ");
            builder.Append(source.name).Append("(").Append(source.clip != null ? source.clip.name : "<none>")
                   .Append(" vol ").Append(source.volume.ToString("F3")).Append(")");
        }
        return builder.ToString();
    }

    private static string Describe(List<AudioSource> sources) { return sources.Count == 0 ? "" : ": " + Names(sources); }

    private static bool Resolve()
    {
        player = Object.FindAnyObjectByType<PlayerHealth>();
        if (player == null) return false;
        weapon = player.GetComponent<HitscanWeapon>();
        input = player.GetComponent<FpsInput>();
        director = Object.FindAnyObjectByType<GameAudioDirector>();
        weaponAudio = Object.FindAnyObjectByType<WeaponAudio>();
        session = GameSession.Instance;
        music = MusicAudio.Instance;
        return weapon != null && input != null && director != null && weaponAudio != null;
    }

    private static void SetPrivate(object target, string fieldName, object value)
    {
        if (target == null) return;
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field != null) field.SetValue(target, value);
    }

    private static ulong Id(Object obj)
    {
        return obj == null ? 0UL : EntityId.ToULong(obj.GetEntityId());
    }
}
