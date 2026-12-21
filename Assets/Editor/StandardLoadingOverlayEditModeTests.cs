using NUnit.Framework;
using RAV.Scripts.UI.Helpers;
using RAV.Scripts.UI.Lobby;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace RAV.Editor.Tests
{
    public sealed class StandardLoadingOverlayEditModeTests
    {
        [Test]
        public void LoadingRequestsAreIndependentAndIdempotent()
        {
            StandardLoadingOverlay.LoadingRequest first = null;
            StandardLoadingOverlay.LoadingRequest second = null;

            try
            {
                first = StandardLoadingOverlay.BeginRequest();
                second = StandardLoadingOverlay.BeginRequest();

                Assert.IsTrue(StandardLoadingOverlay.IsOpen);

                first.End();
                Assert.IsTrue(StandardLoadingOverlay.IsOpen);

                first.End();
                Assert.IsTrue(StandardLoadingOverlay.IsOpen);

                second.Dispose();
                Assert.IsFalse(StandardLoadingOverlay.IsOpen);
            }
            finally
            {
                first?.Dispose();
                second?.Dispose();
            }
        }

        [Test]
        public void SceneLoadingSuppressionCanBeReleasedForMenuRequests()
        {
            StandardLoadingOverlay.LoadingRequest request = null;

            try
            {
                request = StandardLoadingOverlay.BeginRequest();
                Assert.IsTrue(StandardLoadingOverlay.IsOpen);

                StandardLoadingOverlay.SetSceneLoadingSuppressed(true);
                Assert.IsFalse(StandardLoadingOverlay.IsOpen);

                StandardLoadingOverlay.SetSceneLoadingSuppressed(false);
                Assert.IsTrue(StandardLoadingOverlay.IsOpen);
            }
            finally
            {
                StandardLoadingOverlay.SetSceneLoadingSuppressed(false);
                request?.Dispose();
            }
        }

        [Test]
        public void MatchmakingTransitionStartsBeforeTheSearchPresentationCompletes()
        {
            GameObject viewObject = new GameObject("MatchmakingTransitionRegression");
            List<string> events = new List<string>();
            Action startedHandler = () => events.Add("started");
            Action readyHandler = () => events.Add("ready");

            try
            {
                var view = viewObject.AddComponent<MatchmakingStatusView>();
                // EditMode does not invoke MonoBehaviour.Awake on AddComponent.
                typeof(MatchmakingStatusView).GetMethod("Awake",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(view, null);
                MatchmakingStatusView.OnGameTransitionStarted += startedHandler;
                MatchmakingStatusView.OnGameTransitionReady += readyHandler;

                MatchmakingStatusView.BeginSearch();
                MatchmakingStatusView.BeginGameTransition();

                CollectionAssert.AreEqual(new[] { "started", "ready" }, events);
            }
            finally
            {
                MatchmakingStatusView.OnGameTransitionStarted -= startedHandler;
                MatchmakingStatusView.OnGameTransitionReady -= readyHandler;
                typeof(MatchmakingStatusView).GetMethod("OnDestroy",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(viewObject.GetComponent<MatchmakingStatusView>(), null);
                UnityEngine.Object.DestroyImmediate(viewObject);
            }
        }
    }
}
