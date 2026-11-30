using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Exercises extracted production planning functions without starting the capture gate or a native workload.</summary>
public sealed class ClassicCaptureGateScriptTests
{
    private static readonly Lazy<Task<JsonElement>> Results = new(RunHarnessAsync);

    /// <summary>Accepted receipts replay effective framing while retaining their original display and pose arguments.</summary>
    [Theory]
    [InlineData("v1-missing", true)]
    [InlineData("v1-source", false)]
    [InlineData("v2-missing", true)]
    [InlineData("v2-null", true)]
    [InlineData("v2-source", false)]
    [InlineData("v2-policy", true)]
    [InlineData("v3-fill", true)]
    [InlineData("v3-source", false)]
    [InlineData("v3-large-integer", false)]
    [InlineData("v4-fill", true)]
    [InlineData("v4-source", false)]
    public async Task AcceptedReceiptsReplayTheirEffectiveFraming(string name, bool fill)
    {
        var result = (await Results.Value).GetProperty("accepted").GetProperty(name);
        Assert.Equal(fill, result.GetProperty("fill").GetBoolean());
        Assert.False(result.GetProperty("noFog").GetBoolean());
        // T95: a receipt without request.gameLens (every receipt before it) replays without the Game lens.
        Assert.Equal(JsonValueKind.Null, result.GetProperty("gameLens").ValueKind);
        List<string> expected = ["render", "classic-world", result.GetProperty("dataRoot").GetString()!,
            "-e", "shadowkey/level/azra", "-o", "output.png", "--size", "20x8", "--profile", "Shadowkey"];
        if (fill)
        {
            expected.Add("--fill-view");
        }
        expected.AddRange(["--faithful", "--hide-layer", "scene.triggers", "--hide-layer", "scene.path",
            "--pose", "1,-2.5,3,45,-10"]);
        Assert.Equal(expected, result.GetProperty("arguments").EnumerateArray().Select(static value => value.GetString()!));
    }

    /// <summary>Malformed or contradictory receipts cannot silently select the new CLI default.</summary>
    [Theory]
    [InlineData("unknown-schema")]
    [InlineData("missing-policy")]
    [InlineData("missing-preferred")]
    [InlineData("missing-aspect")]
    [InlineData("unknown-policy")]
    [InlineData("policy-case")]
    [InlineData("fill-with-preferred")]
    [InlineData("source-with-null")]
    [InlineData("zero-preferred")]
    [InlineData("negative-preferred")]
    [InlineData("string-preferred")]
    [InlineData("boolean-preferred")]
    [InlineData("nonfinite-preferred")]
    [InlineData("overflow-integer-preferred")]
    [InlineData("array-preferred")]
    [InlineData("array-policy")]
    [InlineData("array-aspect")]
    [InlineData("zero-aspect")]
    [InlineData("string-aspect")]
    [InlineData("overflow-aspect")]
    [InlineData("underflow-aspect")]
    [InlineData("legacy-policy")]
    [InlineData("legacy-contradiction")]
    [InlineData("legacy-negative")]
    [InlineData("legacy-string")]
    [InlineData("legacy-null-policy")]
    [InlineData("legacy-missing-aspect")]
    public async Task MalformedFramingIsRefused(string name) =>
        Assert.True((await Results.Value).GetProperty("refused").GetProperty(name).GetBoolean(), name);

    /// <summary>
    ///     A v4 receipt whose request.distanceFade is off replays --no-fog after --faithful and before the hidden layer sets;
    ///     every other argument is the fog-on receipt's. Control that must fail: a script that ignores the member (the
    ///     v4-fill arguments, without --no-fog).
    /// </summary>
    [Fact]
    public async Task AFogOffReceiptReplaysNoFog()
    {
        var result = (await Results.Value).GetProperty("accepted").GetProperty("v4-off");
        Assert.True(result.GetProperty("noFog").GetBoolean());
        List<string> expected = ["render", "classic-world", result.GetProperty("dataRoot").GetString()!,
            "-e", "shadowkey/level/azra", "-o", "output.png", "--size", "20x8", "--profile", "Shadowkey", "--fill-view",
            "--faithful", "--no-fog", "--hide-layer", "scene.triggers", "--hide-layer", "scene.path",
            "--pose", "1,-2.5,3,45,-10"];
        Assert.Equal(expected, result.GetProperty("arguments").EnumerateArray().Select(static value => value.GetString()!));
    }

    /// <summary>
    ///     A fog-off capture records the faded copy's set among its hidden layer sets (the adapter's default set swapped by
    ///     --no-fog), and the gate replays --no-fog and --hide-layer travels.fog.faded together, which the capture admits
    ///     (the set the fog choice already hides). Control that must fail: the argument list without either.
    /// </summary>
    [Fact]
    public async Task AFogOffReceiptWithItsFogSetReplaysBoth()
    {
        var result = (await Results.Value).GetProperty("accepted").GetProperty("v4-off-fog-set");
        List<string> expected = ["render", "classic-world", result.GetProperty("dataRoot").GetString()!,
            "-e", "shadowkey/level/azra", "-o", "output.png", "--size", "20x8", "--profile", "Shadowkey", "--fill-view",
            "--faithful", "--no-fog", "--hide-layer", "travels.fog.faded", "--pose", "1,-2.5,3,45,-10"];
        Assert.Equal(expected, result.GetProperty("arguments").EnumerateArray().Select(static value => value.GetString()!));
    }

    /// <summary>
    ///     A v4 receipt without request.distanceFade, with an unknown value or with an array, and a v3 receipt that records
    ///     one, are refused before anything is replayed.
    /// </summary>
    /// <param name="name">The malformed receipt's name in the harness.</param>
    [Theory]
    [InlineData("v4-missing-fade")]
    [InlineData("unknown-fade")]
    [InlineData("array-fade")]
    [InlineData("legacy-fade")]
    public async Task MalformedFadeIsRefused(string name) =>
        Assert.True((await Results.Value).GetProperty("fadeRefused").GetProperty(name).GetBoolean(), name);

    /// <summary>
    ///     A v4 receipt that records request.gameLens (T95, a capture under <c>render classic-world --game-lens</c>)
    ///     replays --game-lens with the strength as its shortest round-trip invariant text, after --faithful and before
    ///     the hidden layer sets, under the harness's fr-FR culture; every other argument is the source-framed fog-on
    ///     receipt's, with neither --fill-view nor --no-fog (the CLI refuses both beside the lens). Controls that must
    ///     fail: a script that ignores the member (no --game-lens), one that formats the strength by the current
    ///     culture ("0,5"), and one that rounds it ("0.3" for 0.30000000000000004, which the CLI would parse to another
    ///     double, so the replay's receipt would record another strength and refuse).
    /// </summary>
    /// <param name="name">The lens receipt's name in the harness.</param>
    /// <param name="strength">The --game-lens text the replay must pass.</param>
    [Theory]
    [InlineData("v4-lens", "1")]
    [InlineData("v4-lens-half", "0.5")]
    [InlineData("v4-lens-sum", "0.30000000000000004")]
    public async Task AGameLensReceiptReplaysItsStrength(string name, string strength)
    {
        var result = (await Results.Value).GetProperty("accepted").GetProperty(name);
        Assert.False(result.GetProperty("fill").GetBoolean());
        Assert.False(result.GetProperty("noFog").GetBoolean());
        Assert.Equal(strength, result.GetProperty("gameLens").GetString());
        List<string> expected = ["render", "classic-world", result.GetProperty("dataRoot").GetString()!,
            "-e", "shadowkey/level/azra", "-o", "output.png", "--size", "20x8", "--profile", "Shadowkey",
            "--faithful", "--game-lens", strength, "--hide-layer", "scene.triggers", "--hide-layer", "scene.path",
            "--pose", "1,-2.5,3,45,-10"];
        Assert.Equal(expected, Arguments(result));
    }

    /// <summary>
    ///     A request.gameLens of 0, below 0, above 1 or beyond a double, one written as a string, a boolean, an array
    ///     or null, a v3 receipt that records one, and a lens receipt that records its fog off or none or fill framing
    ///     (render classic-world refuses --game-lens beside --no-fog and beside --fill-view, so no capture records
    ///     them together) are refused before anything is replayed. Control that must fail: the lens receipts of
    ///     <see cref="AGameLensReceiptReplaysItsStrength" /> are read, so the reader refuses by the member's value.
    /// </summary>
    /// <param name="name">The malformed receipt's name in the harness.</param>
    [Theory]
    [InlineData("zero-lens")]
    [InlineData("negative-lens")]
    [InlineData("above-lens")]
    [InlineData("nonfinite-lens")]
    [InlineData("string-lens")]
    [InlineData("boolean-lens")]
    [InlineData("array-lens")]
    [InlineData("null-lens")]
    [InlineData("legacy-lens")]
    [InlineData("fog-off-lens")]
    [InlineData("fade-none-lens")]
    [InlineData("fill-lens")]
    public async Task MalformedGameLensIsRefused(string name) =>
        Assert.True((await Results.Value).GetProperty("lensRefused").GetProperty(name).GetBoolean(), name);

    /// <summary>
    ///     A baseline entry's GameLens (T95) appends --game-lens with its invariant text to the arguments the same
    ///     entry has without it; 0 is no lens, as render classic-world's default, and explicit false NoFog and FillView
    ///     may stand beside a strength. A string, a boolean, an array, a strength outside [0, 1], and a strength beside
    ///     a true NoFog or FillView throw before anything is captured. Controls that must fail: a script that ignores
    ///     the member, one that passes --game-lens 0, and one that takes the string "1" as a number (PowerShell reads
    ///     '1' -eq 1 as true).
    /// </summary>
    [Fact]
    public async Task ABaselineEntryMayAskForTheGameLens()
    {
        var result = await Results.Value;
        var baseline = result.GetProperty("baseline");
        var plain = Arguments(baseline.GetProperty("missing"));
        Assert.DoesNotContain("--game-lens", plain);
        foreach (var (name, strength) in new[] { ("lens", "1"), ("lens-half", "0.5") })
        {
            List<string> expected = [.. plain, "--game-lens", strength];
            Assert.Equal(expected, Arguments(baseline.GetProperty(name)));
        }

        Assert.Equal(plain, Arguments(baseline.GetProperty("lens-zero")));
        foreach (var name in new[] { "string", "boolean", "array", "above", "negative", "with-no-fog",
                     "with-fill-view" })
        {
            Assert.True(result.GetProperty("customLensRefused").GetProperty(name).GetBoolean(), name);
        }
    }

    /// <summary>Custom fill is opt-in, while missing custom settings and built-in entries retain the new CLI default.</summary>
    [Fact]
    public async Task BaselinePlansCarryAnExplicitFillChoice()
    {
        var result = await Results.Value;
        foreach (var name in new[] { "missing", "contain", "built-in" })
        {
            var item = result.GetProperty("baseline").GetProperty(name);
            Assert.False(item.GetProperty("fill").GetBoolean());
            Assert.DoesNotContain("--fill-view", item.GetProperty("arguments").EnumerateArray()
                .Select(static value => value.GetString()));
            Assert.DoesNotContain("--no-fog", item.GetProperty("arguments").EnumerateArray()
                .Select(static value => value.GetString()));
            Assert.DoesNotContain("--game-lens", item.GetProperty("arguments").EnumerateArray()
                .Select(static value => value.GetString()));
        }
        var fill = result.GetProperty("baseline").GetProperty("fill");
        Assert.True(fill.GetProperty("fill").GetBoolean());
        Assert.Contains("--fill-view", fill.GetProperty("arguments").EnumerateArray().Select(static value => value.GetString()));
        Assert.DoesNotContain("--no-fog", fill.GetProperty("arguments").EnumerateArray()
            .Select(static value => value.GetString()));
        // D9: a custom entry's NoFog is opt-in as its FillView is.
        Assert.Contains("--no-fog", result.GetProperty("baseline").GetProperty("no-fog").GetProperty("arguments")
            .EnumerateArray().Select(static value => value.GetString()));
        Assert.True(result.GetProperty("customMalformedRefused").GetBoolean());
        Assert.True(result.GetProperty("customNoFogRefused").GetBoolean());
    }

    /// <summary>The capture arguments the harness recorded for one plan item.</summary>
    /// <param name="item">The item's harness result.</param>
    /// <returns>The arguments, in order.</returns>
    private static List<string> Arguments(JsonElement item) =>
        [.. item.GetProperty("arguments").EnumerateArray().Select(static value => value.GetString()!)];

    /// <summary>Runs one bounded PowerShell batch, importing only named function definitions and the schema constant.</summary>
    private static async Task<JsonElement> RunHarnessAsync()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var script = Path.Combine(SourceContract.RepoRoot, "tools", "scripts", "Invoke-ClassicCaptureGate.ps1")
            .Replace("'", "''", StringComparison.Ordinal);
        var fixtureRoot = directory.Path.Replace("'", "''", StringComparison.Ordinal);
        var harness = $$$$"""
            Set-StrictMode -Version Latest
            $ErrorActionPreference = 'Stop'
            $tokens = $null
            $errors = $null
            $ast = [Management.Automation.Language.Parser]::ParseFile('{{{{script}}}}', [ref]$tokens, [ref]$errors)
            if ($errors.Count -ne 0) { throw ($errors | Out-String) }
            foreach ($name in @('Get-OptionalProperty', 'Format-JsonNumber', 'Get-ReceiptFillView', 'Get-ReceiptNoFog',
                'Test-JsonNumber', 'ConvertTo-GameLensText', 'Get-ReceiptGameLens',
                'Find-GateEntry', 'Resolve-EntryRoot', 'Get-PlanFromAcceptedSet', 'Get-BaselinePlan', 'Get-CaptureArguments')) {
                $definition = $ast.Find({ param($node)
                    $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name
                }, $true)
                if ($null -eq $definition) { throw "Missing production function $name" }
                Invoke-Expression $definition.Extent.Text
            }
            $schemas = $ast.Find({ param($node)
                $node -is [Management.Automation.Language.AssignmentStatementAst] -and
                    $node.Left.Extent.Text -eq '$receiptSchemas'
            }, $true)
            if ($null -eq $schemas) { throw 'Missing production receiptSchemas' }
            Invoke-Expression $schemas.Extent.Text
            $fixtureRoot = '{{{{fixtureRoot}}}}'
            $acceptedRoot = Join-Path $fixtureRoot 'accepted'
            [void][IO.Directory]::CreateDirectory($acceptedRoot)
            $receiptSuffix = '.png.capture.json'
            $gateEntries = @()
            $DataRoot = @{}
            $invariant = [Globalization.CultureInfo]::InvariantCulture
            [Threading.Thread]::CurrentThread.CurrentCulture = [Globalization.CultureInfo]::GetCultureInfo('fr-FR')
            function New-Receipt([string]$schema, [string]$extra, [switch]$AsJson,
                [string]$hidden = '["scene.triggers","scene.path"]') {
                $rootJson = ConvertTo-Json -InputObject $fixtureRoot -Compress
                $json = '{"schema":"' + $schema + '","profile":"Shadowkey","dataRoot":' + $rootJson + ',"installDetected":false,' +
                    '"entry":{"id":"shadowkey/level/azra"},"request":{"width":20,"height":8' + $extra + '},' +
                    '"composition":{"pointSampledTextures":true,"hiddenLayerSets":' + $hidden + '},' +
                    '"camera":{"explicitPose":{"x":1,"y":-2.5,"z":3,"yawDegrees":45,"pitchDegrees":-10}}}'
                if ($AsJson) { return $json }
                return ($json | ConvertFrom-Json)
            }
            $v1 = 'bmt-classic-world-native-capture-v1'
            $v2 = 'bmt-classic-world-native-capture-v2'
            $v3 = 'bmt-classic-world-native-capture-v3'
            $v4 = 'bmt-classic-world-native-capture-v4'
            $valid = [ordered]@{
                'v1-missing' = @($v1, ',"aspectRatio":2.5')
                'v1-source' = @($v1, ',"preferredAspectRatio":1.3333333333333333,"aspectRatio":1.25')
                'v2-missing' = @($v2, ',"aspectRatio":2.5')
                'v2-null' = @($v2, ',"preferredAspectRatio":null,"aspectRatio":2.5')
                'v2-source' = @($v2, ',"preferredAspectRatio":1.3333333333333333,"aspectRatio":1.25')
                'v2-policy' = @($v2, ',"preferredAspectRatio":null,"framingPolicy":"fill","aspectRatio":2.5')
                'v3-fill' = @($v3, ',"preferredAspectRatio":null,"framingPolicy":"fill","aspectRatio":2.5')
                'v3-source' = @($v3, ',"preferredAspectRatio":1.3333333333333333,"framingPolicy":"source-aspect","aspectRatio":1.25')
                'v3-large-integer' = @($v3, ',"preferredAspectRatio":10000000000000000000,"framingPolicy":"source-aspect","aspectRatio":20')
                'v4-fill' = @($v4, ',"preferredAspectRatio":null,"framingPolicy":"fill","aspectRatio":2.5,"distanceFade":"on"')
                'v4-source' = @($v4, ',"preferredAspectRatio":1.3333333333333333,"framingPolicy":"source-aspect","aspectRatio":1.25,"distanceFade":"on"')
                'v4-off' = @($v4, ',"preferredAspectRatio":null,"framingPolicy":"fill","aspectRatio":2.5,"distanceFade":"off"')
                # T95: captures under the Game lens, framed in the game's view with the fog on, as the CLI draws them.
                'v4-lens' = @($v4, ',"preferredAspectRatio":1.3333333333333333,"framingPolicy":"source-aspect","aspectRatio":1.25,"distanceFade":"on","gameLens":1')
                'v4-lens-half' = @($v4, ',"preferredAspectRatio":1.3333333333333333,"framingPolicy":"source-aspect","aspectRatio":1.25,"distanceFade":"on","gameLens":0.5')
                'v4-lens-sum' = @($v4, ',"preferredAspectRatio":1.3333333333333333,"framingPolicy":"source-aspect","aspectRatio":1.25,"distanceFade":"on","gameLens":0.30000000000000004')
            }
            foreach ($entry in $valid.GetEnumerator()) {
                # Keep the numeric spelling, including an integer beyond Int64, in the actual accepted receipt.
                New-Receipt $entry.Value[0] $entry.Value[1] -AsJson |
                    Set-Content -LiteralPath (Join-Path $acceptedRoot ($entry.Key + $receiptSuffix)) -Encoding utf8
            }
            # A fog-off capture records the faded copy's set among its hidden layer sets; the gate replays both.
            New-Receipt $v4 ',"preferredAspectRatio":null,"framingPolicy":"fill","aspectRatio":2.5,"distanceFade":"off"' -AsJson `
                -hidden '["travels.fog.faded"]' |
                Set-Content -LiteralPath (Join-Path $acceptedRoot ('v4-off-fog-set' + $receiptSuffix)) -Encoding utf8
            $accepted = [ordered]@{}
            foreach ($item in Get-PlanFromAcceptedSet) {
                $accepted[$item.Name] = @{ fill = $item.FillView; noFog = $item.NoFog; gameLens = $item.GameLens;
                    dataRoot = $item.DataRoot; arguments = (Get-CaptureArguments $item 'output.png') }
            }
            $invalid = [ordered]@{
                'unknown-schema' = @('bmt-classic-world-native-capture-v99', '')
                'missing-policy' = @($v3, ',"preferredAspectRatio":null,"aspectRatio":2.5')
                'missing-preferred' = @($v3, ',"framingPolicy":"fill","aspectRatio":2.5')
                'missing-aspect' = @($v3, ',"framingPolicy":"fill","preferredAspectRatio":null')
                'unknown-policy' = @($v3, ',"framingPolicy":"crop","preferredAspectRatio":null,"aspectRatio":2.5')
                'policy-case' = @($v3, ',"framingPolicy":"Fill","preferredAspectRatio":null,"aspectRatio":2.5')
                'fill-with-preferred' = @($v3, ',"framingPolicy":"fill","preferredAspectRatio":1,"aspectRatio":1')
                'source-with-null' = @($v3, ',"framingPolicy":"source-aspect","preferredAspectRatio":null,"aspectRatio":1')
                'zero-preferred' = @($v3, ',"framingPolicy":"source-aspect","preferredAspectRatio":0,"aspectRatio":1')
                'negative-preferred' = @($v3, ',"framingPolicy":"source-aspect","preferredAspectRatio":-1,"aspectRatio":1')
                'string-preferred' = @($v3, ',"framingPolicy":"source-aspect","preferredAspectRatio":"1","aspectRatio":1')
                'boolean-preferred' = @($v3, ',"framingPolicy":"source-aspect","preferredAspectRatio":true,"aspectRatio":1')
                'nonfinite-preferred' = @($v3, ',"framingPolicy":"source-aspect","preferredAspectRatio":1e400,"aspectRatio":1')
                'overflow-integer-preferred' = @($v3, (',"framingPolicy":"source-aspect","preferredAspectRatio":1' + ('0' * 400) + ',"aspectRatio":1'))
                'array-preferred' = @($v3, ',"framingPolicy":"source-aspect","preferredAspectRatio":[1],"aspectRatio":1')
                'array-policy' = @($v3, ',"framingPolicy":["fill"],"preferredAspectRatio":null,"aspectRatio":1')
                'array-aspect' = @($v3, ',"framingPolicy":"fill","preferredAspectRatio":null,"aspectRatio":[1]')
                'zero-aspect' = @($v3, ',"framingPolicy":"fill","preferredAspectRatio":null,"aspectRatio":0')
                'string-aspect' = @($v3, ',"framingPolicy":"fill","preferredAspectRatio":null,"aspectRatio":"1"')
                'overflow-aspect' = @($v3, ',"framingPolicy":"fill","preferredAspectRatio":null,"aspectRatio":1e100')
                'underflow-aspect' = @($v3, ',"framingPolicy":"fill","preferredAspectRatio":null,"aspectRatio":1e-100')
                'legacy-policy' = @($v1, ',"framingPolicy":"crop","aspectRatio":2.5')
                'legacy-contradiction' = @($v2, ',"framingPolicy":"fill","preferredAspectRatio":1,"aspectRatio":1')
                'legacy-negative' = @($v2, ',"preferredAspectRatio":-1,"aspectRatio":2.5')
                'legacy-string' = @($v1, ',"preferredAspectRatio":"1","aspectRatio":2.5')
                'legacy-null-policy' = @($v2, ',"framingPolicy":null,"aspectRatio":2.5')
                'legacy-missing-aspect' = @($v1, '')
            }
            $refused = [ordered]@{}
            foreach ($entry in $invalid.GetEnumerator()) {
                try { $null = Get-ReceiptFillView (New-Receipt $entry.Value[0] $entry.Value[1]); $refused[$entry.Key] = $false }
                catch { $refused[$entry.Key] = $true }
            }
            $fadeInvalid = [ordered]@{
                'v4-missing-fade' = @($v4, ',"preferredAspectRatio":null,"framingPolicy":"fill","aspectRatio":2.5')
                'unknown-fade' = @($v4, ',"preferredAspectRatio":null,"framingPolicy":"fill","aspectRatio":2.5,"distanceFade":"dim"')
                'array-fade' = @($v4, ',"preferredAspectRatio":null,"framingPolicy":"fill","aspectRatio":2.5,"distanceFade":["off"]')
                'legacy-fade' = @($v3, ',"preferredAspectRatio":null,"framingPolicy":"fill","aspectRatio":2.5,"distanceFade":"off"')
            }
            $fadeRefused = [ordered]@{}
            foreach ($entry in $fadeInvalid.GetEnumerator()) {
                try { $null = Get-ReceiptNoFog (New-Receipt $entry.Value[0] $entry.Value[1]); $fadeRefused[$entry.Key] = $false }
                catch { $fadeRefused[$entry.Key] = $true }
            }
            # T95: each receipt below has valid framing and fade members; only request.gameLens, or what stands beside it,
            # is wrong.
            $lensSource = ',"preferredAspectRatio":1.3333333333333333,"framingPolicy":"source-aspect","aspectRatio":1.25'
            $lensInvalid = [ordered]@{
                'zero-lens' = @($v4, ($lensSource + ',"distanceFade":"on","gameLens":0'))
                'negative-lens' = @($v4, ($lensSource + ',"distanceFade":"on","gameLens":-0.5'))
                'above-lens' = @($v4, ($lensSource + ',"distanceFade":"on","gameLens":1.5'))
                'nonfinite-lens' = @($v4, ($lensSource + ',"distanceFade":"on","gameLens":1e400'))
                'string-lens' = @($v4, ($lensSource + ',"distanceFade":"on","gameLens":"1"'))
                'boolean-lens' = @($v4, ($lensSource + ',"distanceFade":"on","gameLens":true'))
                'array-lens' = @($v4, ($lensSource + ',"distanceFade":"on","gameLens":[1]'))
                'null-lens' = @($v4, ($lensSource + ',"distanceFade":"on","gameLens":null'))
                'legacy-lens' = @($v3, ($lensSource + ',"gameLens":1'))
                'fog-off-lens' = @($v4, ($lensSource + ',"distanceFade":"off","gameLens":1'))
                'fade-none-lens' = @($v4, ($lensSource + ',"distanceFade":"none","gameLens":1'))
                'fill-lens' = @($v4, ',"preferredAspectRatio":null,"framingPolicy":"fill","aspectRatio":2.5,"distanceFade":"on","gameLens":1')
            }
            $lensRefused = [ordered]@{}
            foreach ($entry in $lensInvalid.GetEnumerator()) {
                try { $null = Get-ReceiptGameLens (New-Receipt $entry.Value[0] $entry.Value[1]); $lensRefused[$entry.Key] = $false }
                catch { $lensRefused[$entry.Key] = $true }
            }
            $EntriesPath = Join-Path $fixtureRoot 'entries.json'
            $Size = '20x8'
            @(@{ Name = 'missing'; Game = 'Shadowkey'; Entry = 'azra'; DataRoot = $fixtureRoot },
                @{ Name = 'contain'; Game = 'Shadowkey'; Entry = 'azra'; DataRoot = $fixtureRoot; FillView = $false },
                @{ Name = 'fill'; Game = 'Shadowkey'; Entry = 'azra'; DataRoot = $fixtureRoot; FillView = $true },
                @{ Name = 'no-fog'; Game = 'Shadowkey'; Entry = 'azra'; DataRoot = $fixtureRoot; NoFog = $true },
                @{ Name = 'lens'; Game = 'Shadowkey'; Entry = 'azra'; DataRoot = $fixtureRoot; GameLens = 1; NoFog = $false;
                    FillView = $false },
                @{ Name = 'lens-half'; Game = 'Shadowkey'; Entry = 'azra'; DataRoot = $fixtureRoot; GameLens = 0.5 },
                @{ Name = 'lens-zero'; Game = 'Shadowkey'; Entry = 'azra'; DataRoot = $fixtureRoot; GameLens = 0 }) |
                ConvertTo-Json | Set-Content -LiteralPath $EntriesPath -Encoding utf8
            $baseline = [ordered]@{}
            foreach ($item in Get-BaselinePlan) {
                $baseline[$item.Name] = @{ fill = $item.FillView; arguments = (Get-CaptureArguments $item 'output.png') }
            }
            # T95: a GameLens the CLI would not take, or one beside the fog or framing choice it refuses, throws.
            $lensEntries = [ordered]@{
                'string' = @{ GameLens = '1' }
                'boolean' = @{ GameLens = $true }
                'array' = @{ GameLens = @(1) }
                'above' = @{ GameLens = 1.5 }
                'negative' = @{ GameLens = -0.5 }
                'with-no-fog' = @{ GameLens = 1; NoFog = $true }
                'with-fill-view' = @{ GameLens = 1; FillView = $true }
            }
            $customLensRefused = [ordered]@{}
            foreach ($bad in $lensEntries.GetEnumerator()) {
                @(@{ Name = 'bad-lens'; Game = 'Shadowkey'; Entry = 'azra'; DataRoot = $fixtureRoot } + $bad.Value) |
                    ConvertTo-Json | Set-Content -LiteralPath $EntriesPath -Encoding utf8
                try { $null = @(Get-BaselinePlan); $customLensRefused[$bad.Key] = $false }
                catch { $customLensRefused[$bad.Key] = $true }
            }
            @(@{ Name = 'bad'; Game = 'Shadowkey'; Entry = 'azra'; DataRoot = $fixtureRoot; FillView = 'false' }) |
                ConvertTo-Json | Set-Content -LiteralPath $EntriesPath -Encoding utf8
            $customMalformedRefused = $false
            try { $null = @(Get-BaselinePlan) } catch { $customMalformedRefused = $true }
            # A string NoFog would read as true ('true' -eq $true); it is refused as a string FillView is.
            @(@{ Name = 'bad-fog'; Game = 'Shadowkey'; Entry = 'azra'; DataRoot = $fixtureRoot; NoFog = 'true' }) |
                ConvertTo-Json | Set-Content -LiteralPath $EntriesPath -Encoding utf8
            $customNoFogRefused = $false
            try { $null = @(Get-BaselinePlan) } catch { $customNoFogRefused = $true }
            $EntriesPath = $null
            $gateEntries = @([pscustomobject]@{ Name = 'built-in'; Game = 'Shadowkey'; Entry = 'azra'; Media = $null })
            $DataRoot = @{ 'built-in' = $fixtureRoot }
            $item = @(Get-BaselinePlan)[0]
            $baseline['built-in'] = @{ fill = $item.FillView; arguments = (Get-CaptureArguments $item 'output.png') }
            @{ accepted = $accepted; refused = $refused; fadeRefused = $fadeRefused; lensRefused = $lensRefused;
                baseline = $baseline; customMalformedRefused = $customMalformedRefused;
                customNoFogRefused = $customNoFogRefused; customLensRefused = $customLensRefused } |
                ConvertTo-Json -Depth 8 -Compress
            """;
        var harnessPath = Path.Combine(directory.Path, "planning.ps1");
        await File.WriteAllTextAsync(harnessPath, harness, new UTF8Encoding(false), TestContext.Current.CancellationToken);
        Process? process;
        try
        {
            process = Process.Start(new ProcessStartInfo
            {
                FileName = "pwsh",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                ArgumentList = { "-NoLogo", "-NoProfile", "-NonInteractive", "-File", harnessPath }
            });
        }
        catch (Win32Exception)
        {
            Assert.SkipWhen(true, "PowerShell 7 is not installed; capture gate planning tests require pwsh.");
            throw;
        }
        Assert.NotNull(process);
        using (process)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            try { await process.WaitForExitAsync(timeout.Token); }
            catch
            {
                if (!process.HasExited)
                {
                    process.Kill(true);
                }
                await process.WaitForExitAsync(CancellationToken.None);
                throw;
            }
            Assert.Equal(0, process.ExitCode);
            Assert.True(string.IsNullOrWhiteSpace(await error), await error);
            using var json = JsonDocument.Parse(await output);
            return json.RootElement.Clone();
        }
    }
}
