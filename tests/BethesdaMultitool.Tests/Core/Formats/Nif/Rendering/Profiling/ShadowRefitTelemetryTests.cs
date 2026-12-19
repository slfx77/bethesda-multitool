using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Profiling;

public sealed class ShadowRefitTelemetryTests
{
    [Fact]
    public void UnpublishedKeysCannotBeMistakenForStreamedContent()
    {
        var cause = ShadowRefitTelemetry.Classify(false, true, true, true, true, true, true);
        Assert.Equal(ShadowRefitCause.Initial | ShadowRefitCause.Forced, cause);
    }

    [Fact]
    public void AThrottledChangeIsNotTheCauseOfAPoseOrVisibilityRefit()
    {
        var cause = ShadowRefitTelemetry.Classify(true, false, true, true, false, true, true);
        Assert.Equal(ShadowRefitCause.Pose | ShadowRefitCause.Visibility, cause);
        Assert.Equal(ShadowRefitCause.None,
            ShadowRefitTelemetry.Classify(true, false, false, false, false, true, false));
    }

    [Fact]
    public void OnlyAReferenceChangeAloneCanCountAsPotentiallyAvoidable()
    {
        var frame = new ShadowRefitTelemetry();
        frame.Record(0, ShadowRefitTelemetry.Classify(true, false, false, false, true, true, false));
        frame.Record(1, ShadowRefitTelemetry.Classify(true, false, false, false, true, true, true));
        frame.Record(2, ShadowRefitTelemetry.Classify(true, false, true, true, true, true, false));
        frame.Record(3, ShadowRefitTelemetry.Classify(true, true, false, false, true, true, false));
        var fields = new Dictionary<string, object?>();
        frame.WriteTo(fields);
        Assert.Equal(15, fields["shadowRefitReferencesMask"]);
        Assert.Equal(1, fields["shadowRefitReferencesOnlyMask"]);
        Assert.Equal(2, fields["shadowRefitTerrainMask"]);
        Assert.Equal(4, fields["shadowRefitPoseMask"]);
        Assert.Equal(4, fields["shadowRefitVisibilityMask"]);
        Assert.Equal(8, fields["shadowRefitForcedMask"]);
        Assert.Equal(0, fields["shadowRefitInitialMask"]);
    }

    [Fact]
    public void AnIdleFrameReplacesAllMasksAndCannotMutateLastFramesTrace()
    {
        var frame = new ShadowRefitTelemetry();
        frame.Record(3, ShadowRefitCause.Initial);
        var previous = new Dictionary<string, object?>();
        frame.WriteTo(previous);
        frame = default;
        var current = new Dictionary<string, object?>();
        frame.WriteTo(current);
        Assert.Equal(8, previous["shadowRefitInitialMask"]);
        Assert.Equal(7, current.Count);
        Assert.All(current.Values, value => Assert.Equal(0, value));
    }
}
