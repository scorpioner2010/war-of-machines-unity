using System;
using System.IO;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using RAV.Scripts.API.Endpoints;

namespace RAV.Scripts.Networking.Lobby
{
    // Only the server writes these records. Never persist HTTP credentials or player tokens.
    internal static class MatchSettlement
    {
        [Serializable]
        private sealed class Record
        {
            public string key;
            public string map;
            public MatchRosterInput[] roster;
            public ParticipantInput[] results;
            public bool cancel;
        }

        private static int generation;
        private static string directory;
        private static readonly HashSet<string> Running = new();

        public static void Stop()
        {
            generation++;
            Running.Clear();
            directory = null;
        }

        public static void Resume()
        {
            Stop();
            string id = MatchesManager.SettlementServerId;
            if (string.IsNullOrEmpty(id))
            {
                return;
            }
            string folder = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(id)).Replace('/', '_');
            directory = Path.Combine(Application.persistentDataPath, "MatchSettlement", folder);
            try
            {
                Directory.CreateDirectory(directory);
                foreach (string file in Directory.GetFiles(directory, "*.json"))
                {
                    try
                    {
                        var record = JsonUtility.FromJson<Record>(File.ReadAllText(file));
                        if (Guid.TryParse(record.key, out _) && record.results != null && record.results.Length > 0)
                        {
                            Deliver(record, file, generation).Forget();
                        }
                    }
                    catch (Exception error)
                    {
                        Debug.LogWarning("Unreadable match journal: " + error.Message);
                    }
                }
            }
            catch (IOException error)
            {
                Debug.LogWarning("Match storage unavailable: " + error.Message);
            }
        }

        // An interrupted live room is cancelled on recovery. Its final score atomically replaces this intent.
        public static void Begin(ServerRoom room)
        {
            if (directory == null)
            {
                return;
            }
            Record record = Create(room, MatchResultService.BuildParticipantInputs(room), true);
            if (record.results.Length == 0 || !Persist(record))
            {
                return;
            }
            Start(room, record).Forget();
        }

        private static async UniTask Start(ServerRoom room, Record record)
        {
            try
            {
                var response = await MatchesManager.StartMatchAsDedicatedServer(record.map, record.roster, record.key);
                if (room && response.isSuccess)
                {
                    room.matchId = response.matchId;
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("Match start deferred: " + error.Message);
            }
        }

        private static Record Create(ServerRoom room, ParticipantInput[] results, bool cancel)
        {
            return new Record { key = room.roomId, map = room.selectedLocation,
                roster = MatchResultService.BuildMatchRoster(room), results = results, cancel = cancel };
        }

        private static bool Persist(Record record)
        {
            string file = Path.Combine(directory, record.key + ".json");
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(file + ".tmp", JsonUtility.ToJson(record));
                if (File.Exists(file))
                {
                    File.Replace(file + ".tmp", file, null);
                }
                else
                {
                    File.Move(file + ".tmp", file);
                }
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("Match journal write failed: " + error.Message);
                return false;
            }
        }

        public static async UniTask<MatchParticipantView[]> Finish(ServerRoom room, ParticipantInput[] results, bool cancel)
        {
            if (directory == null || results.Length == 0 || !Guid.TryParse(room.roomId, out _))
            {
                return Array.Empty<MatchParticipantView>();
            }
            Record record = Create(room, results, cancel);
            Persist(record);
            var first = new UniTaskCompletionSource<MatchParticipantView[]>();
            Deliver(record, Path.Combine(directory, record.key + ".json"), generation, first, room.matchId).Forget();
            return await first.Task;
        }

        private static async UniTask Deliver(Record record, string file, int epoch,
            UniTaskCompletionSource<MatchParticipantView[]> first = null, int matchId = 0)
        {
            var empty = Array.Empty<MatchParticipantView>();
            if (!Running.Add(record.key))
            {
                first?.TrySetResult(empty);
                return;
            }
            try
            {
                int delay = 1000;
                while (epoch == generation)
                {
                    try
                    {
                        if (matchId <= 0)
                        {
                            var start = await MatchesManager.StartMatchAsDedicatedServer(record.map, record.roster, record.key);
                            matchId = start.matchId;
                        }
                        if (matchId > 0 && epoch == generation)
                        {
                            var end = await MatchesManager.EndMatchAsDedicatedServer(matchId, record.results, record.key, record.cancel);
                            if (epoch != generation)
                            {
                                break;
                            }
                            var rewards = end.response?.participants;
                            if (end.isSuccess && (record.cancel || MatchResultService.HasAuthoritativeRewards(rewards, record.results)))
                            {
                                File.Delete(file);
                                first?.TrySetResult(rewards ?? empty);
                                return;
                            }
                        }
                    }
                    catch (Exception error)
                    {
                        Debug.LogWarning("Match settlement deferred: " + error.Message);
                    }
                    first?.TrySetResult(empty);
                    first = null;
                    if (epoch != generation)
                    {
                        break;
                    }
                    Persist(record);
                    await UniTask.Delay(delay, ignoreTimeScale: true);
                    delay = Math.Min(60000, delay * 2);
                }
            }
            finally
            {
                if (epoch == generation)
                {
                    Running.Remove(record.key);
                }
                first?.TrySetResult(empty);
            }
        }
    }
}
