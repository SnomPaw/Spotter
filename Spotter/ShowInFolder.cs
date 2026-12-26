using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Spotter;

/// <summary>Shows a file in Windows Explorer. When its folder is open already, that window is used and not another one.</summary>
public static class ShowInFolder
{
    /// <param name="log">Can be called from another thread.</param>
    public static void Show(string file, Action<string> log)
    {
        // Windows wants a thread of its own kind for this, and the game should not wait for it.
        var thread = new Thread(() =>
        {
            try
            {
                if (Select(file))
                    return;

                // Always a new window, but better than none.
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true })?.Dispose();
            }
            catch (Exception ex)
            {
                log($"The folder of the log could not be opened: {ex.Message}");
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private static bool Select(string file)
    {
        var item = ILCreateFromPathW(file);
        if (item == nint.Zero)
            return false;

        try
        {
            // Without a list of items, the first one is the file itself, and its folder is opened.
            return SHOpenFolderAndSelectItems(item, 0, nint.Zero, 0) >= 0;
        }
        finally
        {
            ILFree(item);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint ILCreateFromPathW(string path);

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHOpenFolderAndSelectItems(nint folder, uint count, nint items, uint flags);

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern void ILFree(nint item);
}
