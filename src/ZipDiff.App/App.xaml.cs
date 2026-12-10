using System.IO;
using System.Windows;

namespace ZipDiff.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Registra anche le eccezioni che avvengono prima della visualizzazione della finestra.
        DispatcherUnhandledException += (_, args) =>
        {
            ReportError("Eccezione interfaccia", args.Exception);
            args.Handled = true;
            Shutdown(1);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                WriteLog("Eccezione non gestita", ex);
        };
        try
        {
            base.OnStartup(e);
            MainWindow = new MainWindow();
            MainWindow.Show();
        }
        catch (Exception ex)
        {
            ReportError("Errore di avvio", ex);
            Shutdown(1);
        }
    }

    private static string WriteLog(string context, Exception ex)
    {
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZipDiffManager");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "startup.log");
            File.AppendAllText(path, $"{DateTime.Now:O} | {context}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
            return path;
        }
        catch { return "Log non scrivibile"; }
    }

    private static void ReportError(string context, Exception ex)
    {
        var path = WriteLog(context, ex);
        MessageBox.Show($"{context}: {ex.GetBaseException().Message}\n\nLog: {path}", "ZipDiff Manager", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
