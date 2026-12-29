using Microsoft.VisualStudio.Settings;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Settings;

namespace RegexerVsix
{
    /// <summary>Remembers the user's choices between sessions, in Visual Studio's own settings. Only for use on the main thread.</summary>
    internal static class Settings
    {
        private const string Collection = "Regexer";

        public static bool Get(string name, bool defaultValue)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return GetStore().GetBoolean(Collection, name, defaultValue);
        }

        public static string Get(string name, string defaultValue)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return GetStore().GetString(Collection, name, defaultValue);
        }

        public static void Set(string name, bool value)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            GetStoreForWriting().SetBoolean(Collection, name, value);
        }

        public static void Set(string name, string value)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            GetStoreForWriting().SetString(Collection, name, value);
        }

        private static WritableSettingsStore GetStoreForWriting()
        {
            var store = GetStore();
            store.CreateCollection(Collection); //Does nothing if it exists
            return store;
        }

        private static WritableSettingsStore GetStore() =>
            new ShellSettingsManager(ServiceProvider.GlobalProvider).GetWritableSettingsStore(SettingsScope.UserSettings);
    }
}
