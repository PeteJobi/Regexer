using System.IO;
using System.Reflection;

namespace RegexerVsix
{
    /// <summary>
    /// .NET Framework only accepts the exact version of a library that was asked for, and some of the engine's libraries ask for slightly
    /// older versions than the ones in this extension's folder. Apps list the replacements in their config file, but extensions can't.
    /// </summary>
    internal static class LibraryResolver
    {
        private static readonly string Folder = Path.GetDirectoryName(typeof(LibraryResolver).Assembly.Location)!;

        public static void Register() => AppDomain.CurrentDomain.AssemblyResolve += (_, args) => Resolve(new AssemblyName(args.Name));

        /// <summary>Only called for libraries that Visual Studio couldn't find, which can also be from other extensions.</summary>
        private static Assembly? Resolve(AssemblyName wanted)
        {
            var path = Path.Combine(Folder, wanted.Name + ".dll");
            if (wanted.Version == null || !File.Exists(path)) return null;
            var ours = AssemblyName.GetAssemblyName(path);
            var isCompatible = ours.Version.Major == wanted.Version.Major && ours.Version >= wanted.Version &&
                               ours.GetPublicKeyToken().SequenceEqual(wanted.GetPublicKeyToken() ?? []);
            return isCompatible ? Assembly.LoadFrom(path) : null;
        }
    }
}
