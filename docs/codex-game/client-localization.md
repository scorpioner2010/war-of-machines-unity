# Client localization ownership

`ClientLocalizationRuntime` is the focused owner of client language state and client UI localization.

## Responsibilities

- Keeps the selected language in `Settings.Language` and exposes the three stable dropdown indices: English, Ukrainian, Russian.
- Configures every dropdown under a `Language` object in the loaded Client scene, including the saved control in Settings/General; when Auth has no language control in the scene, it receives a runtime clone of the same client-owned group.
- Applies catalog translations to authored scene text and to text components on instantiated client prefabs.
- Translates client-authored runtime labels and status templates while preserving embedded values such as player names, vehicle names, addresses, and numeric results.

## Boundary

API-owned values are not catalog entries and are never translated. This includes API vehicle/player names, map names, server response messages, and `errorMessage`/`result.message` values. Client code may translate a surrounding label or prompt, but it passes those values through unchanged.

Unknown text is returned unchanged. Adding a new client-authored label requires adding its source string and Ukrainian/Russian values to `ClientLocalizationCatalog`; adding an API response must not add it to the catalog.

## Wiring

The Settings scene reference is serialized in `Assets/Game/Scenes/Client.unity`. Runtime discovery covers the Auth fallback and dynamically instantiated client prefabs. `GeneralTabView`, HUD presenters, loading status, battle summaries, and client popup producers use the same runtime owner so language changes are applied consistently.
