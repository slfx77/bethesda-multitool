using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>The Oblivion speaker picker selects the INFO's declared speaker by itself and never guesses another.</summary>
public sealed class DialogueOblivionSpeakerChoicesTests
{
    /// <summary>The owner's case: the line declares its speaker, who fits the file, so she is selected without a click.</summary>
    [Fact]
    public void DeclaredSpeakerIsSelectedAutomatically()
    {
        var tivela = new DialogueSpeakerOption(0x000034D3, "Tivela Lythandas [000034D3]");
        var choices = new DialogueOblivionSpeakerChoices([tivela], tivela.FormId);

        Assert.Same(tivela, choices.Select(null));
    }

    /// <summary>A fitting explicit choice survives a candidate change; one that no longer fits gives way to the declaration.</summary>
    [Fact]
    public void FittingManualChoiceWinsAndAnUnfittingOneDoesNotSurvive()
    {
        var manual = new DialogueSpeakerOption(1, "Manual");
        var declared = new DialogueSpeakerOption(2, "Declared");

        Assert.Same(manual, new DialogueOblivionSpeakerChoices([manual, declared], declared.FormId).Select(manual.FormId));
        Assert.Same(declared, new DialogueOblivionSpeakerChoices([declared], declared.FormId).Select(manual.FormId));
    }

    /// <summary>Without a declaration a fitting actor waits for a deliberate choice, even when there is only one.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(7u)]
    public void WithoutADeclarationNothingIsSelected(uint? previous)
    {
        var only = new DialogueSpeakerOption(3, "Only");

        Assert.Null(new DialogueOblivionSpeakerChoices([only], null).Select(previous));
        Assert.Null(new DialogueOblivionSpeakerChoices([], null).Select(previous));
    }
}
