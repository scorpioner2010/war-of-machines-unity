using System;
using RAV.Scripts.Audio;
using RAV.Scripts.MenuController;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.UI.Screens
{
    public class PopupScreen<T> : MonoBehaviour where T : PopupScreen<T>
    {
        public TMP_Text text;
        
        public Button ok;
        public Button confirm;
        public Button cancel;
        
        public GameObject popup;
        
        private static T _in;
        
        protected virtual void Awake()
        {
            _in = (T)this;
            ok.onClick.AddListener(HideInfo);
            cancel.onClick.AddListener(HideDenied);
        }

        private void Hide()
        {
            _in.popup.SetActive(false);
        }

        private void HideInfo()
        {
            SoundCaller.PlayUi(AudioEventNames.UiActionConfirm);
            Hide();
        }

        private void HideDenied()
        {
            SoundCaller.PlayUi(AudioEventNames.UiActionDenied);
            Hide();
        }

        public static void ShowText(string message, Color color, Action act = null, PopupType typePopup = PopupType.Info)
        {
            if (_in == null)
            {
                return;
            }
            
            if (string.IsNullOrWhiteSpace(message))
            {
                message = "The operation failed without an error message. Check the client and server diagnostic logs for details.";
            }

            if (act != null)
            {
                _in.confirm.onClick.RemoveAllListeners();
                _in.confirm.onClick.AddListener(() =>
                {
                    SoundCaller.PlayUi(AudioEventNames.UiActionConfirm);
                    act?.Invoke();
                    _in.confirm.onClick.RemoveAllListeners();
                    _in.Hide();
                });
            }

            _in.confirm.gameObject.SetActive(typePopup == PopupType.Confirm);
            _in.cancel.gameObject.SetActive(typePopup == PopupType.Confirm);
            _in.ok.gameObject.SetActive(typePopup == PopupType.Info);

            _in.BringPopupToFront();
            _in.popup.SetActive(true);
            _in.gameObject.SetActive(true);
            _in.text.color = color;
            _in.text.text = message;
        }

        private void BringPopupToFront()
        {
            if (popup == null)
            {
                return;
            }

            MenuManager.BringUiElementToFront(popup.transform);
        }
    }
}
