using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using JuegoTI.Combat;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class AmmoRun1
{
    private const string Dir = ".Aura/Automation/Ammo";
    private static readonly StringBuilder Log = new StringBuilder();
    private static bool _hooked;
    private static int _step = -1;
    private static double _phaseStart;
    private static int _frames;
    private static bool _finished;
    private static double _watchdog;

    private static PlayerHealth _player;
    private static HitscanWeapon _weapon;
    private static FpsInput _input;
    private static GameHud _hud;
    private static AmmoPickupSpawner _spawner;

    private static AmmoPickup _pickupA, _pickupB;
    private static int _reserveBeforeFullTest;
    private static int _spawnCountBeforeDeathTest;
    private static int _playerInstanceBeforeRetry;
    private static bool _inputControlOk;
    private static int _shotsFired;
    private static readonly List<string> Failures = new List<string>();

    public static string Execute()
    {
        Directory.CreateDirectory(Dir);
        Log.Clear();
        Failures.Clear();
        Log.AppendLine("AMMO FEATURE PLAY MODE RUN 1");
        Log.AppendLine("scene at start = " + SceneManager.GetActiveScene().name);
        _step = -1; _finished = false; _frames = 0; _shotsFired = 0;
        _phaseStart = 0; _watchdog = 0;
        Hook();
        return "hooked; waiting for play mode";
    }

    private static void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        EditorApplication.update += Tick;
    }

    private static void Finish(string reason)
    {
        if (_finished) return;
        _finished = true;
        if (_hooked) { EditorApplication.update -= Tick; _hooked = false; }
        Log.AppendLine();
        Log.AppendLine("RESULT: " + reason);
        Log.AppendLine(Failures.Count == 0 ? "ALL CHECKS PASSED" : "FAILURES: " + Failures.Count);
        foreach (string f in Failures) Log.AppendLine("  FAIL " + f);
        try { File.WriteAllText(Path.GetFullPath(Dir + "/Run1Report.txt"), Log.ToString()); } catch { }
        Debug.Log("[AmmoValidation] finished: " + reason + " (" + Failures.Count + " failures)");
    }

    private static void Check(bool condition, string message)
    {
        Log.AppendLine((condition ? "  PASS " : "  FAIL ") + message);
        if (!condition) Failures.Add(message);
    }

    private static void Flush()
    {
        try { File.WriteAllText(Path.GetFullPath(Dir + "/Run1Report.txt"), Log.ToString()); } catch { }
    }

    private static void Next(int step)
    {
        _step = step;
        _phaseStart = Time.unscaledTimeAsDouble;
        _watchdog = _phaseStart;
        Log.AppendLine($"-- step {step} @ {_phaseStart:F2}s (frame {_frames})");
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
        if (!EditorApplication.isPlaying) { Finish("play mode is not active"); return; }
        _frames++;

        if (_step < 0) { Step0(); return; }

        // Watchdog: no phase may run longer than 25 s of real time.
        if (Time.unscaledTimeAsDouble - _watchdog > 25d)
        {
            Check(false, "step " + _step + " timed out");
            Finish("stalled at step " + _step);
            return;
        }

        switch (_step)
        {
            case 1: if (Wait(.5)) Step2(); break;
            case 2: if (Wait(.4)) Step3(); break;
            case 3: if (Wait(.5)) Step4(); break;
            case 4: if (Wait(.4)) Step5(); break;
            case 5: if (Wait(.3)) Step6(); break;
            case 6: if (Wait(.5)) Step7(); break;
            case 7: Step8(); break;
            case 8: if (Wait(.4)) Step9(); break;
            case 9: Step10(); break;
            case 10: if (Wait(1.5)) Step11(); break;
            case 11: Step12(); break;
            case 12: if (Wait(2.0) && Resolve() && _player.GetInstanceID() != _playerInstanceBeforeRetry) StepAfterRetry(); break;
        }
    }

    // ---------------------------------------------------------------- step 0
    private static void Step0()
    {
        if (!Resolve())
        {
            if (_phaseStart <= 0) _phaseStart = Time.unscaledTimeAsDouble;
            if (Time.unscaledTimeAsDouble - _phaseStart > 5d) Finish("could not resolve player/weapon/hud/spawner");
            return;
        }
        _phaseStart = 0;

        Log.AppendLine("WEAPON: magazine=" + _weapon.Magazine + " reserve=" + _weapon.Reserve +
                       " magazineSize=" + _weapon.MagazineSize + " maxReserve=" + _weapon.MaxReserveAmmo +
                       " reload=" + _weapon.ReloadSeconds.ToString("F2") + " damage=" + _weapon.Damage +
                       " fireInterval=" + _weapon.FireInterval);
        Log.AppendLine("HUD: displayedAmmo=\"" + _hud.DisplayedAmmo + "\" panelVisible=" + _hud.AmmoPanelVisible +
                       " state=\"" + _hud.DisplayedAmmoState + "\"");
        Log.AppendLine("INPUT: canControl=" + _input.CanControl + " cursorCaptured=" + _input.CursorCaptured);

        Check(_hud.AmmoPanelVisible, "ammunition panel exists and is active");
        Check(_hud.DisplayedAmmo == $"{_weapon.Magazine} / {_weapon.Reserve}",
            $"HUD text matches the weapon ({_hud.DisplayedAmmo})");
        Check(_hud.Weapon == _weapon, "HUD is bound to the player's HitscanWeapon");
        Check(Mathf.Approximately(_weapon.Damage, 25f) && Mathf.Approximately(_weapon.FireInterval, .25f),
            "weapon damage (25) and fire interval (.25) are unchanged");

        _inputControlOk = _input.CanControl;
        if (!_inputControlOk) { _input.SetCursorCaptured(true); _inputControlOk = _input.CanControl; }
        Log.AppendLine("  input after SetCursorCaptured(true): canControl=" + _input.CanControl);
        Check(_inputControlOk, "player input control is available for the firing tests");

        VerifyAmmoPanelGeometry();
        Shot("AmmoHud_Initial");
        Next(1);
    }

    private static void VerifyAmmoPanelGeometry()
    {
        RectTransform ammo = _hud.AmmoPanelRect;
        Check(ammo != null, "ammunition panel has a RectTransform");
        if (ammo == null) return;

        Check(Vector2.Distance(ammo.anchorMin, new Vector2(1, 0)) < .001f &&
              Vector2.Distance(ammo.anchorMax, new Vector2(1, 0)) < .001f,
            "panel is anchored to the bottom-right corner");

        Rect ammoRect = ScreenRect(ammo);
        Vector2 screen = new Vector2(Screen.width, Screen.height);
        Log.AppendLine($"  screen={screen} ammoRect={ammoRect}");
        Check(ammoRect.xMin >= screen.x * .5f, "panel sits in the right half of the screen");
        Check(ammoRect.yMin >= 0 && ammoRect.yMin <= 160f,
            "panel is anchored near the bottom edge (yMin=" + ammoRect.yMin.ToString("F0") + "px)");
        Check(ammoRect.xMax >= screen.x - 60f, "panel is anchored near the right edge (xMax=" + ammoRect.xMax.ToString("F0") + "px)");

        string[] others = { "HealthPanel", "ClockPanel", "TimeHint", "WavePanel", "PortalPanel", "WaveCountdown", "CompletionBanner" };
        Transform canvas = ammo.parent;
        foreach (string name in others)
        {
            Transform t = canvas.Find(name);
            if (t == null) { Log.AppendLine("  (no " + name + ")"); continue; }
            if (!t.gameObject.activeInHierarchy) { Log.AppendLine("  " + name + " inactive, skipped"); continue; }
            Rect other = ScreenRect(t as RectTransform);
            bool overlaps = ammoRect.Overlaps(other);
            Log.AppendLine($"  {name}: {other} overlapsAmmo={overlaps}");
            Check(!overlaps, "ammunition panel does not overlap " + name);
        }

        Rect centre = new Rect(screen.x * .5f - 40f, screen.y * .5f - 40f, 80f, 80f);
        Check(!ammoRect.Overlaps(centre), "ammunition panel does not cover the crosshair area");
    }

    private static Rect ScreenRect(RectTransform rt)
    {
        if (rt == null) return new Rect();
        var corners = new Vector3[4];
        rt.GetWorldCorners(corners);
        float minX = Mathf.Min(Mathf.Min(corners[0].x, corners[1].x), Mathf.Min(corners[2].x, corners[3].x));
        float maxX = Mathf.Max(Mathf.Max(corners[0].x, corners[1].x), Mathf.Max(corners[2].x, corners[3].x));
        float minY = Mathf.Min(Mathf.Min(corners[0].y, corners[1].y), Mathf.Min(corners[2].y, corners[3].y));
        float maxY = Mathf.Max(Mathf.Max(corners[0].y, corners[1].y), Mathf.Max(corners[2].y, corners[3].y));
        return new Rect(minX, minY, maxX - minX, maxY - minY);
    }

    // ---------------------------------------------------------------- step 2: spawn pickup A
    private static void Step2()
    {
        // Test-only: lower the reserve through the private field so a collected pickup must be clamped.
        SetPrivate(_weapon, "reserve", 110);
        Log.AppendLine("  reserve forced to 110 for the clamp test (weapon.Reserve=" + _weapon.Reserve + ")");

        bool spawned = _spawner.TrySpawnNow();
        Check(spawned, "spawner placed a pickup");
        _pickupA = spawned ? _spawner.ActivePickups[_spawner.ActivePickups.Count - 1] : null;
        if (_pickupA != null)
            Log.AppendLine("  pickup A at " + _pickupA.transform.position.ToString("F2") +
                           " active=" + _spawner.ActivePickupCount);
        Next(2);
    }

    // ---------------------------------------------------------------- step 3: validate placement
    private static void Step3()
    {
        Check(_pickupA != null, "pickup A exists");
        if (_pickupA == null) { Next(3); return; }

        Vector3 position = _pickupA.transform.position;
        Log.AppendLine("  pickup A position = " + position.ToString("F3"));

        bool groundHit = Physics.Raycast(position + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore);
        Check(groundHit && Mathf.Abs(hit.point.y + .3f - position.y) < .2f,
            $"pickup rests on the ground (ray hit {hit.point.y:F2}, pickup y {position.y:F2})");
        Check(hit.normal.y > .7f, "pickup rests on a walkable, non-vertical surface");

        Vector3 arenaCentre = _spawner.AreaCenter;
        Vector2 half = _spawner.AreaHalfExtents;
        Check(Mathf.Abs(position.x - arenaCentre.x) <= half.x + .5f && Mathf.Abs(position.z - arenaCentre.z) <= half.y + .5f,
            $"pickup is inside the playable field (|x|<={half.x:F1}, |z|<={half.y:F1})");

        float playerDistance = Vector3.Distance(_player.transform.position, position);
        Check(playerDistance >= 7.5f, $"pickup is not on top of the player ({playerDistance:F2} m)");

        bool navOk = UnityEngine.AI.NavMesh.SamplePosition(position, out UnityEngine.AI.NavMeshHit navHit, 2f, UnityEngine.AI.NavMesh.AllAreas);
        Check(navOk, "pickup is on the baked NavMesh (reachable, " + (navOk ? navHit.position.ToString("F2") : "no sample") + ")");

        int others = _spawner.ActivePickupCount - 1;
        Check(others == 0, "no other pickup is stacked on the same spot (" + others + " others)");

        Shot("AmmoPickup_InWorld");
        Next(3);
    }

    // ---------------------------------------------------------------- step 4: walk into pickup A
    private static void Step4()
    {
        if (_pickupA == null) { Next(4); return; }
        Vector3 target = _pickupA.transform.position;
        _player.transform.position = new Vector3(target.x, _player.transform.position.y, target.z);
        Physics.SyncTransforms();
        Log.AppendLine("  player teleported onto pickup A at " + _player.transform.position.ToString("F2"));
        Next(4);
    }

    // ---------------------------------------------------------------- step 5: collection result
    private static void Step5()
    {
        Check(_pickupA == null || _pickupA.IsCollected, "pickup A was collected by walking into it");
        Check(ReferenceEquals(_pickupA, null) || _pickupA.AcceptedAmount == 20,
            "the accepted amount was clamped to the free reserve space (20 of 30), got " +
            (ReferenceEquals(_pickupA, null) ? "n/a" : _pickupA.AcceptedAmount.ToString()));
        Check(_weapon.Reserve == 120, "reserve reached its configured limit and not one round more (" + _weapon.Reserve + ")");
        Check(_weapon.Reserve <= _weapon.MaxReserveAmmo, "reserve never exceeds maxReserveAmmo");
        Check(_hud.DisplayedAmmo == $"{_weapon.Magazine} / {_weapon.Reserve}",
            "HUD updated immediately after collection (" + _hud.DisplayedAmmo + ")");
        Log.AppendLine("  HUD state text after collection = \"" + _hud.DisplayedAmmoState + "\"");
        Log.AppendLine("  spawner: spawned=" + _spawner.TotalSpawnedCount + " collected=" + _spawner.TotalCollectedCount +
                       " active=" + _spawner.ActivePickupCount);
        Shot("AmmoHud_Collected");
        Next(5);
    }

    // ---------------------------------------------------------------- step 6: full-reserve refusal
    private static void Step6()
    {
        _reserveBeforeFullTest = _weapon.Reserve;
        bool spawned = _spawner.TrySpawnNow();
        Check(spawned, "a second pickup spawned for the full-reserve test");
        _pickupB = spawned ? _spawner.ActivePickups[_spawner.ActivePickups.Count - 1] : null;
        Next(6);
    }

    // ---------------------------------------------------------------- step 7: double-collect + full refusal
    private static void Step7()
    {
        Check(_pickupB != null, "pickup B exists");
        if (_pickupB == null) { Next(7); return; }

        Collider playerCollider = _player.GetComponent<Collider>();
        bool first = _pickupB.TryCollect(playerCollider);
        bool second = _pickupB.TryCollect(playerCollider);
        Log.AppendLine($"  TryCollect twice while the reserve is full: first={first} second={second} " +
                       $"reserve={_weapon.Reserve} rejections={_pickupB.FullReserveRejectionCount}");
        Check(!first, "a full reserve refuses the pickup instead of consuming it");
        Check(!second, "a repeated trigger cannot award ammunition twice");
        Check(_weapon.Reserve == _reserveBeforeFullTest, "the refused pickup did not change the reserve");
        Check(!ReferenceEquals(_pickupB, null) && !_pickupB.IsCollected, "the refused pickup stays in the world");

        SetPrivate(_weapon, "reserve", 60);
        bool once = _pickupB.TryCollect(playerCollider);
        bool twice = _pickupB.TryCollect(playerCollider);
        int after = _weapon.Reserve;
        Log.AppendLine($"  TryCollect twice with room: once={once} twice={twice} reserve={after}");
        Check(once, "a single collection is accepted when the reserve has room");
        Check(!twice, "the same pickup cannot be collected a second time");
        Check(after == 90, "exactly one payload was awarded (reserve 60 -> " + after + ")");
        Check(ReferenceEquals(_pickupB, null) || _pickupB.IsCollected, "the collected pickup is consumed");
        Next(7);
    }

    // ---------------------------------------------------------------- step 8: firing + reload
    private static void Step8()
    {
        if (!_inputControlOk) { Log.AppendLine("  firing skipped: no input control"); Next(8); return; }

        if (_weapon.IsReloading)
        {
            Log.AppendLine("  reload started after " + _shotsFired + " shots; reloadProgress=" + _weapon.ReloadProgress.ToString("F2"));
            Check(_hud.DisplayedAmmoState == "RECARGANDO", "the HUD reports the reload state (got \"" + _hud.DisplayedAmmoState + "\")");
            Next(8);
            return;
        }

        int before = _weapon.Magazine;
        bool fired = _weapon.TryFire();
        if (fired)
        {
            _shotsFired++;
            Check(_weapon.Magazine == before - 1, $"shot {_shotsFired} decremented the magazine ({before} -> {_weapon.Magazine})");
            Check(_hud.DisplayedAmmo == $"{_weapon.Magazine} / {_weapon.Reserve}",
                $"HUD tracked shot {_shotsFired} immediately ({_hud.DisplayedAmmo})");
        }

        if (_shotsFired == 0 && Wait(1.5))
        {
            Check(false, "the weapon could not fire while input control was reported as available");
            Next(8);
        }
    }

    // ---------------------------------------------------------------- step 9: reload completes
    private static void Step9()
    {
        Check(!_weapon.IsReloading, "the automatic reload finished");
        Check(_weapon.Magazine == 30, "the magazine refilled to full (" + _weapon.Magazine + ")");
        Check(_weapon.Reserve == 90, "the reserve paid for the reload (90 expected, got " + _weapon.Reserve + ")");
        Check(_hud.DisplayedAmmo == $"{_weapon.Magazine} / {_weapon.Reserve}",
            "HUD shows the reloaded values (" + _hud.DisplayedAmmo + ")");
        Check(string.IsNullOrEmpty(_hud.DisplayedAmmoState), "the reload state clears once the magazine is full (\"" + _hud.DisplayedAmmoState + "\")");
        Log.AppendLine("  shots fired to empty the magazine = " + _shotsFired);
        Next(9);
    }

    // ---------------------------------------------------------------- step 10: low ammo warning
    private static void Step10()
    {
        if (!_inputControlOk) { Log.AppendLine("  low-ammo test skipped: no input control"); Next(10); return; }

        if (_weapon.MagazineFraction > .25f && !_weapon.IsReloading)
        {
            _weapon.TryFire();
            return;
        }

        Log.AppendLine("  magazine=" + _weapon.Magazine + " fraction=" + _weapon.MagazineFraction.ToString("F2") +
                       " lowWarning=" + _hud.AmmoLowWarningActive + " fillColor=" + _hud.AmmoFillColor);
        Check(_hud.AmmoLowWarningActive, "the low-ammunition warning is active at or below 25% of the magazine");
        Check(_hud.AmmoFillColor.r > _hud.AmmoFillColor.b, "the low-ammunition fill switched to the caution colour");
        Shot("AmmoHud_Low");
        Next(10);
    }

    // ---------------------------------------------------------------- step 11: clamp + death gate
    private static void Step11()
    {
        int accepted = _weapon.RefillReserve(999);
        Log.AppendLine("  RefillReserve(999) accepted " + accepted + "; reserve=" + _weapon.Reserve);
        Check(_weapon.Reserve == 120, "a large refill is clamped to maxReserveAmmo (" + _weapon.Reserve + ")");

        _spawnCountBeforeDeathTest = _spawner.TotalSpawnedCount;
        _player.TakeDamage(10000f);
        SetPrivate(_spawner, "nextSpawnAt", Time.unscaledTimeAsDouble - 1d);
        Log.AppendLine("  player dead=" + _player.IsDead + "; nextSpawnAt forced due; spawner active=" + _spawner.IsGameplayActive);
        Check(_player.IsDead, "the player is dead for the suspension test");
        Check(!_spawner.IsGameplayActive, "the spawner reports gameplay as inactive while the player is dead");
        Next(11);
    }

    // ---------------------------------------------------------------- step 12: retry
    private static void Step12()
    {
        Check(_spawner.TotalSpawnedCount == _spawnCountBeforeDeathTest,
            $"no pickup spawned while dead ({_spawner.TotalSpawnedCount} now, {_spawnCountBeforeDeathTest} before)");
        Check(_hud.DeathVisible, "the death overlay is showing");
        _playerInstanceBeforeRetry = _player.GetInstanceID();
        _player.RetryCurrentLevel();
        Log.AppendLine("  retry requested from instance " + _playerInstanceBeforeRetry);
        Next(12);
    }

    // ---------------------------------------------------------------- step 13: state after retry
    private static void StepAfterRetry()
    {
        Check(_player.GetInstanceID() != _playerInstanceBeforeRetry, "retry reloaded the level (new player instance)");

        var spawners = UnityEngine.Object.FindObjectsByType<AmmoPickupSpawner>(FindObjectsSortMode.None);
        var pickups = UnityEngine.Object.FindObjectsByType<AmmoPickup>(FindObjectsSortMode.None);
        Log.AppendLine("  after retry: spawners=" + spawners.Length + " pickups=" + pickups.Length +
                       " magazine=" + _weapon.Magazine + " reserve=" + _weapon.Reserve +
                       " hud=\"" + _hud.DisplayedAmmo + "\"");

        Check(spawners.Length == 1, "exactly one spawner exists after the retry (no duplicates)");
        Check(pickups.Length == 0, "no stale pickups survived the retry (" + pickups.Length + " live)");
        Check(_weapon.Magazine == 30 && _weapon.Reserve == 90, "the ammo state reset with the level (30 / 90)");
        Check(_hud.DisplayedAmmo == "30 / 90", "the HUD reads the fresh weapon state (" + _hud.DisplayedAmmo + ")");
        Check(_hud.AmmoPanelVisible, "the ammunition panel is present after the retry");
        Shot("AmmoHud_AfterRetry");
        Finish("completed all steps");
    }

    // ---------------------------------------------------------------- helpers
    private static bool Resolve()
    {
        _player = UnityEngine.Object.FindAnyObjectByType<PlayerHealth>();
        if (_player == null) return false;
        _weapon = _player.GetComponent<HitscanWeapon>();
        _input = _player.GetComponent<FpsInput>();
        _hud = _player.GetComponent<GameHud>();
        _spawner = UnityEngine.Object.FindAnyObjectByType<AmmoPickupSpawner>();
        return _weapon != null && _input != null && _hud != null && _spawner != null;
    }

    private static void SetPrivate(object target, string fieldName, object value)
    {
        if (target == null) return;
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null) { Log.AppendLine("  (reflection: field " + fieldName + " not found)"); return; }
        field.SetValue(target, value);
    }
}
