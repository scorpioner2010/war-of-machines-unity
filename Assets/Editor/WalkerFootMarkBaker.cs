using System.IO;
using UnityEditor;
using UnityEngine;

internal static class WalkerFootMarkBaker
{
    private const int Size = 256;
    private const string Root = "Assets/Game/Content/Rendering/";
    // Reference depth over a unit square, in metres. See GroundMarkRelief.hlsl.
    private const float Depth = 0.02f;

    [MenuItem("RAV/Rendering/Rebuild Walker Footprint Maps")]
    public static void Bake()
    {
        var surface = new Color[Size * Size];
        var normals = new Color[Size * Size];
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            float u = (x + .5f) / Size;
            float v = (y + .5f) / Size;
            float grain = Mathf.PerlinNoise(u * 13f, v * 13f) - .5f;
            float grit = Mathf.PerlinNoise(u * 49f, v * 49f) - .5f;
            Vector2 p = new Vector2(Mathf.Abs(2f * u - 1f), Mathf.Abs(2f * v - 1f));
            float toe = Pad(p.x, p.y - .65f, .32f, .25f, .105f);
            float wing = Pad(p.x - .62f, p.y, .28f, .21f, .09f);
            float hub = Pad(p.x, p.y, .38f, .35f, .16f);
            float edge = Mathf.Min(Mathf.Min(toe, wing), hub);
            float block = Mathf.Min(Mathf.Max(toe, .038f - Mathf.Abs(p.y - .64f + p.x * .23f)),
                Mathf.Min(Mathf.Max(wing, .035f - Mathf.Abs(p.x - .62f)), Mathf.Max(hub, .14f - p.magnitude)));
            float wear = .06f * grain + .025f * grit;
            float bed = 1f - Ramp(-.04f, .075f, edge + wear);
            float contact = 1f - Ramp(-.045f, .045f, block + wear);
            float rim = Ramp(-.03f, .025f, edge + wear) * (1f - Ramp(.025f, .10f, edge + wear));
            float fade = 1f - Ramp(.9f, .985f, Mathf.Max(p.x, p.y));
            float press = (.32f * bed + .68f * contact) * (.90f + .14f * grain + .09f * grit);
            surface[y * Size + x] = new Color(press * fade, rim * fade, 0f, 1f);
        }

        float Height(int i) => Depth * (.21f * surface[i].g - surface[i].r);
        for (int i = 0; i < normals.Length; i++)
        {
            bool border = i < Size || i >= normals.Length - Size || i % Size == 0 || i % Size == Size - 1;
            Vector3 n = border ? Vector3.forward : new Vector3(
                (Height(i - 1) - Height(i + 1)) * Size * .5f,
                (Height(i - Size) - Height(i + Size)) * Size * .5f, 1f).normalized;
            normals[i] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1f);
        }

        // Reimport can reload the material. Finish both imports before assigning either map.
        Save("WalkerSolePressure", surface, TextureImporterType.Default);
        Save("WalkerSoleNormal", normals, TextureImporterType.NormalMap);
        var pressure = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/WalkerSolePressure.png");
        var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/WalkerSoleNormal.png");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(Root + "Materials/WalkerFootMarks.mat");
        if (!material || !pressure || !normal)
            throw new System.InvalidOperationException("Walker footprint material or baked maps unavailable.");
        material.SetTexture("_SoleMap", pressure);
        material.SetTexture("_BumpMap", normal);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
    }

    private static float Ramp(float a, float b, float t) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

    private static float Pad(float x, float y, float halfWidth, float halfLength, float bevel)
    {
        float dx = Mathf.Abs(x) - halfWidth;
        float dy = Mathf.Abs(y) - halfLength;
        return Mathf.Max(Mathf.Max(dx, dy), (dx + dy + bevel) * .7071f);
    }

    private static void Save(string name, Color[] pixels, TextureImporterType type)
    {
        string path = Root + "Textures/" + name + ".png";
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
        texture.SetPixels(pixels);
        texture.Apply(false);
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = type;
        importer.sRGBTexture = false;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Trilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
    }
}

