using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Script;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Script;

/// <summary>
///     Fallout 3's own script command table (FO3-IDENTITY R3), generated from Fallout3.exe 1.7.0.4 by
///     tools/extract_fo3_condition_functions.py: 204 console rows (0x0100-0x01CB) and 568 game rows (0x1000-0x1237).
///     Every expected value is a fact read in the executable (verifier C13; the console array D-4, read by the designer
///     and again by the design review), compared here against BMT's New Vegas table, which is the X360 final's.
///     Each fact carries the near miss it rules out: the pre-package route that served Fallout 3 the New Vegas rows.
/// </summary>
public sealed class Fallout3ScriptFunctionTableTests
{
    private static readonly ScriptFunctionSet Fallout3 = ScriptFunctionTables.For(BethesdaGame.Fallout3);
    private static readonly ScriptFunctionSet NewVegas = ScriptFunctionTables.For(BethesdaGame.FalloutNewVegas);

    [Fact]
    public void Fallout3Set_UsesItsOwnRows()
    {
        Assert.Equal(BethesdaGame.Fallout3, Fallout3.Game);
        Assert.Equal(204, Fallout3ScriptFunctionTable.ConsoleCommandCount);
        Assert.Equal(568, Fallout3ScriptFunctionTable.GameCommandCount);
        Assert.Equal(772, Fallout3ScriptFunctionTable.FunctionCount);
        Assert.Equal(237, Fallout3ScriptFunctionTable.ConditionCallbackCount);
        Assert.Equal(772, Fallout3ScriptFunctionTable.Functions.Count);
        Assert.Equal(204, Fallout3ScriptFunctionTable.Functions.Keys.Count(opcode => opcode < 0x1000));

        var addItem = Fallout3.Get(0x1002);
        Assert.NotNull(addItem);
        Assert.Equal("AddItem", addItem.Name);
        Assert.Same(Fallout3ScriptFunctionTable.Functions[0x1002], addItem);
        // Near miss: the route before this package served Fallout 3 the New Vegas definition objects.
        Assert.NotSame(NewVegas.Get(0x1002), addItem);
        Assert.NotSame(ScriptFunctionTable.Get(0x1002), addItem);
    }

    [Fact]
    public void GameDomain_KeepsFnvNamesAndRefusesFnvOnlyOpcodes()
    {
        for (var opcode = 0x1000; opcode <= 0x1237; opcode++)
        {
            var fo3 = Fallout3.Get((ushort)opcode);
            var fnv = NewVegas.Get((ushort)opcode);
            Assert.NotNull(fo3);
            Assert.NotNull(fnv);
            Assert.Equal(fnv.Name, fo3.Name);
            Assert.Equal(fnv.ShortName, fo3.ShortName);
            Assert.Equal(fnv.IsReferenceFunction, fo3.IsReferenceFunction);
            // Every Fallout 3 parameter is New Vegas's at the same position (C13: 0 parameter-type differences).
            Assert.Equal(fnv.Params.Take(fo3.Params.Length).ToArray(), fo3.Params);
        }

        // New Vegas adds opcodes from 0x1238 (BMT's X360-final table holds 56 of the PC binary's 72).
        Assert.Null(Fallout3.Get(0x1238));
        Assert.Null(Fallout3.Get(0x126F));
        Assert.Equal("UnknownFunc_0x1238", Fallout3.GetName(0x1238));
        // Near miss: the New Vegas set names them.
        Assert.Equal("SetReputation", NewVegas.Get(0x1238)?.Name);
        Assert.Equal("IsDLCInstalled", NewVegas.Get(0x126F)?.Name);
        Assert.DoesNotContain(Fallout3ScriptFunctionTable.Functions.Keys, opcode => opcode >= 0x1238);
    }

    [Fact]
    public void GameDomain_ParameterCountsAreFo3s()
    {
        var differing = Enumerable.Range(0x1000, 0x238)
            .Where(opcode => Fallout3.Get((ushort)opcode)!.Params.Length != NewVegas.Get((ushort)opcode)!.Params.Length)
            .ToArray();

        // EnableFastTravel, AddPerk, SetGlobalTimeMultiplier, RemovePerk and HasPerk take one parameter in Fallout 3.
        Assert.Equal(new[] { 0x1111, 0x1176, 0x1186, 0x11A8, 0x11C1 }, differing);
        foreach (var opcode in differing)
        {
            Assert.Single(Fallout3.Get((ushort)opcode)!.Params);
            // Near miss: BMT's New Vegas table (the X360 final's) gives each a second, optional parameter.
            var fnv = NewVegas.Get((ushort)opcode)!;
            Assert.Equal(2, fnv.Params.Length);
            Assert.True(fnv.Params[1].Optional);
        }

        // IsLimbGone has one parameter in both (C13: the FNV PC 1.4 binary's second one is not in BMT's table).
        Assert.Single(Fallout3.Get(0x118E)!.Params);
        Assert.Single(NewVegas.Get(0x118E)!.Params);
    }

    [Fact]
    public void ConsoleDomain_IsShiftedAtSetCameraFov()
    {
        for (var opcode = 0x0100; opcode <= 0x0137; opcode++)
        {
            AssertSameDefinition(NewVegas.Get((ushort)opcode), Fallout3.Get((ushort)opcode));
        }

        var camera = Fallout3.Get(0x0138);
        Assert.NotNull(camera);
        Assert.Equal("SetCameraFOV", camera.Name);
        Assert.Equal("FOV", camera.ShortName);
        Assert.Equal(2, camera.Params.Length);
        Assert.All(camera.Params, parameter =>
        {
            Assert.Equal(ScriptParamType.Float, parameter.Type);
            Assert.True(parameter.Optional);
        });
        // New Vegas moved SetCameraFOV to game opcode 0x1246, so its console 0x0138 is the next command.
        AssertSameDefinition(NewVegas.Get(0x1246), camera);
        Assert.Equal("Verbose", NewVegas.Get(0x0138)?.Name);

        var shifted = 0;
        var sameSlot = 0;
        for (var opcode = 0x0139; opcode <= 0x01CB; opcode++)
        {
            var fo3 = Fallout3.Get((ushort)opcode);
            AssertSameDefinition(NewVegas.Get((ushort)(opcode - 1)), fo3);
            shifted++;
            if (fo3!.Name == NewVegas.Get((ushort)opcode)?.Name)
            {
                sameSlot++;
            }
        }

        Assert.Equal(147, shifted);
        // Near miss: reading Fallout 3's console opcodes through New Vegas's slots names none of the 147 rightly.
        Assert.Equal(0, sameSlot);
        Assert.Null(Fallout3.Get(0x01CC));
        Assert.Equal("ToggleProjectileDebug", NewVegas.Get(0x01CC)?.Name);
        Assert.All(Fallout3ScriptFunctionTable.Functions.Where(pair => pair.Key < 0x1000),
            pair => Assert.False(pair.Value.IsConditionFunction));
    }

    [Fact]
    public void ConditionMap_IsUnchangedAndConsistent()
    {
        var conditions = ConditionFunctionTable.For(BethesdaGame.Fallout3);
        Assert.Equal(237, Fallout3ConditionFunctionTable.ConditionFunctions.Count);
        foreach (var (rawIndex, condition) in Fallout3ConditionFunctionTable.ConditionFunctions)
        {
            Assert.Same(condition, Fallout3.GetConditionFunction(rawIndex));
            Assert.Same(condition, conditions.Get(rawIndex));
            var command = Fallout3ScriptFunctionTable.Functions[(ushort)(0x1000 + rawIndex)];
            AssertSameDefinition(condition, command);
            Assert.True(command.IsConditionFunction);
        }

        Assert.Equal(237, Fallout3ScriptFunctionTable.Functions.Values.Count(definition => definition.IsConditionFunction is true));
        Assert.Equal(535, Fallout3ScriptFunctionTable.Functions.Values.Count(definition => definition.IsConditionFunction is false));

        // Near miss: a generator that copied New Vegas's callback bits would mark these three as conditions.
        foreach (var opcode in new ushort[] { 0x11A4, 0x11A5, 0x11CE })
        {
            Assert.False(Fallout3.Get(opcode)?.IsConditionFunction);
            Assert.True(NewVegas.Get(opcode)?.IsConditionFunction);
            Assert.Null(Fallout3.GetConditionFunction((ushort)(opcode - 0x1000)));
        }
    }

    [Fact]
    public void Decompile_UsesTheGamesConsoleNames()
    {
        // Opcode 0x0139 with an empty payload: Fallout 3's Verbose, New Vegas's ToggleGodMode.
        byte[] bytecode = [0x39, 0x01, 0x00, 0x00];
        var fo3 = Fallout3.Get(0x0139)!;
        var fnv = NewVegas.Get(0x0139)!;

        var fo3Text = Decompile(bytecode, Fallout3);
        var fnvText = Decompile(bytecode, NewVegas);

        Assert.Equal("VERBOSE", fo3.ShortName);
        Assert.Equal("TGM", fnv.ShortName);
        Assert.Equal(fo3.ShortName, fo3Text);
        Assert.Equal(fnv.ShortName, fnvText);
        Assert.NotEqual(fo3Text, fnvText);

        // An FNV-only opcode is unknown to Fallout 3.
        byte[] reputation = [0x38, 0x12, 0x00, 0x00];
        Assert.Equal("UnknownFunc_0x1238", Decompile(reputation, Fallout3));
        Assert.Equal("SetReputation", Decompile(reputation, NewVegas));
    }

    [Fact]
    public void InlineResultScripts_DecodeWithTheRecordsGame()
    {
        // FD-3: INFO and PACK result scripts take the record's game (Fallout 3 its own table; the rest New Vegas's).
        Assert.Equal(BethesdaGame.Fallout3, DialogueResultScriptParser.InlineScriptGame(BethesdaGame.Fallout3));
        Assert.Equal(BethesdaGame.FalloutNewVegas,
            DialogueResultScriptParser.InlineScriptGame(BethesdaGame.FalloutNewVegas));
        Assert.Equal(BethesdaGame.FalloutNewVegas, DialogueResultScriptParser.InlineScriptGame(BethesdaGame.Unknown));
        Assert.Equal(BethesdaGame.FalloutNewVegas, DialogueResultScriptParser.InlineScriptGame(BethesdaGame.Oblivion));

        var fo3 = Assert.Single(DialogueResultScriptParser.BuildResultScripts(
            [ResultBlock()], "TestInfo", 0x3000, _ => null, game: BethesdaGame.Fallout3));
        var defaultGame = Assert.Single(DialogueResultScriptParser.BuildResultScripts(
            [ResultBlock()], "TestInfo", 0x3000, _ => null));
        var fnv = Assert.Single(DialogueResultScriptParser.BuildResultScripts(
            [ResultBlock()], "TestInfo", 0x3000, _ => null, game: BethesdaGame.FalloutNewVegas));

        Assert.False(fo3.IsBigEndianBytecode);
        Assert.Equal("VERBOSE", fo3.DecompiledText?.Trim());
        // Near miss: the default (New Vegas) route names the same bytes ToggleGodMode.
        Assert.Equal("TGM", defaultGame.DecompiledText?.Trim());
        Assert.Equal("TGM", fnv.DecompiledText?.Trim());
    }

    [Fact]
    public void GeneratedTable_PinsRetailOracleAndExtractionContract()
    {
        var generated = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Esm", "Script",
            "Fallout3ScriptFunctionTable.Generated.cs");
        Assert.Contains("Fallout3.exe 1.7.0.4; 16,855,040 bytes", generated, StringComparison.Ordinal);
        Assert.Contains("C3F97C2255FA041A851C17CF372D69AAADD8694E2DC4230BA556001BBFBD2F3E", generated,
            StringComparison.Ordinal);
        Assert.Contains("204 console commands at file offset 0xD0F670 and 568 game commands at 0xD09D88",
            generated, StringComparison.Ordinal);
        Assert.Contains("0x0100 array is inferred from its structure", generated, StringComparison.Ordinal);
        Assert.Contains("not generated by subtracting rows from or copying definitions out of the FNV table",
            generated, StringComparison.Ordinal);
        Assert.Contains("normal builds/runtime have no dependency on it", generated, StringComparison.Ordinal);

        var extractor = SourceContract.ReadSource("tools", "extract_fo3_condition_functions.py");
        Assert.Contains("EXPECTED_CONSOLE_ARRAY_FILE_OFFSET = 0x00D0F670", extractor, StringComparison.Ordinal);
        Assert.Contains("EXPECTED_CONSOLE_COMMAND_COUNT = 204", extractor, StringComparison.Ordinal);
        Assert.Contains("candidates != [EXPECTED_CONSOLE_ARRAY_FILE_OFFSET]", extractor, StringComparison.Ordinal);
        Assert.Contains("EXPECTED_CONSOLE_PARAM_TYPES = frozenset({0, 1, 2, 4, 5, 6, 8, 14, 27})", extractor,
            StringComparison.Ordinal);
        Assert.Contains("validate_function_table(console, console_sentinel, commands, conditions)", extractor,
            StringComparison.Ordinal);
        Assert.Contains("def generate_function_table_csharp(", extractor, StringComparison.Ordinal);
        Assert.Contains("\"--function-output\"", extractor, StringComparison.Ordinal);
    }

    private static DialogueResultScriptParser.DialogueResultScriptBuilder ResultBlock()
    {
        return new DialogueResultScriptParser.DialogueResultScriptBuilder
        {
            CompiledData = [0x39, 0x01, 0x00, 0x00],
            HasSerializedHeader = true,
            ExpectedCompiledSize = 4
        };
    }

    private static string Decompile(byte[] bytecode, ScriptFunctionSet functions)
    {
        var decompiler = new ScriptDecompiler(new List<ScriptVariableInfo>(), new List<uint>(), _ => null,
            false, "Fallout3TableTest", null, functions);
        return decompiler.Decompile(bytecode).Trim();
    }

    private static void AssertSameDefinition(ScriptFunctionDef? expected, ScriptFunctionDef? actual)
    {
        Assert.NotNull(expected);
        Assert.NotNull(actual);
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.ShortName, actual.ShortName);
        Assert.Equal(expected.IsReferenceFunction, actual.IsReferenceFunction);
        Assert.Equal(expected.Params, actual.Params);
    }
}
