using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Export.Scripts;

/// <summary>
///     The scripts of a Morrowind (TES3) plugin for <c>export scripts</c>, Morrowind only. A TES3 load keeps its SCPT
///     records as generic records (<see cref="RecordCollection.GenericRecords" />): the parser never fills
///     <see cref="RecordCollection.Scripts" />, and its decoded fields hold the source text with its trailing NULs
///     stripped. So each SCPT's subrecords are read again from the plugin, at the record's own offset, and the
///     export's <see cref="ScriptRecord" /> is built from the stored bytes:
///     <list type="bullet">
///         <item>
///             <description>
///                 The name is SCHD's first 32 bytes up to the first zero byte (Morrowind.esm, Tribunal.esm and
///                 Bloodmoon.esm: every SCHD is 52 bytes, measured 2026-11-17), read as Windows-1252 with trailing
///                 ASCII white space trimmed. A SCHD shorter than 32 bytes gives no name, and the file is then named
///                 after the record's FormID (the command's missing-editor-id rule).
///             </description>
///         </item>
///         <item>
///             <description>
///                 The source text is SCTX decoded with <see cref="EsmStringUtils.DecodeGameText" />, which maps every
///                 one of the 256 byte values to one character that <see cref="EsmStringUtils.EncodeGameText" />
///                 maps back: the writer's file is the stored bytes, CR LF and bytes above 0x7F included (the
///                 writer drops one trailing NUL and says so in the manifest; no SCTX of the three masters ends in
///                 one). A SCPT without SCTX, or with an empty one, has no source: the writer skips it.
///             </description>
///         </item>
///         <item>
///             <description>
///                 SCDT is the record's compiled data (the manifest's <c>bytecode</c>; nothing decompiles it, so a
///                 script with SCDT and no SCTX is skipped as <c>bytecode-not-decompiled</c>). SCHD's three
///                 variable counts (shorts, longs, floats) are summed into
///                 <see cref="ScriptRecord.VariableCount" /> and its compiled size is
///                 <see cref="ScriptRecord.CompiledSize" />. The SCVR variable names are not listed: the manifest's
///                 <c>variables</c> stays empty. The bytecode's byte order evidence is
///                 <see cref="ScriptBytecodeByteOrderEvidence.NotWalked" />: "little" is the container's order, and
///                 SCDT's layout was not read.
///             </description>
///         </item>
///     </list>
///     <para>
///         The test that a load is Morrowind is the records' TES3 framing (<see cref="RecordCollection.IsTes3" />),
///         never the load's game label alone: a real TES3 plugin loads with its game Unknown today and only that flag
///         set. Each record is checked before it is used: the bytes at its offset must be a SCPT whose SCHD name reads,
///         by the loader's rule (Windows-1252 to the first zero, trailing white space trimmed, as Tes3Cursor reads
///         it), as the record's id. So a load whose offsets are not this file's (a merged load order) fails instead
///         of exporting another file's bytes. A
///         SCPT that also stores a NAME (the loader then takes NAME as its id) is placed by its signature only and
///         keeps the loader's id.
///     </para>
/// </summary>
internal static class Tes3ScriptSource
{
    /// <summary>The script record type.</summary>
    internal const string ScriptRecordType = "SCPT";

    /// <summary>A TES3 record header: signature, data size, a header word, flags.</summary>
    internal const int RecordHeaderLength = 16;

    /// <summary>The fixed width of the script name at the start of SCHD.</summary>
    internal const int ScriptNameLength = 32;

    /// <summary>
    ///     The SCHD of xEdit's layout (Tes3Schema.g.cs SCPT): the name, then five u32 (shorts, longs, floats, compiled
    ///     size, local variable size).
    /// </summary>
    internal const int ScriptHeaderLength = 52;

    /// <summary>The header record of a TES3 plugin.</summary>
    private const string PluginHeaderRecordType = "TES3";

    /// <summary>A bound on one re-read SCPT; the longest SCTX of the three masters is 12,991 bytes.</summary>
    private const int MaxScriptRecordDataLength = 16 * 1024 * 1024;

    /// <summary>A bound on the TES3 header record's data (a 300-byte HEDR, then MAST and DATA pairs).</summary>
    private const int MaxHeaderRecordDataLength = 1024 * 1024;

    /// <summary>The game a TES3-framed load is exported as.</summary>
    internal static BethesdaGame Game => BethesdaGame.Morrowind;

    /// <summary>Whether <paramref name="records" /> is a TES3 (Morrowind) load: its framing, not its label.</summary>
    internal static bool Applies(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return records.IsTes3;
    }

    /// <summary>
    ///     Every SCPT of a single-plugin TES3 load as an export item, in load order, built from the bytes stored in
    ///     <paramref name="pluginPath" /> at each record's offset (see the class remarks).
    /// </summary>
    /// <param name="records">The load of <paramref name="pluginPath" />.</param>
    /// <param name="pluginPath">The plugin the load was read from.</param>
    /// <param name="scripts">The scripts, when every SCPT was read.</param>
    /// <param name="problem">Why reading failed: an unreadable file, or a record not where the load says.</param>
    /// <returns>Whether every SCPT was read.</returns>
    internal static bool TryReadScripts(
        RecordCollection records,
        string pluginPath,
        [NotNullWhen(true)] out IReadOnlyList<ScriptRecord>? scripts,
        [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginPath);

        var result = new List<ScriptRecord>();
        try
        {
            using var stream = new FileStream(
                pluginPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            foreach (var record in records.GenericRecords)
            {
                if (record.RecordType != ScriptRecordType)
                {
                    continue;
                }

                var data = ReadRecordData(stream, record.Offset, ScriptRecordType, MaxScriptRecordDataLength);
                result.Add(ToScript(record, data));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                               or InvalidDataException)
        {
            scripts = null;
            problem = $"Could not read the Morrowind scripts of {Path.GetFileName(pluginPath)}: {exception.Message}";
            return false;
        }

        scripts = result;
        problem = null;
        return true;
    }

    /// <summary>
    ///     <paramref name="source" /> as a Morrowind plugin: the game, a little-endian container (TES3 framing is
    ///     little-endian) and, from the plugin's TES3 header record, the HEDR version and the MAST list. A file whose
    ///     header record cannot be read keeps the version and masters it had (none).
    /// </summary>
    /// <param name="source">The description <see cref="ScriptExportSource.Describe" /> gave for the plugin.</param>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file could not be opened.</exception>
    internal static ScriptExportSource DescribePlugin(ScriptExportSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var described = source with { Game = Game, ContainerEndianness = "little" };
        if (source.IsMemoryDump || !File.Exists(source.Path))
        {
            return described;
        }

        byte[] header;
        using (var stream = new FileStream(
                   source.Path,
                   FileMode.Open,
                   FileAccess.Read,
                   FileShare.ReadWrite | FileShare.Delete))
        {
            try
            {
                header = ReadRecordData(stream, 0, PluginHeaderRecordType, MaxHeaderRecordDataLength);
            }
            catch (InvalidDataException)
            {
                return described;
            }
        }

        float? version = null;
        var masters = new List<string>();
        foreach (var sub in Tes3SubrecordUtils.IterateSubrecords(header, header.Length))
        {
            var span = header.AsSpan(sub.DataOffset, sub.DataLength);
            switch (sub.Signature)
            {
                case "HEDR" when span.Length >= 4 && version is null:
                    version = BinaryPrimitives.ReadSingleLittleEndian(span);
                    break;
                case "MAST":
                    masters.Add(EsmStringUtils.ReadNullTermString(span));
                    break;
            }
        }

        return described with { PluginVersion = version, PluginMasters = masters };
    }

    /// <summary>The export item for one SCPT from its stored subrecords (see the class remarks).</summary>
    /// <param name="record">The loaded generic record.</param>
    /// <param name="data">The record's data as stored (after its 16-byte header).</param>
    /// <exception cref="InvalidDataException">
    ///     The stored SCHD names another script than the load does (checked only when the record has no NAME).
    /// </exception>
    internal static ScriptRecord ToScript(GenericEsmRecord record, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(data);

        byte[]? schd = null;
        byte[]? scdt = null;
        byte[]? sctx = null;
        var hasName = false;
        foreach (var sub in Tes3SubrecordUtils.IterateSubrecords(data, data.Length))
        {
            // The first of each is taken; no SCPT of the three masters repeats one (measured 2026-11-17).
            switch (sub.Signature)
            {
                case "SCHD":
                    schd ??= data.AsSpan(sub.DataOffset, sub.DataLength).ToArray();
                    break;
                case "SCDT":
                    scdt ??= data.AsSpan(sub.DataOffset, sub.DataLength).ToArray();
                    break;
                case "SCTX":
                    sctx ??= data.AsSpan(sub.DataOffset, sub.DataLength).ToArray();
                    break;
                case "NAME":
                    hasName = true;
                    break;
            }
        }

        // A NAME subrecord replaces the SCHD id in the loader (Tes3RecordParser.TryCaptureHeaderField; no SCPT of the
        // five masters has one): the SCHD name is then not the record's id, so it is not compared, and the script
        // keeps the id the loader gave it. The signature check has already placed the record.
        string? name = null;
        if (hasName)
        {
            name = string.IsNullOrEmpty(record.EditorId) ? null : record.EditorId;
        }
        else if (schd is { Length: >= ScriptNameLength })
        {
            var field = schd.AsSpan(0, ScriptNameLength);
            var zero = field.IndexOf((byte)0);
            var nameBytes = zero >= 0 ? field[..zero] : field;
            var loaderId = EsmStringUtils.DecodeGameText(nameBytes).TrimEnd();
            if (loaderId.Length > 0 && !string.Equals(loaderId, record.EditorId, StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    $"the SCPT at offset {record.Offset} is named '{loaderId}' in the file, '{record.EditorId}' in " +
                    "the load; the load's offsets are not this file's.");
            }

            var decoded = EsmStringUtils.DecodeGameText(nameBytes).TrimEnd(' ', '\t', '\r', '\n', '\v', '\f');
            name = decoded.Length > 0 ? decoded : null;
        }

        uint variableCount = 0;
        uint compiledSize = 0;
        if (schd is { Length: >= ScriptHeaderLength })
        {
            var counts = schd.AsSpan(ScriptNameLength);
            variableCount = unchecked(BinaryPrimitives.ReadUInt32LittleEndian(counts)
                                      + BinaryPrimitives.ReadUInt32LittleEndian(counts[4..])
                                      + BinaryPrimitives.ReadUInt32LittleEndian(counts[8..]));
            compiledSize = BinaryPrimitives.ReadUInt32LittleEndian(counts[12..]);
        }

        var compiled = scdt is { Length: > 0 } ? scdt : null;
        return new ScriptRecord
        {
            FormId = record.FormId,
            EditorId = name,
            SourceText = sctx is null ? null : EsmStringUtils.DecodeGameText(sctx),
            CompiledData = compiled,
            CompiledSize = compiledSize,
            VariableCount = variableCount,
            IsCompiled = compiled is not null,
            Offset = record.Offset,
            IsBigEndian = false,
            IsBigEndianBytecode = false,
            // "little" is the container's order; SCDT's own layout was not read, so no walk decided it.
            BytecodeByteOrderEvidence = compiled is null
                ? ScriptBytecodeByteOrderEvidence.NotApplicable
                : ScriptBytecodeByteOrderEvidence.NotWalked
        };
    }

    /// <summary>
    ///     The data of the record at <paramref name="offset" />, after checking its signature and that it fits the
    ///     file and <paramref name="maxLength" />.
    /// </summary>
    /// <exception cref="InvalidDataException">No such record at that offset.</exception>
    private static byte[] ReadRecordData(FileStream stream, long offset, string signature, int maxLength)
    {
        if (offset < 0 || offset > stream.Length - RecordHeaderLength)
        {
            throw new InvalidDataException($"no record header fits at offset {offset}.");
        }

        stream.Position = offset;
        var header = new byte[RecordHeaderLength];
        stream.ReadExactly(header);
        var stored = Encoding.ASCII.GetString(header, 0, 4);
        if (!string.Equals(stored, signature, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"the record at offset {offset} is {stored}, not {signature}.");
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4));
        if (length > (uint)maxLength || offset + RecordHeaderLength + length > stream.Length)
        {
            throw new InvalidDataException(
                $"the {signature} at offset {offset} declares {length} bytes, past its bound.");
        }

        var data = new byte[length];
        stream.ReadExactly(data);
        return data;
    }
}
