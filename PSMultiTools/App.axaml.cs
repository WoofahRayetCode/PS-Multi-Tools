using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using PSMultiTools.Classes;

namespace PSMultiTools
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                string? path = StartupFile.GetSupportedPath(desktop.Args);
                desktop.MainWindow = path is null ? new MainWindow() : CreateFileWindow(path);
            }

            base.OnFrameworkInitializationCompleted();
        }

        private static Avalonia.Controls.Window CreateFileWindow(string path)
        {
            switch (System.IO.Path.GetExtension(path).ToLowerInvariant())
            {
                case ".pkg":
                    return new MultiPlatformTools.PKGInfo { SelectedPKG = path };
                case ".json":
                {
                    if (System.IO.Path.GetFileName(path).Equals("param.json", System.StringComparison.OrdinalIgnoreCase))
                        return new PS5.Tools.Editors.PS5ParamEditor { ReceivedParamFile = path };
                    return new PS5.Tools.Editors.PS5ManifestEditor { ReceivedManifestFile = path };
                }
                case ".elf" or ".bin":
                    return new PS5.Tools.PS5Sender { ReceivedPayload = path };
                default:
                    return new MainWindow();
            }
        }
    }
}
