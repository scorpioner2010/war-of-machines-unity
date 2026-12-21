using UnityEngine;
using RAV.Scripts.AI.WaypointGraph;
using UEScene = UnityEngine.SceneManagement.Scene;

namespace RAV.Scripts.Networking.Lobby
{
    public sealed class MatchSceneOffsetService
    {
        public void ApplyOffset(UEScene scene, int offset)
        {
            Vector3 worldOffset = Vector3.right * offset;
            GameObject[] rootObjects = scene.GetRootGameObjects();
            for (int i = 0; i < rootObjects.Length; i++)
            {
                GameObject rootObject = rootObjects[i];
                if (rootObject != null)
                {
                    PrepareForRuntimeTranslation(rootObject);
                    rootObject.transform.position += worldOffset;

                    WaypointGraphRuntime[] graphs = rootObject.GetComponentsInChildren<WaypointGraphRuntime>(true);
                    for (int graphIndex = 0; graphIndex < graphs.Length; graphIndex++)
                    {
                        if (graphs[graphIndex] != null)
                        {
                            graphs[graphIndex].ApplyWorldOffset(worldOffset);
                        }
                    }
                }
            }

            Physics.SyncTransforms();
            RAV.Scripts.Gameplay.MapPresentation.MapLightProbeOffset.Translate(scene, worldOffset);
        }

        private static void PrepareForRuntimeTranslation(GameObject rootObject)
        {
            Transform[] transforms = rootObject.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                GameObject gameObject = transforms[i].gameObject;
                if (gameObject.isStatic)
                {
                    gameObject.isStatic = false;
                }
            }
        }
    }
}
