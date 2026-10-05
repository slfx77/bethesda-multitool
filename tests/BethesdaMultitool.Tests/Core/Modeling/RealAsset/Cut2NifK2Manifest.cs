namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>The parsed cut-2 slice K2 cover manifest (<see cref="Cut2NifK2CoverManifest.Parse" />).</summary>
/// <param name="Files">Every manifest file, in manifest order.</param>
/// <param name="Skeletons">The skeleton pin of every <c>kf</c> row, by the row's SHA-256.</param>
internal sealed record Cut2NifK2Manifest(
    IReadOnlyList<Cut1aCoverFile> Files,
    IReadOnlyDictionary<string, Cut2NifK2SkeletonPin> Skeletons);
