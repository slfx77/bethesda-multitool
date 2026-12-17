using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Papyrus;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check of every Papyrus script in the installed Starfield's archives against an
///     independent Python reader (SF-PEX oracle/pexsf.py, December 17, 2026): per script its archive, path, length,
///     objects, guard names, instructions and guard opcodes. A game update can change the pinned hash.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class PexStarfieldRetailTests
{
    /// <summary>
    ///     All 5,708 scripts parse to their last byte and agree with the Python reader line for line: 124 guards,
    ///     210,878 instructions, 294 LockGuards, 326 UnlockGuards, 2 TryLockGuards. Each also lists and decompiles
    ///     with no unsupported opcode, and its source declares every guard.
    /// </summary>
    [Fact]
    public void EveryScriptAgreesWithTheIndependentReader()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Starfield();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Starfield"));
        var data = Path.GetDirectoryName(master!)!;
        var lines = new List<string>();
        var totals = (Guards: 0, Instructions: 0, Lock: 0, Unlock: 0, TryLock: 0);
        var problems = new List<string>();
        foreach (var archive in Directory.EnumerateFiles(data, "*.ba2")
                     .Where(static path => path.EndsWith(".ba2", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(static path => Path.GetFileName(path).ToLowerInvariant(), StringComparer.Ordinal))
        {
            using var reader = ArchiveReader.Open(archive);
            foreach (var (entry, path) in Scripts(reader))
            {
                var bytes = reader.Extract(entry);
                var file = PexParser.Parse(bytes);
                Assert.Equal((PexGameId.Starfield, bytes.Length), (file.Header.GameId, file.BytesConsumed));
                var guards = file.Objects.SelectMany(static obj => obj.Guards).Select(static g => g.Value).ToList();
                var instructions = file.Objects.SelectMany(Functions).SelectMany(static f => f.Instructions).ToList();
                var counts = (Lock: Count(instructions, PexOpCode.LockGuards),
                    Unlock: Count(instructions, PexOpCode.UnlockGuards),
                    TryLock: Count(instructions, PexOpCode.TryLockGuards));
                lines.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{Path.GetFileName(archive)}|{path}|{bytes.Length}|{file.Objects.Length}|" +
                    $"{string.Join(',', guards)}|{instructions.Count}|{counts.Lock}|{counts.Unlock}|{counts.TryLock}"));
                totals = (totals.Guards + guards.Count, totals.Instructions + instructions.Count,
                    totals.Lock + counts.Lock, totals.Unlock + counts.Unlock, totals.TryLock + counts.TryLock);
                var source = PexDecompiler.Decompile(file);
                var listing = PexDisassembler.Disassemble(file);
                if (source.Contains("Unsupported VM opcode", StringComparison.Ordinal) ||
                    guards.Any(guard => !source.Contains("Guard " + guard, StringComparison.Ordinal)) ||
                    listing.Length == 0)
                {
                    problems.Add(path);
                }
            }
        }

        Assert.Empty(problems);
        Assert.Equal(5_708, lines.Count);
        Assert.Equal((124, 210_878, 294, 326, 2), totals);
        var hash = Convert.ToHexStringLower(SHA256.HashData(
            Encoding.UTF8.GetBytes(string.Concat(lines.Select(static line => line + "\n")))));
        Assert.Equal("bd4478ce635de8f4e8cbc5416a0e5d1e2ad43fde2514f9cb264c645420c63145", hash);
    }

    /// <summary>The scripts of one archive in the order pexsf.py takes them: by path, lowercased, ordinal.</summary>
    private static IEnumerable<(ArchiveEntry Entry, string Path)> Scripts(ArchiveHandle reader)
    {
        return reader.ListFiles()
            .Where(static entry => entry.FullPath.EndsWith(".pex", StringComparison.OrdinalIgnoreCase))
            .Select(static entry => (entry, entry.FullPath.Replace('\\', '/').ToLowerInvariant()))
            .OrderBy(static script => script.Item2, StringComparer.Ordinal);
    }

    private static IEnumerable<PexFunction> Functions(PexObject obj)
    {
        return obj.States.SelectMany(static state => state.Functions)
            .Concat(obj.Properties.SelectMany(static property =>
                new[] { property.ReadFunction, property.WriteFunction }.OfType<PexFunction>()));
    }

    private static int Count(List<PexInstruction> instructions, PexOpCode opcode)
    {
        return instructions.Count(instruction => instruction.OpCode == opcode);
    }
}
