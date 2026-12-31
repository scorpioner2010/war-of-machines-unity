using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RAV.Scripts.Networking.Lobby;
using RAV.Scripts.Gameplay.Robots;
using UnityEngine;

public class MatchAliasEditModeTests
{
    [Test]
    public void NamesFitRosterAndAvoidPlayersAndBots()
    {
        var names = Resources.Load<TextAsset>("RavBotNames").text.Split(
            new[] {'\r','\n'}, System.StringSplitOptions.RemoveEmptyEntries);
        Assert.AreEqual(2000, names.Length);
        var all = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        foreach (string name in names)
        {
            Assert.IsTrue(all.Add(name));
            StringAssert.IsMatch("^[a-zA-Z0-9_]{5,10}$", name);
        }
        var pick = typeof(MatchBotPopulationService).GetMethod("BuildBotName", BindingFlags.NonPublic | BindingFlags.Static);
        var state = Random.state;
        try
        {
            var room = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase) { names[0].ToUpperInvariant() };
            for (int i = 0; i < 1999; i++)
                Assert.IsTrue(all.Contains((string)pick.Invoke(null, new object[] { names, room })));
            Assert.AreEqual(2000, room.Count);
            Assert.IsFalse(all.Contains((string)pick.Invoke(null, new object[] { names, room })));
            Assert.AreEqual(2001, room.Count);
        }
        finally { Random.state = state; }
    }

    [TestCase(0f, 0)]
    [TestCase(.1f, 1)]
    [TestCase(12.7f, 13)]
    public void RemainingHealth(float hp, int shown) => Assert.AreEqual(shown, HealthBarUI.DisplayHp(hp));
    [Test]
    public void FillRoomKeepsHumanAndExistingAliases()
    {
        var state = Random.state;
        var go = new GameObject("Test room");
        try
        {
            var room = go.AddComponent<ServerRoom>();
            room.isInGame = true;
            room.players.Add(new Player { loginName = "CORALFOX" });
            var service = new MatchBotPopulationService();
            Assert.AreEqual(9, service.FillToTarget(room, 10, "nv_l2_scout"));
            var first = room.players[1].loginName;
            Assert.AreEqual(10, service.FillToTarget(room, 20, "nv_l2_scout"));
            Assert.AreEqual(0, service.FillToTarget(room, 20, "nv_l2_scout"));
            Assert.AreEqual(first, room.players[1].loginName);
            var names = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var p in room.players)
            {
                Assert.IsTrue(names.Add(p.loginName));
                if (p.isBot) Assert.IsFalse(p.loginName.StartsWith("Bot "));
            }
            Assert.AreEqual(20, names.Count);
        }
        finally { Object.DestroyImmediate(go); Random.state = state; }
    }

}
