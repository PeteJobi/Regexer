using Microsoft.VisualStudio;
using Microsoft.VisualStudio.ComponentModelHost;
using Microsoft.VisualStudio.Editor;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.TextManager.Interop;

namespace RegexerVsix
{
    /// <summary>The files that are open in Visual Studio, whether or not they're in the current tab. Only for use on the main thread.</summary>
    internal static class OpenFiles
    {
        /// <summary>Gets the text of each open file, by path. Null for those that aren't open as text.</summary>
        public static Dictionary<string, ITextBuffer?> GetAll()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var files = new Dictionary<string, ITextBuffer?>(StringComparer.OrdinalIgnoreCase);
            var table = Package.GetGlobalService(typeof(SVsRunningDocumentTable));
            if (table is not IVsRunningDocumentTable documents || table is not IVsRunningDocumentTable4 details ||
                ErrorHandler.Failed(documents.GetRunningDocumentsEnum(out var cookies))) return files;
            var next = new uint[1];
            while (cookies.Next(1, next, out var count) == VSConstants.S_OK && count == 1)
            {
                //Tabs from the last session aren't loaded until they're clicked, and projects and solutions are in this table too
                const uint notLoaded = (uint)_VSRDTFLAGS4.RDT_PendingInitialization | (uint)_VSRDTFLAGS.RDT_VirtualDocument | (uint)_VSRDTFLAGS.RDT_ProjSlnDocument;
                if ((details.GetDocumentFlags(next[0]) & notLoaded) == 0) files[details.GetDocumentMoniker(next[0])] = GetBuffer(details.GetDocumentData(next[0]));
            }
            return files;
        }

        private static ITextBuffer? GetBuffer(object? document)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (document is not IVsTextBuffer && document is IVsTextBufferProvider provider && ErrorHandler.Succeeded(provider.GetTextBuffer(out var lines))) document = lines;
            return document is IVsTextBuffer buffer && Package.GetGlobalService(typeof(SComponentModel)) is IComponentModel components
                ? components.GetService<IVsEditorAdaptersFactoryService>().GetDocumentBuffer(buffer) : null;
        }

        /// <summary>Opens a file as text, in the preview tab unless it's already open.</summary>
        /// <returns>Whether it worked.</returns>
        public static bool Show(string path)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return Open(path, __VSNEWDOCUMENTSTATE.NDS_Provisional);
        }

        /// <summary>Opens a file as text in its own tab, not the preview tab.</summary>
        /// <returns>Whether it worked.</returns>
        public static bool OpenInOwnTab(string path)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return Open(path, __VSNEWDOCUMENTSTATE.NDS_Permanent);
        }

        private static bool Open(string path, __VSNEWDOCUMENTSTATE state)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            using (new NewDocumentStateScope(state, VSConstants.NewDocumentStateReason.FindResults))
                try
                {
                    VsShellUtilities.OpenDocument(ServiceProvider.GlobalProvider, path, VSConstants.LOGVIEWID.TextView_guid, out _, out _, out var frame);
                    return frame != null;
                }
                catch (Exception e) when (!ErrorHandler.IsCriticalException(e))
                {
                    return false;
                }
        }
    }
}
