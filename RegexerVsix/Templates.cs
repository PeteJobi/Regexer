using System.IO;
using System.Windows.Forms;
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
            else Dialogs.ShowMessage($"\"{name}\" isn't a Regexer template.", OLEMSGICON.OLEMSGICON_WARNING);
        }

        private void Save()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (control.FindPattern.Length == 0)
            {
                Dialogs.ShowMessage("Type something to find first.", OLEMSGICON.OLEMSGICON_INFO);
                return;
            }
            using var dialog = new SaveTemplateDialog(control.TemplateName ?? "", n => !TemplateFiles.Exists(folder, n) || Dialogs.Confirm($"Replace the template \"{n}\"?"));
            if (dialog.ShowDialog(Dialogs.GetOwner()) != DialogResult.OK) return;
            TemplateFiles.Save(folder, dialog.TemplateName, control.FindPattern, control.ReplacePattern);
            Refresh();
            control.TemplateName = dialog.TemplateName;
        }

        private void Delete()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (control.TemplateName is not { } name || !Dialogs.Confirm($"Move the template \"{name}\" to the Recycle Bin?")) return;
            TemplateFiles.MoveToRecycleBin(folder, name);
            Refresh();
        }

        private void ChangeFolder()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (Dialogs.ChooseFolder("Choose the folder for Regexer's templates", folder) is not { } chosen) return;
            folder = chosen;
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
                Dialogs.ShowMessage(e.Message, OLEMSGICON.OLEMSGICON_WARNING);
            }
        }
    }
}
