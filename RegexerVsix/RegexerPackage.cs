using System.ComponentModel.Design;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace RegexerVsix
{
    /// <summary>
    /// The extension's entry point. Visual Studio reads the attributes to learn what the extension provides,
    /// and only creates this class when the Regexer window or command is first used.
    /// </summary>
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideToolWindow(typeof(RegexerToolWindow))]
    [Guid(PackageGuid)]
    public sealed class RegexerPackage : AsyncPackage
    {
        //These must match the values in RegexerPackage.vsct
        public const string PackageGuid = "1eea4587-7270-486c-8dd7-10abb10b38c1";
        private static readonly Guid CommandSet = new("dd5749dc-3402-4eb3-9656-6f5bca80dd7d");
        private const int ShowRegexerWindowCommandId = 0x0100;

        //Before anything uses the engine
        static RegexerPackage() => LibraryResolver.Register();

        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            if (await GetServiceAsync(typeof(IMenuCommandService)) is not OleMenuCommandService commandService) return;
            commandService.AddCommand(new MenuCommand(ShowRegexerWindow, new CommandID(CommandSet, ShowRegexerWindowCommandId)));
        }

        private void ShowRegexerWindow(object sender, EventArgs e) =>
            JoinableTaskFactory.RunAsync(async () =>
            {
                await JoinableTaskFactory.SwitchToMainThreadAsync(DisposalToken);
                var hadFocus = FindToolWindow(typeof(RegexerToolWindow), 0, false) is RegexerToolWindow { HasFocus: true };
                if (await ShowToolWindowAsync(typeof(RegexerToolWindow), 0, true, DisposalToken) is RegexerToolWindow window) window.OnOpened(!hadFocus);
            }).FileAndForget("Regexer/ShowWindow");
    }
}
