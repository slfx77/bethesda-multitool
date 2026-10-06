namespace BethesdaMultitool.Tests.CLI.Commands.Scene;

/// <summary>What a <see cref="FakeSceneReader" /> read does.</summary>
internal enum FakeSceneBehavior
{
    /// <summary>Returns the two-node document.</summary>
    Succeed,

    /// <summary>Throws <see cref="InvalidDataException" />, a corrupt input.</summary>
    Throw,

    /// <summary>Cancels the caller's token and throws <see cref="OperationCanceledException" />.</summary>
    Cancel
}
