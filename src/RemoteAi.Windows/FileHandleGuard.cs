using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace RemoteAi.Windows;

internal enum FileHandleKind
{
    Inspect,
    Read,
    Write,
    Delete,
    Directory
}

internal sealed record FileIdentity(
    uint VolumeSerialNumber,
    uint FileIndexHigh,
    uint FileIndexLow,
    uint FileSizeHigh,
    uint FileSizeLow,
    long LastWriteTimeUtcTicks);

internal sealed record ValidatedFile(bool Exists, FileIdentity? Identity);

internal sealed class OpenedFile : IDisposable
{
    private readonly SafeFileHandle _handle;

    internal OpenedFile(SafeFileHandle handle, string fullPath, FileIdentity identity, bool created, bool isDirectory)
    {
        _handle = handle;
        FullPath = fullPath;
        Identity = identity;
        Created = created;
        IsDirectory = isDirectory;
    }

    internal SafeFileHandle Handle => _handle;
    internal string FullPath { get; }
    internal FileIdentity Identity { get; }
    internal bool Created { get; }
    internal bool IsDirectory { get; }

    internal void ValidateCurrent(IReadOnlyList<string> roots, bool allowRoot = false)
    {
        FileHandleGuard.ValidateCurrent(this, roots, allowRoot);
    }

    internal void DeleteOnClose()
    {
        FileHandleGuard.DeleteOnClose(this);
    }

    public void Dispose()
    {
        _handle.Dispose();
    }
}

internal static class FileHandleGuard
{
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint DeleteAccess = 0x00010000;
    private const uint FileReadAttributes = 0x0080;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint FileShareDelete = 0x00000004;
    private const uint OpenExisting = 3;
    private const uint OpenAlways = 4;
    private const uint FileAttributeDirectory = 0x00000010;
    private const uint FileAttributeReparsePoint = 0x00000400;
    private const uint FileFlagOverlapped = 0x40000000;
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const uint FileFlagOpenReparsePoint = 0x00200000;
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorAlreadyExists = 183;

    public static ValidatedFile Capture(
        string path,
        IReadOnlyList<string> roots,
        bool allowRoot,
        bool allowMissing)
    {
        var fullPath = FilePathGuard.Resolve(path, roots, allowRoot);
        try
        {
            using var opened = OpenNative(fullPath, roots, FileHandleKind.Inspect, allowRoot);
            return new ValidatedFile(true, opened.Identity);
        }
        catch (FileNotFoundException) when (allowMissing)
        {
            return new ValidatedFile(false, null);
        }
    }

    public static OpenedFile Inspect(
        string path,
        IReadOnlyList<string> roots,
        bool allowRoot = false)
    {
        var fullPath = FilePathGuard.Resolve(path, roots, allowRoot);
        return OpenNative(fullPath, roots, FileHandleKind.Inspect, allowRoot);
    }

    public static OpenedFile Open(
        string path,
        IReadOnlyList<string> roots,
        FileHandleKind kind,
        ValidatedFile expected,
        bool allowRoot = false)
    {
        var fullPath = FilePathGuard.Resolve(path, roots, allowRoot);
        var opened = OpenNative(fullPath, roots, kind, allowRoot);
        try
        {
            if (kind == FileHandleKind.Write && !expected.Exists)
            {
                if (!opened.Created)
                {
                    throw IdentityChanged();
                }
                return opened;
            }

            if (!expected.Exists || opened.Created || expected.Identity != opened.Identity)
            {
                throw IdentityChanged();
            }
            return opened;
        }
        catch
        {
            opened.Dispose();
            throw;
        }
    }

    internal static void ValidateCurrent(OpenedFile opened, IReadOnlyList<string> roots, bool allowRoot)
    {
        var info = GetInfo(opened.Handle);
        EnsureNotReparsePoint(info);
        var finalPath = GetNormalizedFinalPath(opened.Handle, roots, allowRoot);
        if (!string.Equals(finalPath, opened.FullPath, StringComparison.OrdinalIgnoreCase))
        {
            throw IdentityChanged();
        }

        var current = CreateIdentity(info);
        if (current.VolumeSerialNumber != opened.Identity.VolumeSerialNumber ||
            current.FileIndexHigh != opened.Identity.FileIndexHigh ||
            current.FileIndexLow != opened.Identity.FileIndexLow)
        {
            throw IdentityChanged();
        }
    }

    internal static void DeleteOnClose(OpenedFile opened)
    {
        var info = new FILE_DISPOSITION_INFO { DeleteFile = true };
        if (!SetFileInformationByHandle(
                opened.Handle,
                FILE_INFO_BY_HANDLE_CLASS.FileDispositionInfo,
                ref info,
                (uint)Marshal.SizeOf<FILE_DISPOSITION_INFO>()))
        {
            throw NativeError("Não foi possível marcar o arquivo para exclusão.");
        }
    }

    private static OpenedFile OpenNative(
        string fullPath,
        IReadOnlyList<string> roots,
        FileHandleKind kind,
        bool allowRoot)
    {
        var (access, share, disposition, flags) = NativeOptions(kind);
        var handle = CreateFile(
            fullPath,
            access,
            share,
            IntPtr.Zero,
            disposition,
            flags,
            IntPtr.Zero);
        var error = Marshal.GetLastWin32Error();
        if (handle.IsInvalid)
        {
            handle.Dispose();
            if (error == ErrorFileNotFound || error == ErrorPathNotFound)
            {
                throw new FileNotFoundException("O arquivo não existe.", fullPath, new Win32Exception(error));
            }
            throw NativeError("Não foi possível abrir o arquivo.", error);
        }

        try
        {
            var info = GetInfo(handle);
            EnsureNotReparsePoint(info);
            var isDirectory = (info.FileAttributes & FileAttributeDirectory) != 0;
            if (kind != FileHandleKind.Directory && kind != FileHandleKind.Inspect && isDirectory)
            {
                throw new UnauthorizedAccessException("A operação exige um arquivo, não um diretório.");
            }
            if (kind == FileHandleKind.Directory && !isDirectory)
            {
                throw new UnauthorizedAccessException("A operação exige um diretório.");
            }

            var finalPath = GetNormalizedFinalPath(handle, roots, allowRoot);
            var expectedPath = Path.TrimEndingDirectorySeparator(fullPath);
            if (!string.Equals(finalPath, expectedPath, StringComparison.OrdinalIgnoreCase))
            {
                throw IdentityChanged();
            }

            var created = kind == FileHandleKind.Write && error != ErrorAlreadyExists;
            return new OpenedFile(handle, finalPath, CreateIdentity(info), created, isDirectory);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static (uint Access, uint Share, uint Disposition, uint Flags) NativeOptions(FileHandleKind kind)
    {
        const uint shareAll = FileShareRead | FileShareWrite | FileShareDelete;
        const uint commonFlags = FileFlagBackupSemantics | FileFlagOpenReparsePoint;
        return kind switch
        {
            FileHandleKind.Inspect => (GenericRead | FileReadAttributes, shareAll, OpenExisting, commonFlags),
            FileHandleKind.Read => (GenericRead, FileShareRead, OpenExisting, commonFlags | FileFlagOverlapped),
            FileHandleKind.Write => (GenericRead | GenericWrite, 0, OpenAlways, commonFlags | FileFlagOverlapped),
            FileHandleKind.Delete => (GenericRead | DeleteAccess | FileReadAttributes, shareAll, OpenExisting, commonFlags),
            FileHandleKind.Directory => (GenericRead | FileReadAttributes, shareAll, OpenExisting, commonFlags),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    private static BY_HANDLE_FILE_INFORMATION GetInfo(SafeFileHandle handle)
    {
        if (!GetFileInformationByHandle(handle, out var info))
        {
            throw NativeError("Não foi possível identificar o arquivo.");
        }
        return info;
    }

    private static void EnsureNotReparsePoint(BY_HANDLE_FILE_INFORMATION info)
    {
        if ((info.FileAttributes & FileAttributeReparsePoint) != 0)
        {
            throw new UnauthorizedAccessException("Links e reparse points não são permitidos.");
        }
    }

    private static string GetNormalizedFinalPath(
        SafeFileHandle handle,
        IReadOnlyList<string> roots,
        bool allowRoot)
    {
        var buffer = new StringBuilder(32768);
        var length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);
        if (length == 0)
        {
            throw NativeError("Não foi possível obter o caminho final do arquivo.");
        }
        if (length >= buffer.Capacity)
        {
            throw new IOException("O caminho final do arquivo é longo demais.");
        }

        var path = buffer.ToString(0, checked((int)length));
        if (!path.StartsWith(@"\\?\", StringComparison.Ordinal) ||
            path.Length < 7 ||
            !char.IsLetter(path[4]) ||
            path[5] != ':')
        {
            throw new UnauthorizedAccessException("O caminho final do arquivo não é uma unidade local permitida.");
        }

        var normalized = Path.TrimEndingDirectorySeparator(path[4..]);
        FilePathGuard.Resolve(normalized, roots, allowRoot);
        return normalized;
    }

    private static FileIdentity CreateIdentity(BY_HANDLE_FILE_INFORMATION info)
    {
        var fileTime = ((long)info.LastWriteTime.dwHighDateTime << 32) | info.LastWriteTime.dwLowDateTime;
        return new FileIdentity(
            info.VolumeSerialNumber,
            info.FileIndexHigh,
            info.FileIndexLow,
            info.FileSizeHigh,
            info.FileSizeLow,
            DateTime.FromFileTimeUtc(fileTime).Ticks);
    }

    private static UnauthorizedAccessException IdentityChanged()
    {
        return new UnauthorizedAccessException("A identidade do arquivo mudou após a aprovação.");
    }

    private static IOException NativeError(string message, int? error = null)
    {
        var code = error ?? Marshal.GetLastWin32Error();
        return new IOException(message, new Win32Exception(code));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BY_HANDLE_FILE_INFORMATION
    {
        public uint FileAttributes;
        public FILETIME CreationTime;
        public FILETIME LastAccessTime;
        public FILETIME LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_DISPOSITION_INFO
    {
        [MarshalAs(UnmanagedType.Bool)]
        public bool DeleteFile;
    }

    private enum FILE_INFO_BY_HANDLE_CLASS
    {
        FileDispositionInfo = 4
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(
        SafeFileHandle hFile,
        out BY_HANDLE_FILE_INFORMATION lpFileInformation);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(
        SafeFileHandle hFile,
        StringBuilder lpszFilePath,
        uint cchFilePath,
        uint dwFlags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(
        SafeFileHandle hFile,
        FILE_INFO_BY_HANDLE_CLASS FileInformationClass,
        ref FILE_DISPOSITION_INFO lpFileInformation,
        uint dwBufferSize);
}
