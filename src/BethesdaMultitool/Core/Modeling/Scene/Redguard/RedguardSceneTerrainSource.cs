using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Redguard;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     Owned exact WLD source plus the existing bounded stored-tile parse. Terrain mesh projection remains separate:
///     it needs native positions under the scene frame Q = diag(1, -1, -1), matching textures, source retention and an
///     identity scene placement.
///     The quad diagonal is RG.EXE's own (FUN_003600E5, FUN_00351128): the builder's (cx, cz)-(cx+1, cz+1) split is exact.
/// </summary>
/// <param name="Bytes">Owned original terrain bytes.</param>
/// <param name="Sha256">Original byte hash.</param>
/// <param name="World">Existing WLD parser's stored-tile fields.</param>
internal sealed record RedguardSceneTerrainSource(ReadOnlyMemory<byte> Bytes, string Sha256, RedguardWldFile World)
{
    /// <summary>Reads a borrowed WLD under its fixed source size; unsupported procedural tiles still fail.</summary>
    internal static RedguardSceneTerrainSource Read(Stream stream, string name, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(name);
        var bytes = RedguardSceneBytes.Read(stream, RedguardWldFile.FileLength, token);
        token.ThrowIfCancellationRequested();
        var world = RedguardWldFile.Parse(bytes, name);
        token.ThrowIfCancellationRequested();
        return new RedguardSceneTerrainSource(bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)), world);
    }
}
