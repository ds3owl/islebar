using System.Runtime.InteropServices;
using IsleBar.App.Interop;
using IsleBar.Core.Search;

namespace IsleBar.App.Search;

/// <summary>
/// The apps in the Start menu's "All apps" list — desktop programs and Store apps alike — read from the shell's AppsFolder
/// (user 12-09: file search shows matching apps above the files, and Store apps are not files Everything could find).
/// <para>
/// The list is read on its own short-lived STA thread (shell enumeration is COM), never on the UI thread, and kept in memory.
/// <see cref="Refresh"/> reads it again when the last read is older than <see cref="AppListRead.MaxAge"/> — called as file search starts,
/// so an app installed a minute ago shows up the next time without polling. The first read comes earlier, before a search needs it
/// (MainWindow.ReadAppsAhead). Every COM object is released as soon as it was read; nothing WinRT is involved.
/// </para>
/// </summary>
internal static class AppCatalog
{
    private static readonly object Gate = new();
    private static IReadOnlyList<AppEntry> _apps = [];
    private static DateTime _nextRead = DateTime.MinValue;
    private static bool _reading;
    private static Action? _done;   // of the read under way

    /// <summary>The apps from the last read (empty until the first read finishes).</summary>
    public static IReadOnlyList<AppEntry> Apps => Volatile.Read(ref _apps);

    /// <summary>The first list is still being read: <see cref="Apps"/> is empty, but that doesn't mean no app matches.</summary>
    public static bool FirstReadRunning
    {
        get
        {
            lock (Gate)
            {
                return _reading && _apps.Count == 0;
            }
        }
    }

    /// <summary>Starts a new read in the background if the list is old (or was never read). Returns at once.</summary>
    /// <param name="done">Runs on the reading thread when the read is over, also one already under way. Also after a failed one:
    /// an Enter may be waiting for it.</param>
    public static void Refresh(Action? done = null)
    {
        lock (Gate)
        {
            if (_reading)
            {
                _done = done ?? _done;
                return;
            }

            if (DateTime.UtcNow < _nextRead)
            {
                return;
            }

            (_reading, _done) = (true, done);
        }

        var thread = new Thread(() =>
        {
            var started = Environment.TickCount64;
            IReadOnlyList<AppEntry>? list = null;
            try
            {
                list = Read();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)   // on a thread of its own anything escaping ends the app, and it runs at every start
            {
                AppLog.Write("apps: could not read the app list — " + ex.Message);
            }

            lock (Gate)
            {
                if (list is not null && AppListRead.IsGood(list.Count))
                {
                    Volatile.Write(ref _apps, list);
                    AppLog.Write($"apps: {list.Count} in {Environment.TickCount64 - started} ms");
                }
                else if (list is not null)
                {
                    AppLog.Write("apps: the app list came back empty");   // the one read before stays
                }

                _nextRead = DateTime.UtcNow + AppListRead.NextIn(list?.Count);
                (_reading, done, _done) = (false, _done, null);
            }

            done?.Invoke();
        })
        { IsBackground = true, Name = "IsleBar apps" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>Opens an app from the list, the way the Start menu does.</summary>
    public static void Open(AppEntry app)
        => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", @"shell:AppsFolder\" + app.Id)
        {
            UseShellExecute = false,
        });

    private static List<AppEntry> Read()
    {
        var apps = new List<AppEntry>(256);
        var folderId = FolderIdAppsFolder;
        var shellItemIid = typeof(IShellItem).GUID;
        if (SHGetKnownFolderItem(ref folderId, 0, IntPtr.Zero, ref shellItemIid, out var folderObject) != 0 || folderObject is null)
        {
            return apps;
        }

        var folder = (IShellItem)folderObject;
        IEnumShellItems? items = null;
        try
        {
            var enumHandler = BhidEnumItems;
            var enumIid = typeof(IEnumShellItems).GUID;
            if (folder.BindToHandler(IntPtr.Zero, ref enumHandler, ref enumIid, out var itemsObject) != 0 || itemsObject is null)
            {
                return apps;
            }

            items = (IEnumShellItems)itemsObject;
            while (items.Next(1, out var item, out var fetched) == 0 && fetched == 1 && item is not null)
            {
                try
                {
                    var name = Name(item, SigdnNormalDisplay);
                    var id = Name(item, SigdnParentRelativeParsing);
                    if (name is not null && id is not null)
                    {
                        apps.Add(new AppEntry(name, id));
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(item);
                }
            }
        }
        finally
        {
            if (items is not null)
            {
                Marshal.ReleaseComObject(items);
            }

            Marshal.ReleaseComObject(folder);
        }

        return apps;
    }

    private static string? Name(IShellItem item, uint kind)
    {
        if (item.GetDisplayName(kind, out var text) != 0 || text == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUni(text);
        }
        finally
        {
            Marshal.FreeCoTaskMem(text);
        }
    }

    private const uint SigdnNormalDisplay = 0x00000000;
    // the id inside AppsFolder (an AUMID, or the shortcut's target path); SIGDN_PARSINGNAME fails with E_INVALIDARG here (12-09)
    private const uint SigdnParentRelativeParsing = 0x80018001;
    private static readonly Guid FolderIdAppsFolder = new("1e87508d-89c2-42f0-8a7e-645a0f50ca58");
    private static readonly Guid BhidEnumItems = new("94f60519-2850-4924-aa5a-d15e84868039");

    [ComImport]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig]
        int BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object? result);

        [PreserveSig]
        int GetParent(out IntPtr parent);

        [PreserveSig]
        int GetDisplayName(uint sigdnName, out IntPtr name);

        [PreserveSig]
        int GetAttributes(uint mask, out uint attributes);

        [PreserveSig]
        int Compare(IntPtr other, uint hint, out int order);
    }

    [ComImport]
    [Guid("70629033-e363-4a28-a567-0db78006e6d7")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems
    {
        [PreserveSig]
        int Next(uint count, [MarshalAs(UnmanagedType.Interface)] out IShellItem? item, out uint fetched);

        [PreserveSig]
        int Skip(uint count);

        [PreserveSig]
        int Reset();

        [PreserveSig]
        int Clone(out IntPtr copy);
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderItem(ref Guid folderId, uint flags, IntPtr token, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object? item);
}
