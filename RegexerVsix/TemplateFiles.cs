using System.IO;
using Microsoft.VisualBasic.FileIO;

namespace RegexerVsix
{
    /// <summary>Reads and writes template files, in the same format as the Regexer app: Find, a line of dashes, then Replace.</summary>
    internal static class TemplateFiles
    {
        private const string Separator = "\n-----------\n", WindowsSeparator = "\r\n-----------\r\n";
        private const string Extension = ".txt";

        public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "RegexerTemplates");

        /// <summary>Gets the names of the templates in a folder. None if the folder doesn't exist.</summary>
        public static string[] GetNames(string folder) => !Directory.Exists(folder) ? [] : Directory.GetFiles(folder)
            .Where(f => Extension.Equals(Path.GetExtension(f), StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetFileNameWithoutExtension(f))
            .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToArray();

        public static bool Exists(string folder, string name) => File.Exists(GetPath(folder, name));

        /// <summary>Whether Windows allows the name for a file.</summary>
        public static bool IsValidName(string name) =>
            name.Length > 0 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !name.EndsWith(".") && name.Trim() == name;

        /// <returns>The two patterns, or null if the file isn't a template.</returns>
        public static (string Find, string Replace)? Load(string folder, string name)
        {
            var text = File.ReadAllText(GetPath(folder, name));
            //The app's separator only has \n, even though the patterns have \r\n. The second one is for files that were changed by something else.
            foreach (var separator in new[] { Separator, WindowsSeparator })
            {
                var index = text.IndexOf(separator, StringComparison.Ordinal);
                if (index >= 0) return (text.Substring(0, index), text.Substring(index + separator.Length));
            }
            return null;
        }

        public static void Save(string folder, string name, string find, string replace)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(GetPath(folder, name), find + Separator + replace);
        }

        public static void MoveToRecycleBin(string folder, string name) =>
            FileSystem.DeleteFile(GetPath(folder, name), UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);

        private static string GetPath(string folder, string name) => Path.Combine(folder, name + Extension);
    }
}
