namespace RemoteAi.Windows;

internal static class FilePathGuard
{
    private static readonly HashSet<string> SensitiveNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".env",
        "id_rsa",
        "id_dsa",
        "id_ed25519",
        "agent-credential.json",
        "audit.db",
        "apps.json",
        "files.json",
        "ntuser.dat",
        "sam"
    };

    private static readonly HashSet<string> SensitiveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pem",
        ".key",
        ".pfx",
        ".p12",
        ".kdbx",
        ".keystore"
    };

    public static string ValidateRoot(string path, string dataDirectory)
    {
        var fullPath = GetFullPath(path);
        if (Path.GetPathRoot(fullPath)?.Equals(fullPath, StringComparison.OrdinalIgnoreCase) == true ||
            fullPath.StartsWith(@"\\", StringComparison.Ordinal) ||
            IsSameOrWithin(dataDirectory, fullPath) ||
            IsSensitivePath(fullPath))
        {
            throw new UnauthorizedAccessException("A pasta raiz não é permitida.");
        }

        var windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (IsSameOrWithin(windowsDirectory, fullPath) || IsSameOrWithin(programFiles, fullPath) || IsSameOrWithin(programData, fullPath))
        {
            throw new UnauthorizedAccessException("Pastas do sistema não podem ser liberadas.");
        }

        if (!Directory.Exists(fullPath))
        {
            throw new DirectoryNotFoundException("A pasta raiz não existe.");
        }

        EnsureReparseFree(fullPath, fullPath);
        return fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    public static string Resolve(string path, IReadOnlyList<string> roots, bool allowRoot = false)
    {
        var fullPath = GetFullPath(path);
        if (fullPath.StartsWith(@"\\", StringComparison.Ordinal) || fullPath[2..].Contains(':'))
        {
            throw new UnauthorizedAccessException("Caminho não permitido.");
        }

        var root = roots.FirstOrDefault(candidate =>
            IsWithin(candidate, fullPath) || (allowRoot && candidate.Equals(fullPath, StringComparison.OrdinalIgnoreCase)));
        if (root is null)
        {
            throw new UnauthorizedAccessException("O caminho está fora das pastas liberadas.");
        }

        if (!allowRoot && root.Equals(fullPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("A operação exige um arquivo dentro da pasta liberada.");
        }

        if (IsSensitivePath(fullPath))
        {
            throw new UnauthorizedAccessException("O arquivo ou pasta é protegido por ser sensível.");
        }

        EnsureReparseFree(root, fullPath);
        return fullPath;
    }

    private static bool IsSameOrWithin(string root, string candidate)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var fullCandidate = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return fullRoot.Equals(fullCandidate, StringComparison.OrdinalIgnoreCase) || IsWithin(fullRoot, fullCandidate);
    }

    public static bool IsWithin(string root, string candidate)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var fullCandidate = Path.GetFullPath(candidate);
        return fullCandidate.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsSensitivePath(string path)
    {
        var segments = path.Split('\\', '/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Any(segment => segment.EndsWith(" ", StringComparison.Ordinal) ||
            segment.EndsWith(".", StringComparison.Ordinal) ||
            segment.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
            segment.Equals(".ssh", StringComparison.OrdinalIgnoreCase) ||
            SensitiveNames.Contains(segment) ||
            segment.StartsWith(".env.", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return SensitiveExtensions.Contains(Path.GetExtension(path));
    }

    public static bool IsReparsePoint(string path)
    {
        return HasReparsePoint(path);
    }

    private static string GetFullPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 1024 || path.Contains('\0'))
        {
            throw new InvalidDataException("Caminho inválido.");
        }

        return Path.GetFullPath(path);
    }

    private static void EnsureReparseFree(string root, string fullPath)
    {
        var current = root;
        if (HasReparsePoint(current))
        {
            throw new UnauthorizedAccessException("Links e reparse points não são permitidos.");
        }

        var relative = Path.GetRelativePath(root, fullPath);
        if (relative == ".")
        {
            return;
        }

        foreach (var segment in relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            current = Path.Combine(current, segment);
            if (HasReparsePoint(current))
            {
                throw new UnauthorizedAccessException("Links e reparse points não são permitidos.");
            }
        }
    }

    private static bool HasReparsePoint(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return false;
        }

        return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
    }
}
