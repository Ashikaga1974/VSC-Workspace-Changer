namespace VSCodeWorkspaceSwitcher.App.Localization;

/// <summary>
/// Short static accessor for translations in code (ViewModels, tray, message boxes):
/// <c>Loc.T("Dialog.Reset.Message")</c>.
/// </summary>
public static class Loc
{
    /// <summary>Translates a key, optionally formatting positional arguments ({0}, {1}, …).</summary>
    public static string T(string key, params object[] args) =>
        LocalizationManager.Instance.Translate(key, args);
}
