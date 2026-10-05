namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The skeleton a <c>kf</c> row of the cut-2 slice K2 cover manifest (<see cref="Cut2NifK2CoverManifest" />) binds
///     to: the nearest ancestor <c>skeleton.nif</c>, including the unsupported 20.0.0.5 boundary, pinned by entry and
///     SHA-256. The skeleton is itself a row of the same manifest, so it resolves through
///     <see cref="Cut1aFixtureResolver" /> like any other row, verified against the same digest.
/// </summary>
/// <param name="Entry">The skeleton's entry in Oblivion's Meshes archive (forward slashes, lower case).</param>
/// <param name="Sha256">The skeleton's pinned lowercase SHA-256.</param>
internal sealed record Cut2NifK2SkeletonPin(string Entry, string Sha256);
