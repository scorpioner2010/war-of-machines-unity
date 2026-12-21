#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class MapGraphicsStressPlayModeTests
{
    [UnityTest, Timeout(240000)]
    public IEnumerator MeasureHighWithTwentyContactsAndMovingCamera()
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
        var target = new RenderTexture(1920,1080,24);
        var tex = new Texture2D(1920,1080,TextureFormat.RGB24,false);
        Directory.CreateDirectory("Logs/MapQuality");
        cam.targetTexture = target;
        cam.enabled = true;
        Application.targetFrameRate = -1;
        var mapRoot = GameObject.Find("MapFull").transform;
        // Team B has enough dry ground for all four rows of contact points.
        var focus = mapRoot.TransformPoint(20.4f,22,-368.9f) + Vector3.forward * 44;
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Content/Robots/IronAlliance/IA_L1_Starter/TZ-18.prefab");
        var group = new GameObject("Static graphics samples");
        group.SetActive(false);
        for(int i=0;i<20;i++)
        {
            var pos = focus + new Vector3((i%5-2)*12,0,-(i/5)*15);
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
            if(i==17) focus.y=ground;
            var model=Object.Instantiate(prefab,pos+normal*3.35f,Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.Euler(0,155+i*25,0),group.transform);
            foreach(var box in model.GetComponentsInChildren<BoxCollider>(true))
                if(box.name=="GroundContact")
                {
                    model.transform.position+=pos-box.transform.TransformPoint(box.center);
                    break;
                }
            foreach(var b in model.GetComponentsInChildren<Behaviour>(true))
                b.enabled=b.GetType().Name=="GroundContactGrassInteraction";
            foreach(var rb in model.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic=true;
            foreach(var c in model.GetComponentsInChildren<Collider>(true))
                c.enabled=c.name=="GroundContact";
        }
        group.SetActive(true);
        try
        {
            foreach (int view in new[]{0,1,2,3})
            {
                int q=2;
                if (QualitySettings.GetQualityLevel()!=q)
                    QualitySettings.SetQualityLevel(q,true);
                QualitySettings.vSyncCount = 0;
                yield return null;
                yield return null;
                Assert.AreEqual(q>0, volume.isActiveAndEnabled);
                Assert.AreEqual(q>0, field.GetValue(owner)!=null);
                int count=0;
                foreach(var t in Terrain.activeTerrains)
                {
                    if(t.gameObject.scene!=scene) continue;
                    count++;
                    Assert.That(t.detailObjectDistance, Is.EqualTo(Shader.GetGlobalFloat("_RAV_MapGrassRange")).Within(.01f));
                    Assert.That(t.detailObjectDistance, Is.GreaterThanOrEqualTo(140));
                    Assert.That(t.detailObjectDensity, Is.GreaterThan(0));
                }
                Assert.Greater(count,0);
                var border=GameObject.Find("MapBorder");
                Assert.IsNotNull(border);
                foreach(var collider in border.GetComponentsInChildren<BoxCollider>())
                {
                    Assert.IsTrue(collider.enabled);
                    var renderer=collider.GetComponent<MeshRenderer>();
                    if(renderer) Assert.IsFalse(renderer.enabled);
                }
                var (baseCameraPosition, yaw) = view switch
                {
                    0 => (focus + new Vector3(0,18,-74), 0f),
                    1 => (focus + new Vector3(-46,20,-52), 56f),
                    2 => (new Vector3(-390,22,330), 225f),
                    _ => (mapRoot.TransformPoint(-28.2f,22.15f,139.3f), 180f)
                };
                cam.transform.position = baseCameraPosition;
                cam.transform.LookAt(focus+Vector3.up*2);
                double warmupEnd=Time.realtimeSinceStartupAsDouble+3;
                for(int i=0;i<120 || Time.realtimeSinceStartupAsDouble<warmupEnd;i++)
                {
                    cam.transform.rotation=Quaternion.Euler(19,yaw+30*Mathf.Sin(i*Mathf.PI/60f),0);
                    yield return null;
                }
                var times = new double[360];
                double start=Time.realtimeSinceStartupAsDouble, last=start;
                for(int i=0;i<times.Length;i++)
                {
                    cam.transform.position = baseCameraPosition+Vector3.right*(5*Mathf.Sin(i*Mathf.PI/180f));
                    cam.transform.rotation=Quaternion.Euler(19, yaw+30*Mathf.Sin(i*Mathf.PI/180f),0);
                    yield return null;
                    double now=Time.realtimeSinceStartupAsDouble;
                    times[i]=(now-last)*1000;
                    last=now;
                }
                System.Array.Sort(times);
                Debug.Log($"MapBench {SystemInfo.graphicsDeviceName} {QualitySettings.names[q]} fps={360/(last-start):F1} p95ms={times[341]:F2} p99ms={times[356]:F2} maxms={times[359]:F2}");
                Application.targetFrameRate=60;
                for(int i=0;i<45;i++) yield return null;
                start=last=Time.realtimeSinceStartupAsDouble;
                for(int i=0;i<times.Length;i++)
                {
                    cam.transform.position=baseCameraPosition+Vector3.right*(5*Mathf.Sin(i*Mathf.PI/180f));
                    cam.transform.rotation=Quaternion.Euler(19,yaw+30*Mathf.Sin(i*Mathf.PI/180f),0);
                    yield return null;
                    double now=Time.realtimeSinceStartupAsDouble;
                    times[i]=(now-last)*1000;
                    last=now;
                }
                System.Array.Sort(times);
                Debug.Log($"MapBench60 {SystemInfo.graphicsDeviceName} {QualitySettings.names[q]} view={view} fps={360/(last-start):F1} p95ms={times[341]:F2} p99ms={times[356]:F2} maxms={times[359]:F2}");
                Application.targetFrameRate=-1;
                var prev=RenderTexture.active;
                RenderTexture.active=target;
                tex.ReadPixels(new Rect(0,0,1920,1080),0,0);
                RenderTexture.active=prev;
                File.WriteAllBytes("Logs/MapQuality/stress-view-"+view+".png",tex.EncodeToPNG());
            }
        }
        finally
        {
            cam.targetTexture=null;
            Object.Destroy(group);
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
