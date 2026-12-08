using Xunit;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     xUnit collection for the CPU sprite tests that set NifSpriteRenderer's static switches (bilinear, bump mapping,
///     textures, wireframe, bump strength) or compare pictures exactly under their defaults. Classes outside one
///     collection run in parallel, so a class that turns bilinear off for its own scope moved other classes' pictures
///     by a code at edge texels.
/// </summary>
[CollectionDefinition(Name)]
public sealed class CpuSpriteRendererStateGroup
{
    public const string Name = "CpuSpriteRendererState";

    private CpuSpriteRendererStateGroup()
    {
    }
}
