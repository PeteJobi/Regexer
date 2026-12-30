using System.IO;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace RegexerVsix
{
    /// <summary>Which files of a scope to search.</summary>
    /// <param name="types">Such as "*.cs;*.txt". Empty for all files.</param>
    internal sealed class FileFilter(string types, bool includeSubfolders)
    {
        private readonly Regex[] patterns = types.Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.StartsWith(".") ? "*" + t : t)
            .Select(t => new Regex("^" + Regex.Escape(t).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToArray();

        /// <summary>Only for folders.</summary>
        public bool IncludeSubfolders => includeSubfolders;

        public bool Matches(string path)
        {
            var name = Path.GetFileName(path);
            return patterns.Length == 0 || patterns.Any(p => p.IsMatch(name));
        }
    }

    /// <summary>A place with files to search. It stays the same when another document is opened. Only for use on the main thread.</summary>
    internal abstract class FileScope(string name)
    {
        /// <summary>Tells the user which project or folder it is.</summary>
        public string Name => name;

        public abstract bool Contains(string path, FileFilter filter);

        /// <summary>Gets the paths of the files, in order.</summary>
        public async Task<string[]> GetPathsAsync(FileFilter filter, CancellationToken token) =>
            (await FindPathsAsync(filter, token)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();

        protected abstract Task<List<string>> FindPathsAsync(FileFilter filter, CancellationToken token);
    }

    internal sealed class FolderScope(string folder) : FileScope(folder)
    {
        private static readonly HashSet<string> SkippedFolders = new([".git", ".vs", ".svn", ".hg", "bin", "obj", "node_modules"], StringComparer.OrdinalIgnoreCase);
        private readonly string start = folder.TrimEnd('\\') + "\\";

        public override bool Contains(string path, FileFilter filter)
        {
            if (!path.StartsWith(start, StringComparison.OrdinalIgnoreCase) || !filter.Matches(path)) return false;
            var parts = path.Substring(start.Length).Split('\\');
            return parts.Length == 1 || filter.IncludeSubfolders && !parts.Take(parts.Length - 1).Any(SkippedFolders.Contains);
        }

        protected override Task<List<string>> FindPathsAsync(FileFilter filter, CancellationToken token) => Task.Run(() =>
        {
            var paths = new List<string>();
            var folders = new Stack<string>([start]);
            while (folders.Count > 0 && !token.IsCancellationRequested)
            {
                try
                {
                    foreach (var item in new DirectoryInfo(folders.Pop()).EnumerateFileSystemInfos())
                        if (item is not DirectoryInfo)
                        {
                            if (filter.Matches(item.FullName)) paths.Add(item.FullName);
                        }
                        //A link to another folder could lead back to this one
                        else if (filter.IncludeSubfolders && !SkippedFolders.Contains(item.Name) && !item.Attributes.HasFlag(FileAttributes.ReparsePoint)) folders.Push(item.FullName);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } //Such as folders that only administrators can open
            }
            return paths;
        });
    }

    /// <summary>The files of one project, or of all the projects and solution folders. Visual Studio calls them all hierarchies.</summary>
    internal sealed class ProjectScope : FileScope
    {
        private readonly IVsProject? project; //Null for the whole solution

        private ProjectScope(string name, IVsProject? project) : base(name) => this.project = project;

        /// <summary>Gets the project of the document in the current tab. Null if it isn't in one.</summary>
        public static ProjectScope? GetCurrentProject()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (OpenDocument.GetCurrentFrame() is not { } frame || ErrorHandler.Failed(frame.GetProperty((int)__VSFPROPID.VSFPROPID_Hierarchy, out var value)) ||
                value is not IVsProject project || value is not IVsHierarchy hierarchy || IsForOtherFiles(project)) return null;
            hierarchy.GetProperty(VSConstants.VSITEMID_ROOT, (int)__VSHPROPID.VSHPROPID_Name, out var name);
            return new ProjectScope(name as string ?? "", project);
        }

        /// <summary>Gets the open solution. Null if there isn't one.</summary>
        public static ProjectScope? GetSolution()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!GetProjects().Any()) return null;
            ((IVsSolution)Package.GetGlobalService(typeof(SVsSolution))).GetSolutionInfo(out _, out var file, out _);
            return new ProjectScope(string.IsNullOrEmpty(file) ? "Solution" : Path.GetFileNameWithoutExtension(file), null);
        }

        public override bool Contains(string path, FileFilter filter)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!filter.Matches(path)) return false;
            foreach (var p in project == null ? GetProjects() : [project])
                if (ErrorHandler.Succeeded(p.IsDocumentInProject(path, out var isFound, new VSDOCUMENTPRIORITY[1], out var item)) && isFound != 0 &&
                    p is IVsHierarchy hierarchy && !IsExcluded(hierarchy, item)) return true;
            return false;
        }

        protected override async Task<List<string>> FindPathsAsync(FileFilter filter, CancellationToken token)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            var paths = new List<string>();
            foreach (var p in project == null ? GetProjects() : [project])
                if (p is IVsHierarchy hierarchy) AddPaths(p, hierarchy, VSConstants.VSITEMID_ROOT, filter, paths);
            return paths;
        }

        private static void AddPaths(IVsProject project, IVsHierarchy hierarchy, uint parent, FileFilter filter, List<string> paths)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            for (var item = GetItem(hierarchy, parent, __VSHPROPID.VSHPROPID_FirstChild); item != VSConstants.VSITEMID_NIL; item = GetItem(hierarchy, item, __VSHPROPID.VSHPROPID_NextSibling))
            {
                if (IsExcluded(hierarchy, item)) continue;
                if (ErrorHandler.Succeeded(hierarchy.GetGuidProperty(item, (int)__VSHPROPID.VSHPROPID_TypeGuid, out var type)) && type == VSConstants.GUID_ItemType_PhysicalFile &&
                    ErrorHandler.Succeeded(project.GetMkDocument(item, out var path)) && !string.IsNullOrEmpty(path) && filter.Matches(path)) paths.Add(path);
                AddPaths(project, hierarchy, item, filter, paths); //Files can have others under them, such as Form1.Designer.cs
            }
        }

        private static uint GetItem(IVsHierarchy hierarchy, uint item, __VSHPROPID property)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return ErrorHandler.Succeeded(hierarchy.GetProperty(item, (int)property, out var value)) && value != null
                ? unchecked((uint)Convert.ToInt64(value)) : VSConstants.VSITEMID_NIL;
        }

        /// <summary>Whether Solution Explorer only shows it because of "Show All Files".</summary>
        private static bool IsExcluded(IVsHierarchy hierarchy, uint item)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return ErrorHandler.Succeeded(hierarchy.GetProperty(item, (int)__VSHPROPID.VSHPROPID_IsNonMemberItem, out var value)) && value is true;
        }

        private static IEnumerable<IVsProject> GetProjects()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var kind = Guid.Empty;
            if (Package.GetGlobalService(typeof(SVsSolution)) is not IVsSolution solution ||
                ErrorHandler.Failed(solution.GetProjectEnum((uint)__VSENUMPROJFLAGS.EPF_LOADEDINSOLUTION, ref kind, out var projects)) || projects == null) yield break;
            var next = new IVsHierarchy[1];
            while (projects.Next(1, next, out var count) == VSConstants.S_OK && count == 1)
                if (next[0] is IVsProject project && !IsForOtherFiles(project)) yield return project;
        }

        /// <summary>Visual Studio puts open files that aren't in the solution in a hidden project called Miscellaneous Files.</summary>
        private static bool IsForOtherFiles(IVsProject project)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return Package.GetGlobalService(typeof(SVsExternalFilesManager)) is IVsExternalFilesManager manager &&
                ErrorHandler.Succeeded(manager.GetExternalFilesProject(out var other)) && other == project;
        }
    }
}
