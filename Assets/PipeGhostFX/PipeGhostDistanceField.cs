using UnityEngine;

// Generated once during preparation. The two separable distance passes are O(pixels),
// independent of how many samples a curved pipe contains.
public static class PipeGhostDistanceField
{
    public struct Field
    {
        public Texture2D Texture;
        public Vector2 Min, Max;
        public float Range;
    }

    /// <summary>CPU result of the distance field, safe to compute on a worker thread.</summary>
    public sealed class Data
    {
        public Color32[] Pixels;
        public int Width, Height;
        public Vector2 Min, Max;
        public float Range;
    }

    public static Field Build(Vector2[] path, float padding, float worldTexel, int maxResolution)
    {
        return CreateTexture(Compute(path, padding, worldTexel, maxResolution));
    }

    /// <summary>Main thread only: uploads a computed field.</summary>
    public static Field CreateTexture(Data data)
    {
        var texture = new Texture2D(data.Width, data.Height, TextureFormat.RGBA32, 1, true)
        { name = "Pipe Glow Distance Field", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels32(data.Pixels);
        texture.Apply(false, true);
        return new Field { Texture = texture, Min = data.Min, Max = data.Max, Range = data.Range };
    }

    /// <summary>Pure math, no Unity objects: can run on a worker thread.</summary>
    public static Data Compute(Vector2[] path, float padding, float worldTexel, int maxResolution)
    {
        if (path == null || path.Length == 0) throw new System.ArgumentException("Empty pipe path");
        Vector2 lo = path[0], hi = path[0];
        foreach (var point in path) { lo = Vector2.Min(lo, point); hi = Vector2.Max(hi, point); }
        padding = Mathf.Max(.01f, padding) + Mathf.Max(.005f, worldTexel) * 2f;
        lo -= Vector2.one * padding; hi += Vector2.one * padding;
        maxResolution = Mathf.Clamp(maxResolution, 128, 512);
        float texel = Mathf.Max(.005f, worldTexel, Mathf.Max(hi.x - lo.x, hi.y - lo.y) / (maxResolution - 1));
        int width = Mathf.Clamp(Mathf.CeilToInt((hi.x - lo.x) / texel) + 1, 2, maxResolution);
        int height = Mathf.Clamp(Mathf.CeilToInt((hi.y - lo.y) / texel) + 1, 2, maxResolution);
        hi = lo + new Vector2(width - 1, height - 1) * texel;
        var distances = new float[width * height];
        for (int i = 0; i < distances.Length; i++) distances[i] = 1e20f;
        for (int i = 0; i < path.Length; i++)
        {
            Vector2 a = (path[Mathf.Max(0, i - 1)] - lo) / texel;
            Vector2 b = (path[i] - lo) / texel;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) * 2f));
            for (int j = 0; j <= steps; j++)
            {
                Vector2 p = Vector2.Lerp(a, b, (float)j / steps);
                int x = Mathf.Clamp(Mathf.RoundToInt(p.x), 0, width - 1);
                int y = Mathf.Clamp(Mathf.RoundToInt(p.y), 0, height - 1);
                distances[y * width + x] = 0f;
            }
        }
        int size = Mathf.Max(width, height);
        var input = new float[size]; var output = new float[size];
        var sites = new int[size]; var boundaries = new float[size + 1];
        for (int y = 0; y < height; y++)
        {
            System.Array.Copy(distances, y * width, input, 0, width);
            Transform(input, output, width, sites, boundaries);
            System.Array.Copy(output, 0, distances, y * width, width);
        }
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++) input[y] = distances[y * width + x];
            Transform(input, output, height, sites, boundaries);
            for (int y = 0; y < height; y++) distances[y * width + x] = output[y];
        }
        float range = padding * 1.5f;
        var pixels = new Color32[distances.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            int encoded = Mathf.RoundToInt(Mathf.Clamp01(Mathf.Sqrt(distances[i]) * texel / range) * 65535f);
            pixels[i] = new Color32((byte)(encoded >> 8), (byte)(encoded & 255), 0, 255);
        }
        // Vertices sit at the texture edges; account for the half texel there.
        return new Data { Pixels = pixels, Width = width, Height = height,
            Min = lo - Vector2.one * texel * .5f, Max = hi + Vector2.one * texel * .5f, Range = range };
    }

    private static void Transform(float[] input, float[] output, int length, int[] sites, float[] boundaries)
    {
        int last = -1;
        for (int q = 0; q < length; q++)
        {
            if (input[q] >= 1e19f) continue;
            float intersection = float.NegativeInfinity;
            while (last >= 0)
            {
                int p = sites[last];
                intersection = (float)(((double)input[q] + q * q - input[p] - p * p) / (2.0 * (q - p)));
                if (intersection > boundaries[last]) break;
                last--;
            }
            last++;
            sites[last] = q;
            boundaries[last] = last == 0 ? float.NegativeInfinity : intersection;
            boundaries[last + 1] = float.PositiveInfinity;
        }
        int site = 0;
        for (int q = 0; q < length; q++)
        {
            if (last < 0) { output[q] = 1e20f; continue; }
            while (site < last && boundaries[site + 1] < q) site++;
            float delta = q - sites[site];
            output[q] = delta * delta + input[sites[site]];
        }
    }
}
