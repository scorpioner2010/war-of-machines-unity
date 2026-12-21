using System.Collections.Generic;
using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.Networking.Lobby;
using RAV.Scripts.Server;
using UnityEngine;
using LobbyPlayer = RAV.Scripts.Networking.Lobby.Player;

namespace RAV.Scripts.AI.WaypointGraph
{
    internal sealed class BotTargetScanner
    {
        private readonly List<MatchVisibleEnemy> _visibleEnemies = new List<MatchVisibleEnemy>(16);
        private readonly BotTargetValidator _targetValidator;
        private readonly BotAimPointResolver _aimPointResolver;
        private readonly BotLineOfFireChecker _lineOfFireChecker;
        private readonly BotAimController _aimController;

        public BotTargetScanner(
            BotTargetValidator targetValidator,
            BotAimPointResolver aimPointResolver,
            BotLineOfFireChecker lineOfFireChecker,
            BotAimController aimController)
        {
            _targetValidator = targetValidator;
            _aimPointResolver = aimPointResolver;
            _lineOfFireChecker = lineOfFireChecker;
            _aimController = aimController;
        }

        public bool TryRefreshCurrentTarget(
            VehicleRoot selfRoot,
            ServerRoom room,
            VehicleRoot targetRoot,
            float now,
            out MatchVisibleEnemy visibleEnemy)
        {
            visibleEnemy = default;
            if (selfRoot == null || room == null || targetRoot == null)
            {
                return false;
            }

            MatchVisibilityService visibility = PrepareVisibility(room, now);
            return visibility != null && visibility.TryGetVisibleEnemyFor(selfRoot, targetRoot, out visibleEnemy);
        }

        public bool TryFindBestTarget(
            VehicleRoot selfRoot,
            ServerRoom room,
            VehicleRoot currentTarget,
            BotCombatSettings settings,
            float now,
            out BotTargetCandidate bestCandidate)
        {
            bestCandidate = default;
            if (selfRoot == null || room == null)
            {
                return false;
            }

            MatchVisibilityService visibility = PrepareVisibility(room, now);
            if (visibility == null)
            {
                return false;
            }

            visibility.FillVisibleEnemiesFor(selfRoot, _visibleEnemies);
            bool found = false;
            for (int i = 0; i < _visibleEnemies.Count; i++)
            {
                MatchVisibleEnemy visibleEnemy = _visibleEnemies[i];
                VehicleRoot candidateRoot = visibleEnemy.Root;
                if (!_targetValidator.IsEnemyTarget(selfRoot, candidateRoot))
                {
                    continue;
                }

                BotTargetCandidate candidate = BuildCandidate(selfRoot, room, currentTarget, visibleEnemy, settings);
                if (!found || IsBetter(candidate, bestCandidate, settings))
                {
                    bestCandidate = candidate;
                    found = true;
                }
            }

            return found;
        }

        private MatchVisibilityService PrepareVisibility(ServerRoom room, float now)
        {
            if (room == null)
            {
                return null;
            }

            MatchVisibilityService visibility = room.Visibility;
            if (!visibility.IsRunning)
            {
                visibility.Start(room);
            }

            visibility.RefreshForBotQueries(now);
            return visibility;
        }

        private BotTargetCandidate BuildCandidate(
            VehicleRoot selfRoot,
            ServerRoom room,
            VehicleRoot currentTarget,
            MatchVisibleEnemy visibleEnemy,
            BotCombatSettings settings)
        {
            Vector3 selfPosition = BotCombatUtility.GetMovePosition(selfRoot);
            Vector3 delta = visibleEnemy.Position - selfPosition;
            delta.y = 0f;

            Vector3 aimPoint = visibleEnemy.IsDirectlySpotted
                ? _aimPointResolver.Resolve(visibleEnemy.Root, settings, Vector3.zero)
                : visibleEnemy.Position + Vector3.up * settings.fallbackTargetHeight;
            bool hasLineOfFire = false;
            bool hasAimSolution = false;
            float aimErrorDeg = float.PositiveInfinity;

            if (visibleEnemy.IsDirectlySpotted)
            {
                hasLineOfFire = _lineOfFireChecker.TryGetFirstVisiblePoint(selfRoot, aimPoint, visibleEnemy.Root, settings, out var exposed);
                if (hasLineOfFire)
                {
                    aimPoint = exposed;
                    // A visible enemy behind an ally is not a usable firing lane.
                    // Rank it below an unobstructed contact before committing the turret.
                    hasLineOfFire = !BotCombatTacticSelector.HasFriendlyFireLaneBlocker(
                        room, selfRoot, visibleEnemy.Root, selfPosition, BotCombatUtility.GetMovePosition(visibleEnemy.Root));
                }
                Vector3 aimForward = _aimController.ResolveAimForward(selfRoot, aimPoint);
                VehicleAimInputResult aimResult = _aimController.SolveAim(selfRoot, aimPoint, aimForward);
                hasAimSolution = _aimController.IsReachable(selfRoot, aimPoint, aimResult);
                if (hasAimSolution)
                {
                    aimErrorDeg = _aimController.EstimateAimErrorDeg(selfRoot, aimResult, aimPoint);
                }
            }

            return new BotTargetCandidate
            {
                Root = visibleEnemy.Root,
                MapPosition = visibleEnemy.Position,
                AimPoint = aimPoint,
                HasLineOfFire = hasLineOfFire,
                HasAimSolution = hasAimSolution,
                IsCurrentTarget = visibleEnemy.Root == currentTarget,
                IsDirectlySpotted = visibleEnemy.IsDirectlySpotted,
                AlliedAttackers = CountAlliedAttackers(selfRoot, room, visibleEnemy.Root),
                AimErrorDeg = aimErrorDeg,
                DistanceSqr = delta.sqrMagnitude
            };
        }

        private static bool IsBetter(BotTargetCandidate candidate, BotTargetCandidate best, BotCombatSettings settings)
        {
            int candidatePriority = GetPriority(candidate, settings);
            int bestPriority = GetPriority(best, settings);
            if (candidatePriority != bestPriority)
            {
                return candidatePriority < bestPriority;
            }

            if (candidate.HasLineOfFire && best.HasLineOfFire)
            {
                // Do not keep facing a distant contact while an exposed enemy closes in.
                const float closeRangeSqr = 35f * 35f;
                if (candidate.DistanceSqr < closeRangeSqr && candidate.DistanceSqr * 4f < best.DistanceSqr)
                {
                    return true;
                }
                if (best.DistanceSqr < closeRangeSqr && best.DistanceSqr * 4f < candidate.DistanceSqr)
                {
                    return false;
                }
                // Once aligned, finish settling instead of chasing small changes in scan ranking.
                if (candidate.IsCurrentTarget && candidate.AimErrorDeg <= 8f) return true;
                if (best.IsCurrentTarget && best.AimErrorDeg <= 8f) return false;
                if (!candidate.IsCurrentTarget
                    && !best.IsCurrentTarget
                    && candidate.AlliedAttackers != best.AlliedAttackers)
                {
                    return candidate.AlliedAttackers < best.AlliedAttackers;
                }

                float candidateAimError = ApplyCurrentTargetBonus(candidate.AimErrorDeg, candidate.IsCurrentTarget, 0.9f);
                float bestAimError = ApplyCurrentTargetBonus(best.AimErrorDeg, best.IsCurrentTarget, 0.9f);
                if (Mathf.Abs(candidateAimError - bestAimError) > 1f)
                {
                    return candidateAimError < bestAimError;
                }
            }

            float candidateDistance = ApplyCurrentTargetBonus(candidate.DistanceSqr, candidate.IsCurrentTarget, 0.75f);
            float bestDistance = ApplyCurrentTargetBonus(best.DistanceSqr, best.IsCurrentTarget, 0.75f);
            return candidateDistance < bestDistance;
        }

        private static int CountAlliedAttackers(VehicleRoot selfRoot, ServerRoom room, VehicleRoot targetRoot)
        {
            if (selfRoot == null || room == null || targetRoot == null)
            {
                return 0;
            }

            MatchTeam selfTeam = ResolveTeam(selfRoot, null);
            if (!MatchTeamUtility.IsAssigned(selfTeam))
            {
                return 0;
            }

            List<LobbyPlayer> players = room.GetPlayers();
            if (players == null)
            {
                return 0;
            }

            int attackers = 0;
            for (int i = 0; i < players.Count; i++)
            {
                LobbyPlayer player = players[i];
                VehicleRoot otherRoot = player != null ? player.playerRoot : null;
                if (otherRoot == null || otherRoot == selfRoot || otherRoot.botBrain == null)
                {
                    continue;
                }

                if (otherRoot.health != null && otherRoot.health.IsDead)
                {
                    continue;
                }

                MatchTeam otherTeam = ResolveTeam(otherRoot, player);
                if (MatchTeamUtility.AreSameAssignedTeam(selfTeam, otherTeam)
                    && otherRoot.botBrain.CurrentTargetRoot == targetRoot)
                {
                    attackers++;
                }
            }

            return attackers;
        }

        private static MatchTeam ResolveTeam(VehicleRoot root, LobbyPlayer player)
        {
            MatchTeam team = player != null ? player.team : MatchTeam.None;
            if (!MatchTeamUtility.IsAssigned(team) && root != null && root.characterInit != null)
            {
                team = root.characterInit.Team.Value;
            }

            return team;
        }

        private static int GetPriority(BotTargetCandidate candidate, BotCombatSettings settings)
        {
            if (!candidate.IsDirectlySpotted) return 3;
            if (!settings.requireLineOfSightToAcquire)
            {
                return candidate.HasAimSolution ? 0 : 1;
            }

            if (candidate.HasLineOfFire && candidate.HasAimSolution)
            {
                return 0;
            }

            if (candidate.HasLineOfFire)
            {
                return 1;
            }

            return 2;
        }

        private static float ApplyCurrentTargetBonus(float value, bool isCurrentTarget, float multiplier)
        {
            return isCurrentTarget ? value * multiplier : value;
        }
    }
}
