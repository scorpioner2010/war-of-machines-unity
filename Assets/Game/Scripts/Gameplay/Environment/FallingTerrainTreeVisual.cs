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

        public void Begin(Vector3 fallDirection)
        {
            Vector3 resolvedDirection = fallDirection;
            resolvedDirection.y = 0f;
            if (resolvedDirection.sqrMagnitude <= 0.0001f)
            {
                resolvedDirection = transform.forward;
                resolvedDirection.y = 0f;
            }

            resolvedDirection.Normalize();
            DisableColliders();
            StartCoroutine(FallRoutine(resolvedDirection));
        }

        private IEnumerator FallRoutine(Vector3 fallDirection)
        {
            Quaternion initialRotation = transform.rotation;
            Vector3 rotationAxis = TerrainTreeImpactMath.ResolveFallAxis(fallDirection);
            float elapsed = 0f;

            while (elapsed < FallDuration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / FallDuration);
                float easedProgress = TerrainTreeImpactMath.EvaluateFallProgress(progress);
                transform.rotation = Quaternion.AngleAxis(
                    FallAngle * easedProgress,
                    rotationAxis) * initialRotation;
                yield return null;
            }

            float impactElapsed = 0f;
            while (impactElapsed < ImpactSettleDuration)
            {
                impactElapsed += Time.deltaTime;
                float impactProgress = Mathf.Clamp01(impactElapsed / ImpactSettleDuration);
                float rockAngle = TerrainTreeImpactMath.EvaluateImpactRockAngle(
                    impactProgress,
                    ImpactRockAngle);
                transform.rotation = Quaternion.AngleAxis(
                    FallAngle + rockAngle,
                    rotationAxis) * initialRotation;
                yield return null;
            }

            transform.rotation = Quaternion.AngleAxis(FallAngle, rotationAxis) * initialRotation;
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
