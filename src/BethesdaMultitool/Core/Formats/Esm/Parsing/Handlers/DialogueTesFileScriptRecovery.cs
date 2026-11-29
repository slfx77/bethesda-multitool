using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Core.Formats.Esm.Runtime;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

internal static class DialogueTesFileScriptRecovery
{
    private const int HeaderSize = 24;
    private const int MaxRecordDataSize = 65536;

    internal static List<DialogueTesFileMappingSegment> CalibrateSegments(
        IEnumerable<DialogueRecord> dialogues,
        MinidumpInfo? minidumpInfo)
    {
        if (minidumpInfo == null)
        {
            return [];
        }

        var groups = dialogues
            .Where(dialogue => dialogue.RawRecordOffset > 0 && dialogue.TesFileOffset > 0)
            .Select(dialogue =>
            {
                var rawVa = minidumpInfo.FileOffsetToVirtualAddress(dialogue.RawRecordOffset);
                return rawVa.HasValue
                    ? new
                    {
                        Dialogue = dialogue,
                        BaseVirtualAddress = rawVa.Value - dialogue.TesFileOffset
                    }
                    : null;
            })
            .Where(item => item != null)
            .GroupBy(item => item!.BaseVirtualAddress)
            .Select(group => new DialogueTesFileMappingSegment
            {
                BaseVirtualAddress = group.Key,
                MinTesFileOffset = group.Min(item => item!.Dialogue.TesFileOffset),
                MaxTesFileOffset = group.Max(item => item!.Dialogue.TesFileOffset),
                MatchCount = group.Count(),
                ExampleFormId = group.First()!.Dialogue.FormId,
                ExampleRawRecordOffset = group.First()!.Dialogue.RawRecordOffset
            })
            .OrderByDescending(segment => segment.MatchCount)
            .ThenBy(segment => segment.MinTesFileOffset)
            .ToList();

        return groups;
    }

    /// <summary>
    ///     Recovers an INFO's result scripts from the plugin file bytes mapped in a parse's dump: the view of
    ///     <paramref name="context" /> (<see cref="DumpMemoryView.From" />), read as the overload below reads it.
    /// </summary>
    internal static DialogueTesFileScriptRecoveryResult TryRecover(
        RecordParserContext context,
        IReadOnlyList<DialogueTesFileMappingSegment> segments,
        uint tesFileOffset,
        uint expectedFormId,
        string? editorId,
        bool captureRecordBytes = false)
    {
        return TryRecover(DumpMemoryView.From(context), segments, tesFileOffset, expectedFormId, editorId,
            captureRecordBytes);
    }

    /// <summary>
    ///     Recovers an INFO's result scripts from the plugin file bytes mapped in a dump: the INFO's TES-file offset
    ///     through each calibrated segment holding it, the record header there checked (signature, FormID, not
    ///     compressed), its payload (at most 64 KB) parsed. The status says where it stopped.
    /// </summary>
    internal static DialogueTesFileScriptRecoveryResult TryRecover(
        DumpMemoryView view,
        IReadOnlyList<DialogueTesFileMappingSegment> segments,
        uint tesFileOffset,
        uint expectedFormId,
        string? editorId,
        bool captureRecordBytes = false)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (tesFileOffset == 0)
        {
            return new DialogueTesFileScriptRecoveryResult
            {
                Status = DialogueTesFileScriptRecoveryStatus.NoTesFileOffset,
                TesFileOffset = tesFileOffset
            };
        }

        if (view.Accessor == null || view.MinidumpInfo == null)
        {
            return new DialogueTesFileScriptRecoveryResult
            {
                Status = DialogueTesFileScriptRecoveryStatus.UncalibratedBase,
                TesFileOffset = tesFileOffset
            };
        }

        if (segments.Count == 0)
        {
            return new DialogueTesFileScriptRecoveryResult
            {
                Status = DialogueTesFileScriptRecoveryStatus.UncalibratedBase,
                TesFileOffset = tesFileOffset
            };
        }

        var candidateSegments = segments
            .Where(segment => segment.Contains(tesFileOffset))
            .ToList();

        if (candidateSegments.Count == 0)
        {
            return new DialogueTesFileScriptRecoveryResult
            {
                Status = DialogueTesFileScriptRecoveryStatus.MappedPageMissing,
                TesFileOffset = tesFileOffset
            };
        }

        DialogueTesFileScriptRecoveryResult? firstMapped = null;
        DialogueTesFileScriptRecoveryResult? firstInfoMismatch = null;
        var sawMappedCandidate = false;

        foreach (var segment in candidateSegments)
        {
            var targetVa = segment.BaseVirtualAddress + tesFileOffset;
            var mappedDumpOffset = view.MinidumpInfo.VirtualAddressToFileOffset(targetVa);
            if (!mappedDumpOffset.HasValue)
            {
                continue;
            }

            sawMappedCandidate = true;
            var candidate = TryRecoverFromMappedLocation(
                view,
                mappedDumpOffset.Value,
                targetVa,
                segment.BaseVirtualAddress,
                tesFileOffset,
                expectedFormId,
                editorId,
                captureRecordBytes);

            if (candidate.Status is DialogueTesFileScriptRecoveryStatus.Recovered or
                DialogueTesFileScriptRecoveryStatus.NoScriptSubrecords or
                DialogueTesFileScriptRecoveryStatus.CompressedRecord)
            {
                return candidate;
            }

            firstMapped ??= candidate;

            if (candidate.Status == DialogueTesFileScriptRecoveryStatus.FormIdMismatch)
            {
                firstInfoMismatch ??= candidate;
            }
        }

        if (!sawMappedCandidate)
        {
            return new DialogueTesFileScriptRecoveryResult
            {
                Status = DialogueTesFileScriptRecoveryStatus.MappedPageMissing,
                TesFileOffset = tesFileOffset
            };
        }

        return firstInfoMismatch ?? firstMapped ?? new DialogueTesFileScriptRecoveryResult
        {
            Status = DialogueTesFileScriptRecoveryStatus.MappedPageMissing,
            TesFileOffset = tesFileOffset
        };
    }

    private static DialogueTesFileScriptRecoveryResult TryRecoverFromMappedLocation(
        DumpMemoryView view,
        long mappedDumpOffset,
        long targetVa,
        long segmentBaseVirtualAddress,
        uint tesFileOffset,
        uint expectedFormId,
        string? editorId,
        bool captureRecordBytes)
    {
        var memory = new RuntimeMemoryContext(view.Accessor!, view.FileSize, view.MinidumpInfo!);
        var header = memory.ReadBytesAtVa(targetVa, HeaderSize);
        if (header == null)
        {
            return new DialogueTesFileScriptRecoveryResult
            {
                Status = DialogueTesFileScriptRecoveryStatus.HeaderReadFailed,
                TesFileOffset = tesFileOffset, SegmentBaseVirtualAddress = segmentBaseVirtualAddress,
                TargetVirtualAddress = targetVa, MappedDumpOffset = mappedDumpOffset
            };
        }

        var signature = Encoding.ASCII.GetString(header, 0, 4);
        var dataSize = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4));
        var flags = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(8));
        var recordFormId = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(12));

        if (signature != "INFO")
        {
            return new DialogueTesFileScriptRecoveryResult
            {
                Status = DialogueTesFileScriptRecoveryStatus.SignatureMismatch,
                TesFileOffset = tesFileOffset,
                SegmentBaseVirtualAddress = segmentBaseVirtualAddress,
                TargetVirtualAddress = targetVa,
                MappedDumpOffset = mappedDumpOffset,
                Signature = signature,
                RecordFormId = recordFormId,
                RecordFlags = flags,
                RecordDataSize = dataSize,
                HeaderBytes = header
            };
        }

        if (recordFormId != expectedFormId)
        {
            return new DialogueTesFileScriptRecoveryResult
            {
                Status = DialogueTesFileScriptRecoveryStatus.FormIdMismatch,
                TesFileOffset = tesFileOffset,
                SegmentBaseVirtualAddress = segmentBaseVirtualAddress,
                TargetVirtualAddress = targetVa,
                MappedDumpOffset = mappedDumpOffset,
                Signature = signature,
                RecordFormId = recordFormId,
                RecordFlags = flags,
                RecordDataSize = dataSize,
                HeaderBytes = header
            };
        }

        if ((flags & 0x00040000) != 0)
        {
            return new DialogueTesFileScriptRecoveryResult
            {
                Status = DialogueTesFileScriptRecoveryStatus.CompressedRecord,
                TesFileOffset = tesFileOffset,
                SegmentBaseVirtualAddress = segmentBaseVirtualAddress,
                TargetVirtualAddress = targetVa,
                MappedDumpOffset = mappedDumpOffset,
                Signature = signature,
                RecordFormId = recordFormId,
                RecordFlags = flags,
                RecordDataSize = dataSize,
                HeaderBytes = header
            };
        }

        var recordData = dataSize <= MaxRecordDataSize && targetVa <= long.MaxValue - HeaderSize
            ? memory.ReadBytesAtVa(targetVa + HeaderSize, (int)dataSize) : null;
        if (recordData == null)
        {
            return new DialogueTesFileScriptRecoveryResult
            {
                Status = dataSize > MaxRecordDataSize
                    ? DialogueTesFileScriptRecoveryStatus.RecordTooLarge
                    : DialogueTesFileScriptRecoveryStatus.PayloadReadFailed,
                TesFileOffset = tesFileOffset, SegmentBaseVirtualAddress = segmentBaseVirtualAddress,
                TargetVirtualAddress = targetVa, MappedDumpOffset = mappedDumpOffset,
                Signature = signature, RecordFormId = recordFormId, RecordFlags = flags,
                RecordDataSize = dataSize, HeaderBytes = header
            };
        }

        var scripts = DialogueResultScriptParser.ParseResultScriptsFromSubrecords(
            recordData,
            (int)dataSize,
            true,
            editorId,
            expectedFormId,
            view.ResolveFormName,
            true);

        return new DialogueTesFileScriptRecoveryResult
        {
            Status = scripts.Count > 0
                ? DialogueTesFileScriptRecoveryStatus.Recovered
                : DialogueTesFileScriptRecoveryStatus.NoScriptSubrecords,
            TesFileOffset = tesFileOffset,
            SegmentBaseVirtualAddress = segmentBaseVirtualAddress,
            TargetVirtualAddress = targetVa,
            MappedDumpOffset = mappedDumpOffset,
            Signature = signature,
            RecordFormId = recordFormId,
            RecordFlags = flags,
            RecordDataSize = dataSize,
            HeaderBytes = header,
            RecordDataBytes = captureRecordBytes ? recordData : null,
            Scripts = scripts
        };
    }
}
