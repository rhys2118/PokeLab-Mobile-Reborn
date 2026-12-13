using System.IO.Compression;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Pidgeotto 14.1: build a disposable emulator-import ZIP using a separately
/// validated SaveData.bin copy and a backup selected by the user.
/// Never writes to SaveFile, overwrites the original, or fabricates a backup.
/// </summary>
public static class PidgeottoEmulatorZip
{
    public const string SaveEntry = "SaveData.bin";
    public const string BackupEntry = "Backup.bin";
    public const int MaxBackupBytes = 32 * 1024 * 1024;
    public const string BrilliantDiamondTitleId = "0100000011D90000";
    public const string ShiningPearlTitleId = "010018E011D92000";

    // Luminescent Platinum is a MOD: its extended save data stays intact,
    // but its emulator import directory MUST use the underlying game's title ID.
    public static string SuggestTitleId(SaveExportNaming.GameProfile game) => game switch
    {
        SaveExportNaming.GameProfile.BrilliantDiamond => BrilliantDiamondTitleId,
        SaveExportNaming.GameProfile.ShiningPearl => ShiningPearlTitleId,
        SaveExportNaming.GameProfile.LuminescentPlatinum => BrilliantDiamondTitleId,
        _ => throw new NotSupportedException("Unknown game title: choose a supported game before creating an emulator import ZIP."),
    };

    private static void ValidateSupportedTitleId(string titleId)
    {
        if (titleId is not (BrilliantDiamondTitleId or ShiningPearlTitleId))
            throw new InvalidDataException("Import ZIP must use the known Brilliant Diamond or Shining Pearl title ID.");
    }


    public static string SuggestedFilename(SaveExportNaming.GameProfile game, DateTime date)
    {
        string gameCode = game switch
        {
            SaveExportNaming.GameProfile.LuminescentPlatinum => "LuminescentPlatinum-2.2F",
            SaveExportNaming.GameProfile.BrilliantDiamond => "OriginalBD",
            SaveExportNaming.GameProfile.ShiningPearl => "OriginalSP",
            _ => throw new NotSupportedException("Cannot prepare an emulator ZIP for an unidentified save."),
        };
        return $"PokeLab-{gameCode}-EmulatorImport-{date:yyyyMMdd-HHmmss}.zip";
    }

    public static void ValidateBackupName(string filename)
    {
        // Files picked from Android need a recognisable backup name. Normalise
        // the archive entry's case but never rename the user's original file.
        if (!string.Equals(filename, BackupEntry, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Please select the matching Backup.bin file from your emulator save.");
    }

    // Existing flat-archive behaviour is retained for manual file import.
    public static byte[] Build(byte[] validatedSaveData, byte[] backupBytes) =>
        BuildWithPrefix(validatedSaveData, backupBytes, string.Empty);

    // For Yuzu/Eden Android "Import saves" the first archive directory is the
    // game's title ID, even when Brilliant Diamond runs Luminescent Platinum.
    public static byte[] BuildTitleIdImport(
        byte[] validatedSaveData, byte[] backupBytes, string titleId)
    {
        ValidateSupportedTitleId(titleId);
        return BuildWithPrefix(validatedSaveData, backupBytes, titleId + "/");
    }

    private static byte[] BuildWithPrefix(byte[] validatedSaveData, byte[] backupBytes, string prefix)
    {
        ArgumentNullException.ThrowIfNull(validatedSaveData);
        ArgumentNullException.ThrowIfNull(backupBytes);
        if (validatedSaveData.Length == 0)
            throw new InvalidDataException("Validated SaveData.bin cannot be empty.");
        if (backupBytes.Length == 0 || backupBytes.Length > MaxBackupBytes)
            throw new InvalidDataException("Backup.bin must be non-empty and no larger than 32 MiB.");

        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, prefix + SaveEntry, validatedSaveData);
            Write(archive, prefix + BackupEntry, backupBytes);
        }

        byte[] zipped = buffer.ToArray();
        VerifyWithPrefix(zipped, validatedSaveData, backupBytes, prefix);
        return zipped;
    }

    /// <summary>
    /// Verify exact root entry names, exactly two entries and byte-for-byte
    /// content. A ZIP passing this test is not automatically game-compatible.
    /// </summary>
    public static void Verify(byte[] zipBytes, byte[] expectedSave, byte[] expectedBackup) =>
        VerifyWithPrefix(zipBytes, expectedSave, expectedBackup, string.Empty);

    public static void VerifyTitleIdImport(
        byte[] zipBytes, byte[] expectedSave, byte[] expectedBackup, string titleId)
    {
        ValidateSupportedTitleId(titleId);
        VerifyWithPrefix(zipBytes, expectedSave, expectedBackup, titleId + "/");
    }

    private static void VerifyWithPrefix(
        byte[] zipBytes, byte[] expectedSave, byte[] expectedBackup, string prefix)
    {
        using var data = new MemoryStream(zipBytes, writable: false);
        using var archive = new ZipArchive(data, ZipArchiveMode.Read);
        if (archive.Entries.Count != 2 ||
            archive.Entries.Count(e => e.FullName == prefix + SaveEntry) != 1 ||
            archive.Entries.Count(e => e.FullName == prefix + BackupEntry) != 1)
            throw new InvalidDataException(
                "Emulator ZIP must contain exactly the matching SaveData.bin and Backup.bin in the selected import directory.");

        Check(archive.GetEntry(prefix + SaveEntry)!, expectedSave);
        Check(archive.GetEntry(prefix + BackupEntry)!, expectedBackup);
    }

    private static void Check(ZipArchiveEntry entry, byte[] expected)
    {
        if (entry.Length != expected.Length)
            throw new InvalidDataException($"ZIP entry {entry.FullName} has the wrong length.");
        using var stream = entry.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        if (!copy.ToArray().AsSpan().SequenceEqual(expected))
            throw new InvalidDataException($"ZIP entry {entry.FullName} failed byte-for-byte verification.");
    }

    private static void Write(ZipArchive archive, string name, byte[] bytes)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var output = entry.Open();
        output.Write(bytes);
    }
}
