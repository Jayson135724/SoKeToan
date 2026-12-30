using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using SoKeToan.Core;

namespace SoKeToan.App;

/// <summary>
/// The app is its own installer: a copy whose file name starts with "CaiDat" offers to install itself for the
/// current user, which needs no administrator rights. Accounting data lives elsewhere and is never touched.
/// </summary>
public class Installer(string programs, string desktop, string startMenu, string registryName)
{
    public const string SetupPrefix = "CaiDat", LinkName = "Sổ Kế Toán.lnk", ExeName = "SoKeToan.exe";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";

    public static Installer ForUser() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "SoKeToan"),
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.Programs), "SoKeToan");

    /// <summary>Keeps everything under one folder, so tests leave the real desktop alone.</summary>
    public static Installer ForTest(string root) => new(Path.Combine(root, "Programs"), Path.Combine(root, "Desktop"), Path.Combine(root, "StartMenu"), "SoKeToan-Test");

    public string Exe => Path.Combine(programs, ExeName);
    string Notices => Path.Combine(programs, "THIRD-PARTY-NOTICES.txt");
    public bool Installed => File.Exists(Exe);

    public void Install(string source)
    {
        Directory.CreateDirectory(programs);
        // Copy beside the old version first: a failed copy must not break a working app.
        var fresh = Exe + ".new";
        File.Copy(source, fresh, true);
        try { File.Move(fresh, Exe, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            File.Delete(fresh);
            throw new UserError("Phần mềm Sổ Kế Toán đang mở. Vui lòng đóng lại rồi bấm nút một lần nữa.");
        }
        using (var from = typeof(Installer).Assembly.GetManifestResourceStream("Notices.txt")!)
        using (var to = File.Create(Notices)) from.CopyTo(to);
        Link(desktop); Link(startMenu);
        using var k = Registry.CurrentUser.CreateSubKey(UninstallKey + registryName);
        k.SetValue("DisplayName", "Sổ Kế Toán"); k.SetValue("DisplayIcon", Exe); k.SetValue("Publisher", "Jayson135724");
        k.SetValue("DisplayVersion", typeof(Installer).Assembly.GetName().Version!.ToString(3)); k.SetValue("InstallLocation", programs);
        k.SetValue("UninstallString", $"\"{Exe}\" --uninstall"); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
    }

    void Link(string folder)
    {
        Directory.CreateDirectory(folder);
        // Not WScript.Shell: it fails when the Windows user name has Vietnamese letters.
        var link = (IShellLinkW)new ShellLink();
        link.SetPath(Exe); link.SetWorkingDirectory(programs); link.SetIconLocation(Exe, 0);
        ((IPersistFile)link).Save(Path.Combine(folder, LinkName), true);
        Marshal.FinalReleaseComObject(link);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink;

    // Methods must stay in this order: it is the layout Windows expects. Unused ones are only placeholders.
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath(); void GetIDList(); void SetIDList(); void GetDescription(); void SetDescription(); void GetWorkingDirectory();
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments(); void SetArguments(); void GetHotkey(); void SetHotkey(); void GetShowCmd(); void SetShowCmd(); void GetIconLocation();
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath(); void Resolve();
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    /// <summary>Removes the program and its icons. The running .exe is deleted a moment after it exits.</summary>
    public void Uninstall()
    {
        File.Delete(Path.Combine(desktop, LinkName)); File.Delete(Path.Combine(startMenu, LinkName));
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey + registryName, false);
        File.Delete(Notices);
        Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c ping -n 4 127.0.0.1 >nul & del /q \"{Exe}\" & rmdir \"{programs}\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }
}

public class InstallWindow : AppWindow
{
    public InstallWindow(Installer setup, string source, string arguments = "") : base("Cài đặt Sổ Kế Toán", 560, 330)
    {
        ShowInTaskbar = true; ResizeMode = ResizeMode.NoResize;
        bool update = setup.Installed; Button go = null!;
        go = Ui.Btn(update ? "Cập nhật và mở phần mềm" : "Cài đặt và mở phần mềm", () =>
        {
            go.IsEnabled = false;
            try { setup.Install(source); } finally { go.IsEnabled = true; }
            Process.Start(new ProcessStartInfo(setup.Exe, arguments) { UseShellExecute = true });
            Close();
        }, "Primary");
        go.MinHeight = 56; go.FontSize = 18; go.IsDefault = true; go.Margin = new(0, 18, 0, 0);
        var s = Ui.Stack(Ui.Title("Sổ Kế Toán"),
            new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 16, LineHeight = 25,
                Text = update ? "Máy này đã có Sổ Kế Toán. Bấm nút bên dưới để cập nhật phiên bản mới. Dữ liệu kế toán được giữ nguyên."
                    : "Bấm nút bên dưới để cài đặt. Sau khi cài, biểu tượng Sổ Kế Toán sẽ nằm trên màn hình chính. Những lần sau chỉ cần bấm đúp vào biểu tượng đó.",
            }, go);
        s.Margin = new(30, 24, 30, 24); SetRoot(s);
    }
}
