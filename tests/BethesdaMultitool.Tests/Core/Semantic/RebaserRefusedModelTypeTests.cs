using System.Runtime.ExceptionServices;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Semantic;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic;

/// <summary>
///     A positional record has no parameterless constructor, so <see cref="RecordCollectionFormIdRebaser" /> shares
///     it. The activator throws for such a type on every call, and a New Vegas load order with its DLC asked more
///     than 34,000 times. The rebaser remembers the refusal per type. Near miss: without that memory every later
///     model of the type throws again and the count below is 3.
///     <see cref="RecordCollectionFormIdRebaserParityTests" /> holds what is copied and shared.
/// </summary>
public sealed class RebaserRefusedModelTypeTests
{
    [Fact]
    public void A_refused_model_type_is_shared_without_asking_the_activator_again()
    {
        // The first model of the type may be the one that teaches the rebaser.
        var first = new ImageSpaceModifierRawSubrecord("DNAM", [1, 2, 3]);
        Assert.Same(first, RecordCollectionFormIdRebaser.RebaseModel(first, ToSlotOne, default));

        // Other tests throw on their own threads; this counts this thread's alone.
        var thread = Environment.CurrentManagedThreadId;
        var thrown = 0;
        void Count(object? sender, FirstChanceExceptionEventArgs e)
        {
            if (Environment.CurrentManagedThreadId == thread)
            {
                thrown++;
            }
        }

        AppDomain.CurrentDomain.FirstChanceException += Count;
        try
        {
            for (var i = 0; i < 3; i++)
            {
                var later = new ImageSpaceModifierRawSubrecord("DNAM", [(byte)i]);
                Assert.Same(later, RecordCollectionFormIdRebaser.RebaseModel(later, ToSlotOne, default));
            }
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= Count;
        }

        Assert.Equal(0, thrown);
    }

    private static uint ToSlotOne(uint id) => id | 0x01000000;
}
