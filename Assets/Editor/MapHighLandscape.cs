#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RAV.Scripts.Gameplay.MapPresentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static partial class MapHighFidelityBuilder
{
    private const string LandscapeName = "High Landscape";
    private const string Sources = "Assets/TerrainDemoScene_URP/Prefabs/";
    private const string PineAtlas = "Assets/Forest_EnvironmentSample/Art/Environment/Vegetation/Trees/Pines/Pine_007/Materials/pine_007_01_billboard_Albedo.tif";

    [MenuItem("RAV/Map/Rebuild High Landscape")]
    public static void RebuildLandscape()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var owner = Object.FindFirstObjectByType<MapGraphicsQuality>();
        var field = GameObject.Find("MapGrassComputeField").transform;
        var water = GameObject.Find("WaterPlane").GetComponent<Renderer>();
        var walls = GameObject.Find("MapBorder").GetComponentsInChildren<BoxCollider>();
        var arena = walls[0].bounds;
        foreach (var wall in walls) arena.Encapsulate(wall.bounds);

        var old = field.Find(LandscapeName);
        var serialized = new SerializedObject(owner);
        if (old && serialized.FindProperty("landscape").objectReferenceValue != old.gameObject)
            throw new InvalidOperationException("High Landscape is not the generated root. Check the Map preset references.");
        var scenery = new GameObject(LandscapeName);
        scenery.transform.SetParent(field, true);
        scenery.SetActive(false);
        var landscape = new Landscape(arena, water.bounds, scenery.transform);
        landscape.Generate();
        var river = ShaderMaterial("MapRiver", "RAV/Map/River");
        var sky = AssetDatabase.LoadAssetAtPath<Material>(Root + "/MapHighSky.mat");
        river.SetTexture("_Sky", sky.GetTexture("_Tex"));
        river.SetFloat("_SkyRotation", sky.GetFloat("_Rotation"));
        river.SetFloat("_Exposure", sky.GetFloat("_Exposure"));
        river.SetTexture("_Normal_Map", water.sharedMaterial.GetTexture("_Normal_Map"));
        river.SetColor("_Deep_Water_Color", new Color(.14f,.31f,.32f));
        river.SetColor("_Shallow_Water_Color", new Color(.38f,.49f,.36f));
        river.SetFloat("_Normal_Strength", .09f);
        EditorUtility.SetDirty(river);

        serialized.FindProperty("landscape").objectReferenceValue = scenery;
        serialized.FindProperty("river").objectReferenceValue = water;
        serialized.FindProperty("highRiver").objectReferenceValue = river;
        serialized.FindProperty("groundShade").objectReferenceValue = landscape.SaveShade();
        serialized.FindProperty("clouds").objectReferenceValue = CloudShadows();
        var grass = field.GetComponent<RAV.Scripts.Gameplay.Grass.TerrainGrassMapComputeFieldInteraction>();
        var grid = (Transform)new SerializedObject(grass).FindProperty("terrainRoot").objectReferenceValue;
        serialized.FindProperty("shadeBounds").vector4Value = landscape.ShadeBounds(grid.position);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        if (old) Object.DestroyImmediate(old.gameObject);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Cannot save Map");
        Debug.Log("Landscape saved");
    }

    private static Material ShaderMaterial(string name, string shaderName)
    {
        Shader shader = Shader.Find(shaderName);
        if (!shader || !shader.isSupported) throw new InvalidOperationException("Missing shader " + shaderName);
        string path = Root + "/" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        else if (material.shader != shader)
        {
            material.shader = shader;
            material.renderQueue = -1;
        }
        return material;
    }

    private static Texture2D CloudShadows()
    {
        // Periodic noise across the sun's projection, baked once and shared by all lit surfaces.
        const int size = 512;
        var pixels = new Color32[size * size];
        for (int j = 0; j < size; j++)
        for (int i = 0; i < size; i++)
        {
            float u = (float)i / size;
            float v = (float)j / size;
            float cloud = 0;
            for (int scale = 4; scale <= 32; scale *= 2)
            {
                float x = u * scale + 17;
                float y = v * scale + 38;
                float near = Mathf.Lerp(Mathf.PerlinNoise(x,y), Mathf.PerlinNoise(x-scale,y), u);
                float far = Mathf.Lerp(Mathf.PerlinNoise(x,y-scale), Mathf.PerlinNoise(x-scale,y-scale), u);
                cloud += Mathf.Lerp(near, far, v) * (2.133333f / scale);
            }
            byte light = (byte)(255 * Mathf.SmoothStep(.55f, 1, Mathf.InverseLerp(.36f, .56f, cloud)));
            pixels[j*size+i] = new Color32(light,light,light,255);
        }
        return SaveMask("MapClouds", pixels, size, TextureWrapMode.Repeat);
    }

    private static Texture2D SaveMask(string name, Color32[] pixels, int resolution, TextureWrapMode wrap)
    {
        string path = Root + "/" + name + ".png";
        var texture = new Texture2D(resolution,resolution,TextureFormat.RGB24,false,true);
        texture.SetPixels32(pixels);
        texture.Apply();
        File.WriteAllBytes(path,texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.sRGBTexture = false;
        importer.wrapMode = wrap;
        importer.mipmapEnabled = true;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static Material MaterialAsset(string name, Material source)
    {
        string path = Root + "/" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material) return material;
        material = new Material(source) { name = name, enableInstancing = true };
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    // All random sampling, terrain queries and soft ground shadows run only on rebuild.
    private sealed class Landscape
    {
        private const int Resolution = 2048;
        private readonly Color32[] shade = new Color32[Resolution * Resolution];
        private readonly System.Random random = new System.Random(15612);
        private readonly Bounds arena;
        private readonly Bounds water;
        private readonly Transform parent;
        private readonly Vector2 corner;
        private readonly List<Vector3> roots = new();
        private readonly List<Vector2> offsets = new();
        private readonly List<Vector2> atlas = new();
        private readonly List<Color32> colors = new();
        private readonly List<int> triangles = new();
        private readonly Vector3 shadow = Quaternion.Euler(31,-118,0) * Vector3.forward;
        private readonly Terrain[] terrains = Terrain.activeTerrains.OrderBy(t => t.name).ToArray();
        private readonly Mesh bush = AssetDatabase.LoadAssetAtPath<Mesh>(Sources + "Details/Models/Bush_B.asset");
        private readonly Mesh rock = AssetDatabase.LoadAllAssetsAtPath(Sources + "Rocks/Models/Rock_C_01.fbx")
            .OfType<Mesh>().First(m => m.name.EndsWith("_LOD04", StringComparison.OrdinalIgnoreCase));
        private Material bushes;
        private Material stones;
        private int shrubCount;
        private int stoneCount;

        public Landscape(Bounds arena, Bounds water, Transform parent)
        {
            this.arena = arena;
            this.water = water;
            this.parent = parent;
            corner = new Vector2(arena.center.x, arena.center.z) - Vector2.one * (Resolution / 2);
        }

        // Use the same local origin as the grass interaction grid after a match offset.
        public Vector4 ShadeBounds(Vector3 grid) => new Vector4(corner.x - grid.x,
            corner.y - grid.z, 1f / Resolution, 1f / Resolution);
        private float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        public void Generate()
        {
            var stoneSource = AssetDatabase.LoadAssetAtPath<Material>(Sources + "Rocks/Materials/Rock_C.mat");
            stones = MaterialAsset("MapBankStone", stoneSource);
            stones.SetColor("_BaseColor", new Color(.62f, .64f, .63f));
            EditorUtility.SetDirty(stones);
            bushes = ShaderMaterial("MapUndergrowth", "Universal Render Pipeline/Lit");
            bushes.enableInstancing = true;
            bushes.DisableKeyword("_EMISSION");
            bushes.SetColor("_EmissionColor", Color.black);
            bushes.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            bushes.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Sources + "Details/Textures/Bush_A_BaseColor.tif"));
            bushes.SetColor("_BaseColor", new Color(.83f,.94f,.87f));
            bushes.SetFloat("_Cutoff", .36f);
            bushes.SetFloat("_AlphaClip", 1);
            bushes.SetFloat("_Cull", 0);
            bushes.SetFloat("_Smoothness", .12f);
            bushes.EnableKeyword("_ALPHATEST_ON");
            bushes.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(bushes);

            foreach (var terrain in terrains)
            {
                var data = terrain.terrainData;
                var origin = terrain.transform.position;
                var prototypes = data.treePrototypes;
                foreach (var tree in data.treeInstances)
                {
                    var prefab = prototypes[tree.prototypeIndex].prefab;
                    if (!prefab) continue;
                    Vector3 p = origin + Vector3.Scale(tree.position, data.size);
                    if (!prefab.name.StartsWith("Pine") && prefab.name != "Conifer" && !prefab.name.StartsWith("Cypress")) continue;
                    float height = tree.heightScale * prefab.GetComponent<LODGroup>().size;
                    ShadeTree(p, Mathf.Clamp(height, 4f, 32f), false);
                    if (Inside(p, 0) && Range(0,1) < .31f)
                        Shrubs(terrain, p, 1.45f);
                }

                // A jittered lattice bounds the instance count. Two noise scales leave
                // clearings between forest stands and an irregular alpine tree line.
                const float step = 7.2f;
                for (float z = origin.z; z < origin.z + data.size.z - step; z += step)
                for (float x = origin.x; x < origin.x + data.size.x - step; x += step)
                {
                    var p = new Vector3(x + Range(.4f,step), 0, z + Range(.4f,step));
                    if (Mathf.Abs(p.x - arena.center.x) > 960 || Mathf.Abs(p.z - arena.center.z) > 960) continue;
                    float u = (p.x - origin.x) / data.size.x;
                    float v = (p.z - origin.z) / data.size.z;
                    p.y = data.GetInterpolatedHeight(u, v) + origin.y;
                    if (Inside(p, 0) && p.y > water.center.y - .2f && p.y < water.center.y + 1.55f &&
                        water.Contains(new Vector3(p.x,water.center.y,p.z)) && Range(0,1) < .49f)
                        Shore(terrain,p);
                    if (Inside(p, 60) || p.y < water.center.y + 2 || p.y > 210 || data.GetSteepness(u,v) > 37) continue;
                    float stand = Mathf.PerlinNoise(x * .008f + 23, z * .008f + 41);
                    float patch = Mathf.PerlinNoise(x * .027f + 80, z * .027f + 50);
                    float density = Mathf.Clamp01(stand * 2.2f + patch * 1.05f - 1.29f);
                    density *= 1 - Mathf.InverseLerp(90, 210, p.y);
                    if (Range(0,1) < density) Pine(p, Range(10, 24) * (.78f + .4f * stand));
                }
            }
            SaveWoodland();
            BuildBanks();
            Debug.Log($"Landscape trees={roots.Count / 4} shrubs={shrubCount} stones={stoneCount}");
        }

        private void BuildBanks()
        {
            var bank = new Chunk();
            var uv = new List<Vector2>();
            var detailRoot = new GameObject("River grasses");
            detailRoot.transform.SetParent(parent, false);
            var lower = Vector3.Max(arena.min, water.min);
            var upper = Vector3.Min(arena.max, water.max);
            foreach (var terrain in terrains)
            {
                var origin = terrain.transform.position;
                var data = terrain.terrainData;
                var begin = Vector3.Max(lower, origin);
                var end = Vector3.Min(upper, origin + data.size);
                for (float z = begin.z; z < end.z; z += .87f)
                for (float x = begin.x; x < end.x; x += .87f)
                {
                    var point = new Vector3(x + Range(0,.87f), 0, z + Range(0,.87f));
                    point.y = terrain.SampleHeight(point) + origin.y;
                    float elevation = point.y - water.center.y;
                    if (elevation < -.21f || elevation > 1.45f) continue;
                    float patch = Mathf.PerlinNoise(x * .085f + 5, z * .085f + 36);
                    if (patch + Range(-.13f,.13f) < .51f + elevation * .095f) continue;
                    float seed = Range(0,1);
                    float height = Range(.56f,1.36f) * (.6f + patch);
                    float angle = Range(0, Mathf.PI);
                    Vector3 axis = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle)) * Range(.31f,.67f);
                    point.y -= .08f;
                    AddCard(point, axis, height, seed);
                    AddCard(point, Vector3.Cross(Vector3.up, axis), height, seed);
                }
            }

            var material = ShaderMaterial("MapReeds", "RAV/Map/Far Grass");
            var grass = AssetDatabase.LoadAssetAtPath<Material>(Root + "/MapFarGrass.mat");
            material.SetTexture("_BaseMap", grass.GetTexture("_BaseMap"));
            material.SetFloat("_Cutoff", .34f);
            material.EnableKeyword("_BANK_REEDS");
            EditorUtility.SetDirty(material);
            var mesh = LandscapeMesh("MapReeds");
            mesh.SetVertices(bank.vertices);
            mesh.SetUVs(0,bank.pivots);
            mesh.SetUVs(1,uv);
            mesh.SetColors(bank.colors);
            mesh.SetTriangles(bank.triangles,0);
            SaveRenderer(detailRoot, mesh, material);
            Debug.Log($"Landscape river grass clumps={bank.vertices.Count / 8}");

            void AddCard(Vector3 point, Vector3 radius, float height, float seed)
            {
                int start = bank.vertices.Count;
                var top = point + Vector3.up * height;
                bank.vertices.Add(point - radius);
                bank.vertices.Add(point + radius);
                bank.vertices.Add(top + radius);
                bank.vertices.Add(top - radius);
                float bottom = seed < .5f ? .184f : .465f;
                float upperV = seed < .5f ? .389f : .657f;
                uv.Add(new Vector2(.012f,bottom));
                uv.Add(new Vector2(.396f,bottom));
                uv.Add(new Vector2(.396f,upperV));
                uv.Add(new Vector2(.012f,upperV));
                for (int v = 0; v < 4; v++)
                {
                    bank.pivots.Add(new Vector4(point.x, point.y, point.z, seed));
                    bank.colors.Add(Color.Lerp(new Color(.50f,.64f,.34f), new Color(.98f,.83f,.47f), seed));
                }
                bank.triangles.Add(start);
                bank.triangles.Add(start+1);
                bank.triangles.Add(start+2);
                bank.triangles.Add(start);
                bank.triangles.Add(start+2);
                bank.triangles.Add(start+3);
            }
        }

        private bool Inside(Vector3 p, float margin) =>
            Mathf.Abs(p.x - arena.center.x) < arena.extents.x + margin &&
            Mathf.Abs(p.z - arena.center.z) < arena.extents.z + margin;

        private void Shore(Terrain terrain, Vector3 p)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector3 point = p + new Vector3(Range(-3,3),0,Range(-3,3));
                point.y = terrain.SampleHeight(point) + terrain.transform.position.y;
                if (point.y < water.center.y - .38f || point.y > water.center.y + 1.95f) continue;
                float width = i == 0 ? Range(1.1f,2.6f) : Range(.35f,1.25f);
                Detail(rock, stones, point, width, .28f);
                stoneCount++;
            }
            if (p.y > water.center.y + .35f) Shrubs(terrain,p,2.5f);
        }

        private void Shrubs(Terrain terrain, Vector3 p, float spread)
        {
            for (int i = 0; i < 3; i++)
            {
                var point = p + new Vector3(Range(-spread,spread),0,Range(-spread,spread));
                point.y = terrain.SampleHeight(point) + terrain.transform.position.y;
                if (point.y < water.center.y + .2f) continue;
                Detail(bush, bushes, point, Range(.65f,1.55f), .1f);
                shrubCount++;
            }
        }

        private void Detail(Mesh mesh, Material material, Vector3 at, float width, float sink)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            float scale = width / Mathf.Max(mesh.bounds.size.x,mesh.bounds.size.z);
            go.transform.localScale = Vector3.one * scale;
            go.transform.rotation = Quaternion.Euler(0,Range(0,360),0);
            go.transform.position = at - Vector3.up * ((mesh.bounds.min.y + mesh.bounds.size.y * sink) * scale);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            Stamp(at,width * .95f,.50f,false);
        }

        private void Pine(Vector3 p, float height)
        {
            ShadeTree(p, height, true);
            float halfWidth = height * Range(.14f,.21f);
            float left = random.Next(2) * .5f;
            float tint = Range(.63f,1);
            int start = roots.Count;
            for (int i = 0; i < 4; i++)
            {
                bool top = i >= 2;
                bool right = i == 1 || i == 2;
                roots.Add(p);
                offsets.Add(new Vector2(right ? halfWidth : -halfWidth, top ? height : -.68f));
                atlas.Add(new Vector2(left + (right ? .498f : .002f), top ? .99f : .03f));
                colors.Add(new Color(tint * .74f, tint, tint * .91f, top ? 1 : .17f));
            }
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
            triangles.Add(start);
            triangles.Add(start + 2);
            triangles.Add(start + 3);
        }

        private void ShadeTree(Vector3 p, float height, bool distant)
        {
            Stamp(p, height * .29f, distant ? .87f : .67f, false);
            // The green channel extends the soft shadow beyond the real-time cascades.
            for (int i = 1; i <= 5; i++)
            {
                Vector3 center = p + shadow * (height * .31f * i);
                Stamp(center, height * (.22f - i * .014f), .88f, true);
            }
        }

        private void Stamp(Vector3 p, float radius, float intensity, bool cast)
        {
            float x = p.x - corner.x - .5f;
            float z = p.z - corner.y - .5f;
            int xEnd = Mathf.Min(Resolution - 1, Mathf.CeilToInt(x + radius));
            int zEnd = Mathf.Min(Resolution - 1, Mathf.CeilToInt(z + radius));
            for (int j = Mathf.Max(0, Mathf.FloorToInt(z - radius)); j <= zEnd; j++)
            for (int i = Mathf.Max(0, Mathf.FloorToInt(x - radius)); i <= xEnd; i++)
            {
                float r2 = ((x-i)*(x-i) + (z-j)*(z-j)) / (radius*radius);
                if (r2 >= 1) continue;
                ref Color32 pixel = ref shade[j * Resolution + i];
                byte value = (byte)(255 * intensity * (1 - r2));
                if (cast) pixel.g = Math.Max(pixel.g, value);
                else pixel.r = Math.Max(pixel.r, value);
            }
        }

        public Texture2D SaveShade() => SaveMask("MapGroundShade", shade, Resolution, TextureWrapMode.Clamp);

        private static Mesh LandscapeMesh(string name)
        {
            string path = Root + "/" + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh)
            {
                mesh = new Mesh { name = name };
                AssetDatabase.CreateAsset(mesh,path);
            }
            mesh.Clear();
            mesh.indexFormat = IndexFormat.UInt32;
            return mesh;
        }

        private void SaveWoodland()
        {
            var mesh = LandscapeMesh("MapWoodland");
            mesh.SetVertices(roots);
            mesh.SetUVs(0,offsets);
            mesh.SetUVs(1,atlas);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles,0);
            var bounds = mesh.bounds;
            bounds.Expand(64);
            mesh.bounds = bounds;
            var material = ShaderMaterial("MapWoodland", "RAV/Map/Woodland");
            var pine = AssetDatabase.LoadAssetAtPath<Texture2D>(PineAtlas);
            if (!pine || !material.shader.isSupported) throw new InvalidOperationException("Missing woodland atlas or shader");
            material.SetTexture("_BaseMap",pine);
            material.SetFloat("_Cutoff",.38f);
            EditorUtility.SetDirty(material);
            SaveRenderer(parent.gameObject, mesh, material);
        }

        private static void SaveRenderer(GameObject target, Mesh mesh, Material material)
        {
            EditorUtility.SetDirty(mesh);
            target.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = target.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }
}
#endif
