// SPDX-License-Identifier: 0BSD
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>States the bytes consumed by one fresh raw-model preparation without retaining their payloads.</summary>
/// <remarks>
/// The browser still prepares on every tile lookup. This digest complements the native texture manifest;
/// it does not replace source discovery with stored stat metadata or create another cache. A conflicting,
/// incomplete or excessive read set cannot admit persistent artwork.
/// </remarks>
internal sealed class NifBrowserPreparationInputs
{
    private readonly Dictionary<(string Kind, string Path, string Source), string?> _inputs = [];
    private bool _complete = true;

    /// <summary>Prevents a partially prepared scene from being treated as a reusable complete input set.</summary>
    internal void Refuse() => _complete = false;

    /// <summary>Records the exact successful read or an optional absence; hashing never rereads the source.</summary>
    internal void AddPayload(string kind, string path, string? source, byte[]? payload) =>
        AddHash(kind, path, source ?? string.Empty,
            payload is null ? null : Convert.ToHexStringLower(SHA256.HashData(payload)));

    /// <summary>Uses the existing actor dependency rules to reject ambiguous, failed or unstated material reads.</summary>
    internal void AddMaterialReads(IReadOnlyList<AssetSelectionReceipt> reads)
    {
        if (reads.Count == 0) return;
        var stated = ActorTileDependencySet.TryCreate([], reads, [], out _);
        if (stated is null) { Refuse(); return; }
        foreach (var input in stated.Items)
            AddHash("material", input.RequestedPath, string.Empty, input.PayloadSha256);
    }

    /// <summary>Returns a bounded canonical digest, or null after any refusal. No source handles escape.</summary>
    internal string? Finish()
    {
        if (!_complete || _inputs.Count == 0) return null;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer, new UTF8Encoding(false, true), leaveOpen: true);
        writer.Write("bmt-nif-preparation/v1;initial-pose-time-zero");
        writer.Write(_inputs.Count);
        foreach (var input in _inputs.OrderBy(x => x.Key.Kind, StringComparer.Ordinal)
                     .ThenBy(x => x.Key.Path, StringComparer.Ordinal).ThenBy(x => x.Key.Source, StringComparer.Ordinal))
        {
            writer.Write(input.Key.Kind);
            writer.Write(input.Key.Path);
            writer.Write(input.Key.Source);
            writer.Write(input.Value is not null);
            if (input.Value is not null) writer.Write(Convert.FromHexString(input.Value));
            writer.Flush();
            hash.AppendData(buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length)));
            buffer.SetLength(0);
            buffer.Position = 0;
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>Repeated reads must agree, and paths/counts remain within the existing dependency bounds.</summary>
    private void AddHash(string kind, string path, string source, string? hash)
    {
        if (!_complete) return;
        if (path.Length > ActorTileDependencySet.MaximumPathLength ||
            source.Length > ActorTileDependencySet.MaximumPathLength)
        { Refuse(); return; }
        var key = (kind, path.Replace('/', '\\').ToLowerInvariant(), source);
        if (_inputs.TryGetValue(key, out var prior))
        {
            if (prior != hash) Refuse();
            return;
        }
        if (_inputs.Count == ActorTileDependencySet.MaximumItems) { Refuse(); return; }
        _inputs.Add(key, hash);
    }
}
