using System.Globalization;
using System.IO.Compression;
using System.Text.Json;

namespace WritingIDE.Core.Persistence;

/// <summary>
/// Keeps a project safe when a newer format is about to replace an older one. A project saved in an older format is
/// upgraded in memory when it is opened and nothing on disk changes; the first save writes the new format, and just
/// before it this class zips the project file and the manuscript as they were.
/// </summary>
public static class ProjectMigration {
    public const string BackupFolder = "Backups";

    /// <summary>
    /// The format version of a project file on disk, without loading the project: 0 when the file cannot be read as
    /// one, null when there is no file.
    /// </summary>
    public static int? ReadFormatVersion(string projectFilePath) {
        if (!File.Exists(projectFilePath)) {
            return null;
        }
        try {
            using FileStream stream = File.OpenRead(projectFilePath);
            using JsonDocument document = JsonDocument.Parse(stream);
            // Files from before the version was written are version 2 at the latest; the reader treats them as 2.
            return (document.RootElement.ValueKind == JsonValueKind.Object) && document.RootElement.TryGetProperty("FormatVersion", out JsonElement version)
                && version.TryGetInt32(out int number) ? number : 2;
        }
        catch (JsonException) {
            return 0;
        }
    }

    /// <summary>
    /// Backs the project up when the file on disk is in an older format than this version of WritingIDE writes (or
    /// cannot be read at all). Call it before anything is written. If the backup cannot be made, it throws and the
    /// save must not go ahead.
    /// </summary>
    /// <returns>The path of the backup, or null when none was needed.</returns>
    public static string? BackUpBeforeUpgrade(string projectFilePath) {
        int? version = ReadFormatVersion(projectFilePath);
        if ((version is null) || (version >= ProjectSerializer.CurrentFormatVersion)) {
            return null;
        }
        return BackUp(projectFilePath, $"v{version.Value.ToString(CultureInfo.InvariantCulture)}");
    }

    /// <summary>
    /// Zips the project file and every chapter file under Manuscript/ into Backups/&lt;name&gt;-&lt;label&gt;-&lt;time&gt;.zip
    /// in the project folder. The zip is written under a temporary name first, so a half-written one is never left
    /// looking like a backup.
    /// </summary>
    public static string BackUp(string projectFilePath, string label) {
        string directory = Path.GetDirectoryName(Path.GetFullPath(projectFilePath)) ?? "";
        string folder = Path.Combine(directory, BackupFolder);
        Directory.CreateDirectory(folder);
        string name = Path.GetFileNameWithoutExtension(projectFilePath);
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string target = Path.Combine(folder, $"{name}-{label}-{stamp}.zip");
        int counter = 2;
        while (File.Exists(target)) {
            target = Path.Combine(folder, $"{name}-{label}-{stamp}-{counter++}.zip");
        }
        string temporary = target + ".tmp";
        try {
            using (FileStream stream = new(temporary, FileMode.Create, FileAccess.Write, FileShare.None)) {
                using ZipArchive archive = new(stream, ZipArchiveMode.Create);
                archive.CreateEntryFromFile(projectFilePath, Path.GetFileName(projectFilePath));
                string manuscript = Path.Combine(directory, ProjectSerializer.ManuscriptFolder);
                if (Directory.Exists(manuscript)) {
                    foreach (string file in Directory.EnumerateFiles(manuscript, "*", SearchOption.AllDirectories)) {
                        archive.CreateEntryFromFile(file, Path.GetRelativePath(directory, file).Replace('\\', '/'));
                    }
                }
            }
            File.Move(temporary, target);
        }
        catch {
            if (File.Exists(temporary)) {
                File.Delete(temporary);
            }
            throw;
        }
        return target;
    }
}