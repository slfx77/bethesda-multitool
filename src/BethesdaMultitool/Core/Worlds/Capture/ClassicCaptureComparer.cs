using System.Globalization;

namespace BethesdaMultitool.Core.Worlds.Capture;

/// <summary>The outcome of comparing a capture with its accepted capture.</summary>
internal enum ClassicCaptureVerdict
{
    /// <summary>Byte-identical, or within the tolerance.</summary>
    Pass,

    /// <summary>Comparable, and beyond the tolerance.</summary>
    Fail,

    /// <summary>Not comparable, not intact, or the control cannot discriminate; nothing is passed.</summary>
    Refused
}

/// <summary>Why a comparison refused to pass anything.</summary>
/// <param name="Category">
///     <c>integrity</c> (a capture is incomplete or does not match its receipt), <c>control</c> (the mirrored control
///     stays within the tolerance), or the <see cref="ClassicCaptureFactKind" /> whose fact differs (<c>entry</c>,
///     <c>inputs</c>, <c>budgets</c>, <c>display</c>, <c>request</c>, <c>adapter</c>, <c>lighting</c>).
/// </param>
/// <param name="Field">The receipt path, prefixed with the side for an integrity refusal.</param>
/// <param name="Expected">The accepted capture's value (integrity: what the receipt recorded).</param>
/// <param name="Actual">The candidate's value (integrity: what was measured; control: its scores).</param>
/// <param name="Reason">One sentence.</param>
internal sealed record ClassicCaptureRefusal(string Category, string Field, string Expected, string Actual, string Reason);

/// <summary>A context leaf whose value differs between the two receipts (reported, never refused).</summary>
/// <param name="Path">The receipt path.</param>
/// <param name="Accepted">The accepted receipt's value, or <see cref="ClassicCaptureComparer.Absent" />.</param>
/// <param name="Candidate">The candidate receipt's value, or <see cref="ClassicCaptureComparer.Absent" />.</param>
internal sealed record ClassicCaptureDifference(string Path, string Accepted, string Candidate);

/// <summary>A scored comparison of a capture with its accepted capture.</summary>
internal sealed class ClassicCaptureComparison
{
    /// <summary>The accepted capture.</summary>
    internal required ClassicCaptureImage Accepted { get; init; }

    /// <summary>The candidate capture.</summary>
    internal required ClassicCaptureImage Candidate { get; init; }

    /// <summary>The tolerance it was scored under.</summary>
    internal required ClassicCaptureTolerance Tolerance { get; init; }

    /// <summary>The verdict.</summary>
    internal required ClassicCaptureVerdict Verdict { get; init; }

    /// <summary>Whether the two images are byte-identical.</summary>
    internal required bool Exact { get; init; }

    /// <summary>Every refusal; empty unless <see cref="Verdict" /> is <see cref="ClassicCaptureVerdict.Refused" />.</summary>
    internal required IReadOnlyList<ClassicCaptureRefusal> Refusals { get; init; }

    /// <summary>The candidate scored against the accepted capture; null when their sizes differ.</summary>
    internal LuminanceDeltaStatistics? Delta { get; init; }

    /// <summary>The bounds <see cref="Delta" /> exceeds.</summary>
    internal IReadOnlyList<string> Exceeded { get; init; } = [];

    /// <summary>The control: the accepted capture scored against its own horizontal mirror.</summary>
    internal required LuminanceDeltaStatistics Control { get; init; }

    /// <summary>The bounds the control exceeds; it must exceed at least one.</summary>
    internal required IReadOnlyList<string> ControlExceeded { get; init; }

    /// <summary>Whether the control exceeds the tolerance, so a chirality regression could not pass.</summary>
    internal bool ControlDiscriminates => ControlExceeded.Count > 0;

    /// <summary>The first <see cref="ClassicCaptureComparer.MaximumContextDifferences" /> context differences.</summary>
    internal required IReadOnlyList<ClassicCaptureDifference> ContextDifferences { get; init; }

    /// <summary>How many context leaves differ in all.</summary>
    internal required int ContextDifferenceCount { get; init; }
}

/// <summary>
///     Scores a classic world capture against its accepted capture: the classic capture parity gate of plan slice B15, with
///     the tolerance owner decision OD-7 allows only where a GPU adapter is in the loop, and the control it requires.
/// </summary>
/// <remarks>
///     <para>
///         Refusals come first and are all reported, not just the first: either capture is incomplete or its file does
///         not match its receipt (<c>integrity</c>); the two receipts differ in a fact (<see cref="ClassicCaptureFact" />:
///         entry, inputs by SHA-256, budgets, display settings, request, adapter); or the control cannot discriminate.
///         The control is computed in image space: the accepted image against its own horizontal mirror, under the same
///         tolerance, must exceed it; otherwise a capture drawn mirror-imaged (a chirality regression) could pass, and the
///         comparer passes nothing. No product switch renders a mirrored scene for it.
///     </para>
///     <para>
///         A comparable pair passes when the images are byte-identical, or when the luma deltas stay within
///         <see cref="ClassicCaptureTolerance" />; otherwise it fails. Context (catalog, document facts, composition counts,
///         camera, appearance) is reported where it differs, to explain a failure, and decides nothing.
///     </para>
/// </remarks>
internal static class ClassicCaptureComparer
{
    /// <summary>The value of a fact or leaf one receipt does not have.</summary>
    internal const string Absent = "(absent)";

    /// <summary>The most context differences listed (all are counted).</summary>
    internal const int MaximumContextDifferences = 200;

    /// <summary>The integrity refusal category.</summary>
    internal const string IntegrityCategory = "integrity";

    /// <summary>The control refusal category.</summary>
    internal const string ControlCategory = "control";

    /// <summary>Compares a candidate capture with an accepted capture.</summary>
    /// <param name="accepted">The accepted capture.</param>
    /// <param name="candidate">The candidate capture.</param>
    /// <param name="tolerance">The tolerance; the gate uses <see cref="ClassicCaptureTolerance.Gate" />.</param>
    /// <returns>The comparison.</returns>
    internal static ClassicCaptureComparison Compare(ClassicCaptureImage accepted, ClassicCaptureImage candidate,
        ClassicCaptureTolerance tolerance)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(tolerance);
        var refusals = new List<ClassicCaptureRefusal>();
        AddIntegrityRefusals(refusals, "accepted", accepted);
        AddIntegrityRefusals(refusals, "candidate", candidate);
        AddFactRefusals(refusals, accepted.Receipt.Facts, candidate.Receipt.Facts);

        var control = LuminanceDelta.CompareWithMirror(accepted.Width, accepted.Height, accepted.Rgba,
            tolerance.ThresholdNumerator);
        var controlExceeded = tolerance.Exceeded(control);
        if (controlExceeded.Count == 0)
        {
            refusals.Add(new ClassicCaptureRefusal(ControlCategory, "control.horizontalMirror",
                "beyond the tolerance", Describe(control),
                "The accepted image against its own horizontal mirror stays within the tolerance, so a mirror-imaged " +
                "(chirality) regression would pass; nothing is passed for this capture."));
        }

        LuminanceDeltaStatistics? delta = null;
        IReadOnlyList<string> exceeded = [];
        var exact = false;
        if (accepted.Width == candidate.Width && accepted.Height == candidate.Height)
        {
            delta = LuminanceDelta.Compare(accepted.Width, accepted.Height, accepted.Rgba, candidate.Rgba,
                tolerance.ThresholdNumerator);
            exceeded = tolerance.Exceeded(delta);
            exact = delta.Identical;
        }
        else
        {
            refusals.Add(new ClassicCaptureRefusal(nameof(ClassicCaptureFactKind.Request).ToLowerInvariant(),
                "output.size", Size(accepted.Width, accepted.Height), Size(candidate.Width, candidate.Height),
                "The images differ in size, so their pixels cannot be compared."));
        }

        var differences = new List<ClassicCaptureDifference>();
        var count = DiffContext(accepted.Receipt.Context, candidate.Receipt.Context, differences);
        return new ClassicCaptureComparison
        {
            Accepted = accepted,
            Candidate = candidate,
            Tolerance = tolerance,
            Verdict = Decide(refusals.Count, exact, exceeded.Count),
            Exact = exact,
            Refusals = refusals.AsReadOnly(),
            Delta = delta,
            Exceeded = exceeded,
            Control = control,
            ControlExceeded = controlExceeded,
            ContextDifferences = differences.AsReadOnly(),
            ContextDifferenceCount = count
        };
    }

    /// <summary>One line describing a scored comparison's statistics.</summary>
    /// <param name="statistics">The statistics.</param>
    /// <returns>Mean, 99th percentile, maximum and the pixels above the threshold.</returns>
    internal static string Describe(LuminanceDeltaStatistics statistics)
    {
        ArgumentNullException.ThrowIfNull(statistics);
        return string.Create(CultureInfo.InvariantCulture,
            $"mean {Number(statistics.Mean)}, p99 {Number(statistics.P99)}, maximum {Number(statistics.Maximum)}, {statistics.PixelsAboveThreshold} of {statistics.Pixels} pixels above {Number(statistics.Threshold)}, {statistics.AlphaDifferingPixels} with another alpha");
    }

    /// <summary>A number for a message: invariant, at most four decimals (every statistic is a multiple of 0.0001).</summary>
    /// <param name="value">The number.</param>
    /// <returns>The text.</returns>
    internal static string Number(double value)
    {
        return value.ToString("0.####", CultureInfo.InvariantCulture);
    }

    /// <summary>The verdict from the refusal count, exactness and the exceeded bounds.</summary>
    /// <param name="refusals">How many refusals there are.</param>
    /// <param name="exact">Whether the images are byte-identical.</param>
    /// <param name="exceeded">How many bounds the delta exceeds.</param>
    /// <returns>The verdict.</returns>
    private static ClassicCaptureVerdict Decide(int refusals, bool exact, int exceeded)
    {
        if (refusals > 0) return ClassicCaptureVerdict.Refused;
        return exact || exceeded == 0 ? ClassicCaptureVerdict.Pass : ClassicCaptureVerdict.Fail;
    }

    /// <summary>Refuses a capture that is incomplete or does not match its receipt.</summary>
    /// <param name="refusals">The refusals to add to.</param>
    /// <param name="side">accepted or candidate.</param>
    /// <param name="image">The capture.</param>
    private static void AddIntegrityRefusals(List<ClassicCaptureRefusal> refusals, string side,
        ClassicCaptureImage image)
    {
        var receipt = image.Receipt;
        if (!string.Equals(receipt.CaptureState, "completed", StringComparison.Ordinal))
            refusals.Add(Integrity(side, "captureState", "completed", receipt.CaptureState,
                "The receipt does not record a completed capture."));
        if (!receipt.NativeDisposalSucceeded)
            refusals.Add(Integrity(side, "nativeDisposalSucceeded", "true", "false",
                "The receipt does not record the native device's retirement."));
        if (!receipt.InputHashesUnchanged)
            refusals.Add(Integrity(side, "inputHashesUnchanged", "true", "false",
                "The receipt does not record its inputs unchanged during the capture."));
        if (!string.Equals(receipt.PngSha256, image.PngSha256, StringComparison.OrdinalIgnoreCase))
            refusals.Add(Integrity(side, "output.pngSha256", receipt.PngSha256, image.PngSha256,
                "The PNG's bytes do not hash to the digest its receipt recorded."));
        if (!string.Equals(receipt.RgbaSha256, image.RgbaSha256, StringComparison.OrdinalIgnoreCase))
            refusals.Add(Integrity(side, "output.rgbaSha256", receipt.RgbaSha256, image.RgbaSha256,
                "The decoded pixels do not hash to the digest its receipt recorded."));
        var recorded = Size(receipt.OutputWidth, receipt.OutputHeight);
        if (receipt.OutputWidth != image.Width || receipt.OutputHeight != image.Height)
            refusals.Add(Integrity(side, "output.size", recorded, Size(image.Width, image.Height),
                "The decoded image is not the size its receipt recorded."));
        if (receipt.OutputWidth != receipt.RequestWidth || receipt.OutputHeight != receipt.RequestHeight)
            refusals.Add(Integrity(side, "request.size", Size(receipt.RequestWidth, receipt.RequestHeight), recorded,
                "The receipt records an output of another size than the request."));
    }

    /// <summary>An integrity refusal.</summary>
    /// <param name="side">accepted or candidate.</param>
    /// <param name="field">The receipt path.</param>
    /// <param name="recorded">What the receipt records or should record.</param>
    /// <param name="measured">What was found.</param>
    /// <param name="reason">One sentence.</param>
    /// <returns>The refusal.</returns>
    private static ClassicCaptureRefusal Integrity(string side, string field, string recorded, string measured,
        string reason)
    {
        return new ClassicCaptureRefusal(IntegrityCategory, side + "." + field, recorded, measured, reason);
    }

    /// <summary>Refuses every fact that differs, or that only one receipt has.</summary>
    /// <param name="refusals">The refusals to add to.</param>
    /// <param name="accepted">The accepted receipt's facts.</param>
    /// <param name="candidate">The candidate receipt's facts.</param>
    private static void AddFactRefusals(List<ClassicCaptureRefusal> refusals,
        IReadOnlyList<ClassicCaptureFact> accepted, IReadOnlyList<ClassicCaptureFact> candidate)
    {
        var candidates = new Dictionary<string, ClassicCaptureFact>(StringComparer.Ordinal);
        foreach (var fact in candidate) candidates.TryAdd(fact.Path, fact);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fact in accepted)
        {
            seen.Add(fact.Path);
            if (!candidates.TryGetValue(fact.Path, out var other))
                refusals.Add(FactRefusal(fact.Kind, fact.Path, fact.Value, Absent));
            else if (!string.Equals(fact.Value, other.Value, StringComparison.Ordinal))
                refusals.Add(FactRefusal(fact.Kind, fact.Path, fact.Value, other.Value));
        }

        foreach (var fact in candidate)
        {
            if (!seen.Contains(fact.Path)) refusals.Add(FactRefusal(fact.Kind, fact.Path, Absent, fact.Value));
        }
    }

    /// <summary>A refusal for a differing fact.</summary>
    /// <param name="kind">What the fact decides.</param>
    /// <param name="path">Its path.</param>
    /// <param name="accepted">The accepted value.</param>
    /// <param name="candidate">The candidate value.</param>
    /// <returns>The refusal.</returns>
    private static ClassicCaptureRefusal FactRefusal(ClassicCaptureFactKind kind, string path, string accepted,
        string candidate)
    {
        var reason = kind switch
        {
            ClassicCaptureFactKind.Entry => "The captures are of different games or entries.",
            ClassicCaptureFactKind.Inputs => "The install inputs differ (path, length or SHA-256).",
            ClassicCaptureFactKind.Budgets => "The capture budgets differ.",
            ClassicCaptureFactKind.Display => "The display settings differ (faithful filtering or hidden layer sets).",
            ClassicCaptureFactKind.Request =>
                "The capture requests differ (size, framing, fog, alpha, display blends, clip policy or explicit pose).",
            ClassicCaptureFactKind.Lighting =>
                "The palette light programs differ (route revision, environment content or the state drawn); a world " +
                "whose lighting changed needs its capture accepted again.",
            _ => "The adapters differ; a new adapter needs its own accepted capture."
        };
        return new ClassicCaptureRefusal(kind.ToString().ToLowerInvariant(), path, accepted, candidate, reason);
    }

    /// <summary>Lists the context leaves whose values differ, in accepted order then candidate-only leaves.</summary>
    /// <param name="accepted">The accepted receipt's context.</param>
    /// <param name="candidate">The candidate receipt's context.</param>
    /// <param name="differences">Receives the first <see cref="MaximumContextDifferences" />.</param>
    /// <returns>How many leaves differ in all.</returns>
    private static int DiffContext(IReadOnlyList<KeyValuePair<string, string>> accepted,
        IReadOnlyList<KeyValuePair<string, string>> candidate, List<ClassicCaptureDifference> differences)
    {
        var candidates = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var leaf in candidate) candidates.TryAdd(leaf.Key, leaf.Value);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var count = 0;
        foreach (var leaf in accepted)
        {
            seen.Add(leaf.Key);
            var value = candidates.GetValueOrDefault(leaf.Key, Absent);
            if (string.Equals(leaf.Value, value, StringComparison.Ordinal)) continue;
            count++;
            if (differences.Count < MaximumContextDifferences)
                differences.Add(new ClassicCaptureDifference(leaf.Key, leaf.Value, value));
        }

        foreach (var leaf in candidate)
        {
            if (seen.Contains(leaf.Key)) continue;
            count++;
            if (differences.Count < MaximumContextDifferences)
                differences.Add(new ClassicCaptureDifference(leaf.Key, Absent, leaf.Value));
        }

        return count;
    }

    /// <summary>A size as WIDTHxHEIGHT.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The text.</returns>
    private static string Size(int width, int height)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{width}x{height}");
    }
}
