using System.Collections;
using UnityEngine;

namespace RAV.Scripts.Gameplay.TerrainTrees
{
    public sealed class FallingTerrainTreeVisual : MonoBehaviour
    {
        private const float FallDuration = 0.9f;
        private const float ImpactSettleDuration = 0.34f;
        private const float ImpactRockAngle = 5f;
        private const float FallAngle = 90f;

        public void Begin(Vector3 direction, float startTime)
        {
            StartCoroutine(FallRoutine(TerrainTreeImpactMath.ResolveFallAxis(direction), startTime));
        }

        private IEnumerator FallRoutine(Vector3 axis, float startTime)
        {
            Quaternion initial = transform.rotation;
            while (Time.time - startTime < FallDuration)
            {
                float progress = (Time.time - startTime) / FallDuration;
                float angle = FallAngle * TerrainTreeImpactMath.EvaluateFallProgress(progress);
                transform.rotation = Quaternion.AngleAxis(angle, axis) * initial;
                yield return null;
            }

            DisableColliders();
            float landed = startTime + FallDuration;
            while (Time.time - landed < ImpactSettleDuration)
            {
                float progress = (Time.time - landed) / ImpactSettleDuration;
                float rock = TerrainTreeImpactMath.EvaluateImpactRockAngle(progress, ImpactRockAngle);
                transform.rotation = Quaternion.AngleAxis(FallAngle + rock, axis) * initial;
                yield return null;
            }

            transform.rotation = Quaternion.AngleAxis(FallAngle, axis) * initial;
        }

        private void DisableColliders()
        {
            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            for (int index = 0; index < colliders.Length; index++)
            {
                colliders[index].enabled = false;
            }
        }
    }
}
