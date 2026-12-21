using System.Reflection;
using NUnit.Framework;
using RAV.Scripts.Audio;
using UnityEngine;
using UnityEngine.UI;

public sealed class ButtonComponentEditModeTests
{
    [Test]
    public void CanvasGroupActivationRestoresChildGraphicWithoutPointerHover()
    {
        GameObject root = new GameObject("ButtonComponentRoot", typeof(RectTransform), typeof(CanvasGroup));
        root.SetActive(false);

        try
        {
            CanvasGroup canvasGroup = root.GetComponent<CanvasGroup>();
            canvasGroup.interactable = false;

            GameObject buttonObject = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(root.transform, false);
            Image targetGraphic = buttonObject.GetComponent<Image>();
            Button button = buttonObject.GetComponent<Button>();
            button.targetGraphic = targetGraphic;

            GameObject childGraphicObject = new GameObject("Label", typeof(RectTransform), typeof(Image));
            childGraphicObject.transform.SetParent(buttonObject.transform, false);
            Image childGraphic = childGraphicObject.GetComponent<Image>();
            Color originalColor = new Color(0.75f, 0.6f, 0.35f, 1f);
            childGraphic.color = originalColor;

            ButtonComponent buttonComponent = buttonObject.AddComponent<ButtonComponent>();
            buttonComponent.ConfigureForEditor(button);
            FieldInfo childGraphicsField = typeof(ButtonComponent).GetField("childGraphics", BindingFlags.Instance | BindingFlags.NonPublic);
            childGraphicsField.SetValue(buttonComponent, new Graphic[] { childGraphic });

            root.SetActive(true);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(ButtonComponent).GetMethod("OnEnable", flags).Invoke(buttonComponent, null);
            // Graphic.CrossFadeColor multiplies via CanvasRenderer, preserving the authored color.
            Assert.That(childGraphic.canvasRenderer.GetColor().r, Is.EqualTo(button.colors.disabledColor.r).Within(0.001f));

            canvasGroup.interactable = true;
            typeof(ButtonComponent).GetMethod("OnCanvasGroupChanged", flags).Invoke(buttonComponent, null);

            Assert.That(childGraphic.canvasRenderer.GetColor(), Is.EqualTo(Color.white));
            Assert.That(childGraphic.color, Is.EqualTo(originalColor));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }
}
