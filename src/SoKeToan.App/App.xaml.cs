using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using SoKeToan.Core;

namespace SoKeToan.App;

public partial class App : Application
{
    /// <summary>Folder the person sees: PDF copies and backups.</summary>
    public static string UserFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "So Ke Toan");
    static string DataFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SoKeToan");
    public static bool Demo { get; private set; }
    Mutex? mutex;

    public static void UseVietnamese()
    {
        var vn = new CultureInfo("vi-VN");
        vn.DateTimeFormat.ShortDatePattern = "dd/MM/yyyy";
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = vn;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        UseVietnamese();
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage("vi-VN")));
        Ui.HideDateHint();
        DispatcherUnhandledException += (_, a) => { a.Handled = true; Report(a.Exception); };

        int root = Array.IndexOf(e.Args, "--install-root"); // test installs stay inside one folder
        var setup = root >= 0 && root + 1 < e.Args.Length ? Installer.ForTest(e.Args[root + 1]) : Installer.ForUser();
        if (e.Args.Contains("--uninstall"))
        {
            if (Dialogs.Confirm("Gỡ phần mềm Sổ Kế Toán khỏi máy này?\n\nDữ liệu kế toán và các bản sao lưu vẫn được giữ lại.", "Gỡ phần mềm")) Ui.Try(setup.Uninstall);
            Shutdown(); return;
        }
        if (Path.GetFileName(Environment.ProcessPath!).StartsWith(Installer.SetupPrefix, StringComparison.OrdinalIgnoreCase))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int d = Array.IndexOf(e.Args, "--data");
            new InstallWindow(setup, Environment.ProcessPath!, d >= 0 && d + 1 < e.Args.Length ? $"--data \"{e.Args[d + 1]}\"" : "").ShowDialog();
            Shutdown(); return;
        }

        Demo = e.Args.Contains("--demo");
        int at = Array.IndexOf(e.Args, "--data"); // separate data folder, used for testing
        if (at >= 0 && at + 1 < e.Args.Length) { DataFolder = Path.GetFullPath(e.Args[at + 1]); UserFolder = Path.Combine(DataFolder, "So Ke Toan"); }
        if (Demo) { DataFolder = Path.Combine(DataFolder, "demo"); UserFolder = Path.Combine(DataFolder, "So Ke Toan"); }

        // Two copies writing to the same books would confuse people, so only one may run per data folder.
        mutex = new Mutex(true, "SoKeToan-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(DataFolder.ToLowerInvariant())))[..16], out bool first);
        if (!first)
        {
            Dialogs.Info("Phần mềm Sổ Kế Toán đang được mở. Vui lòng chuyển sang cửa sổ đó.");
            Shutdown(); return;
        }
        try
        {
            var books = new Books(new Database(Path.Combine(DataFolder, "sokettoan.db")));
            if (Demo && books.Company.Name == "") SampleData.Fill(books, DateTime.Today);
            if (books.Company.Name == "")
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown; // the welcome window must not end the app
                if (new WelcomeWindow(books).ShowDialog() != true) { books.Db.Dispose(); Shutdown(); return; }
                ShutdownMode = ShutdownMode.OnMainWindowClose;
            }
            Ui.SetTextSize(books.Company.TextSize);
            MainWindow = new MainWindow(books);
            MainWindow.Show();
        }
        catch (Exception x)
        {
            Report(x); Shutdown();
        }
    }

    /// <summary>User mistakes show their message; anything unexpected is logged and explained in plain words.</summary>
    public static void Report(Exception x)
    {
        if (x is UserError) { Dialogs.Error(x.Message); return; }
        var log = Path.Combine(DataFolder, "loi.txt");
        try { Directory.CreateDirectory(DataFolder); File.AppendAllText(log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{x}\n\n"); } catch (IOException) { }
        Dialogs.Error(x is IOException or UnauthorizedAccessException
            ? "Không ghi được tệp. Tệp có thể đang mở trong chương trình khác hoặc ổ đĩa đã đầy.\n\n" + x.Message
            : $"Có lỗi ngoài dự kiến, thao tác vừa rồi chưa được lưu.\n\n{x.Message}\n\nChi tiết đã ghi vào tệp:\n{log}");
    }
}
