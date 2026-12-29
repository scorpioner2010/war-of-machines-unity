using RAV.Scripts.Audio;
using RAV.Scripts.MenuController;
using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.UI.Settings
{
    public class SettingsView : MonoBehaviour
    {
        public GeneralTabView GeneralTab;
        public VideoTabView VideoTab;
        public SoundTabView SoundTab;
        public ControlsTabView ControlsTab;
        
        public Button GeneralTabButton;
        public Button VideoTabButton;
        public Button SoundTabButton;
        public Button ControlsTabButton;
        
        public Button ApplyButton;
        public Button BackButton;

        private SettingsController _controller;
        private SettingsModel _model;

        public enum TabType
        {
            General = 0,
            Video = 1, 
            Sounds = 2, 
            Controls = 3
        }
        
        private TabType _currentTab;
        private bool _hasDisplayedTab;

        private void Start()
        {
            _model = new SettingsModel();
            _controller = new SettingsController(_model);

            GeneralTab.Initialize(_controller);
            VideoTab.Initialize(_controller);
            SoundTab.Initialize(_controller);
            ControlsTab.Initialize(_controller);

            VideoTab.PendingChangesChanged -= OnVideoPendingChangesChanged;
            VideoTab.PendingChangesChanged += OnVideoPendingChangesChanged;

            GeneralTab.SetData(_model);
            VideoTab.SetData(_model);
            SoundTab.SetData(_model);
            ControlsTab.SetData(_model);

            GeneralTabButton.onClick.AddListener(() => ShowTab(TabType.General));
            VideoTabButton.onClick.AddListener(() => ShowTab(TabType.Video));
            SoundTabButton.onClick.AddListener(() => ShowTab(TabType.Sounds));
            ControlsTabButton.onClick.AddListener(() => ShowTab(TabType.Controls));

            ApplyButton.onClick.AddListener(OnApplyClicked);
            BackButton.onClick.AddListener(OnBackClicked);

            MenuManager.OnEnable += HandleMenuOpened;
            MenuManager.OnDisable += HandleMenuClosed;
            ShowTab(TabType.Video);
        }

        private void OnApplyClicked()
        {
            _controller.ApplyChanges(_currentTab);

            if (_currentTab == TabType.Video)
            {
                VideoTab.MarkChangesApplied();
            }

            UpdateApplyButtonState();
        }

        // Normal navigation closes sibling panels directly, without raising OnDisable.
        private void HandleMenuOpened(MenuType menu)
        {
            if (menu != MenuType.Settings && MenuManager.PreviousType == MenuType.Settings)
            {
                VideoTab.DiscardPendingChanges(_model);
            }
        }

        private void HandleMenuClosed(MenuType menu)
        {
            if (menu == MenuType.Settings)
            {
                VideoTab.DiscardPendingChanges(_model);
            }
        }

        private void OnBackClicked()
        {
            if (MenuManager.PreviousType == MenuType.GameplayPause)
            {
                MenuManager.OpenMenu(MenuType.GameplayPause);
                return;
            }

            MenuManager.OpenMenu(MenuType.MainMenu);
        }
        
        private void ShowTab(TabType tab)
        {
            if (_hasDisplayedTab)
            {
                SoundCaller.PlayUi(AudioEventNames.UiSettingsTabs);
            }

            _currentTab = tab;

            GeneralTab.gameObject.SetActive(tab == TabType.General);
            VideoTab.gameObject.SetActive(tab == TabType.Video);
            SoundTab.gameObject.SetActive(tab == TabType.Sounds);
            ControlsTab.gameObject.SetActive(tab == TabType.Controls);

            HighlightTab(GeneralTabButton, tab == TabType.General);
            HighlightTab(VideoTabButton, tab == TabType.Video);
            HighlightTab(SoundTabButton, tab == TabType.Sounds);
            HighlightTab(ControlsTabButton, tab == TabType.Controls);
            UpdateApplyButtonState();
            _hasDisplayedTab = true;
        }

        private static void HighlightTab(Button button, bool active)
        {
            if (button == null) return;
            var label = button.GetComponentInChildren<TMPro.TMP_Text>(true);
            if (label != null)
                label.color = active ? new Color32(255, 195, 103, 255) : new Color32(244, 245, 236, 255);
        }

        private void OnVideoPendingChangesChanged(bool hasPendingChanges)
        {
            if (_currentTab == TabType.Video && ApplyButton != null)
            {
                ApplyButton.interactable = hasPendingChanges;
            }
        }

        private void UpdateApplyButtonState()
        {
            if (ApplyButton == null)
            {
                return;
            }

            ApplyButton.interactable = _currentTab != TabType.Video || VideoTab.HasPendingChanges;
        }

        private void OnDestroy()
        {
            MenuManager.OnEnable -= HandleMenuOpened;
            MenuManager.OnDisable -= HandleMenuClosed;
            if (VideoTab != null)
            {
                VideoTab.PendingChangesChanged -= OnVideoPendingChangesChanged;
            }
        }
    }
}
