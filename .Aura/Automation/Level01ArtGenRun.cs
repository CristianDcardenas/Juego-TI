using JuegoTI.EditorTools;

// Thin entry point: executes the Level01 art-direction geometry build.
// The generator rewrites its meshes in place, so existing GUIDs (and therefore every
// sharedMesh reference already stored in the scene) are preserved.
public static class Level01ArtGenRun
{
    public static string Execute()
    {
        return Level01ArtGen.BuildAll(true);
    }
}
