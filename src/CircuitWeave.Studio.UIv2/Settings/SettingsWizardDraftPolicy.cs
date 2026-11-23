namespace CircuitWeave.Studio.UIv2.Settings;

/// <summary>Choosing Settings again resumes an open tab's staged draft; new tabs start from saved preferences.</summary>
internal static class SettingsWizardDraftPolicy
{
    internal static UiUserPreferences SelectDraft(
        bool settingsTabAlreadyOpen, UiUserPreferences? stagedDraft, UiUserPreferences savedPreferences) =>
        settingsTabAlreadyOpen && stagedDraft is not null ? stagedDraft : savedPreferences;
}
