using PKHeX.Core;
using System.Security.Cryptography;

// Usage: dotnet run --project tests/BeedrillRecordInspector -- <SaveData.bin> [Backup.bin]
// No files are written. No Pokémon records, trainer identifiers, or save bytes are uploaded.
if (args.Length is < 1 or > 2)
{
    Console.Error.WriteLine("Usage: BeedrillRecordInspector <SaveData.bin> [Backup.bin]");
    return 2;
}

// Mirror the Luminescent form-ratio rule without depending on any Android UI code.
static int? RequiredGender(PKM pk)
{
    if (pk.Species == 0 || !PersonalTable.BDSPLUMI.IsPresentInGame(pk.Species, pk.Form))
        return null;
    return PersonalTable.BDSPLUMI.GetFormEntry(pk.Species, pk.Form).Gender switch
    {
        0 => 0, 254 => 1, 255 => 2, _ => null,
    };
}
try
{
    foreach (var path in args)
    {
        var input = File.ReadAllBytes(path);
        var before = SHA256.HashData(input);
        var save = SaveUtil.GetVariantSAV(input) as SAV8BSLuminescent
            ?? throw new InvalidDataException("Not a recognised Luminescent Platinum save.");
        Console.WriteLine($"FILE {Path.GetFileName(path)} | save checksum valid: {save.ChecksumsValid}");
        // Box 2 slots 1-4: the reported normal, working, and crashing Pichu positions.
        for (int slot = 0; slot < 4; slot++)
        {
            var pk = save.GetBoxSlotAtIndex(1, slot);
            if (pk.Species == 0)
            {
                Console.WriteLine($"Box 2 slot {slot + 1}: empty");
                continue;
            }
            Console.WriteLine($"Box 2 slot {slot + 1}: species={pk.Species} form={pk.Form} gender={pk.Gender} " +
                $"form_gender_mismatch={(RequiredGender(pk) is int required && pk.Gender != required)} " +
                $"ability={pk.Ability} ability_slot={pk.AbilityNumber} level={pk.CurrentLevel} " +
                $"egg={pk.IsEgg} shiny={pk.IsShiny} checksum={pk.ChecksumValid} " +
                $"PID={pk.PID:X8} EC={pk.EncryptionConstant:X8} " +
                $"IV={pk.IV_HP},{pk.IV_ATK},{pk.IV_DEF},{pk.IV_SPA},{pk.IV_SPD},{pk.IV_SPE} " +
                $"moves={pk.GetMove(0)},{pk.GetMove(1)},{pk.GetMove(2)},{pk.GetMove(3)}");
        }
        // Scan every PC slot for sex-locked or genderless species/form mismatches.
        // Only report species, form and box location; never names or trainer identifiers.
        int mismatchCount = 0;
        for (int box = 0; box < save.BoxCount; box++)
        for (int slot = 0; slot < save.BoxSlotCount; slot++)
        {
            var pk = save.GetBoxSlotAtIndex(box, slot);
            int? required = RequiredGender(pk);
            if (required is null || pk.Gender == required.Value) continue;
            mismatchCount++;
            string expected = required.Value switch
            {
                0 => "male", 1 => "female", _ => "genderless",
            };
            Console.WriteLine($"GENDER MISMATCH Box {box + 1} slot {slot + 1}: " +
                $"species={pk.Species} form={pk.Form} stored_gender={pk.Gender} required={expected}");
        }
        Console.WriteLine($"All-box gender/form scan: {mismatchCount} mismatch(es) detected.");
        // Compare the two adjacent records without disclosing personal metadata.
        var left = save.GetBoxSlotAtIndex(1, 1);
        var right = save.GetBoxSlotAtIndex(1, 2);
        if (left.Species != 0 && right.Species != 0)
        {
            var a = left.Data.ToArray();
            var b = right.Data.ToArray();
            Console.WriteLine($"Box 2 slots 2 vs 3: byte differences={a.Zip(b).Count(p => p.First != p.Second)}; " +
                $"record sizes={a.Length},{b.Length}");
            // Offsets only: never print raw bytes, names, OT, IDs or whole records.
            Console.WriteLine("Differing record offsets (hex): " +
                string.Join(",", Enumerable.Range(0, Math.Min(a.Length, b.Length))
                    .Where(i => a[i] != b[i]).Select(i => i.ToString("X3"))));
        }
        if (!SHA256.HashData(File.ReadAllBytes(path)).AsSpan().SequenceEqual(before))
            throw new IOException("Source file changed during inspection.");
        Console.WriteLine("Read-only source integrity: PASSED");
    }
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Inspection failed: {ex.GetType().Name}: {ex.Message}");
    return 1;
}
