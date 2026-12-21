using System;
using System.Collections.Generic;
using FishNet.Connection;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.Server;
using UnityEngine;

namespace RAV.Scripts.Networking.Lobby
{
    public enum MapVehicleVisibilityRelation : byte
    {
        Hidden = 0,
        Ally = 1,
        Enemy = 2,
        Destroyed = 3,
        EnemyLastKnown = 4
    }

    public interface IMatchVisibilityUpdateSink
    {
        void SendMapVisibility(
            NetworkConnection target,
            int version,
            int count,
            int[] objectIds,
            byte[] relations,
            Vector3[] positions,
            float[] yaws,
            float[] remainingVisibilitySeconds);
    }

    public sealed class MatchVisibilityService
    {
        private const int RaycastBufferSize = 96;
        private const int ArmorLayer = 6;
        private const int ChassisLayer = 7;
        private static readonly RaycastHit[] RaycastBuffer = new RaycastHit[RaycastBufferSize];

        private readonly List<VisibilityParticipant> _participants = new List<VisibilityParticipant>(16);
        private readonly List<MapVisibilityEntry> _entries = new List<MapVisibilityEntry>(16);
        private readonly Dictionary<long, CachedLineOfSight> _lineOfSightCache = new Dictionary<long, CachedLineOfSight>(64);
        private readonly List<long> _expiredLineOfSightKeys = new List<long>(64);
        private readonly TeamVisibilityState _teamA = new TeamVisibilityState(MatchTeam.TeamA);
        private readonly TeamVisibilityState _teamB = new TeamVisibilityState(MatchTeam.TeamB);
        private readonly MatchVisibilitySnapshotRecipients _snapshotRecipients =
            new MatchVisibilitySnapshotRecipients();

        private ServerRoom _room;
        private float _nextTickTime;
        private float _lastStateRefreshTime;
        private int _version;
        private readonly Dictionary<(int, int), float> _heldUntil = new();
        private readonly List<(int, int)> _finishedHolds = new();
        private int _spottingPairCursor;
        private int _maintenanceCursor;

        public bool IsRunning => _room != null;

        public void Start(ServerRoom room)
        {
            _room = room;
            _nextTickTime = 0f;
            _lastStateRefreshTime = float.NegativeInfinity;
            _version = 0;
            _teamA.Clear();
            _teamB.Clear();
            _participants.Clear();
            _entries.Clear();
            _heldUntil.Clear();
            _lineOfSightCache.Clear();
            _expiredLineOfSightKeys.Clear();
            _spottingPairCursor = _maintenanceCursor = 0;
        }

        public void Stop()
        {
            _room = null;
            _nextTickTime = 0f;
            _lastStateRefreshTime = float.NegativeInfinity;
            _teamA.Clear();
            _teamB.Clear();
            _participants.Clear();
            _entries.Clear();
            _heldUntil.Clear();
            _lineOfSightCache.Clear();
            _expiredLineOfSightKeys.Clear();
            _spottingPairCursor = _maintenanceCursor = 0;
        }

        public void Tick(float now, IMatchVisibilityUpdateSink updateSink)
        {
            if (_room == null || updateSink == null)
            {
                return;
            }

            MatchVisibilityGlobalSettings settings = ServerSettings.GetMatchVisibility();
            if (!settings.enabled)
            {
                SendEmptySnapshots(updateSink);
                _nextTickTime = now + Mathf.Max(0.05f, settings.tickInterval);
                return;
            }

            if (now < _nextTickTime)
            {
                return;
            }

            // Bot queries may already have advanced this interval before Update.
            // Publish that same result instead of spending a second ray budget.
            RefreshForBotQueries(now);
            _nextTickTime = _lastStateRefreshTime + Mathf.Max(0.05f, settings.tickInterval);

            using (ProfileScope.Measure("Server.Visibility.SendSnapshots", DiagnosticsCategories.Network))
            {
                SendSnapshots(updateSink);
            }
        }

        public void RefreshForBotQueries(float now)
        {
            if (_room == null)
            {
                return;
            }

            MatchVisibilityGlobalSettings settings = ServerSettings.GetMatchVisibility();
            float interval = Mathf.Max(0.05f, settings.tickInterval);
            if (now < _lastStateRefreshTime + interval)
            {
                return;
            }

            if (!settings.enabled)
            {
                ClearVisibilityState();
                _lastStateRefreshTime = now;
                return;
            }

            RefreshState(now, settings);
        }

        private void RefreshState(float now, MatchVisibilityGlobalSettings settings)
        {
            _version++;

            using (ProfileScope.Measure("Server.Visibility.RebuildParticipants", DiagnosticsCategories.Server))
            {
                RebuildParticipants(settings);
            }

            using (ProfileScope.Measure("Server.Visibility.UpdateTeamSpotting", DiagnosticsCategories.Server))
            {
                UpdateTeamSpotting(now, settings);
            }

            using (ProfileScope.Measure("Server.Visibility.BuildSnapshots", DiagnosticsCategories.Server))
            {
                BuildSnapshotForTeam(_teamA, now, settings);
                BuildSnapshotForTeam(_teamB, now, settings);
            }

            _lastStateRefreshTime = now;
        }

        private void ClearVisibilityState()
        {
            _teamA.Clear();
            _teamB.Clear();
            _participants.Clear();
            _entries.Clear();
            _heldUntil.Clear();
            _lineOfSightCache.Clear();
            _expiredLineOfSightKeys.Clear();
        }

        public bool IsVisibleForTeam(MatchTeam viewerTeam, VehicleRoot targetRoot)
        {
            if (!MatchTeamUtility.IsAssigned(viewerTeam) || targetRoot == null || targetRoot.networkObject == null)
            {
                return false;
            }

            if (targetRoot.characterInit != null
                && MatchTeamUtility.AreSameAssignedTeam(viewerTeam, targetRoot.characterInit.Team.Value))
            {
                return true;
            }

            TeamVisibilityState teamState = GetTeamState(viewerTeam);
            if (teamState == null)
            {
                return false;
            }

            return teamState.IsVisible(targetRoot.networkObject.ObjectId, Time.time);
        }

        public bool TryGetVisibleEnemyFor(VehicleRoot viewerRoot, VehicleRoot targetRoot, out MatchVisibleEnemy visibleEnemy)
        {
            visibleEnemy = default;
            if (viewerRoot == null || viewerRoot.characterInit == null || targetRoot == null)
            {
                return false;
            }

            MatchTeam viewerTeam = viewerRoot.characterInit.Team.Value;
            if (!MatchTeamUtility.IsAssigned(viewerTeam))
            {
                return false;
            }

            TeamVisibilityState teamState = GetTeamState(viewerTeam);
            if (teamState == null)
            {
                return false;
            }

            float now = Time.time;
            for (int i = 0; i < _participants.Count; i++)
            {
                VisibilityParticipant participant = _participants[i];
                if (participant.Root != targetRoot
                    || participant.Root == viewerRoot
                    || participant.IsDead
                    || !ParticipatesInVision(participant.Player)
                    || !MatchTeamUtility.AreOpposingAssignedTeams(viewerTeam, participant.Team))
                {
                    continue;
                }

                if (teamState.TryGetEnemyVisibility(
                        participant.ObjectId,
                        now,
                        participant.Position,
                        participant.Yaw,
                        out Vector3 position,
                        out float yaw))
                {
                    visibleEnemy = new MatchVisibleEnemy
                    {
                        Root = participant.Root,
                        Position = position,
                        Yaw = yaw,
                        IsDirectlySpotted = HasContact(viewerRoot, participant.ObjectId)
                    };
                    return true;
                }
            }

            return false;
        }

        public void FillVisibleEnemiesFor(VehicleRoot viewerRoot, List<VehicleRoot> results)
        {
            if (results == null)
            {
                return;
            }

            results.Clear();
            if (viewerRoot == null || viewerRoot.characterInit == null)
            {
                return;
            }

            MatchTeam viewerTeam = viewerRoot.characterInit.Team.Value;
            if (!MatchTeamUtility.IsAssigned(viewerTeam))
            {
                return;
            }

            TeamVisibilityState teamState = GetTeamState(viewerTeam);
            if (teamState == null)
            {
                return;
            }

            for (int i = 0; i < _participants.Count; i++)
            {
                VisibilityParticipant participant = _participants[i];
                if (participant.Root == null
                    || participant.Root == viewerRoot
                    || participant.IsDead
                    || !ParticipatesInVision(participant.Player)
                    || !MatchTeamUtility.AreOpposingAssignedTeams(viewerTeam, participant.Team))
                {
                    continue;
                }

                if (HasContact(viewerRoot, participant.ObjectId))
                {
                    results.Add(participant.Root);
                }
            }
        }

        public void FillVisibleEnemiesFor(VehicleRoot viewerRoot, List<MatchVisibleEnemy> results)
        {
            if (results == null)
            {
                return;
            }

            results.Clear();
            if (viewerRoot == null || viewerRoot.characterInit == null)
            {
                return;
            }

            MatchTeam viewerTeam = viewerRoot.characterInit.Team.Value;
            if (!MatchTeamUtility.IsAssigned(viewerTeam))
            {
                return;
            }

            TeamVisibilityState teamState = GetTeamState(viewerTeam);
            if (teamState == null)
            {
                return;
            }

            float now = Time.time;
            for (int i = 0; i < _participants.Count; i++)
            {
                VisibilityParticipant participant = _participants[i];
                if (participant.Root == null
                    || participant.Root == viewerRoot
                    || participant.IsDead
                    || !ParticipatesInVision(participant.Player)
                    || !MatchTeamUtility.AreOpposingAssignedTeams(viewerTeam, participant.Team))
                {
                    continue;
                }

                if (!teamState.TryGetEnemyVisibility(
                        participant.ObjectId,
                        now,
                        participant.Position,
                        participant.Yaw,
                        out Vector3 position,
                        out float yaw))
                {
                    continue;
                }

                results.Add(new MatchVisibleEnemy
                {
                    Root = participant.Root,
                    Position = position,
                    Yaw = yaw,
                    IsDirectlySpotted = HasContact(viewerRoot, participant.ObjectId)
                });
            }
        }

        // Leaving ends the client session. A live vehicle taken over by the server
        // still participates in both directions of spotting until it despawns.
        private static bool ParticipatesInVision(Player player)
        {
            return player != null && (!player.leftBattle ||
                (player.playerRoot && player.playerRoot.botBrain && player.playerRoot.botBrain.IsRunning));
        }

        private void RebuildParticipants(MatchVisibilityGlobalSettings settings)
        {
            _participants.Clear();
            if (_room == null)
            {
                return;
            }

            List<Player> players = _room.GetPlayers();
            if (_participants.Capacity < players.Count)
            {
                _participants.Capacity = players.Count;
            }

            if (_entries.Capacity < players.Count)
            {
                _entries.Capacity = players.Count;
            }

            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (!ParticipatesInVision(player) || player.playerRoot == null)
                {
                    continue;
                }

                VehicleRoot root = player.playerRoot;
                if (root.IsMenu || root.networkObject == null || !root.networkObject.IsSpawned)
                {
                    continue;
                }

                MatchTeam team = player.team;
                if (!MatchTeamUtility.IsAssigned(team) && root.characterInit != null)
                {
                    team = root.characterInit.Team.Value;
                }

                if (!MatchTeamUtility.IsAssigned(team))
                {
                    continue;
                }

                Transform trackedTransform = GetTrackedTransform(root);
                VisibilityParticipant participant = new VisibilityParticipant
                {
                    Player = player,
                    Connection = player.Connection,
                    Root = root,
                    Team = team,
                    IsDead = root.health != null && root.health.IsDead,
                    ObjectId = root.networkObject.ObjectId,
                    Position = trackedTransform.position,
                    Yaw = trackedTransform.eulerAngles.y,
                    ViewRange = ResolveViewRange(root, settings)
                };

                // The mover pivot can be near the roof. Sample each capsule once per tick.
                var controller = root.objectMover != null ? root.objectMover.controller : null;
                if (controller != null && controller.enabled && controller.gameObject.activeInHierarchy)
                {
                    participant.Body = controller.bounds;
                }
                _participants.Add(participant);
            }
        }

        private void UpdateTeamSpotting(float now, MatchVisibilityGlobalSettings settings)
        {
            float memorySeconds = Mathf.Max(0f, settings.spottedMemorySeconds);
            _teamA.PruneSpotterLinks(_participants, now, memorySeconds);
            _teamB.PruneSpotterLinks(_participants, now, memorySeconds);
            int budget = Mathf.Max(1, settings.maxLineOfSightChecksPerTick);
            // Alternate the single ray for deliberately constrained profiles.
            int reserved = budget == 1 ? (_version & 1) : budget / 2;
            int maintenance = reserved;
            UpdateTeamSpottingPass(now, settings, memorySeconds, true, ref maintenance, ref _maintenanceCursor);
            budget -= reserved - maintenance;
            UpdateTeamSpottingPass(now, settings, memorySeconds, false, ref budget, ref _spottingPairCursor);

            UpdateHeldContacts(now, memorySeconds);
            _teamA.RemoveExpired(now);
            _teamB.RemoveExpired(now);
            RemoveStaleLineOfSightCache(now, settings);
        }

        private static (int, int) PairKey(int a, int b) => a < b ? (a, b) : (b, a);

        private bool TryGetLiveParticipant(int id, out VisibilityParticipant participant)
        {
            for (int i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].ObjectId != id) continue;
                participant = _participants[i];
                return !participant.IsDead;
            }
            participant = default;
            return false;
        }

        // Deadlines must advance even when the ray budget was exhausted by other pairs.
        private void UpdateHeldContacts(float now, float memorySeconds)
        {
            _finishedHolds.Clear();
            foreach (var entry in _heldUntil)
            {
                var (first, second) = entry.Key;
                if (!TryGetLiveParticipant(first, out var a) || !TryGetLiveParticipant(second, out var b)
                    || !MatchTeamUtility.AreOpposingAssignedTeams(a.Team, b.Team))
                {
                    _finishedHolds.Add(entry.Key);
                    continue;
                }

                bool retained = now < entry.Value;
                SetContact(a, b, retained, now, memorySeconds);
                if (!retained) _finishedHolds.Add(entry.Key);
            }
            foreach (var key in _finishedHolds) _heldUntil.Remove(key);
        }

        private void SetContact(VisibilityParticipant a, VisibilityParticipant b, bool visible, float now, float memorySeconds)
        {
            GetTeamState(a.Team).SetSpotterVisibility(b.ObjectId, a.ObjectId, visible, b.Position, b.Yaw, now, memorySeconds);
            GetTeamState(b.Team).SetSpotterVisibility(a.ObjectId, b.ObjectId, visible, a.Position, a.Yaw, now, memorySeconds);
        }

        private void UpdateTeamSpottingPass(
            float now,
            MatchVisibilityGlobalSettings settings,
            float memorySeconds,
            bool maintenance,
            ref int lineOfSightChecksRemaining,
            ref int pairCursor)
        {
            int participantCount = _participants.Count;
            if (participantCount <= 1)
            {
                return;
            }

            int slots = participantCount * participantCount;
            int start = pairCursor % slots;
            for (int inspected = 0; inspected < slots; inspected++)
            {
                int slot = (start + inspected) % slots;
                // Every pair gets its range check, even after the last ray. Resume
                // expensive checks at the next pair on the following refresh.
                if (lineOfSightChecksRemaining > 0)
                {
                    pairCursor = (slot + 1) % slots;
                }
                int first = slot / participantCount;
                int second = slot % participantCount;
                if (first >= second) continue;

                var a = _participants[first];
                var b = _participants[second];
                if (a.IsDead || b.IsDead || !MatchTeamUtility.AreOpposingAssignedTeams(a.Team, b.Team))
                    continue;

                var teamA = GetTeamState(a.Team);
                if (teamA.HasSpotter(b.ObjectId, a.ObjectId) != maintenance)
                    continue;

                // Evaluate the unordered pair once. An unfinished check changes neither side.
                bool? contact = CheckContact(a, b, settings, now, ref lineOfSightChecksRemaining);
                var key = PairKey(a.ObjectId, b.ObjectId);
                if (contact == true)
                {
                    _heldUntil.Remove(key);
                    SetContact(a, b, true, now, memorySeconds);
                }
                else if (contact == false && maintenance)
                {
                    // Only the first failed check starts the timer. Further misses cannot extend it.
                    if (settings.contactRetentionSeconds > 0f)
                        _heldUntil.TryAdd(key, now + settings.contactRetentionSeconds);
                    else
                        SetContact(a, b, false, now, memorySeconds);
                }
            }
        }

        private bool? CheckContact(VisibilityParticipant a, VisibilityParticipant b,
            MatchVisibilityGlobalSettings settings, float now, ref int budget)
        {
            // Keep the cache stable when players leave and participant indices move.
            if (a.ObjectId > b.ObjectId) (a, b) = (b, a);
            float distance = (b.Position - a.Position).sqrMagnitude;
            float guaranteed = Mathf.Max(0f, settings.guaranteedDetectionRange);
            long key = BuildLineOfSightKey(a.ObjectId, b.ObjectId);
            if (guaranteed > 0f && distance <= guaranteed * guaranteed)
            {
                // Never cache a proximity result as clear sight after leaving the radius.
                _lineOfSightCache.Remove(key);
                return true;
            }

            bool fromA = a.ViewRange > 0f && distance <= a.ViewRange * a.ViewRange;
            bool fromB = b.ViewRange > 0f && distance <= b.ViewRange * b.ViewRange;
            if (!fromA && !fromB)
            {
                _lineOfSightCache.Remove(key);
                return false;
            }
            if (!settings.requireLineOfSight) return true;

            bool cached = _lineOfSightCache.TryGetValue(key, out var state);
            int directions = (fromA ? 1 : 0) | (fromB ? 2 : 0);
            float recheck = settings.lineOfSightRecheckSeconds;
            if (!cached || state.Directions != directions)
                state = new CachedLineOfSight { Directions = directions };
            else if (state.NextProbe == 0 && now - state.CheckedAt < Mathf.Max(.05f, recheck))
                return state.Visible;

            if (budget <= 0)
            {
                return null;
            }

            for (int i = state.NextProbe; i < 6; i++)
            {
                bool reverse = i >= 3;
                if (reverse ? !fromB : !fromA) continue;
                if (budget == 0)
                {
                    state.NextProbe = i;
                    state.CheckedAt = now;
                    _lineOfSightCache[key] = state;
                    return null;
                }
                budget--;
                var source = reverse ? b : a;
                var target = reverse ? a : b;
                var eye = source.SightPoint(0.82f, settings.spotterEyeHeight);
                var point = target.SightPoint(0.68f, settings.targetProbeHeight);
                int probe = i % 3;
                if (probe != 0)
                {
                    // Probe the visible silhouette even when the hull is broadside.
                    var right = Vector3.Cross(Vector3.up, point - eye).normalized;
                    float radius = target.Body.size.y > 0f
                        ? Mathf.Min(target.Body.extents.x, target.Body.extents.z) * 0.55f
                        : Mathf.Max(0f, settings.targetProbeRadius);
                    point += right * radius * (probe == 1 ? 1f : -1f);
                }
                if (!HasLineOfSight(eye, point, settings.lineOfSightMask)) continue;
                state.Visible = true;
                state.NextProbe = 0;
                state.CheckedAt = now;
                _lineOfSightCache[key] = state;
                return true;
            }

            _lineOfSightCache[key] = new CachedLineOfSight { Directions = directions, CheckedAt = now };
            return false;
        }

        private static bool HasLineOfSight(Vector3 origin, Vector3 targetPoint, LayerMask mask)
        {
            Vector3 delta = targetPoint - origin;
            float distance = delta.magnitude;
            if (distance <= 0.001f)
            {
                return true;
            }

            Vector3 direction = delta / distance;
            int hitCount = Physics.RaycastNonAlloc(
                origin,
                direction,
                RaycastBuffer,
                distance,
                mask,
                QueryTriggerInteraction.Ignore);

            float blockDistance = distance - 0.05f;
            for (int i = 0; i < hitCount; i++)
            {
                Collider hitCollider = RaycastBuffer[i].collider;
                if (hitCollider == null)
                {
                    continue;
                }

                if (RaycastBuffer[i].distance >= blockDistance)
                {
                    continue;
                }

                int hitLayer = hitCollider.gameObject.layer;
                if (IsVehicleLayer(hitLayer))
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        private void RemoveStaleLineOfSightCache(float now, MatchVisibilityGlobalSettings settings)
        {
            float staleSeconds = Mathf.Max(settings.lineOfSightRecheckSeconds * 4f, 1f);
            _expiredLineOfSightKeys.Clear();
            foreach (KeyValuePair<long, CachedLineOfSight> pair in _lineOfSightCache)
            {
                if (now - pair.Value.CheckedAt > staleSeconds)
                {
                    _expiredLineOfSightKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < _expiredLineOfSightKeys.Count; i++)
            {
                _lineOfSightCache.Remove(_expiredLineOfSightKeys[i]);
            }

            _expiredLineOfSightKeys.Clear();
        }

        private static long BuildLineOfSightKey(int spotterObjectId, int targetObjectId)
        {
            return ((long)spotterObjectId << 32) ^ (uint)targetObjectId;
        }

        private static bool IsVehicleLayer(int layer)
        {
            return layer == ArmorLayer || layer == ChassisLayer;
        }

        private void BuildSnapshotForTeam(
            TeamVisibilityState teamState,
            float now,
            MatchVisibilityGlobalSettings settings)
        {
            _entries.Clear();
            float directFallbackSeconds = Mathf.Max(0f, settings.spottedMemorySeconds)
                                          + Mathf.Max(0.05f, settings.tickInterval);

            for (int i = 0; i < _participants.Count; i++)
            {
                VisibilityParticipant participant = _participants[i];
                MapVehicleVisibilityRelation relation = ResolveRelationForTeam(
                    teamState,
                    participant,
                    now,
                    out Vector3 position,
                    out float yaw);
                if (relation == MapVehicleVisibilityRelation.Hidden)
                {
                    continue;
                }

                float remainingVisibilitySeconds = -1f;
                if (MatchTeamUtility.AreOpposingAssignedTeams(teamState.Team, participant.Team))
                {
                    remainingVisibilitySeconds = teamState.GetRemainingVisibilitySeconds(
                        participant.ObjectId,
                        now,
                        directFallbackSeconds);
                }

                _entries.Add(new MapVisibilityEntry
                {
                    ObjectId = participant.ObjectId,
                    Relation = relation,
                    Position = position,
                    Yaw = yaw,
                    RemainingVisibilitySeconds = remainingVisibilitySeconds
                });
            }

            teamState.SetSnapshot(_version, _entries);
        }

        private MapVehicleVisibilityRelation ResolveRelationForTeam(
            TeamVisibilityState teamState,
            VisibilityParticipant participant,
            float now,
            out Vector3 position,
            out float yaw)
        {
            position = participant.Position;
            yaw = participant.Yaw;
            MatchTeam viewerTeam = teamState.Team;
            if (MatchTeamUtility.AreSameAssignedTeam(viewerTeam, participant.Team))
            {
                return participant.IsDead
                    ? MapVehicleVisibilityRelation.Destroyed
                    : MapVehicleVisibilityRelation.Ally;
            }

            if (MatchTeamUtility.AreOpposingAssignedTeams(viewerTeam, participant.Team)
                && teamState.TryGetEnemyVisibility(participant.ObjectId, now, participant.Position, participant.Yaw, out position, out yaw))
            {
                if (participant.IsDead)
                {
                    return MapVehicleVisibilityRelation.Destroyed;
                }

                return teamState.IsDirectlySpotted(participant.ObjectId)
                    ? MapVehicleVisibilityRelation.Enemy
                    : MapVehicleVisibilityRelation.EnemyLastKnown;
            }

            return MapVehicleVisibilityRelation.Hidden;
        }

        private bool HasContact(VehicleRoot viewer, int targetId)
        {
            return viewer != null && viewer.networkObject != null && viewer.characterInit != null
                   && GetTeamState(viewer.characterInit.Team.Value)?.HasSpotter(targetId, viewer.networkObject.ObjectId) == true;
        }

        private void SendSnapshots(IMatchVisibilityUpdateSink updateSink)
        {
            _snapshotRecipients.SendSnapshots(
                _room,
                updateSink,
                CreateSnapshot(_teamA),
                CreateSnapshot(_teamB));
        }

        private void SendEmptySnapshots(IMatchVisibilityUpdateSink updateSink)
        {
            _version++;
            _snapshotRecipients.SendEmptySnapshots(_room, updateSink, _version);
        }

        private static MatchVisibilitySnapshot CreateSnapshot(TeamVisibilityState teamState)
        {
            return new MatchVisibilitySnapshot
            {
                Version = teamState.Version,
                Count = teamState.Count,
                ObjectIds = teamState.ObjectIds,
                Relations = teamState.Relations,
                Positions = teamState.Positions,
                Yaws = teamState.Yaws,
                RemainingVisibilitySeconds = teamState.RemainingVisibilitySeconds
            };
        }

        private TeamVisibilityState GetTeamState(MatchTeam team)
        {
            if (team == MatchTeam.TeamA)
            {
                return _teamA;
            }

            if (team == MatchTeam.TeamB)
            {
                return _teamB;
            }

            return null;
        }

        private static Transform GetTrackedTransform(VehicleRoot vehicleRoot)
        {
            if (vehicleRoot != null && vehicleRoot.objectMover != null)
            {
                return vehicleRoot.objectMover.transform;
            }

            return vehicleRoot != null ? vehicleRoot.transform : null;
        }

        private static float ResolveViewRange(VehicleRoot root, MatchVisibilityGlobalSettings settings)
        {
            float viewRange = settings.fallbackViewRange;
            if (root != null && root.HasRuntimeStats && root.RuntimeStats.ViewRange > 0f)
            {
                viewRange = root.RuntimeStats.ViewRange;
            }

            viewRange *= settings.viewRangeScale;
            if (settings.maxViewRange > 0f)
            {
                viewRange = Mathf.Min(viewRange, settings.maxViewRange);
            }

            return Mathf.Max(0f, viewRange);
        }

        private struct VisibilityParticipant
        {
            public Player Player;
            public NetworkConnection Connection;
            public VehicleRoot Root;
            public MatchTeam Team;
            public bool IsDead;
            public int ObjectId;
            public Vector3 Position;
            public float Yaw;
            public float ViewRange;
            public Bounds Body;

            public Vector3 SightPoint(float fraction, float fallbackHeight)
            {
                if (Body.size.y <= 0f)
                {
                    return Position + Vector3.up * Mathf.Max(0f, fallbackHeight);
                }
                return Body.center + Vector3.up * ((fraction - 0.5f) * Body.size.y);
            }
        }

        private struct MapVisibilityEntry
        {
            public int ObjectId;
            public MapVehicleVisibilityRelation Relation;
            public Vector3 Position;
            public float Yaw;
            public float RemainingVisibilitySeconds;
        }

        private struct CachedLineOfSight
        {
            public bool Visible;
            public float CheckedAt;
            public int Directions;
            public int NextProbe;
        }

        private struct SpottedMemoryState
        {
            public float VisibleUntil;
            public Vector3 LastKnownPosition;
            public float LastKnownYaw;
        }

        private sealed class TeamVisibilityState
        {
            private readonly HashSet<int> _directlySpottedObjectIds = new HashSet<int>();
            private readonly Dictionary<int, HashSet<int>> _directSpotterObjectIdsByTarget =
                new Dictionary<int, HashSet<int>>(16);
            private readonly Dictionary<int, SpottedMemoryState> _spottedMemory = new Dictionary<int, SpottedMemoryState>(16);
            private readonly List<int> _expiredObjectIds = new List<int>(16);
            private readonly List<int> _staleDirectTargetIds = new List<int>(16);
            private readonly List<int> _staleSpotterObjectIds = new List<int>(16);

            public readonly MatchTeam Team;
            public int Version;
            public int Count;
            public int[] ObjectIds = Array.Empty<int>();
            public byte[] Relations = Array.Empty<byte>();
            public Vector3[] Positions = Array.Empty<Vector3>();
            public float[] Yaws = Array.Empty<float>();
            public float[] RemainingVisibilitySeconds = Array.Empty<float>();

            public TeamVisibilityState(MatchTeam team)
            {
                Team = team;
            }

            public bool HasSpotter(int targetId, int viewerId)
            {
                return _directSpotterObjectIdsByTarget.TryGetValue(targetId, out var sources)
                       && sources.Contains(viewerId);
            }

            public void SetSpotterVisibility(
                int targetObjectId,
                int spotterObjectId,
                bool visible,
                Vector3 position,
                float yaw,
                float now,
                float memorySeconds)
            {
                if (visible)
                {
                    if (!_directSpotterObjectIdsByTarget.TryGetValue(
                            targetObjectId,
                            out HashSet<int> spotterObjectIds))
                    {
                        spotterObjectIds = new HashSet<int>();
                        _directSpotterObjectIdsByTarget.Add(targetObjectId, spotterObjectIds);
                    }

                    spotterObjectIds.Add(spotterObjectId);
                    _directlySpottedObjectIds.Add(targetObjectId);
                    _spottedMemory[targetObjectId] = new SpottedMemoryState
                    {
                        VisibleUntil = float.PositiveInfinity,
                        LastKnownPosition = position,
                        LastKnownYaw = yaw
                    };
                    return;
                }

                if (!_directSpotterObjectIdsByTarget.TryGetValue(
                        targetObjectId,
                        out HashSet<int> existingSpotterObjectIds)
                    || !existingSpotterObjectIds.Remove(spotterObjectId)
                    || existingSpotterObjectIds.Count > 0)
                {
                    return;
                }

                _directSpotterObjectIdsByTarget.Remove(targetObjectId);
                if (!_directlySpottedObjectIds.Remove(targetObjectId))
                {
                    return;
                }

                SetSpottedMemory(targetObjectId, now, memorySeconds);
            }

            public void PruneSpotterLinks(
                List<VisibilityParticipant> participants,
                float now,
                float memorySeconds)
            {
                _staleDirectTargetIds.Clear();
                foreach (KeyValuePair<int, HashSet<int>> targetPair in _directSpotterObjectIdsByTarget)
                {
                    if (!ContainsTarget(participants, targetPair.Key))
                    {
                        _staleDirectTargetIds.Add(targetPair.Key);
                        continue;
                    }

                    HashSet<int> spotterObjectIds = targetPair.Value;
                    _staleSpotterObjectIds.Clear();
                    foreach (int spotterObjectId in spotterObjectIds)
                    {
                        if (!ContainsLiveSpotter(participants, spotterObjectId))
                        {
                            _staleSpotterObjectIds.Add(spotterObjectId);
                        }
                    }

                    for (int i = 0; i < _staleSpotterObjectIds.Count; i++)
                    {
                        spotterObjectIds.Remove(_staleSpotterObjectIds[i]);
                    }

                    if (spotterObjectIds.Count == 0)
                    {
                        _staleDirectTargetIds.Add(targetPair.Key);
                    }
                }

                for (int i = 0; i < _staleDirectTargetIds.Count; i++)
                {
                    int targetObjectId = _staleDirectTargetIds[i];
                    _directSpotterObjectIdsByTarget.Remove(targetObjectId);
                    if (_directlySpottedObjectIds.Remove(targetObjectId))
                    {
                        if (ContainsTarget(participants, targetObjectId))
                        {
                            SetSpottedMemory(targetObjectId, now, memorySeconds);
                        }
                        else
                        {
                            _spottedMemory.Remove(targetObjectId);
                        }
                    }
                }

                _expiredObjectIds.Clear();
                foreach (KeyValuePair<int, SpottedMemoryState> memoryPair in _spottedMemory)
                {
                    if (!ContainsTarget(participants, memoryPair.Key))
                    {
                        _expiredObjectIds.Add(memoryPair.Key);
                    }
                }

                for (int i = 0; i < _expiredObjectIds.Count; i++)
                {
                    _spottedMemory.Remove(_expiredObjectIds[i]);
                }

                _staleDirectTargetIds.Clear();
                _staleSpotterObjectIds.Clear();
                _expiredObjectIds.Clear();
            }

            private bool ContainsTarget(List<VisibilityParticipant> participants, int objectId)
            {
                for (int i = 0; i < participants.Count; i++)
                {
                    VisibilityParticipant participant = participants[i];
                    if (participant.ObjectId == objectId
                        && ParticipatesInVision(participant.Player)
                        && MatchTeamUtility.AreOpposingAssignedTeams(Team, participant.Team))
                    {
                        return true;
                    }
                }

                return false;
            }

            private bool ContainsLiveSpotter(List<VisibilityParticipant> participants, int objectId)
            {
                for (int i = 0; i < participants.Count; i++)
                {
                    VisibilityParticipant participant = participants[i];
                    if (participant.ObjectId != objectId
                        || participant.Team != Team
                        || participant.IsDead
                        || !ParticipatesInVision(participant.Player))
                    {
                        continue;
                    }

                    return true;
                }

                return false;
            }

            private void SetSpottedMemory(int objectId, float now, float memorySeconds)
            {
                if (!_spottedMemory.TryGetValue(objectId, out SpottedMemoryState state))
                {
                    state = new SpottedMemoryState();
                }

                state.VisibleUntil = now + memorySeconds;
                _spottedMemory[objectId] = state;
            }

            public bool IsDirectlySpotted(int objectId)
            {
                return _directlySpottedObjectIds.Contains(objectId);
            }

            public float GetRemainingVisibilitySeconds(int objectId, float now, float directFallbackSeconds)
            {
                if (_directlySpottedObjectIds.Contains(objectId))
                {
                    return directFallbackSeconds;
                }

                if (_spottedMemory.TryGetValue(objectId, out SpottedMemoryState state))
                {
                    return Mathf.Max(0f, state.VisibleUntil - now);
                }

                return 0f;
            }

            public bool IsVisible(int objectId, float now)
            {
                if (_directlySpottedObjectIds.Contains(objectId))
                {
                    return true;
                }

                return _spottedMemory.TryGetValue(objectId, out SpottedMemoryState state)
                       && state.VisibleUntil > now;
            }

            public bool TryGetEnemyVisibility(
                int objectId,
                float now,
                Vector3 currentPosition,
                float currentYaw,
                out Vector3 position,
                out float yaw)
            {
                if (_directlySpottedObjectIds.Contains(objectId))
                {
                    position = currentPosition;
                    yaw = currentYaw;
                    return true;
                }

                if (_spottedMemory.TryGetValue(objectId, out SpottedMemoryState state) && state.VisibleUntil > now)
                {
                    position = state.LastKnownPosition;
                    yaw = state.LastKnownYaw;
                    return true;
                }

                position = default;
                yaw = 0f;
                return false;
            }

            public void RemoveExpired(float now)
            {
                if (_spottedMemory.Count == 0)
                {
                    return;
                }

                _expiredObjectIds.Clear();
                foreach (KeyValuePair<int, SpottedMemoryState> pair in _spottedMemory)
                {
                    if (pair.Value.VisibleUntil <= now && !_directlySpottedObjectIds.Contains(pair.Key))
                    {
                        _expiredObjectIds.Add(pair.Key);
                    }
                }

                for (int i = 0; i < _expiredObjectIds.Count; i++)
                {
                    _spottedMemory.Remove(_expiredObjectIds[i]);
                }

                _expiredObjectIds.Clear();
            }

            public void SetSnapshot(int version, List<MapVisibilityEntry> entries)
            {
                Version = version;
                Count = entries != null ? entries.Count : 0;
                EnsureSnapshotCapacity(Count);

                for (int i = 0; i < Count; i++)
                {
                    MapVisibilityEntry entry = entries[i];
                    ObjectIds[i] = entry.ObjectId;
                    Relations[i] = (byte)entry.Relation;
                    Positions[i] = entry.Position;
                    Yaws[i] = entry.Yaw;
                    RemainingVisibilitySeconds[i] = entry.RemainingVisibilitySeconds;
                }
            }

            public void Clear()
            {
                Version = 0;
                Count = 0;
                _directlySpottedObjectIds.Clear();
                _directSpotterObjectIdsByTarget.Clear();
                _spottedMemory.Clear();
                _expiredObjectIds.Clear();
                _staleDirectTargetIds.Clear();
                _staleSpotterObjectIds.Clear();
                ObjectIds = Array.Empty<int>();
                Relations = Array.Empty<byte>();
                Positions = Array.Empty<Vector3>();
                Yaws = Array.Empty<float>();
                RemainingVisibilitySeconds = Array.Empty<float>();
            }

            private void EnsureSnapshotCapacity(int count)
            {
                if (ObjectIds.Length >= count)
                {
                    return;
                }

                int nextCapacity = ObjectIds.Length > 0 ? ObjectIds.Length * 2 : 4;
                nextCapacity = Math.Max(nextCapacity, count);
                ObjectIds = new int[nextCapacity];
                Relations = new byte[nextCapacity];
                Positions = new Vector3[nextCapacity];
                Yaws = new float[nextCapacity];
                RemainingVisibilitySeconds = new float[nextCapacity];
            }
        }
    }

    public struct MatchVisibleEnemy
    {
        public VehicleRoot Root;
        public Vector3 Position;
        public float Yaw;
        public bool IsDirectlySpotted;
    }
}
