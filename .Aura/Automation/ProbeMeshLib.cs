using System.Text;
using UnityEngine;

// Probe: can an in-memory automation script reference the project's editor-only mesh library
// (JuegoTI.EditorTools.MeshBuilder / MeshGen in Assets/Game/Editor/Phase7MeshLib.cs) directly?
public static class ProbeMeshLib
{
    public static string Execute()
    {
        var sb = new StringBuilder();
        var mb = new JuegoTI.EditorTools.MeshBuilder();
        JuegoTI.EditorTools.MeshGen.Tube(mb,
            JuegoTI.EditorTools.MeshGen.Spine(Vector3.zero, Vector3.up, .5f, 2, Vector3.zero, 7, 0f),
            JuegoTI.EditorTools.MeshGen.Radii(.08f, .04f, 2, 1f),
            6, 1f, 7, .12f, true, true, 0f, 0f);
        Mesh m = mb.Build("probe");
        sb.AppendLine("faces=" + mb.FaceCount + " verts=" + m.vertexCount + " tris=" + (m.triangles.Length / 3));
        Object.DestroyImmediate(m);
        return sb.ToString();
    }
}
