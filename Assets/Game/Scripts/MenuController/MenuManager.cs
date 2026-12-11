using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace RAV.Scripts.MenuController
{
    public class MenuManager : MonoBehaviour
    {
        private static MenuManager _in;

        [SerializeField] private List<MenuEntry> menus;
        [SerializeField] private Transform alwaysOnTopSibling;
        private Dictionary<MenuType, Menu> _map;
        private Dictionary<MenuType, Component> _presenters;
        public static Action<MenuType> OnDisable;
        public static Action<MenuType> OnEnable;
        public static MenuType CurrentType { get; private set; }
        public static MenuType PreviousType { get; private set; }
        public static bool IsReady => _in != null && _in._map != null;
        
        private void Awake()
        {
            _in = this;
            _map = new Dictionary<MenuType, Menu>();
            _presenters = new Dictionary<MenuType, Component>();
            
            foreach (MenuEntry e in menus)
            {
                if (e.presenter != null)
                {
                    _presenters[e.type] = e.presenter;
                }

                if (e.controller == null)
                {
                    continue;
                }

                _map[e.type] = e.controller;
                e.controller.SetActive(false);
            }

            KeepAlwaysOnTopSibling();
        }

        private void Start()
        {
            KeepAlwaysOnTopSibling();
            OpenMenu(MenuType.Auth);
        }

        public static bool TryGetMenuPresenter<T>(MenuType type, out T presenter) where T : Component
        {
            presenter = null;
            if (!IsReady || !_in._presenters.TryGetValue(type, out Component candidate))
            {
                return false;
            }

            presenter = candidate as T;
            return presenter != null;
        }

        public static bool RegisterMenu(MenuType type, Menu controller)
        {
            if (!IsReady || controller == null)
            {
                return false;
            }

            _in._map[type] = controller;
            controller.SetActive(false);
            return true;
        }

        public static void OpenMenu(MenuType type)
        {
            if (!IsReady)
            {
                return;
            }

            if (CurrentType != type)
            {
                PreviousType = CurrentType;
            }

            _in.KeepAlwaysOnTopSibling();
            CurrentType = type;
            OnEnable?.Invoke(type);
            foreach (KeyValuePair<MenuType, Menu> kv in _in._map)
            {
                if (kv.Value == null)
                {
                    continue;
                }

                if (kv.Key == type)
                {
                    kv.Value.Open(_in.alwaysOnTopSibling);
                }
                else if (ShouldCloseMenu(type, kv.Key))
                {
                    kv.Value.CloseAsync().Forget();
                }
            }

            _in.KeepAlwaysOnTopSibling();
        }

        public static void CloseMenu(MenuType type)
        {
            if (!IsReady)
            {
                return;
            }

            OnDisable?.Invoke(type);
            if (_in._map.ContainsKey(type))
            {
                _in._map[type].CloseAsync().Forget();
            }
        }

        public static void CloseMenuImmediate(MenuType type)
        {
            if (!IsReady)
            {
                return;
            }

            OnDisable?.Invoke(type);
            if (_in._map.TryGetValue(type, out Menu controller) && controller != null)
            {
                controller.CloseImmediate();
            }
        }

        public static void BringMenuToFront(MenuType type)
        {
            if (!IsReady)
            {
                return;
            }

            if (_in._map.TryGetValue(type, out Menu controller) && controller != null)
            {
                controller.BringToFront(_in.alwaysOnTopSibling);
                _in.KeepAlwaysOnTopSibling();
            }
        }

        public static void BringUiElementToFront(Transform element)
        {
            if (element == null)
            {
                return;
            }

            if (!IsReady)
            {
                element.SetAsLastSibling();
                return;
            }

            _in.PlaceBeforeAlwaysOnTopSibling(element);
        }

        private void KeepAlwaysOnTopSibling()
        {
            if (alwaysOnTopSibling != null)
            {
                alwaysOnTopSibling.SetAsLastSibling();
            }
        }

        private void PlaceBeforeAlwaysOnTopSibling(Transform element)
        {
            if (alwaysOnTopSibling == null || alwaysOnTopSibling == element ||
                alwaysOnTopSibling.parent != element.parent)
            {
                element.SetAsLastSibling();
                KeepAlwaysOnTopSibling();
                return;
            }

            int targetIndex = alwaysOnTopSibling.GetSiblingIndex();
            if (element.GetSiblingIndex() < targetIndex)
            {
                targetIndex--;
            }

            element.SetSiblingIndex(Mathf.Max(0, targetIndex));
            KeepAlwaysOnTopSibling();
        }

        [Serializable]
        public struct MenuEntry
        {
            public MenuType type;
            public Menu controller;
            public Component presenter;
        }

        private static bool ShouldCloseMenu(MenuType openingType, MenuType candidateType)
        {
            if (candidateType == MenuType.LoadScreen)
            {
                return false;
            }

            if (openingType == MenuType.LoadScreen && candidateType == MenuType.Matchmaking)
            {
                return false;
            }

            if (candidateType == MenuType.GameplayHUD)
            {
                if (openingType == MenuType.GameplayPause)
                {
                    return false;
                }

                if (openingType == MenuType.Settings && PreviousType == MenuType.GameplayPause)
                {
                    return false;
                }
            }

            return true;
        }

    }
}
