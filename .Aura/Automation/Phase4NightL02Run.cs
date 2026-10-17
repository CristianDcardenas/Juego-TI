using UnityEngine;

// Thin runner for the authoritative Level02 night-silhouette gate.
//   Arm    - edit mode: opens Level01 (the protected baseline scene), marks the session armed.
//            On Play Mode entry the driver loads Level02 itself, freezes the clock at 21:00 Night,
//            waits for an enemy to close to 2.9 m and samples the same NightSilhouette the
//            acceptance run uses. Nothing about the scene, materials or thresholds is edited here.
//   Result - poll until it reports READY or ERROR.
public static class Phase4NightL02Run
{
    public static string Arm()
    {
        // A previous capture rig may have left the clock stopped; the driver waits on real time, so
        // the simulation has to run at normal speed or the enemy can never close the distance.
        Time.timeScale = 1f;
        return Phase4NightTargetTools.Arm();
    }

    public static string Result() { return Phase4NightTargetTools.Result(); }
}
