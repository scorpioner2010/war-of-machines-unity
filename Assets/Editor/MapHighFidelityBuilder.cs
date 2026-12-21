#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using RAV.Scripts.Gameplay.MapPresentation;

public static partial class MapHighFidelityBuilder
{
    private const string ScenePath = "Assets/Game/Scenes/Map.unity";
    private const string Root = "Assets/Game/Content/Configuration/UnitySettings/MapHigh";
    private const float ChunkSize = 48f;
    private const float FarDensity = .055f;
    private const int MaxTufts = 220000;

    [MenuItem("RAV/Map/Generate High Fidelity Assets (first build)")]
    public static void Generate()
    {
        if (AssetDatabase.IsValidFolder(Root) && AssetDatabase.FindAssets("",new[]{Root}).Length>0)
            throw new InvalidOperationException("MapHigh already exists. Preserve authored assets and use their Inspector controls.");
        var scene = EditorSceneManager.OpenScene(ScenePath);
        if (!scene.isLoaded) throw new InvalidOperationException("Map failed to load");
        if (!AssetDatabase.IsValidFolder(Root))
            AssetDatabase.CreateFolder("Assets/Game/Content/Configuration/UnitySettings", "MapHigh");
        var terrains = scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Terrain>(true)).ToArray();
        var owner = UnityEngine.Object.FindFirstObjectByType<MapGraphicsQuality>(FindObjectsInactive.Include);
        var sun = RenderSettings.sun ? RenderSettings.sun : GameObject.Find("Directional Light").GetComponent<Light>();
        var border = GameObject.Find("MapBorder");
        Bounds playable = border.GetComponentsInChildren<BoxCollider>().First().bounds;
        foreach (var collider in border.GetComponentsInChildren<BoxCollider>()) playable.Encapsulate(collider.bounds);
        playable.Expand(new Vector3(580,0,580));
        var grassRoot = new GameObject("Map Distant Grass");
        var computeField=GameObject.Find("MapGrassComputeField");
        grassRoot.transform.SetParent(computeField.transform,true);
        var material = new Material(Shader.Find("RAV/Map/Far Grass")) { name="MapFarGrass" };
        AssetDatabase.CreateAsset(material,Root+"/MapFarGrass.mat");
        BuildFarGrass(terrains, playable, grassRoot.transform, material);
        UpgradeFarGrassCards();
        grassRoot.SetActive(false);

        var high = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(high,Root+"/MapHighDaylight.asset");
        T Add<T>() where T:VolumeComponent
        {
            var component=high.Add<T>(false);
            component.name=typeof(T).Name;
            AssetDatabase.AddObjectToAsset(component, high);
            return component;
        }
        Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var color = Add<ColorAdjustments>();
        color.contrast.Override(11f);
        color.saturation.Override(2f);
        var white = Add<WhiteBalance>();
        white.temperature.Override(-3f);
        white.tint.Override(1f);
        var grade=Add<ShadowsMidtonesHighlights>();
        grade.shadows.Override(new Vector4(.94f,.98f,1.035f,0));
        grade.midtones.Override(new Vector4(1.01f,1f,.98f,0));
        grade.highlights.Override(new Vector4(1.035f,1f,.94f,0));
        var bloom=Add<Bloom>();
        bloom.threshold.Override(1.4f);
        bloom.intensity.Override(.13f);
        bloom.scatter.Override(.55f);
        var vignette=Add<Vignette>();
        vignette.intensity.Override(.08f);
        vignette.smoothness.Override(.55f);
        EditorUtility.SetDirty(high);

        var existingTerrain = terrains.First(t=>t.materialTemplate!=null).materialTemplate;
        var terrainMat=new Material(existingTerrain) { name="MapTerrainHigh", shader=Shader.Find("RAV/Map/Terrain Lit") };
        AssetDatabase.CreateAsset(terrainMat,Root+"/MapTerrainHigh.mat");
        var skySource=AssetDatabase.LoadAssetAtPath<Material>("Assets/TerrainDemoScene_URP/Prefabs/Skybox/Materials/Sky.mat");
        var sky = new Material(skySource) {name="MapHighSky"};
        // The source EXR is calibrated around 0.0035, not unit exposure.
        sky.SetFloat("_Exposure",.0035f);
        AssetDatabase.CreateAsset(sky,Root+"/MapHighSky.mat");
        var originalSky=RenderSettings.skybox;
        var originalRotation=sun.transform.rotation;
        var originalColor=sun.color;
        var originalIntensity=sun.intensity;
        var originalShadow=sun.shadowStrength;
        var serialized = new SerializedObject(owner);
        serialized.FindProperty("highDistance").floatValue=165;
        serialized.FindProperty("highDensity").floatValue=.19f;
        serialized.FindProperty("distantGrass").objectReferenceValue=grassRoot;
        serialized.FindProperty("highDaylight").objectReferenceValue=high;
        serialized.FindProperty("highTerrainMaterial").objectReferenceValue=terrainMat;
        serialized.FindProperty("sun").objectReferenceValue=sun;
        serialized.FindProperty("highSky").objectReferenceValue=sky;
        serialized.FindProperty("mediumSky").objectReferenceValue=originalSky;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        // Dedicated lighting settings; never clear or edit the previous demo asset.
        var settings = UnityEngine.Object.Instantiate(Lightmapping.lightingSettings);
        settings.name="MapLighting";
        settings.lightmapResolution=.5f;
        settings.lightmapMaxSize=1024;
        settings.lightmapper=LightingSettings.Lightmapper.ProgressiveGPU;
        settings.bakedGI=true;
        settings.realtimeGI=false;
        settings.mixedBakeMode=MixedLightingMode.IndirectOnly;
        AssetDatabase.CreateAsset(settings,Root+"/MapLighting.lighting");
        Lightmapping.lightingSettings=settings;
        Lightmapping.lightingDataAsset=null;

        // Reflection cubemaps are static assets; their influence volumes move with Map.
        var reflectionRoot=new GameObject("Map Local Reflections");
        reflectionRoot.transform.SetParent(computeField.transform,true);
        var points=new[]{new Vector3(-430,10,275),new Vector3(3,15,135),new Vector3(-105,17,-140)};
        RenderSettings.skybox=sky;
        sun.transform.rotation=Quaternion.Euler(38,-125,0);
        sun.color=new Color(1,.95f,.86f);
        sun.intensity=2.6f;
        for(int i=0;i<points.Length;i++)
        {
            var go=new GameObject("Reflection "+i);
            go.transform.SetParent(reflectionRoot.transform,true);
            go.transform.position=points[i];
            var probe=go.AddComponent<ReflectionProbe>();
            probe.mode=ReflectionProbeMode.Baked;
            probe.resolution=128;
            probe.size=new Vector3(230,75,230);
            probe.boxProjection=true;
            probe.blendDistance=35;
            probe.intensity=.85f;
            probe.cullingMask=~0;
            probe.clearFlags=ReflectionProbeClearFlags.Skybox;
            probe.hdr=true;
            probe.shadowDistance=90;
            string path=Root+"/Reflection"+i+".exr";
            if(Lightmapping.BakeReflectionProbe(probe,path))
            {
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                var cube=AssetDatabase.LoadAssetAtPath<Cubemap>(path);
                if(cube!=null)
                {
                    probe.mode=ReflectionProbeMode.Custom;
                    probe.customBakedTexture=cube;
                }
                else Debug.LogWarning("Reflection import did not return a Cubemap: "+path);
            }
        }
        RenderSettings.skybox=originalSky;
        sun.transform.rotation=originalRotation;
        sun.color=originalColor;
        sun.intensity=originalIntensity;
        sun.shadowStrength=originalShadow;
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Map save failed");
        Debug.Log("Map high assets generated and serialized");
    }

    [MenuItem("RAV/Map/Bake High Daylight")]
    public static void BakeHighDaylight()
    {
        var scene=EditorSceneManager.OpenScene(ScenePath);
        var sun=RenderSettings.sun;
        var sky=AssetDatabase.LoadAssetAtPath<Material>(Root+"/MapHighSky.mat");
        var originalSky=RenderSettings.skybox;
        var originalRotation=sun.transform.rotation;
        var originalColor=sun.color;
        var originalIntensity=sun.intensity;
        sky.SetFloat("_Exposure",.0035f);
        var owner=UnityEngine.Object.FindFirstObjectByType<MapGraphicsQuality>(FindObjectsInactive.Include);
        var ownerSerialized=new SerializedObject(owner);
        ownerSerialized.FindProperty("mediumSky").objectReferenceValue=originalSky;
        ownerSerialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(sky);
        RenderSettings.skybox=sky;
        sun.transform.rotation=Quaternion.Euler(38,-125,0);
        sun.color=new Color(1,.95f,.86f);
        sun.intensity=2.6f;
        sun.lightmapBakeType=LightmapBakeType.Mixed;
        var reflectionProbes=GameObject.Find("Map Local Reflections").GetComponentsInChildren<ReflectionProbe>(true);
        foreach(var p in reflectionProbes) p.enabled=false;
        try
        {
            for(int i=0;i<reflectionProbes.Length;i++)
            {
                var probe=reflectionProbes[i];
                probe.enabled=true;
                probe.mode=ReflectionProbeMode.Baked;
                string path=Root+"/Reflection"+probe.name.Substring("Reflection ".Length)+".exr";
                if(!Lightmapping.BakeReflectionProbe(probe,path))
                    throw new InvalidOperationException("Reflection bake failed: "+path);
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                var cube=AssetDatabase.LoadAssetAtPath<Cubemap>(path);
                if(cube==null)throw new InvalidOperationException("Reflection is not a cubemap: "+path);
                probe.mode=ReflectionProbeMode.Custom;
                probe.customBakedTexture=cube;
                probe.intensity=.75f;
                probe.enabled=false;
            }
        }
        finally {foreach(var p in reflectionProbes)p.enabled=true;}

        var terrains=scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Terrain>(true)).Where(x=>x.gameObject.activeInHierarchy).ToArray();
        var factory=GameObject.Find("Factory");
        int staticCount=0;
        if(factory)
        foreach(var renderer in factory.GetComponentsInChildren<MeshRenderer>(true))
        {
            if(!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            var flags=GameObjectUtility.GetStaticEditorFlags(renderer.gameObject);
            GameObjectUtility.SetStaticEditorFlags(renderer.gameObject,flags|StaticEditorFlags.ContributeGI);
            staticCount++;
        }
        var border=GameObject.Find("MapBorder");
        var bounds=border.GetComponentsInChildren<BoxCollider>().First().bounds;
        foreach(var c in border.GetComponentsInChildren<BoxCollider>()) bounds.Encapsulate(c.bounds);
        var root=GameObject.Find("MapGrassComputeField").transform;
        var probes=GameObject.Find("Map Baked Light Probes");
        if(!probes)
        {
            probes=new GameObject("Map Baked Light Probes");
            probes.transform.SetParent(root,true);
            var group=probes.AddComponent<LightProbeGroup>();
            var points=new List<Vector3>();
            for(float x=bounds.min.x+12;x<bounds.max.x;x+=28)
            for(float z=bounds.min.z+12;z<bounds.max.z;z+=28)
            {
                float y=float.NegativeInfinity;
                var world=new Vector3(x,0,z);
                foreach(var terrain in terrains)
                {
                    var local=world-terrain.transform.position;
                    if(local.x<0 || local.z<0 || local.x>terrain.terrainData.size.x || local.z>terrain.terrainData.size.z)continue;
                    y=Mathf.Max(y,terrain.SampleHeight(world)+terrain.transform.position.y);
                }
                if(float.IsNegativeInfinity(y))continue;
                points.Add(probes.transform.InverseTransformPoint(new Vector3(x,y+2,z)));
                points.Add(probes.transform.InverseTransformPoint(new Vector3(x,y+7,z)));
            }
            group.probePositions=points.ToArray();
            Debug.Log("Map authored probes: "+points.Count);
        }
        // Use the existing Terrain only where it overlaps the playable area.
        foreach(var terrain in terrains)
        {
            var tBounds=new Bounds(terrain.transform.position+terrain.terrainData.size*.5f,terrain.terrainData.size);
            if(tBounds.min.x>bounds.max.x || tBounds.max.x<bounds.min.x ||
               tBounds.min.z>bounds.max.z || tBounds.max.z<bounds.min.z)continue;
            GameObjectUtility.SetStaticEditorFlags(terrain.gameObject,GameObjectUtility.GetStaticEditorFlags(terrain.gameObject)|StaticEditorFlags.ContributeGI);
        }
        var settings=Lightmapping.lightingSettings;
        var so=new SerializedObject(settings);
        so.FindProperty("m_PVRDirectSampleCount").intValue=16;
        so.FindProperty("m_PVRSampleCount").intValue=64;
        so.FindProperty("m_PVREnvironmentSampleCount").intValue=64;
        so.FindProperty("m_PVRBounces").intValue=2;
        so.FindProperty("m_LightProbeSampleCountMultiplier").floatValue=2;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Map indirect bake starting, factory renderers="+staticCount);
        bool baked=Lightmapping.Bake();
        Debug.Log("Map indirect bake finished="+baked);
        RenderSettings.skybox=originalSky;
        sun.transform.rotation=originalRotation;
        sun.color=originalColor;
        sun.intensity=originalIntensity;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        if(!baked)throw new InvalidOperationException("Map indirect bake failed");
    }

    // Unity's synchronous batch Bake can hit a native main-thread assertion.
    // The asynchronous editor callback keeps the main thread pumping.
    [MenuItem("RAV/Map/Resume Indirect Bake")]
    public static void ResumeIndirectBakeAsync()
    {
        UpgradeFarGrassCards();
        var scene=EditorSceneManager.OpenScene(ScenePath);
        var owner=UnityEngine.Object.FindFirstObjectByType<MapGraphicsQuality>(FindObjectsInactive.Include);
        var mediumSky=new SerializedObject(owner).FindProperty("mediumSky").objectReferenceValue as Material;
        var sun=RenderSettings.sun;
        var sky=AssetDatabase.LoadAssetAtPath<Material>(Root+"/MapHighSky.mat");
        RenderSettings.skybox=sky;
        sun.transform.rotation=Quaternion.Euler(38,-125,0);
        sun.color=new Color(1,.95f,.86f);
        sun.intensity=2.6f;
        sun.lightmapBakeType=LightmapBakeType.Mixed;
        var settings=Lightmapping.lightingSettings;
        settings.lightmapper=LightingSettings.Lightmapper.ProgressiveGPU;
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        var deadline=EditorApplication.timeSinceStartup+900;
        bool finishing=false;
        void Finish(bool success)
        {
            if(finishing)return;
            finishing=true;
            EditorApplication.update-=Poll;
            Lightmapping.bakeCompleted-=Completed;
            RenderSettings.skybox=mediumSky;
            sun.transform.rotation=new Quaternion(.2831936f,-.6333565f,.2195793f,.6858906f);
            sun.color=new Color(1,.954f,.884f);
            sun.intensity=2.25f;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("Map async indirect bake finished="+success+" lightingData="+Lightmapping.lightingDataAsset);
            if (Application.isBatchMode)
                EditorApplication.delayCall+=()=>EditorApplication.Exit(success?0:1);
        }
        void Completed()=>EditorApplication.delayCall+=()=>Finish(Lightmapping.lightingDataAsset!=null && LightmapSettings.lightProbes && LightmapSettings.lightProbes.count>0);
        void Poll()
        {
            if(EditorApplication.timeSinceStartup<deadline)return;
            if(Lightmapping.isRunning)Lightmapping.Cancel();
            Finish(false);
        }
        Lightmapping.bakeCompleted+=Completed;
        EditorApplication.update+=Poll;
        if(!Lightmapping.BakeAsync())Finish(false);
        else Debug.Log("Map async indirect bake started");
    }

    [MenuItem("RAV/Map/Upgrade Distant Grass Cards")]
    public static void UpgradeFarGrassCards()
    {
        var material=AssetDatabase.LoadAssetAtPath<Material>(Root+"/MapFarGrass.mat");
        var texture=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/TerrainDemoScene_URP/Prefabs/Details/Textures/Grass_C_BaseColor.tif");
        if(!material || !texture)throw new InvalidOperationException("Missing far grass material or grass atlas.");
        material.SetTexture("_BaseMap",texture);
        material.SetFloat("_Cutoff",.29f);
        EditorUtility.SetDirty(material);
        int total=0;
        foreach(var mesh in AssetDatabase.LoadAllAssetsAtPath(Root+"/MapFarGrassMeshes.asset").OfType<Mesh>())
        {
            var already=new List<Vector2>();
            mesh.GetUVs(1,already);
            if(already.Count==mesh.vertexCount)continue;
            if(mesh.vertexCount%12!=0)throw new InvalidOperationException("Unexpected tuft layout: "+mesh.name);
            var source=mesh.vertices;
            var colors=mesh.colors32;
            var oldPivots=new List<Vector4>();
            mesh.GetUVs(0,oldPivots);
            var vertices=new List<Vector3>();
            var tints=new List<Color32>();
            var pivots=new List<Vector4>();
            var uv=new List<Vector2>();
            var triangles=new List<int>();
            for(int i=0;i<source.Length;i+=12)
            {
                Vector3 center=Vector3.zero;
                float height=0;
                for(int b=0;b<4;b++)
                {
                    int j=i+b*3;
                    center+=(Vector3)oldPivots[j];
                    height=Mathf.Max(height,source[j+2].y-oldPivots[j].y);
                }
                center*=.25f;
                float width=Mathf.Clamp(Vector3.Distance(source[i],source[i+1])*.95f,.25f,.62f);
                height=Mathf.Clamp(height*.96f,.33f,1.45f);
                float seed=oldPivots[i].w;
                Vector3 firstDirection=(source[i+1]-source[i]).normalized;
                Vector2 lo=seed<.5f?new Vector2(.006f,.184f):new Vector2(.012f,.465f);
                Vector2 hi=seed<.5f?new Vector2(.408f,.389f):new Vector2(.375f,.657f);
                for(int b=0;b<2;b++)
                {
                    Vector3 dir=b==0?firstDirection:Vector3.Cross(Vector3.up,firstDirection);
                    int start=vertices.Count;
                    vertices.Add(center-dir*width);
                    vertices.Add(center+dir*width);
                    vertices.Add(center+dir*width+Vector3.up*height);
                    vertices.Add(center-dir*width+Vector3.up*height);
                    for(int v=0;v<4;v++){pivots.Add(new Vector4(center.x,center.y,center.z,seed));tints.Add(colors[i]);}
                    uv.Add(lo);uv.Add(new Vector2(hi.x,lo.y));uv.Add(hi);uv.Add(new Vector2(lo.x,hi.y));
                    triangles.Add(start);triangles.Add(start+1);triangles.Add(start+2);
                    triangles.Add(start);triangles.Add(start+2);triangles.Add(start+3);
                }
                total++;
            }
            mesh.Clear();
            mesh.indexFormat=IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetColors(tints);
            mesh.SetUVs(0,pivots);
            mesh.SetUVs(1,uv);
            mesh.SetTriangles(triangles,0);
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Map textured far grass upgraded: "+total+" tufts");
    }

    private sealed class Chunk
    {
        public Vector3 origin;
        public readonly List<Vector3> vertices=new();
        public readonly List<Color32> colors=new();
        public readonly List<Vector4> pivots=new();
        public readonly List<int> triangles=new();
        public void Blade(Vector3 pivot,float seed,Vector3 direction,float height,float width,Color32 color)
        {
            int first=vertices.Count;
            vertices.Add(pivot-direction*width);
            vertices.Add(pivot+direction*width);
            vertices.Add(pivot+Vector3.up*height+direction*width*.8f);
            var root=new Vector4(pivot.x,pivot.y,pivot.z,seed);
            pivots.Add(root);pivots.Add(root);pivots.Add(root);
            colors.Add(color);colors.Add(color);colors.Add(color);
            triangles.Add(first);triangles.Add(first+1);triangles.Add(first+2);
        }
    }

    private static void BuildFarGrass(Terrain[] terrains,Bounds playable,Transform parent,Material material)
    {
        var chunks=new Dictionary<Vector2Int,Chunk>();
        int tufts=0;
        var random=new System.Random(1817);
        foreach(var terrain in terrains)
        {
            if(!terrain.drawTreesAndFoliage || !terrain.gameObject.activeInHierarchy) continue;
            var data=terrain.terrainData;
            int n=data.detailPatchCount;
            if(n<=0)continue;
            var origin=terrain.transform.position;
            float px=data.size.x/n,pz=data.size.z/n;
            var layers=data.detailPrototypes;
            for(int z=0;z<n;z++) for(int x=0;x<n;x++)
            {
                float wx=origin.x+x*px,wz=origin.z+z*pz;
                if(wx>playable.max.x || wx+px<playable.min.x || wz>playable.max.z || wz+pz<playable.min.z)continue;
                for(int l=0;l<layers.Length;l++)
                {
                    var proto=layers[l].prototype;
                    if(!proto || !proto.name.StartsWith("Grass",StringComparison.OrdinalIgnoreCase))continue;
                    bool dry=proto.name.IndexOf("Dry",StringComparison.OrdinalIgnoreCase)>=0;
                    var transforms=data.ComputeDetailInstanceTransforms(x,z,l,FarDensity,out _);
                    foreach(var t in transforms)
                    {
                        if(tufts>=MaxTufts) throw new InvalidOperationException("Far grass budget exceeded. Reduce FarDensity and regenerate the new assets.");
                        Vector3 world=origin+new Vector3(t.posX,t.posY,t.posZ);
                        var key=new Vector2Int(Mathf.FloorToInt(world.x/ChunkSize),Mathf.FloorToInt(world.z/ChunkSize));
                        if(!chunks.TryGetValue(key,out var chunk))
                        {
                            chunk=new Chunk{origin=new Vector3(key.x*ChunkSize,terrain.transform.position.y,key.y*ChunkSize)};
                            chunks.Add(key,chunk);
                        }
                        Vector3 pivot=world-chunk.origin;
                        float seed=(float)random.NextDouble();
                        float height=Mathf.Clamp(t.scaleY*.9f,.35f,1.6f);
                        float width=Mathf.Clamp(t.scaleXZ*.16f,.10f,.33f);
                        Color baseColor=dry?new Color(.25f,.19f,.09f):new Color(.16f,.21f,.075f);
                        Color32 col=baseColor*Mathf.Lerp(.78f,1.22f,seed);
                        for(int b=0;b<4;b++)
                        {
                            float angle=t.rotationY+b*1.57f+seed;
                            Vector3 dir=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                            chunk.Blade(pivot+dir*width*.6f,seed,dir,height*(.65f+.35f*(float)random.NextDouble()),width,col);
                        }
                        tufts++;
                    }
                }
            }
        }
        int i=0;
        string meshPath=Root+"/MapFarGrassMeshes.asset";
        foreach(var entry in chunks)
        {
            Chunk c=entry.Value;
            var mesh=new Mesh{name="Grass_"+entry.Key.x+"_"+entry.Key.y,indexFormat=IndexFormat.UInt32};
            mesh.SetVertices(c.vertices);
            mesh.SetColors(c.colors);
            mesh.SetUVs(0,c.pivots);
            mesh.SetTriangles(c.triangles,0);
            mesh.RecalculateBounds();
            if(i++==0)AssetDatabase.CreateAsset(mesh,meshPath);
            else AssetDatabase.AddObjectToAsset(mesh,meshPath);
            var go=new GameObject(mesh.name);
            go.transform.SetParent(parent,true);
            go.transform.position=c.origin;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=true;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
        }
        Debug.Log($"Map far grass: {tufts} tufts, {chunks.Count} chunks");
    }
}
#endif
