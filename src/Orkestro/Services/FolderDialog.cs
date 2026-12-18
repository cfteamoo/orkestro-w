using System.Runtime.InteropServices;

namespace Orkestro.Services;

/// <summary>
/// Windows' own folder picker with several folders at once (Settings → General → Documentation → Add
/// Folder…, 1.14): the picker of WinUI takes one folder only. The common file dialog with "pick folders"
/// and "several". Paths on disk only (a library or a phone is not a folder here).
/// </summary>
public static class FolderDialog
{
    /// <summary>The chosen folders; empty when cancelled.</summary>
    public static IReadOnlyList<string> PickFolders(IntPtr owner, string? title = null)
    {
        var found = new List<string>();
        var dialog = (IFileOpenDialog)new FileOpenDialogClass();
        try
        {
            dialog.GetOptions(out var options);
            dialog.SetOptions(options | FosPickFolders | FosAllowMultiSelect | FosForceFileSystem | FosPathMustExist);
            if (title is { Length: > 0 }) dialog.SetTitle(title);
            if (dialog.Show(owner) != 0) return found; // cancelled (or refused)
            dialog.GetResults(out var items);
            items.GetCount(out var count);
            for (uint i = 0; i < count; i++)
            {
                items.GetItemAt(i, out var item);
                if (item.GetDisplayName(SigdnFileSysPath, out var name) != 0 || name == IntPtr.Zero) continue;
                try
                {
                    if (Marshal.PtrToStringUni(name) is { Length: > 0 } path) found.Add(path);
                }
                finally
                {
                    Marshal.FreeCoTaskMem(name);
                }
            }
        }
        catch (Exception e)
        {
            Log.Error("folder picker", e);
        }
        finally
        {
            Marshal.ReleaseComObject(dialog);
        }
        return found;
    }

    private const uint FosPickFolders = 0x20;
    private const uint FosForceFileSystem = 0x40;
    private const uint FosAllowMultiSelect = 0x200;
    private const uint FosPathMustExist = 0x800;
    private const uint SigdnFileSysPath = 0x80058000;

    [ComImport]
    [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
    private class FileOpenDialogClass
    {
    }

    [ComImport]
    [Guid("d57c7288-d4ad-4768-be02-9d969532d960")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOpenDialog
    {
        // IModalWindow
        [PreserveSig]
        int Show(IntPtr parent);

        // IFileDialog
        void SetFileTypes(uint count, IntPtr filters);

        void SetFileTypeIndex(uint index);

        void GetFileTypeIndex(out uint index);

        void Advise(IntPtr events, out uint cookie);

        void Unadvise(uint cookie);

        void SetOptions(uint options);

        void GetOptions(out uint options);

        void SetDefaultFolder(IShellItem item);

        void SetFolder(IShellItem item);

        void GetFolder(out IShellItem item);

        void GetCurrentSelection(out IShellItem item);

        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);

        void GetFileName(out IntPtr name);

        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);

        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);

        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);

        void GetResult(out IShellItem item);

        void AddPlace(IShellItem item, int place);

        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);

        void Close(int result);

        void SetClientGuid(ref Guid guid);

        void ClearClientData();

        void SetFilter(IntPtr filter);

        // IFileOpenDialog
        void GetResults(out IShellItemArray items);

        void GetSelectedItems(out IShellItemArray items);
    }

    [ComImport]
    [Guid("b63ea76d-1f85-456f-a19c-48159efa858b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemArray
    {
        void BindToHandler(IntPtr bc, ref Guid handler, ref Guid riid, out IntPtr result);

        void GetPropertyStore(int flags, ref Guid riid, out IntPtr result);

        void GetPropertyDescriptionList(IntPtr key, ref Guid riid, out IntPtr result);

        void GetAttributes(int flags, uint mask, out uint attributes);

        void GetCount(out uint count);

        void GetItemAt(uint index, out IShellItem item);

        void EnumItems(out IntPtr items);
    }

    [ComImport]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr bc, ref Guid handler, ref Guid riid, out IntPtr result);

        void GetParent(out IShellItem parent);

        [PreserveSig]
        int GetDisplayName(uint sigdn, out IntPtr name);

        void GetAttributes(uint mask, out uint attributes);

        void Compare(IShellItem other, uint hint, out int order);
    }
}
