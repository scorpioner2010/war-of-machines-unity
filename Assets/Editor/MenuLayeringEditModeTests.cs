using System.Reflection;
using NUnit.Framework;
using RAV.Scripts.MenuController;
using UnityEngine;

public sealed class MenuLayeringEditModeTests
{
    [Test]
    public void MenuIsPlacedImmediatelyBeforeReservedTopSibling()
    {
        GameObject canvasRoot = new GameObject("Canvas", typeof(RectTransform));
        GameObject background = new GameObject("Background", typeof(RectTransform));
        GameObject ping = new GameObject("PING", typeof(RectTransform));
        GameObject menuRoot = new GameObject("Menu", typeof(RectTransform));

        try
        {
            background.transform.SetParent(canvasRoot.transform);
            ping.transform.SetParent(canvasRoot.transform);
            menuRoot.transform.SetParent(canvasRoot.transform);

            Menu menu = menuRoot.AddComponent<Menu>();
            FieldInfo menuRectField = typeof(Menu).GetField("menuRect", BindingFlags.Instance | BindingFlags.NonPublic);
            menuRectField.SetValue(menu, menuRoot.GetComponent<RectTransform>());

            menu.BringToFront(ping.transform);

            Assert.That(menuRoot.transform.GetSiblingIndex() + 1, Is.EqualTo(ping.transform.GetSiblingIndex()));
        }
        finally
        {
            Object.DestroyImmediate(canvasRoot);
        }
    }
}
