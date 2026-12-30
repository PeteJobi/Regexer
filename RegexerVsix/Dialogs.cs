using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace RegexerVsix
{
    /// <summary>Shows Visual Studio's own dialogs. Only for use on the main thread.</summary>
    internal static class Dialogs
    {
        public static void ShowMessage(string message, OLEMSGICON icon)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            VsShellUtilities.ShowMessageBox(ServiceProvider.GlobalProvider, message, "Regexer", icon, OLEMSGBUTTON.OLEMSGBUTTON_OK, OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
        }

        public static bool Confirm(string question)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return VsShellUtilities.ShowMessageBox(ServiceProvider.GlobalProvider, question, "Regexer", OLEMSGICON.OLEMSGICON_QUERY,
                OLEMSGBUTTON.OLEMSGBUTTON_OKCANCEL, OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST) == (int)VSConstants.MessageBoxResult.IDOK;
        }

        /// <returns>The chosen folder, or null if the user cancelled.</returns>
        public static string? ChooseFolder(string title, string? startFolder)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (Package.GetGlobalService(typeof(SVsUIShell)) is not IVsUIShell shell) return null;
            const int maxLength = 1000;
            var path = Marshal.AllocCoTaskMem(maxLength * sizeof(char));
            try
            {
                Marshal.WriteInt16(path, 0); //An empty string
                var info = new VSBROWSEINFOW
                {
                    lStructSize = (uint)Marshal.SizeOf(typeof(VSBROWSEINFOW)),
                    hwndOwner = GetOwner().Handle,
                    pwzDlgTitle = title,
                    pwzInitialDir = Directory.Exists(startFolder) ? startFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    pwzDirName = path,
                    nMaxDirName = maxLength
                };
                var hr = shell.GetDirectoryViaBrowseDlg([info]);
                if (hr == VSConstants.OLE_E_PROMPTSAVECANCELLED) return null;
                ErrorHandler.ThrowOnFailure(hr);
                return Marshal.PtrToStringUni(path);
            }
            finally
            {
                Marshal.FreeCoTaskMem(path);
            }
        }

        /// <summary>Gets the window that a dialog should be in front of.</summary>
        public static IWin32Window GetOwner()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var handle = IntPtr.Zero;
            (Package.GetGlobalService(typeof(SVsUIShell)) as IVsUIShell)?.GetDialogOwnerHwnd(out handle);
            return new Owner(handle);
        }

        private sealed class Owner(IntPtr handle) : IWin32Window
        {
            public IntPtr Handle => handle;
        }
    }
}
