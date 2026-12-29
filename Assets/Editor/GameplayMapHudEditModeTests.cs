using System.Linq;
using NUnit.Framework;
using RAV.Scripts.Client;
using RAV.Scripts.UI.HUD;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class GameplayMapHudEditModeTests
{
    [Test]
    public void ClientUsesTheSameTacticalSquareForBothViews()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Game/Scenes/Client.unity");
        try
        {
            var roots = scene.GetRootGameObjects();
            var hud = roots.SelectMany(r => r.GetComponentsInChildren<GameplayMapHud>(true)).Single();
            var config = roots.SelectMany(r => r.GetComponentsInChildren<ClientSettings>(true)).Single().gameplayRuntime;
            Assert.AreEqual("Hud_Map_Tactical", hud.miniMapImage.sprite.name);
            Assert.AreSame(hud.miniMapImage.sprite, hud.fullMapImage.sprite);
            Assert.AreEqual(KeyCode.M, config.mapFullMapKey);
            Assert.AreEqual(config.mapMiniMapImageOffset, config.mapMiniMapRobotCanvasOffset);
            Assert.AreEqual(config.mapFullMapImageOffset, config.mapFullMapRobotCanvasOffset);
            Assert.AreEqual(Vector2.zero, config.mapMiniMapIconOffset);
            Assert.AreEqual(config.mapMiniMapImageScale * config.mapMiniMapImageScaleX, config.mapMiniMapRobotCanvasScaleX);
            Assert.AreEqual(config.mapMiniMapImageScale * config.mapMiniMapImageScaleY, config.mapMiniMapRobotCanvasScaleY);
            Assert.AreEqual(config.mapFullMapImageScale * config.mapFullMapImageScaleX, config.mapFullMapRobotCanvasScaleX);
            Assert.AreEqual(config.mapFullMapImageScale * config.mapFullMapImageScaleY, config.mapFullMapRobotCanvasScaleY);
            CheckLayers(hud.miniMapImage.rectTransform, hud.miniMapRobotCanvas, hud.localPlayerIconMini);
            CheckLayers(hud.fullMapImage.rectTransform, hud.fullMapRobotCanvas, hud.localPlayerIconFull);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static void CheckLayers(RectTransform image, RectTransform markers, RectTransform player)
    {
        Assert.AreSame(image.parent, markers.parent);
        Assert.AreSame(markers, player.parent);
        Assert.AreEqual(image.anchorMin, markers.anchorMin);
        Assert.AreEqual(image.anchorMax, markers.anchorMax);
        Assert.AreEqual(image.sizeDelta, markers.sizeDelta);
        Assert.AreEqual(image.pivot, markers.pivot);
        Assert.AreEqual(image.anchoredPosition, markers.anchoredPosition);
        Assert.AreEqual(image.localScale, markers.localScale);
        Assert.IsFalse(markers.GetComponent<GameplayMapViewGraphic>().raycastTarget);
    }

    [Test]
    public void MapBakeStillMatchesBattleBoundaryAndFollowsMatchOffset()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Game/Scenes/Map.unity");
        try
        {
            var projection = GameplayMapProjection.FromScene(scene);
            Assert.NotNull(projection);
            Vector2 min = projection.Min;
            Vector2 max = projection.Max;
            // Measured when Hud_Map_Tactical was baked. Recapture if the battlefield moves.
            Assert.Less(Vector2.Distance(min, new Vector2(-747.746f, -42.115f)), 0.02f);
            Assert.Less(Vector2.Distance(max, new Vector2(-115.511f, 590.12f)), 0.02f);
            foreach (var root in scene.GetRootGameObjects())
                root.transform.position += Vector3.right * 8192f;

            Vector2 offset = Vector2.right * 8192f;
            Assert.Less(Vector2.Distance(min + offset, projection.Min), 0.002f);
            Assert.Less(Vector2.Distance(max + offset, projection.Max), 0.002f);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
