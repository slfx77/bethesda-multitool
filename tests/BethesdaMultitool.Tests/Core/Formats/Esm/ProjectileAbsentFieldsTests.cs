using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.CLI.Formatters;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.CLI.Show;
using BethesdaMultitool.Core.Formats.Esm.Export.Csv;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Magic;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     A projectile field the stored PROJ DATA does not hold is absent, never 0.0. The 68-byte DATA (every Fallout 3
///     projectile, some New Vegas PC records) ends at Default Weapon Source: it holds no Rotation X/Y/Z and no Bouncy
///     Mult. The 84-byte DATA holds all four, and a stored 0.0 is a value (the near miss). The records are built here
///     byte by byte and read through the real PROJ handler (<see cref="RecordParser.ParseProjectiles" />); the
///     decision is the stored length, never a game (no game is set on these scans).
/// </summary>
public sealed class ProjectileAbsentFieldsTests
{
    private const uint ProjectileFormId = 0x000043FA;
    private const uint WeaponFormId = 0x0000433C;
    private const string EditorId = "MineFragProjectile";
    private const float Gravity = 1.5f;
    private const float ImpactForce = 2.0f;

    /// <summary>Wide enough that no panel line wraps, so each phrase can be matched whole.</summary>
    private const int WideConsole = 400;

    /// <summary>The four DATA fields the 68-byte layout lacks, by their schema names.</summary>
    private static readonly string[] TailFields =
    [
        "RotationX",
        "RotationY",
        "RotationZ",
        "BouncyMult"
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShortData_HoldsNoRotationAndNoBounce(bool bigEndian)
    {
        var projectile = ParseProjectile(Data(68, bigEndian, 0f, 0f, 0f, 0f), bigEndian);

        Assert.Null(projectile.RotationX);
        Assert.Null(projectile.RotationY);
        Assert.Null(projectile.RotationZ);
        Assert.Null(projectile.BounceMultiplier);

        // Control: the block itself was read.
        Assert.Equal(Gravity, projectile.Gravity);
        Assert.Equal(ImpactForce, projectile.ImpactForce);
        Assert.Equal(WeaponFormId, projectile.DefaultWeaponSource);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LongData_StoringZero_HoldsZero(bool bigEndian)
    {
        // The near miss: an 84-byte DATA that stores 0.0 has the four fields, each 0.0.
        var projectile = ParseProjectile(Data(84, bigEndian, 0f, 0f, 0f, 0f), bigEndian);

        Assert.Equal(0f, projectile.RotationX);
        Assert.Equal(0f, projectile.RotationY);
        Assert.Equal(0f, projectile.RotationZ);
        Assert.Equal(0f, projectile.BounceMultiplier);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LongData_ReadsEachFieldAtItsOffset(bool bigEndian)
    {
        var projectile = ParseProjectile(Data(84, bigEndian, 0.5f, -1.25f, 2.0f, 1.0f), bigEndian);

        Assert.Equal(0.5f, projectile.RotationX);
        Assert.Equal(-1.25f, projectile.RotationY);
        Assert.Equal(2.0f, projectile.RotationZ);
        Assert.Equal(1.0f, projectile.BounceMultiplier);
        Assert.Equal(WeaponFormId, projectile.DefaultWeaponSource);
    }

    [Theory]
    [InlineData(68)]
    [InlineData(84)]
    public void WeaponProjectilePhysics_FollowTheStoredBlock(int length)
    {
        var physics = ParseWeaponProjectilePhysics(Data(length, false, 0f, 0f, 0f, 0f));

        Assert.Equal(length == 84, physics.RotationX.HasValue);
        Assert.Equal(length == 84, physics.RotationY.HasValue);
        Assert.Equal(length == 84, physics.RotationZ.HasValue);
        Assert.Equal(length == 84, physics.BounceMultiplier.HasValue);
        Assert.Equal(ImpactForce, physics.Force);
    }

    [Fact]
    public void Show_ShortData_PrintsNoRotationOrBounceLine()
    {
        var output = RenderShow(ParseProjectile(Data(68, false, 0f, 0f, 0f, 0f), false));

        Assert.Contains("PROJ " + EditorId, output);
        Assert.Contains("Impact Force:", output);
        Assert.DoesNotContain("Rotation", output);
        Assert.DoesNotContain("Bouncy Mult", output);
    }

    [Fact]
    public void Show_LongDataStoringZero_PrintsEachStoredValue()
    {
        var output = RenderShow(ParseProjectile(Data(84, false, 0f, 0f, 0f, 1.0f), false));

        Assert.Contains($"Rotation X:  {0f:F2}", output);
        Assert.Contains($"Rotation Y:  {0f:F2}", output);
        Assert.Contains($"Rotation Z:  {0f:F2}", output);
        Assert.Contains($"Bouncy Mult: {1.0f:F2}", output);
    }

    [Fact]
    public void ProjectilesCsv_KeepsItsShape_WithNoRotationOrBounceColumn()
    {
        var records = new List<ProjectileRecord>
        {
            ParseProjectile(Data(68, false, 0f, 0f, 0f, 0f), false),
            ParseProjectile(Data(84, false, 0.5f, -1.25f, 2.0f, 1.0f), false) with { EditorId = "LongProjectile" }
        };

        var lines = CsvSupplementalWriter.GenerateProjectilesCsv(records)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r'))
            .ToList();

        Assert.Equal(3, lines.Count);
        Assert.DoesNotContain("Rotation", lines[0], StringComparison.Ordinal);
        Assert.DoesNotContain("Bounc", lines[0], StringComparison.Ordinal);
        var columns = lines[0].Split(',').Length;
        Assert.All(lines, line => Assert.Equal(columns, line.Split(',').Length));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Semdiff_ShortAgainstLong_ListsTheFourWithNoValueOnTheShortSide(bool shortFirst)
    {
        var shortData = Data(68, false, 0f, 0f, 0f, 0f);
        var longData = Data(84, false, 0.5f, -1.25f, 2.0f, 1.0f);
        // The comparer sets FirstDifferingOffset to the common prefix length (68 here): with it, a decode that read
        // only the shared 17 fields would add the "(bytes) differ from offset 68" row, which the last assertion
        // refuses.
        var diff = (shortFirst
            ? new SemdiffTypes.FieldDiff("DATA", shortData, longData, null, false, false, "PROJ")
            : new SemdiffTypes.FieldDiff("DATA", longData, shortData, null, false, false, "PROJ"))
            with
        { FirstDifferingOffset = 68 };

        var rows = SemdiffFieldFormatter.BuildFieldRows(diff);

        foreach (var field in TailFields)
        {
            var row = Assert.Single(rows, candidate => candidate.Field == field);
            Assert.False(row.Equal);
            Assert.Null(shortFirst ? row.ValueA : row.ValueB);
            Assert.NotNull(shortFirst ? row.ValueB : row.ValueA);
        }

        Assert.True(Assert.Single(rows, candidate => candidate.Field == "DefaultWeaponSource").Equal);
        Assert.DoesNotContain(rows, candidate => candidate.Field == "(bytes)");
    }

    /// <summary>
    ///     A PROJ DATA of <paramref name="length" /> bytes: Gravity, Impact Force and the Default Weapon Source link
    ///     (stored little-endian on every platform, as the masters store +56..+67), and at +68..+83 the four tail
    ///     floats when the block is 84 bytes long.
    /// </summary>
    private static byte[] Data(int length, bool bigEndian, float rotationX, float rotationY, float rotationZ,
        float bounce)
    {
        var data = new byte[length];
        WriteFloat(data, 4, Gravity, bigEndian);
        WriteFloat(data, 52, ImpactForce, bigEndian);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(64), WeaponFormId);
        if (length == 84)
        {
            WriteFloat(data, 68, rotationX, bigEndian);
            WriteFloat(data, 72, rotationY, bigEndian);
            WriteFloat(data, 76, rotationZ, bigEndian);
            WriteFloat(data, 80, bounce, bigEndian);
        }

        return data;
    }

    private static void WriteFloat(byte[] data, int offset, float value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteSingleBigEndian(data.AsSpan(offset), value);
        }
        else
        {
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset), value);
        }
    }

    private static ProjectileRecord ParseProjectile(byte[] data, bool bigEndian)
    {
        var recordBytes = BuildRecordBytes(ProjectileFormId, "PROJ", bigEndian,
            ("EDID", NullTermString(EditorId)),
            ("DATA", data));
        var mainRecord = new DetectedMainRecord(
            "PROJ", (uint)(recordBytes.Length - 24), 0, ProjectileFormId, 0, bigEndian);

        using var mmf = MemoryMappedFile.CreateNew(null, recordBytes.Length);
        using var accessor = mmf.CreateViewAccessor(0, recordBytes.Length);
        accessor.WriteArray(0, recordBytes, 0, recordBytes.Length);

        var projectiles = new RecordParser(MakeScanResult([mainRecord]), accessor: accessor,
            fileSize: recordBytes.Length).ParseProjectiles();
        return Assert.Single(projectiles);
    }

    /// <summary>A weapon whose DNAM names the projectile, read with it through the full parse.</summary>
    private static ProjectilePhysicsData ParseWeaponProjectilePhysics(byte[] projectileData)
    {
        var dnam = new byte[64];
        BinaryPrimitives.WriteSingleLittleEndian(dnam.AsSpan(4), 1.0f);
        BinaryPrimitives.WriteSingleLittleEndian(dnam.AsSpan(8), 1.0f);
        BinaryPrimitives.WriteUInt32LittleEndian(dnam.AsSpan(36), ProjectileFormId);
        dnam[42] = 1;

        var weaponBytes = BuildRecordBytes(WeaponFormId, "WEAP", false,
            ("EDID", NullTermString("WeapMineFrag")),
            ("DNAM", dnam));
        var projectileBytes = BuildRecordBytes(ProjectileFormId, "PROJ", false,
            ("EDID", NullTermString(EditorId)),
            ("DATA", projectileData));
        var bytes = new byte[weaponBytes.Length + projectileBytes.Length];
        Array.Copy(weaponBytes, 0, bytes, 0, weaponBytes.Length);
        Array.Copy(projectileBytes, 0, bytes, weaponBytes.Length, projectileBytes.Length);

        var mainRecords = new List<DetectedMainRecord>
        {
            new("WEAP", (uint)(weaponBytes.Length - 24), 0, WeaponFormId, 0, false),
            new("PROJ", (uint)(projectileBytes.Length - 24), 0, ProjectileFormId, weaponBytes.Length, false)
        };

        using var mmf = MemoryMappedFile.CreateNew(null, bytes.Length);
        using var accessor = mmf.CreateViewAccessor(0, bytes.Length);
        accessor.WriteArray(0, bytes, 0, bytes.Length);

        var result = new RecordParser(MakeScanResult(mainRecords), accessor: accessor, fileSize: bytes.Length)
            .ParseAll();
        var weapon = Assert.Single(result.Weapons);
        Assert.Equal(ProjectileFormId, weapon.ProjectileFormId);
        Assert.NotNull(weapon.ProjectileData);
        return weapon.ProjectileData;
    }

    private static string RenderShow(ProjectileRecord projectile)
    {
        var records = new RecordCollection { Projectiles = [projectile] };
        var rendered = false;
        var output = CliHelpers.CaptureSpectreOutput(console =>
        {
            console.Profile.Width = WideConsole;
            rendered = new ProjectileShowRenderer().TryShow(records, FormIdResolver.Empty, ProjectileFormId, null,
                new ShowRenderContext(console));
        });

        Assert.True(rendered, "The projectile renderer did not claim the record.");
        return output;
    }
}
