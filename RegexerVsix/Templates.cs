using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace RegexerVsix
{
    /// <summary>Does the work of the template list and its buttons. Only for use on the main thread.</summary>
    internal sealed class Templates
    {
        private const string FolderSetting = "TemplatesFolder";
        private readonly RegexerControl control;
        private string folder;

        public Templates(RegexerControl control)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            this.control = control;
            folder = Settings.Get(FolderSetting, "");
            if (folder.Length == 0) folder = TemplateFiles.DefaultFolder;
            control.TemplateListOpening += (_, _) => Try(Refresh);
            control.TemplateChosen += (_, _) => Try(Apply);
            control.SaveTemplateClicked += (_, _) => Try(Save);
            control.DeleteTemplateClicked += (_, _) => Try(Delete);
            control.TemplatesFolderClicked += (_, _) => Try(ChangeFolder);
            Try(Refresh);
        }

        private void Refresh() => control.SetTemplates(TemplateFiles.GetNames(folder), folder);

        private void Apply()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (control.TemplateName is not { } name) return;
            if (TemplateFiles.Load(folder, name) is { } template) control.SetPatterns(template.Find, template.Replace);
            else ShowMessage($"\"{name}\" isn't a Regexer template.", OLEMSGICON.OLEMSGICON_WARNING);
        }

        private void Save()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (control.FindPattern.Length == 0)
            {
                ShowMessage("Type something to find first.", OLEMSGICON.OLEMSGICON_INFO);
                return;
            }
            using var dialog = new SaveTemplateDialog(control.TemplateName ?? "", n => !TemplateFiles.Exists(folder, n) || Confirm($"Replace the template \"{n}\"?"));
            if (dialog.ShowDialog(GetOwner()) != DialogResult.OK) return;
            TemplateFiles.Save(folder, dialog.TemplateName, control.FindPattern, control.ReplacePattern);
            Refresh();
            control.TemplateName = dialog.TemplateName;
        }

        private void Delete()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (control.TemplateName is not { } name || !Confirm($"Move the template \"{name}\" to the Recycle Bin?")) return;
            TemplateFiles.MoveToRecycleBin(folder, name);
            Refresh();
        }

        private void ChangeFolder()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (Package.GetGlobalService(typeof(SVsUIShell)) is not IVsUIShell shell) return;
            const int maxLength = 1000;
            var path = Marshal.AllocCoTaskMem(maxLength * sizeof(char));
            try
            {
                Marshal.WriteInt16(path, 0); //An empty string
                var info = new VSBROWSEINFOW
                {
                    lStructSize = (uint)Marshal.SizeOf(typeof(VSBROWSEINFOW)),
                    hwndOwner = GetOwner().Handle,
                    pwzDlgTitle = "Choose the folder for Regexer's templates",
                    pwzInitialDir = Directory.Exists(folder) ? folder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    pwzDirName = path,
                    nMaxDirName = maxLength
                };
                var hr = shell.GetDirectoryViaBrowseDlg([info]);
                if (hr == VSConstants.OLE_E_PROMPTSAVECANCELLED) return;
                ErrorHandler.ThrowOnFailure(hr);
                folder = Marshal.PtrToStringUni(path);
            }
            finally
            {
                Marshal.FreeCoTaskMem(path);
            }
            Settings.Set(FolderSetting, folder);
            control.TemplateName = null; //It's from the previous folder
            Refresh();
        }

        /// <summary>Shows a message if the files can't be used, such as when the folder is on a drive that isn't there.</summary>
        private static void Try(Action action)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                action();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or OperationCanceledException)
            {
                ShowMessage(e.Message, OLEMSGICON.OLEMSGICON_WARNING);
            }
        }

        private static void ShowMessage(string message, OLEMSGICON icon)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            VsShellUtilities.ShowMessageBox(ServiceProvider.GlobalProvider, message, "Regexer", icon, OLEMSGBUTTON.OLEMSGBUTTON_OK, OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
        }

        private static bool Confirm(string question)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return VsShellUtilities.ShowMessageBox(ServiceProvider.GlobalProvider, question, "Regexer", OLEMSGICON.OLEMSGICON_QUERY,
                OLEMSGBUTTON.OLEMSGBUTTON_OKCANCEL, OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST) == (int)VSConstants.MessageBoxResult.IDOK;
        }

        private static IWin32Window GetOwner()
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
