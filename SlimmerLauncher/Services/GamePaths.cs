using System;
using System.IO;

namespace SlimmerLauncher.Services;

/// <summary>Path helpers that keep the shared engine working on both Windows and macOS.</summary>
public static class GamePaths
{
    /// <summary>
    /// Converts a relative game path (written with either slash, as in HoYoverse manifests or this codebase)
    /// to the current OS separator. On macOS a backslash is a legal file-name character, so it must never reach the disk.
    /// </summary>
    public static string Native(string relative) => Native(relative, Path.DirectorySeparatorChar);

    public static string Native(string relative, char separator) =>
        relative.Replace('\\', separator).Replace('/', separator);

    /// <summary>
    /// Finder writes .DS_Store files, and "._name" AppleDouble companions on exFAT/NTFS/SMB volumes.
    /// They match wildcards such as "*AQ70_*.usm" but are not game files.
    /// </summary>
    public static bool IsMacMetadata(string fileName) =>
        fileName.StartsWith("._", StringComparison.Ordinal) ||
        fileName.Equals(".DS_Store", StringComparison.OrdinalIgnoreCase);
}
