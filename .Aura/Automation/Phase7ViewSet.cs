using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

// Places the Scene View camera at an explicit eye-level vantage for Phase 7 evidence captures.
public static class Phase7ViewSet
{
    public static string Execute(JObject args)
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null) return "no active scene view";

        float px = (float)args["x"], py = (float)args["y"], pz = (float)args["z"];
        float rx = (float)args["rx"], ry = (float)args["ry"], rz = (float)args["rz"];
        float size = args["size"] != null ? (float)args["size"] : 10f;

        sv.orthographic = false;
        sv.LookAt(new Vector3(px, py, pz), Quaternion.Euler(rx, ry, rz), size);
        sv.Repaint();

        return "scene view: pivot " + px + "," + py + "," + pz
             + " rot " + rx + "," + ry + "," + rz + " size " + size;
    }
}
