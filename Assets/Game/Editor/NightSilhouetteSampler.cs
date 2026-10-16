using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Screen-space silhouette sampling for the Phase 4 Level 02 night readability verdict.
//
// WHY THIS REPLACES THE PROJECTED-AABB RING
// The previous method sampled every pixel inside the enemy's projected capsule AABB and compared that mean with a
// ring drawn around the same rectangle. A projected capsule AABB is not a silhouette: its corners project outside
// the mesh, and it encloses the empty space around and between the legs. Its "enemy" mean is therefore a mixture
// of enemy pixels and background pixels whose ratio moves whenever the rectangle moves, which is exactly what let
// the measured body-minus-background contrast drift (0,119 -> 0,133) while the environment itself was provably
// unchanged (ground patch 0,077 -> 0,078; wall/pillar patch 0,405 -> 0,405).
//
// WHAT THIS MEASURES INSTEAD
// Every triangle of the enemy's own renderers is rasterised into a screen-space mask, so each pixel is classified
// as body / accent / other by which mesh actually covers it. The background is then a band around that mask that
// begins after a safety margin, so enemy pixels, edge antialiasing and any bloom spill are all excluded from it.
// The body mean is measured only on pixels the body mesh really covers.
//
// COORDINATES
// The mask is built with Camera.WorldToScreenPoint, which returns screen pixels whose origin is the bottom-left.
// Texture2D.GetPixels32 hands back rows bottom-up as well, so texture index (x, y) is the screen pixel (x, y) with no
// flip - and that was measured against this project's own captures rather than assumed. The ScreenCapture PNG read
// back through ImageConversion.LoadImage also puts its row 0 at the bottom of the picture: in a 1080-row night frame
// the bottom-centre time hint lands in rows 0..107, the screen-centre crosshair in rows 432..647 and the top-left /
// top-right HUD panels in rows 937..1020. A projected mask therefore applies to a loaded frame unchanged, and no
// (1 - y) mirror belongs anywhere in this path.
public static class NightSilhouetteSampler
{
    public const int None = 0;
    public const int Body = 1;
    public const int Accent = 2;
    public const int Other = 3;

    // A body silhouette smaller than this cannot support a mean; it means the mask or the framing is wrong.
    private const int MinimumBodyPixels = 500;

    public class Mask
    {
        public int width, height;
        public int[] kind;       // None / Body / Accent / Other, one entry per pixel
        public int[] distance;   // Chebyshev pixel distance to the nearest enemy pixel (0 on the enemy itself)
        public int bodyPixels, accentPixels, otherPixels;
        public int minX, maxX, minY, maxY;
    }

    public class Measurement
    {
        public bool ok;
        public string failure;
        public int margin, band;
        public int bodyPixels, accentPixels, otherPixels, backgroundPixels;
        public float bodyMean, bodyMax, bodyMin;
        public float accentMean, accentMax;
        public float silhouetteMax;                 // body + accent: the whole enemy
        public float backgroundMean, backgroundMax, backgroundMin;
        // The band is also reported split into the three parts that mean different things: the floor below the feet,
        // what the enemy is seen against above its head, and the rest beside or between its legs.
        public int belowPixels, besidePixels, abovePixels;
        public float belowMean, besideMean, aboveMean;
        public float difference;                    // bodyMean - backgroundMean
        public float frameMean, frameMax;
    }

    // Builds the silhouette mask for the pose the enemy is in right now. The caller must hold the enemy and the
    // camera still between this call and the matching capture, otherwise the mask and the pixels disagree.
    public static Mask Build(GameObject enemyRoot, Camera view, int width, int height, string bodyPath,
        string accentPath, int maxDistance, out string failure)
    {
        failure = null;
        if (enemyRoot == null) { failure = "no enemy to silhouette."; return null; }
        if (view == null) { failure = "no gameplay camera to project the enemy with."; return null; }
        if (width < 8 || height < 8) { failure = "the capture surface is " + width + "x" + height + " px."; return null; }

        Mask mask = new Mask { width = width, height = height, kind = new int[width * height] };
        mask.minX = width; mask.maxX = -1; mask.minY = height; mask.maxY = -1;

        Renderer[] renderers = enemyRoot.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            int kind = Classify(renderer, bodyPath, accentPath);
            if (kind == None) continue;
            Mesh mesh = MeshOf(renderer);
            if (mesh == null) continue;
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            if (vertices.Length == 0 || triangles.Length < 3) continue;

            Matrix4x4 local = renderer.transform.localToWorldMatrix;
            Vector3[] screen = new Vector3[vertices.Length];
            bool[] visible = new bool[vertices.Length];
            for (int v = 0; v < vertices.Length; v++)
            {
                Vector3 projected = view.WorldToScreenPoint(local.MultiplyPoint3x4(vertices[v]));
                screen[v] = projected;
                visible[v] = projected.z > 0f;
            }
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                if (!visible[a] || !visible[b] || !visible[c]) continue;
                Rasterise(mask, screen[a], screen[b], screen[c], kind);
            }
        }

        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int k = mask.kind[y * width + x];
                if (k == None) continue;
                if (k == Body) mask.bodyPixels++;
                else if (k == Accent) mask.accentPixels++;
                else mask.otherPixels++;
                if (x < mask.minX) mask.minX = x;
                if (x > mask.maxX) mask.maxX = x;
                if (y < mask.minY) mask.minY = y;
                if (y > mask.maxY) mask.maxY = y;
            }

        if (mask.bodyPixels < MinimumBodyPixels)
        {
            failure = "the enemy body silhouette covered only " + mask.bodyPixels + " px (accent " + mask.accentPixels +
                ", other " + mask.otherPixels + "), which is too few to measure a body luminance from.";
            return null;
        }
        mask.distance = Distance(mask.kind, width, height, maxDistance);
        return mask;
    }

    // Samples one captured frame against an already-built mask. The body mean uses body pixels only; the accent
    // pieces are measured separately and are never folded into the body result.
    public static Measurement Measure(Texture2D frame, Mask mask, int margin, int band)
    {
        Measurement result = new Measurement { margin = margin, band = band, bodyMin = 1f, backgroundMin = 1f };
        if (frame == null || mask == null || mask.distance == null)
        {
            result.failure = "the silhouette mask or the captured frame is missing.";
            return result;
        }
        int width = mask.width, height = mask.height;
        if (frame.width != width || frame.height != height)
        {
            result.failure = "the captured frame is " + frame.width + "x" + frame.height + " px but the mask is " +
                width + "x" + height + " px.";
            return result;
        }

        Color32[] pixels = frame.GetPixels32();
        float bodySum = 0f, accentSum = 0f, backgroundSum = 0f, frameSum = 0f;
        float belowSum = 0f, besideSum = 0f, aboveSum = 0f;
        int frameCount = 0;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int index = y * width + x;
                float luma = Luma(pixels[index]);
                frameSum += luma; frameCount++;
                if (luma > result.frameMax) result.frameMax = luma;

                int kind = mask.kind[index];
                if (kind == Body)
                {
                    result.bodyPixels++; bodySum += luma;
                    if (luma > result.bodyMax) result.bodyMax = luma;
                    if (luma < result.bodyMin) result.bodyMin = luma;
                }
                else if (kind == Accent)
                {
                    result.accentPixels++; accentSum += luma;
                    if (luma > result.accentMax) result.accentMax = luma;
                }
                else if (kind == Other) result.otherPixels++;
                else
                {
                    int distance = mask.distance[index];
                    if (distance > margin && distance <= margin + band)
                    {
                        result.backgroundPixels++; backgroundSum += luma;
                        if (luma > result.backgroundMax) result.backgroundMax = luma;
                        if (luma < result.backgroundMin) result.backgroundMin = luma;
                        if (y < mask.minY) { result.belowPixels++; belowSum += luma; }
                        else if (y > mask.maxY) { result.abovePixels++; aboveSum += luma; }
                        else { result.besidePixels++; besideSum += luma; }
                    }
                }
            }

        if (result.bodyPixels > 0) result.bodyMean = bodySum / result.bodyPixels;
        if (result.accentPixels > 0) result.accentMean = accentSum / result.accentPixels;
        if (result.backgroundPixels > 0) result.backgroundMean = backgroundSum / result.backgroundPixels;
        if (result.belowPixels > 0) result.belowMean = belowSum / result.belowPixels;
        if (result.besidePixels > 0) result.besideMean = besideSum / result.besidePixels;
        if (result.abovePixels > 0) result.aboveMean = aboveSum / result.abovePixels;
        result.frameMean = frameCount > 0 ? frameSum / frameCount : 0f;
        result.silhouetteMax = Mathf.Max(result.bodyMax, result.accentMax);
        result.difference = result.bodyMean - result.backgroundMean;
        if (result.bodyPixels == 0) { result.failure = "the mask classified no body pixels in the captured frame."; return result; }
        if (result.backgroundPixels == 0) { result.failure = "the mask produced no background band around the silhouette."; return result; }
        result.ok = true;
        return result;
    }

    public static int Classify(Renderer renderer, string bodyPath, string accentPath)
    {
        Material material = renderer == null ? null : renderer.sharedMaterial;
        if (material == null) return None;
        string path = AssetDatabase.GetAssetPath(material);
        if (path == bodyPath) return Body;
        if (path == accentPath) return Accent;
        // Anything else on the enemy is still part of the enemy: it is kept out of the body mean, but it is also
        // kept out of the background band because it is covered by the mask.
        return Other;
    }

    private static Mesh MeshOf(Renderer renderer)
    {
        MeshFilter filter = renderer.GetComponent<MeshFilter>();
        if (filter != null && filter.sharedMesh != null) return filter.sharedMesh;
        SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
        return skinned == null ? null : skinned.sharedMesh;
    }

    private static void Rasterise(Mask mask, Vector3 a, Vector3 b, Vector3 c, int kind)
    {
        float area = Edge(a, b, c);
        if (Mathf.Abs(area) < 1e-4f) return;
        float sign = area < 0f ? -1f : 1f;
        int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
        int maxX = Mathf.Min(mask.width - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
        int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
        int maxY = Mathf.Min(mask.height - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
        for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                Vector3 p = new Vector3(x + .5f, y + .5f, 0f);
                if (Edge(a, b, p) * sign >= 0f && Edge(b, c, p) * sign >= 0f && Edge(c, a, p) * sign >= 0f)
                    mask.kind[y * mask.width + x] = kind;
            }
    }

    private static float Edge(Vector3 a, Vector3 b, Vector3 p)
    {
        return (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
    }

    // Chebyshev distance to the nearest enemy pixel, by two-pass chamfer. Two passes are exact for the 8-neighbour
    // unit-cost metric, which is the "expand by n pixels in every direction" dilation this band needs.
    private static int[] Distance(int[] kind, int width, int height, int maxDistance)
    {
        const int far = 1 << 20;
        int[] distance = new int[width * height];
        for (int i = 0; i < distance.Length; i++) distance[i] = kind[i] == None ? far : 0;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                if (distance[i] == 0) continue;
                int best = distance[i];
                if (x > 0) best = Mathf.Min(best, distance[i - 1] + 1);
                if (y > 0) best = Mathf.Min(best, distance[i - width] + 1);
                if (x > 0 && y > 0) best = Mathf.Min(best, distance[i - width - 1] + 1);
                if (x < width - 1 && y > 0) best = Mathf.Min(best, distance[i - width + 1] + 1);
                distance[i] = best > maxDistance ? maxDistance : best;
            }
        for (int y = height - 1; y >= 0; y--)
            for (int x = width - 1; x >= 0; x--)
            {
                int i = y * width + x;
                if (distance[i] == 0) continue;
                int best = distance[i];
                if (x < width - 1) best = Mathf.Min(best, distance[i + 1] + 1);
                if (y < height - 1) best = Mathf.Min(best, distance[i + width] + 1);
                if (x < width - 1 && y < height - 1) best = Mathf.Min(best, distance[i + width + 1] + 1);
                if (x > 0 && y < height - 1) best = Mathf.Min(best, distance[i + width - 1] + 1);
                distance[i] = best > maxDistance ? maxDistance : best;
            }
        // The cap is deliberate and lossy only past maxDistance, which is always set beyond margin + band, so no
        // pixel the band can select is ever affected by it.
        return distance;
    }

    public static float Luma(Color32 c)
    {
        return (.2126f * c.r + .7152f * c.g + .0722f * c.b) / 255f;
    }

    // Describes one measurement in the terms the acceptance report has to carry.
    public static string Describe(Measurement m)
    {
        if (m == null) return "no measurement";
        if (!m.ok) return "no measurement (" + m.failure + ")";
        return "masked body mean " + m.bodyMean.ToString("F3") + " / max " + m.bodyMax.ToString("F3") +
            " / min " + m.bodyMin.ToString("F3") + " from " + m.bodyPixels + " px" +
            "; accent mean " + m.accentMean.ToString("F3") + " / max " + m.accentMax.ToString("F3") +
            " from " + m.accentPixels + " px (excluded from the body mean)" +
            (m.otherPixels > 0 ? "; other enemy px " + m.otherPixels : "") +
            "; isolated background mean " + m.backgroundMean.ToString("F3") + " / max " + m.backgroundMax.ToString("F3") +
            " / min " + m.backgroundMin.ToString("F3") + " from " + m.backgroundPixels + " px outside a " +
            m.margin + " px margin and inside a " + m.band + " px band (beside/between " + m.besideMean.ToString("F3") +
            " from " + m.besidePixels + " px, below the feet " + m.belowMean.ToString("F3") + " from " + m.belowPixels +
            " px, above the head " + m.aboveMean.ToString("F3") + " from " + m.abovePixels + " px)" +
            "; body - background " + m.difference.ToString("F3") +
            " (frame mean " + m.frameMean.ToString("F3") + " / max " + m.frameMax.ToString("F3") + ")";
    }
}
