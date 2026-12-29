using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using RAV.Scripts.Networking;
using RAV.Scripts.UI.Helpers;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public sealed class BattleServerBrowserTests
{
    private const string TwoServers = @"{""servers"":[
        {""serverId"":""west-2"",""region"":""EU"",""address"":""127.0.0.1"",""port"":18742,""playersOnline"":3,""isOnline"":true},
        {""serverId"":""west-1"",""region"":""EU"",""address"":""127.0.0.1"",""port"":18741,""playersOnline"":28,""isOnline"":true}
    ]}";

    [Test]
    public void RejectsInvalidOfflineDuplicateAndWrongEnvironment()
    {
        Assert.IsNull(BattleServerDirectory.Parse("not json", true));
        Assert.IsEmpty(BattleServerDirectory.Parse(TwoServers, false));
        Assert.AreEqual(1, BattleServerDirectory.Parse(TwoServers.Replace("18742", "99999"), true).Count);
        Assert.AreEqual(1, BattleServerDirectory.Parse(TwoServers.Replace("west-2", "west-1"), true).Count);
        Assert.IsEmpty(BattleServerDirectory.Parse(TwoServers.Replace("true", "false"), true));
        Assert.AreEqual(2, BattleServerDirectory.Parse(TwoServers.Replace("127.0.0.1", "example.org"), false).Count);
    }

    [Test]
    public async Task PingUsesTheIndividualDedicatedPortAndStopsWithoutHanging()
    {
        using (var first = new ServerLatencyProbe(18741))
        {
            using (var second = new ServerLatencyProbe(18742))
            {
                var pings = await Task.WhenAll(BattleServerDirectory.Parse(TwoServers, true)
                    .Select(entry => ServerLatencyProbe.MeasureAsync(entry.address, (ushort)entry.port, CancellationToken.None)));
                Assert.That(pings, Has.All.GreaterThanOrEqualTo(1));
            }

            Assert.IsNull(await ServerLatencyProbe.MeasureAsync("127.0.0.1", 18742, CancellationToken.None));
            Assert.IsNotNull(await ServerLatencyProbe.MeasureAsync("127.0.0.1", 18741, CancellationToken.None));
        }
    }

    [Test]
    public async Task SilentPortAndCancelledMeasurementsHaveNoInventedLatency()
    {
        using (var silent = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(
            System.Net.IPAddress.Loopback, ServerLatencyProbe.QueryPort(18743))))
        {
            var task = ServerLatencyProbe.MeasureAsync("127.0.0.1", 18743, CancellationToken.None);
            Assert.AreSame(task, await Task.WhenAny(task, Task.Delay(4500)));
            Assert.IsNull(await task);
            Assert.IsNull(await ServerLatencyProbe.MeasureAsync("127.0.0.1", 18743, new CancellationToken(true)));
        }
    }

    [Test]
    public void ClientKeepsSelectedIdOnReorderAndRequiresChoiceAfterRemoval()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Game/Scenes/Client.unity");
        try
        {
            var owner = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<StartServerButtons>(true)).Single();
            var browser = (BattleServerBrowser)new SerializedObject(owner).FindProperty("serverBrowser").objectReferenceValue;
            var login = (Button)new SerializedObject(browser).FindProperty("login").objectReferenceValue;
            var entries = BattleServerDirectory.Parse(TwoServers, true);
            const string api = "https://localhost";
            browser.ShowServers(entries, api);
            Assert.AreEqual("west-2", browser.SelectedId);
            var rows = browser.GetComponentsInChildren<BattleServerRow>(true).Where(row => row.gameObject.activeSelf).ToArray();
            Assert.AreEqual(2, rows.Length);
            Assert.AreEqual("28", rows[0].transform.Find("Count").GetComponent<TMP_Text>().text);
            rows[0].GetComponent<Button>().onClick.Invoke();
            Assert.AreEqual("west-1", browser.SelectedId);
            browser.ShowServers(BattleServerDirectory.Parse(TwoServers, true), api);
            Assert.AreEqual("west-1", browser.SelectedId);
            Assert.IsTrue(login.interactable);
            entries.RemoveAt(0);
            browser.ShowServers(entries, api);
            Assert.IsFalse(login.interactable);
            rows[0].GetComponent<Button>().onClick.Invoke();
            Assert.AreEqual("west-2", browser.SelectedId);
            Assert.IsTrue(login.interactable);
            browser.ShowServers(null, null);
            Assert.IsFalse(login.interactable);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
