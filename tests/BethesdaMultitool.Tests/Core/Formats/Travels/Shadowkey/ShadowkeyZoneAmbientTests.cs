using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

public sealed class ShadowkeyZoneAmbientTests
{
    private static readonly ShadowkeySoundList Sounds = ShadowkeySoundList.Parse("0 rain.wav\n1 NULL.wav\n2 track.ogg", "zone_sounds.txt");

    [Fact]
    public void KeepsAuthoredRequestsAndTheirUncertainty()
    {
        var script = ShadowkeySimkinScript.ParseText("""
            {
                Init[() {
                    Level.PlayAmbient(2, 12);
                    if(yes) { PlayAmbient(0); }
                    PlayAmbient(which, 60);
                    PlayAmbient(99, 40, once);
                    Other.PlayAmbient(2);
                }]
                Other[() { PlayAmbient(1); }]
            }
            """, "zone.s", false);
        Assert.Equal("track.ogg | Level.PlayAmbient(2, 12) | zone.s:3\n" +
            "rain.wav | PlayAmbient(0) (conditional) | zone.s:4\n" +
            "slot is an expression | PlayAmbient(which, 60) | zone.s:5\n" +
            "slot outside sound list | PlayAmbient(99, 40, once) | zone.s:6\n" +
            "Listed Ogg: track.ogg (slot 2)", ShadowkeyZoneAmbient.Describe(script, "zone.s", Sounds));
    }

    [Theory]
    [InlineData("{ Init[0] Init[(){ PlayAmbient(2); }] }")]
    [InlineData("{ init[(){ PlayAmbient(2); }] }")]
    [InlineData("{ Other[(){ PlayAmbient(2); }] }")]
    public void RequiresTheFirstExactInit(string text)
    {
        var script = ShadowkeySimkinScript.ParseText(text, "zone.s", false);
        Assert.Null(ShadowkeyZoneAmbient.Describe(script, "zone.s", Sounds));
    }

    [Fact]
    public void MissingSoundListStillShowsTheRequest()
    {
        var script = ShadowkeySimkinScript.ParseText("{ Init[(){ PlayAmbient(2); }] }", "zone.s", false);
        Assert.Equal("sound list unavailable | PlayAmbient(2) | zone.s:1", ShadowkeyZoneAmbient.Describe(script, "zone.s", null));
    }

    [Theory]
    [InlineData("self.PlayAmbient(1)", "NULL.wav (empty slot) | self.PlayAmbient(1)")]
    [InlineData("PlayAmbient(-1, 40)", "slot outside sound list | PlayAmbient(-1, 40)")]
    [InlineData("PlayAmbient(which)", "slot is an expression | PlayAmbient(which)")]
    public void ReportsTheListedTracksWhenTheRequestDoesNotIdentifyOne(string call, string expected)
    {
        var script = ShadowkeySimkinScript.ParseText("{ Init[(){ " + call + "; }] }", "zone.s", false);
        var sounds = ShadowkeySoundList.Parse("0 a.ogg\n1 NULL.wav\n2 B.OGG", "zone_sounds.txt");
        Assert.Equal(expected + " | zone.s:1\nListed Ogg: a.ogg (slot 0), B.OGG (slot 2)",
            ShadowkeyZoneAmbient.Describe(script, "zone.s", sounds));
    }

    [Theory]
    [InlineData("PlayAmbient()")]
    [InlineData("PlayAmbient(2, 0, 0, 0)")]
    public void UnsupportedArgumentCountsKeepTheAuthoredCall(string call)
    {
        var script = ShadowkeySimkinScript.ParseText("{ Init[(){ " + call + "; }] }", "zone.s", false);
        Assert.Equal("unsupported argument count | " + call + " | zone.s:1",
            ShadowkeyZoneAmbient.Describe(script, "zone.s", Sounds));
    }
}
