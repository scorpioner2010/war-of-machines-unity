#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class MapGraphicsQualityTests
{
    [UnityTest, Timeout(240000)]
    public IEnumerator SwitchMapPresetsAtFullHD()
    {
        int original = QualitySettings.GetQualityLevel();
        int sync = QualitySettings.vSyncCount;
        int limit = Application.targetFrameRate;
        yield return SceneManager.LoadSceneAsync("Map", LoadSceneMode.Additive);
        var scene = SceneManager.GetSceneByName("Map");
        var old = SceneManager.GetActiveScene();
        SceneManager.SetActiveScene(scene);
        yield return null;
        var cam = GameObject.Find("GameplayCamera").GetComponent<Camera>();
        var owner = GameObject.Find("MapGrassComputeField").GetComponent("TerrainGrassMapComputeFieldInteraction");
        var field = owner.GetType().GetField("_field", BindingFlags.Instance | BindingFlags.NonPublic);
        var volume = GameObject.Find("PostProcess").GetComponent("Volume") as Behaviour;
        var graphics = GameObject.Find("PostProcess").GetComponent("MapGraphicsQuality");
        Assert.IsNotNull(graphics);
        var far = (GameObject)graphics.GetType().GetField("distantGrass", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(graphics);
        Assert.IsNotNull(far);
        Assert.IsNotNull(far.GetComponentInChildren<Renderer>(true).sharedMaterial.GetTexture("_BaseMap"));
        var landscape = GameObject.Find("MapGrassComputeField").transform.Find("High Landscape");
        Assert.IsNotNull(landscape);
        Assert.IsEmpty(landscape.GetComponentsInChildren<Collider>(true));
        Assert.IsNotNull(landscape.GetComponent<MeshRenderer>().sharedMaterial.GetTexture("_BaseMap"));
        var reeds = landscape.Find("River grasses");
        Assert.IsTrue(reeds.GetComponent<Renderer>().sharedMaterial.IsKeywordEnabled("_BANK_REEDS"));
        Assert.Greater(reeds.GetComponent<MeshFilter>().sharedMesh.vertexCount, 0);
        var water = GameObject.Find("WaterPlane").GetComponent<Renderer>();
        var sun = GameObject.Find("Directional Light").GetComponent<Light>();
        var target = new RenderTexture(1920,1080,24);
        var tex = new Texture2D(1920,1080,TextureFormat.RGB24,false);
        Directory.CreateDirectory("Logs/MapQuality");
        cam.targetTexture = target;
        cam.enabled = true;
        Application.targetFrameRate = -1;
        var focus = GameObject.Find("MapFull").transform.TransformPoint(20.4f,22,-368.9f);
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Content/Robots/IronAlliance/IA_L1_Starter/TZ-18.prefab");
        var group = new GameObject("Static graphics samples");
        group.SetActive(false);
        for(int i=0;i<6;i++)
        {
            var pos = focus + new Vector3(i==0 ? 0 : (i%2==0?1:-1)*(6+i*3),0,i*8);
            Vector3 normal=Vector3.up;
            float ground=float.NegativeInfinity;
            foreach(var t in Terrain.activeTerrains)
            {
                var local=pos-t.transform.position;
                var size=t.terrainData.size;
                if(t.gameObject.scene!=scene || local.x<0 || local.z<0 || local.x>size.x || local.z>size.z) continue;
                float y=t.SampleHeight(pos)+t.transform.position.y;
                if(y<=ground) continue;
                ground=y;
                normal=t.terrainData.GetInterpolatedNormal(local.x/size.x,local.z/size.z);
            }
            Assert.IsFalse(float.IsInfinity(ground));
            pos.y=ground;
            var model=Object.Instantiate(prefab,pos+normal*3.35f,Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.Euler(0,155+i*25,0),group.transform);
            foreach(var box in model.GetComponentsInChildren<BoxCollider>(true))
                if(box.name=="GroundContact")
                {
                    model.transform.position+=pos-box.transform.TransformPoint(box.center);
                    break;
                }
            foreach(var b in model.GetComponentsInChildren<Behaviour>(true)) b.enabled=false;
            foreach(var rb in model.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic=true;
            foreach(var c in model.GetComponentsInChildren<Collider>(true)) c.enabled=false;
        }
        group.SetActive(true);
        try
        {
            foreach (int q in new[]{0,1,2,3,2,0})
            {
                if (QualitySettings.GetQualityLevel()!=q)
                    QualitySettings.SetQualityLevel(q,true);
                QualitySettings.vSyncCount = 0;
                yield return null;
                yield return null;
                Assert.AreEqual(q>0, volume.isActiveAndEnabled);
                Assert.AreEqual(q == 3 ? 1f : 0f, Shader.GetGlobalFloat("_RAV_MapVeryHigh"));
                if (q >= 2)
                {
                    var profile = volume.GetType().GetField("sharedProfile").GetValue(volume) as Object;
                    Assert.AreEqual(q == 3 ? "MapVeryHighDaylight" : "MapHighDaylight", profile.name);
                }
                Assert.AreEqual(q>=2,far.activeSelf);
                Assert.AreEqual(q>=2,landscape.gameObject.activeSelf);
                Assert.AreEqual(q>=2,water.sharedMaterial.name=="MapRiver");
                Assert.AreEqual(q>=2, sun.cookie && sun.cookie.name=="MapClouds");
                if (q>=2)
                {
                    Assert.IsNotNull(Shader.GetGlobalTexture("_RAV_GroundShade"));
                    Assert.IsNotNull(water.sharedMaterial.GetTexture("_Sky"));
                    Assert.IsNotNull(water.sharedMaterial.GetTexture("_Normal_Map"));
                    Assert.IsTrue(water.sharedMaterial.shader.isSupported);
                }
                Assert.AreEqual(q>0, field.GetValue(owner)!=null);
                int count=0;
                foreach(var t in Terrain.activeTerrains)
                {
                    if(t.gameObject.scene!=scene) continue;
                    count++;
                    Assert.AreEqual(new[] { 0, 105, 165, 205 }[q], t.detailObjectDistance, .01f);
                    Assert.AreEqual(new[] { 0f, .17f, .21f, .34f }[q], t.detailObjectDensity, .001f);
                    Assert.AreEqual(q>0,t.detailObjectDensity>0);
                    Assert.AreEqual(q>=2,t.materialTemplate.shader.name.Contains("RAV/Map"));
                }
                Assert.Greater(count,0);
                cam.transform.position = focus + new Vector3(0,12,-24);
                cam.transform.LookAt(focus+Vector3.up*2);
                double warmupEnd=Time.realtimeSinceStartupAsDouble+3;
                for(int i=0;i<120 || Time.realtimeSinceStartupAsDouble<warmupEnd;i++)
                {
                    cam.transform.rotation=Quaternion.Euler(17,30*Mathf.Sin(i*Mathf.PI/60f),0);
                    yield return null;
                }
                var times = new double[360];
                double start=Time.realtimeSinceStartupAsDouble, last=start;
                for(int i=0;i<times.Length;i++)
                {
                    cam.transform.rotation=Quaternion.Euler(17, 30*Mathf.Sin(i*Mathf.PI/180f),0);
                    yield return null;
                    double now=Time.realtimeSinceStartupAsDouble;
                    times[i]=(now-last)*1000;
                    last=now;
                }
                System.Array.Sort(times);
                Debug.Log($"MapBench {SystemInfo.graphicsDeviceName} {QualitySettings.names[q]} fps={360/(last-start):F1} p95ms={times[341]:F2} p99ms={times[356]:F2} maxms={times[359]:F2}");
                var prev=RenderTexture.active;
                RenderTexture.active=target;
                tex.ReadPixels(new Rect(0,0,1920,1080),0,0);
                RenderTexture.active=prev;
                File.WriteAllBytes("Logs/MapQuality/"+q+".png",tex.EncodeToPNG());
                if (q == 3)
                {
                    Assert.IsTrue(RenderSettings.skybox.shader.isSupported);
                    Assert.AreEqual("RAV/Map/Daylight", RenderSettings.skybox.shader.name);
                    cam.transform.position = group.transform.GetChild(0).position + new Vector3(0, 5, -12);
                    cam.transform.rotation = Quaternion.Euler(6, 0, 0);
                    for (int frame = 0; frame < 15; frame++) yield return null;
                    prev = RenderTexture.active;
                    RenderTexture.active = target;
                    tex.ReadPixels(new Rect(0,0,1920,1080),0,0);
                    RenderTexture.active = prev;
                    File.WriteAllBytes("Logs/MapQuality/horizon.png", tex.EncodeToPNG());
                }
            }
        }
        finally
        {
            cam.targetTexture=null;
            Object.Destroy(target);
            Object.Destroy(tex);
            QualitySettings.SetQualityLevel(original,true);
            QualitySettings.vSyncCount=sync;
            Application.targetFrameRate=limit;
            SceneManager.SetActiveScene(old);
            SceneManager.UnloadSceneAsync(scene);
        }
    }
}
#endif
