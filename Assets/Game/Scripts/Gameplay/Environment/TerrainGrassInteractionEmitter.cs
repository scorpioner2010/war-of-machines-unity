using System.Collections.Generic;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Grass
{
    public static class TerrainGrassInteractionEmitter
    {
        public const int MaxInteractions = 32;

        private const int MaxSamplesPerSource = 8;
        private const int MaxRecoverySamplesPerSource = 16;
        private const float DefaultBendDistance = 1.0f;
        private const float DefaultBendStrength = 4.0f;
        private const float DefaultFlattenAmount = 1.3f;
        private const float DefaultGrassHeight = 1f;
        public const float PressDuration = 0.4f;
        public const float RecoveryDuration = 60.0f;
        public const float ContactDirectionDuration = 0.12f;
        private const float RecoveryTrailDistance = 0.5f;
        private const float MinimumPublishedPressure = 0.001f;
        private const float MinimumInteractionRadius = 0.25f;

        private static readonly int InteractionPointsId = Shader.PropertyToID("_RAV_GrassInteractionPoints");
        private static readonly int InteractionDataId = Shader.PropertyToID("_RAV_GrassInteractionData");
        private static readonly int InteractionCountId = Shader.PropertyToID("_RAV_GrassInteractionCount");
        private static readonly int InteractionBendDistanceId = Shader.PropertyToID("_RAV_GrassInteractionBendDistance");
        private static readonly int InteractionBendStrengthId = Shader.PropertyToID("_RAV_GrassInteractionBendStrength");
        private static readonly int InteractionFlattenAmountId = Shader.PropertyToID("_RAV_GrassInteractionFlattenAmount");
        private static readonly int InteractionGrassHeightId = Shader.PropertyToID("_RAV_GrassInteractionGrassHeight");

        private static readonly Dictionary<GroundContactGrassInteraction, SourceState> Sources =
            new Dictionary<GroundContactGrassInteraction, SourceState>();
        private static readonly Vector4[] PublishedPoints = new Vector4[MaxInteractions];
        private static readonly Vector4[] PublishedData = new Vector4[MaxInteractions];

        private static bool _globalsInitialized;
        public static int ActiveInteractionCount { get; private set; }

        internal static void Register(GroundContactGrassInteraction source)
        {
            if (source == null)
            {
                return;
            }

            EnsureGlobals();
            if (!Sources.TryGetValue(source, out SourceState state))
            {
                Sources.Add(source, new SourceState(MaxSamplesPerSource, Time.unscaledTime));
                return;
            }

            if (state.IsActive)
            {
                return;
            }

            state.IsActive = true;
            state.LastUpdateTime = Time.unscaledTime;
            state.LastSmoothingFrame = -1;
        }

        internal static void Unregister(GroundContactGrassInteraction source)
        {
            if (source == null || !Sources.TryGetValue(source, out SourceState state))
            {
                return;
            }

            state.IsActive = false;
            state.SampleCount = 0;
            state.LastSmoothingFrame = -1;
            // Only registered sensors tick recovery. Never leave frozen shader
            // points behind when the last sensor is hidden or despawned.
            bool hasDriver = false;
            foreach (SourceState candidate in Sources.Values)
            {
                if (!candidate.IsActive) continue;
                hasDriver = true;
                break;
            }
            if (!hasDriver)
                Sources.Clear();
            Publish();
        }

        internal static void BeginSourceFrame(GroundContactGrassInteraction source)
        {
            Register(source);
            if (Sources.TryGetValue(source, out SourceState state))
            {
                state.SampleCount = 0;
            }
        }

        internal static void SubmitSample(
            GroundContactGrassInteraction source,
            Vector3 position,
            Vector3 direction,
            float pressure,
            float radius)
        {
            if (source == null || !Sources.TryGetValue(source, out SourceState state))
            {
                return;
            }

            if (state.SampleCount >= state.TargetPoints.Length)
            {
                return;
            }

            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
            {
                direction = Vector3.forward;
            }
            else
            {
                direction.Normalize();
            }

            int sampleIndex = state.SampleCount++;
            if (state.SampleInitialized[sampleIndex]
                && state.HasTrailPosition[sampleIndex]
                && state.CurrentData[sampleIndex].w > MinimumPublishedPressure
                && HorizontalDistanceSquared(state.LastTrailPositions[sampleIndex], position)
                    >= RecoveryTrailDistance * RecoveryTrailDistance)
            {
                Vector4 recoveryData = state.CurrentData[sampleIndex];
                recoveryData.w = Mathf.Max(recoveryData.w, state.TargetData[sampleIndex].w);
                AddRecoverySample(state, state.CurrentPoints[sampleIndex], recoveryData);
            }

            state.HasTrailPosition[sampleIndex] = true;
            state.LastTrailPositions[sampleIndex] = position;
            state.TargetPoints[sampleIndex] = new Vector4(
                position.x,
                position.y,
                position.z,
                Mathf.Max(MinimumInteractionRadius, radius));
            state.TargetData[sampleIndex] = new Vector4(
                direction.x,
                direction.y,
                direction.z,
                Mathf.Clamp01(pressure));
        }

        internal static void EndSourceFrame()
        {
            Publish();
        }

        internal static void Tick()
        {
            Publish();
        }

        private static void EnsureGlobals()
        {
            if (_globalsInitialized)
            {
                return;
            }

            Shader.SetGlobalVectorArray(InteractionPointsId, PublishedPoints);
            Shader.SetGlobalVectorArray(InteractionDataId, PublishedData);
            Shader.SetGlobalFloat(InteractionCountId, 0f);
            Shader.SetGlobalFloat(InteractionBendDistanceId, DefaultBendDistance);
            Shader.SetGlobalFloat(InteractionBendStrengthId, DefaultBendStrength);
            Shader.SetGlobalFloat(InteractionFlattenAmountId, DefaultFlattenAmount);
            Shader.SetGlobalFloat(InteractionGrassHeightId, DefaultGrassHeight);
            _globalsInitialized = true;
        }

        private static void Publish()
        {
            EnsureGlobals();

            int publishedCount = 0;
            float currentTime = Time.unscaledTime;
            int currentFrame = Time.frameCount;
            List<GroundContactGrassInteraction> completedSources = null;

            foreach (KeyValuePair<GroundContactGrassInteraction, SourceState> pair in Sources)
            {
                SourceState state = pair.Value;
                if (state.LastSmoothingFrame != currentFrame)
                {
                    float deltaTime = state.LastUpdateTime < 0f
                        ? Mathf.Max(Time.unscaledDeltaTime, 0f)
                        : Mathf.Max(currentTime - state.LastUpdateTime, 0f);
                    state.LastUpdateTime = currentTime;
                    UpdateSourceState(
                        state,
                        GetSmoothingFactor(PressDuration, deltaTime),
                        GetSmoothingFactor(RecoveryDuration, deltaTime),
                        GetSmoothingFactor(ContactDirectionDuration, deltaTime));
                    state.LastSmoothingFrame = currentFrame;
                }

                for (int sampleIndex = 0; sampleIndex < state.CurrentPoints.Length; sampleIndex++)
                {
                    if (!state.SampleInitialized[sampleIndex])
                    {
                        continue;
                    }

                    TryPublishSample(
                        state.CurrentPoints[sampleIndex],
                        state.CurrentData[sampleIndex],
                        ref publishedCount);
                }

                for (int recoveryIndex = 0; recoveryIndex < state.RecoveryPoints.Length; recoveryIndex++)
                {
                    if (!state.RecoveryInitialized[recoveryIndex])
                    {
                        continue;
                    }

                    TryPublishSample(
                        state.RecoveryPoints[recoveryIndex],
                        state.RecoveryData[recoveryIndex],
                        ref publishedCount);
                }

                if (!state.IsActive && !state.HasInitializedSamples())
                {
                    completedSources ??= new List<GroundContactGrassInteraction>();
                    completedSources.Add(pair.Key);
                }
            }

            if (completedSources != null)
            {
                for (int index = 0; index < completedSources.Count; index++)
                {
                    Sources.Remove(completedSources[index]);
                }
            }

            for (int clearIndex = publishedCount; clearIndex < MaxInteractions; clearIndex++)
            {
                PublishedPoints[clearIndex] = Vector4.zero;
                PublishedData[clearIndex] = Vector4.zero;
            }

            Shader.SetGlobalVectorArray(InteractionPointsId, PublishedPoints);
            Shader.SetGlobalVectorArray(InteractionDataId, PublishedData);
            Shader.SetGlobalFloat(InteractionCountId, publishedCount);
            ActiveInteractionCount = publishedCount;
        }

        private static void UpdateSourceState(
            SourceState state,
            float pressSmoothingFactor,
            float recoverySmoothingFactor,
            float directionSmoothingFactor)
        {
            for (int sampleIndex = 0; sampleIndex < state.TargetPoints.Length; sampleIndex++)
            {
                if (sampleIndex < state.SampleCount)
                {
                    if (!state.SampleInitialized[sampleIndex])
                    {
                        state.CurrentPoints[sampleIndex] = state.TargetPoints[sampleIndex];
                        state.CurrentData[sampleIndex] = state.TargetData[sampleIndex];
                        state.CurrentData[sampleIndex].w = 0f;
                        state.SampleInitialized[sampleIndex] = true;
                    }

                    Vector3 currentPosition = state.CurrentPoints[sampleIndex];
                    Vector3 targetPosition = state.TargetPoints[sampleIndex];
                    float positionSpeed = 3f;
                    float positionDeltaTime = Mathf.Min(Time.unscaledDeltaTime, 1f / 60f);
                    Vector3 smoothedPosition = Vector3.MoveTowards(
                        currentPosition,
                        targetPosition,
                        positionSpeed * positionDeltaTime);
                    state.CurrentPoints[sampleIndex] = new Vector4(
                        smoothedPosition.x,
                        smoothedPosition.y,
                        smoothedPosition.z,
                        Mathf.MoveTowards(
                            state.CurrentPoints[sampleIndex].w,
                            state.TargetPoints[sampleIndex].w,
                            pressSmoothingFactor));

                    Vector3 currentDirection = GetDirection(state.CurrentData[sampleIndex]);
                    Vector3 targetDirection = GetDirection(state.TargetData[sampleIndex]);
                    Vector3 smoothedDirection = Vector3.RotateTowards(
                        currentDirection,
                        targetDirection,
                        Mathf.PI * directionSmoothingFactor,
                        0f).normalized;
                    state.CurrentData[sampleIndex].x = smoothedDirection.x;
                    state.CurrentData[sampleIndex].y = 0f;
                    state.CurrentData[sampleIndex].z = smoothedDirection.z;
                    state.CurrentData[sampleIndex].w = Mathf.MoveTowards(
                        state.CurrentData[sampleIndex].w,
                        state.TargetData[sampleIndex].w,
                        pressSmoothingFactor);
                    continue;
                }

                if (!state.SampleInitialized[sampleIndex])
                {
                    continue;
                }

                state.CurrentData[sampleIndex].w = Mathf.MoveTowards(
                    state.CurrentData[sampleIndex].w,
                    0f,
                    recoverySmoothingFactor);
                if (state.CurrentData[sampleIndex].w <= MinimumPublishedPressure)
                {
                    state.CurrentPoints[sampleIndex] = Vector4.zero;
                    state.CurrentData[sampleIndex] = Vector4.zero;
                    state.SampleInitialized[sampleIndex] = false;
                    state.HasTrailPosition[sampleIndex] = false;
                }
            }

            for (int recoveryIndex = 0; recoveryIndex < state.RecoveryPoints.Length; recoveryIndex++)
            {
                if (!state.RecoveryInitialized[recoveryIndex])
                {
                    continue;
                }

                state.RecoveryData[recoveryIndex].w = Mathf.MoveTowards(
                    state.RecoveryData[recoveryIndex].w,
                    0f,
                    recoverySmoothingFactor);
                if (state.RecoveryData[recoveryIndex].w <= MinimumPublishedPressure)
                {
                    state.RecoveryPoints[recoveryIndex] = Vector4.zero;
                    state.RecoveryData[recoveryIndex] = Vector4.zero;
                    state.RecoveryInitialized[recoveryIndex] = false;
                }
            }
        }

        private static float GetSmoothingFactor(float duration, float deltaTime)
        {
            return duration <= 0f
                ? 1f
                : Mathf.Clamp01(deltaTime / duration);
        }

        private static Vector3 GetDirection(Vector4 data)
        {
            Vector3 direction = new Vector3(data.x, 0f, data.z);
            return direction.sqrMagnitude < 0.0001f
                ? Vector3.forward
                : direction.normalized;
        }

        private static void AddRecoverySample(SourceState state, Vector4 point, Vector4 data)
        {
            if (data.w <= MinimumPublishedPressure)
            {
                return;
            }

            Vector3 position = point;
            for (int recoveryIndex = 0; recoveryIndex < state.RecoveryPoints.Length; recoveryIndex++)
            {
                if (!state.RecoveryInitialized[recoveryIndex]
                    || HorizontalDistanceSquared(state.RecoveryPoints[recoveryIndex], position)
                    >= RecoveryTrailDistance * RecoveryTrailDistance)
                {
                    continue;
                }

                if (data.w > state.RecoveryData[recoveryIndex].w)
                {
                    state.RecoveryPoints[recoveryIndex] = point;
                    state.RecoveryData[recoveryIndex] = data;
                }

                return;
            }

            int recoverySlot = state.NextRecoverySampleIndex;
            state.RecoveryPoints[recoverySlot] = point;
            state.RecoveryData[recoverySlot] = data;
            state.RecoveryInitialized[recoverySlot] = true;
            state.NextRecoverySampleIndex = (recoverySlot + 1) % state.RecoveryPoints.Length;
        }

        private static float HorizontalDistanceSquared(Vector3 first, Vector3 second)
        {
            Vector3 offset = first - second;
            offset.y = 0f;
            return offset.sqrMagnitude;
        }

        private static void TryPublishSample(Vector4 point, Vector4 data, ref int publishedCount)
        {
            if (data.w <= MinimumPublishedPressure)
            {
                return;
            }

            if (publishedCount < MaxInteractions)
            {
                PublishedPoints[publishedCount] = point;
                PublishedData[publishedCount] = data;
                publishedCount++;
                return;
            }

            int weakestIndex = 0;
            for (int candidateIndex = 1; candidateIndex < MaxInteractions; candidateIndex++)
            {
                if (PublishedData[candidateIndex].w < PublishedData[weakestIndex].w)
                {
                    weakestIndex = candidateIndex;
                }
            }

            if (data.w > PublishedData[weakestIndex].w)
            {
                PublishedPoints[weakestIndex] = point;
                PublishedData[weakestIndex] = data;
            }
        }

        private sealed class SourceState
        {
            public readonly Vector4[] TargetPoints;
            public readonly Vector4[] TargetData;
            public readonly Vector4[] CurrentPoints;
            public readonly Vector4[] CurrentData;
            public readonly bool[] SampleInitialized;
            public readonly Vector4[] RecoveryPoints;
            public readonly Vector4[] RecoveryData;
            public readonly bool[] RecoveryInitialized;
            public readonly Vector3[] LastTrailPositions;
            public readonly bool[] HasTrailPosition;
            public bool IsActive = true;
            public int SampleCount;
            public int NextRecoverySampleIndex;
            public int LastSmoothingFrame = -1;
            public float LastUpdateTime;

            public SourceState(int sampleCapacity, float initialTime)
            {
                TargetPoints = new Vector4[sampleCapacity];
                TargetData = new Vector4[sampleCapacity];
                CurrentPoints = new Vector4[sampleCapacity];
                CurrentData = new Vector4[sampleCapacity];
                SampleInitialized = new bool[sampleCapacity];
                RecoveryPoints = new Vector4[MaxRecoverySamplesPerSource];
                RecoveryData = new Vector4[MaxRecoverySamplesPerSource];
                RecoveryInitialized = new bool[MaxRecoverySamplesPerSource];
                LastTrailPositions = new Vector3[sampleCapacity];
                HasTrailPosition = new bool[sampleCapacity];
                LastUpdateTime = initialTime;
            }

            public bool HasInitializedSamples()
            {
                for (int index = 0; index < SampleInitialized.Length; index++)
                {
                    if (SampleInitialized[index])
                    {
                        return true;
                    }
                }

                for (int index = 0; index < RecoveryInitialized.Length; index++)
                {
                    if (RecoveryInitialized[index])
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }
}
