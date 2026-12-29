using Microsoft.VisualStudio.Settings;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Settings;

namespace RegexerVsix
{
    /// <summary>Remembers the options between sessions, in Visual Studio's own settings. Only for use on the main thread.</summary>
    internal static class SearchOptions
    {
        private const string Collection = "Regexer";

        public static bool Get(string name)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return GetStore().GetBoolean(Collection, name, false);
        }

        public static void Set(string name, bool value)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var store = GetStore();
            store.CreateCollection(Collection); //Does nothing if it exists
            store.SetBoolean(Collection, name, value);
        }

        private static WritableSettingsStore GetStore() =>
            new ShellSettingsManager(ServiceProvider.GlobalProvider).GetWritableSettingsStore(SettingsScope.UserSettings);
    }
}
