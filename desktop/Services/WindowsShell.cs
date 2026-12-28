using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Toir.Desktop.Services;

/// <summary>Печать и уведомления Windows.</summary>
public static class WindowsShell
{
    public static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    /// <summary>Отправляет файл на принтер по умолчанию. Если программа для PDF не умеет печатать, открывает файл.</summary>
    public static void Print(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "print", CreateNoWindow = true }); }
        catch (Win32Exception) { Open(path); }
    }

    /// <summary>Системное уведомление через Shell_NotifyIcon.</summary>
    public static async Task NotifyAsync(IntPtr window, string title, string text)
    {
        var data = new NotifyIconData
        {
            Size = Marshal.SizeOf<NotifyIconData>(), Window = window, Id = 777, Flags = NifInfo | NifIcon,
            Icon = LoadIcon(IntPtr.Zero, IdiInformation), Tip = "",
            Title = Cut(title, 63), Info = Cut(text, 255), InfoFlags = NiifInfo
        };
        if (!Shell_NotifyIcon(NimAdd, ref data)) Shell_NotifyIcon(NimModify, ref data);
        await Task.Delay(TimeSpan.FromSeconds(8));
        Shell_NotifyIcon(NimDelete, ref data);
    }

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..max];

    private const int NimAdd = 0, NimModify = 1, NimDelete = 2, NifIcon = 2, NifInfo = 16, NiifInfo = 1;
    private const int IdiInformation = 32516;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int Size;
        public IntPtr Window;
        public int Id;
        public int Flags;
        public int CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public int State;
        public int StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public int Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
        public int InfoFlags;
        public Guid Guid;
        public IntPtr BalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(int message, ref NotifyIconData data);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadIcon(IntPtr instance, IntPtr name);
}
