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
            Color originalColor = Color.white;
            childGraphic.color = originalColor;

            ButtonComponent buttonComponent = buttonObject.AddComponent<ButtonComponent>();
            buttonComponent.ConfigureForEditor(button);
            FieldInfo childGraphicsField = typeof(ButtonComponent).GetField("childGraphics", BindingFlags.Instance | BindingFlags.NonPublic);
            childGraphicsField.SetValue(buttonComponent, new Graphic[] { childGraphic });

            root.SetActive(true);
            Assert.That(childGraphic.color.r, Is.EqualTo(button.colors.disabledColor.r).Within(0.001f));

            canvasGroup.interactable = true;
            buttonComponent.SendMessage("OnCanvasGroupChanged", SendMessageOptions.DontRequireReceiver);

            Assert.That(childGraphic.color.r, Is.EqualTo(originalColor.r).Within(0.001f));
            Assert.That(childGraphic.color.g, Is.EqualTo(originalColor.g).Within(0.001f));
            Assert.That(childGraphic.color.b, Is.EqualTo(originalColor.b).Within(0.001f));
            Assert.That(childGraphic.color.a, Is.EqualTo(originalColor.a).Within(0.001f));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }
}
