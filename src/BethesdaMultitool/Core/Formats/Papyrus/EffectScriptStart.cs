namespace BethesdaMultitool.Core.Formats.Papyrus;

/// <summary>A record that a script property names.</summary>
/// <param name="FormId">The record.</param>
internal sealed record ScriptForm(uint FormId);

/// <summary>What the start of a magic effect's script leaves on the person it starts on.</summary>
/// <param name="Played">The visual effects and effect shaders still playing on the person, in order.</param>
/// <param name="Equipped">The armor it put on, in order.</param>
internal sealed record EffectScriptOutcome(IReadOnlyList<uint> Played, IReadOnlyList<uint> Equipped);

/// <summary>
///     Follows OnEffectStart of a compiled magic effect script to learn what it puts on a person who stands there awake.
///     Only the questions that Skyrim's own scripts ask at this point have an answer: the sex, whether the model is loaded
///     and the record of the person. Every other question is answered with None, which reads as 0 and as false.
/// </summary>
internal sealed class EffectScriptStart
{
    private const string EntryPoint = "OnEffectStart";
    private const int MostSteps = 4000;
    private const int DeepestCall = 8;

    /// <summary>The person, its record and its reference; the scripts use them one for the other.</summary>
    private static readonly object Person = new();

    private static readonly object Self = new();

    private readonly PexObject _script;
    private readonly IReadOnlyDictionary<string, object?> _properties;
    private readonly bool _isFemale;
    private readonly Dictionary<string, object?> _variables = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<uint> _played = [];
    private readonly List<uint> _equipped = [];
    private int _steps;

    private EffectScriptStart(PexObject script, IReadOnlyDictionary<string, object?> properties, bool isFemale)
    {
        _script = script;
        _properties = properties;
        _isFemale = isFemale;
        foreach (var variable in script.Variables)
        {
            _variables[variable.Name.Value] = Literal(variable.DefaultValue);
        }

        foreach (var property in script.Properties)
        {
            if (property.AutoVariableName is { } variable && properties.TryGetValue(property.Name.Value, out var value))
            {
                _variables[variable.Value] = value;
            }
        }
    }

    /// <summary>Follows the start of a script.</summary>
    /// <param name="file">The compiled script.</param>
    /// <param name="properties">
    ///     The values that the magic effect gives to the script's properties: a <see cref="ScriptForm" />, a number as
    ///     <see cref="double" />, a <see cref="bool" />, a <see cref="string" /> or null.
    /// </param>
    /// <param name="isFemale">The sex of the person.</param>
    /// <returns>What stays on the person; nothing for a script without a start.</returns>
    internal static EffectScriptOutcome Follow(PexFile file, IReadOnlyDictionary<string, object?> properties, bool isFemale)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(properties);
        if (file.Objects.Length == 0)
        {
            return new EffectScriptOutcome([], []);
        }

        var start = new EffectScriptStart(file.Objects[0], properties, isFemale);
        start.Call(EntryPoint, [Person, Person], 0);
        return new EffectScriptOutcome(start._played, start._equipped);
    }

    /// <summary>The function as the script starts with it: the one of its first state, or the one outside every state.</summary>
    private PexFunction? Find(string name) => Find(name, _script.AutoStateName.Value) ?? Find(name, string.Empty);

    private PexFunction? Find(string name, string state) => _script.States
        .Where(candidate => string.Equals(candidate.Name.Value, state, StringComparison.OrdinalIgnoreCase))
        .SelectMany(static candidate => candidate.Functions)
        .FirstOrDefault(function => name.Equals(function.Name?.Value, StringComparison.OrdinalIgnoreCase));

    private object? Call(string name, object?[] arguments, int depth)
    {
        if (depth > DeepestCall || Find(name) is not { } function)
        {
            return null;
        }

        var locals = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < function.Parameters.Length; index++)
        {
            locals[function.Parameters[index].Name.Value] = index < arguments.Length ? arguments[index] : null;
        }

        foreach (var local in function.LocalVariables)
        {
            locals[local.Name.Value] = null;
        }

        var frame = new Frame(this, locals, depth);
        var at = 0;
        while (at >= 0 && at < function.Instructions.Length && _steps++ < MostSteps)
        {
            var line = function.Instructions[at];
            if (line.OpCode == PexOpCode.Return)
            {
                return frame.Read(line.Arguments[0]);
            }

            at += frame.Step(line);
        }

        return null;
    }

    private object? Ask(object? target, string method, object?[] arguments, int depth)
    {
        if (ReferenceEquals(target, Self))
        {
            return method.ToUpperInvariant() is "GETTARGETACTOR" or "GETCASTERACTOR"
                ? Person
                : Call(method, arguments, depth + 1);
        }

        if (target is ScriptForm effect)
        {
            if (arguments.Length > 0 && ReferenceEquals(arguments[0], Person))
            {
                PlayOrStop(effect.FormId, method);
            }

            return null;
        }

        return ReferenceEquals(target, Person) ? AskPerson(method, arguments) : null;
    }

    private void PlayOrStop(uint effect, string method)
    {
        if (method.Equals("Play", StringComparison.OrdinalIgnoreCase) && !_played.Contains(effect))
        {
            _played.Add(effect);
        }
        else if (method.Equals("Stop", StringComparison.OrdinalIgnoreCase))
        {
            _played.Remove(effect);
        }
    }

    private object? AskPerson(string method, object?[] arguments)
    {
        var item = arguments.Length > 0 && arguments[0] is ScriptForm form ? form.FormId : 0;
        switch (method.ToUpperInvariant())
        {
            case "EQUIPITEM" when item != 0 && !_equipped.Contains(item):
                _equipped.Add(item);
                return null;
            case "UNEQUIPITEM":
                _equipped.Remove(item);
                return null;
            case "GETSEX":
                return _isFemale ? 1d : 0d;
            case "IS3DLOADED":
                return true;
            case "GETLEVELEDACTORBASE" or "GETACTORBASE" or "GETBASEOBJECT" or "GETACTORREFERENCE":
                return Person;
            default:
                return null;
        }
    }

    private static object? Literal(PexValue value) => value switch
    {
        PexStringValue text => text.String.Value,
        PexIntegerValue number => (double)number.Value,
        PexFloatValue number => (double)number.Value,
        PexBooleanValue flag => flag.Value,
        _ => null
    };

    private static bool Holds(object? value) => value switch
    {
        null => false,
        bool flag => flag,
        double number => !number.Equals(0d),
        string text => text.Length > 0,
        _ => true
    };

    private static double Number(object? value) => value switch
    {
        double number => number,
        true => 1d,
        _ => 0d
    };

    private static bool Same(object? left, object? right)
    {
        if (left is string || right is string)
        {
            return string.Equals(left as string ?? string.Empty, right as string ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        return left is null or bool or double && right is null or bool or double
            ? Number(left).Equals(Number(right))
            : Equals(left, right);
    }

    /// <summary>The variables of one running function.</summary>
    private sealed class Frame(EffectScriptStart owner, Dictionary<string, object?> locals, int depth)
    {
        /// <summary>The value of an operand.</summary>
        internal object? Read(PexValue operand)
        {
            if (operand is not PexIdentifierValue { Identifier.Value: var name })
            {
                return Literal(operand);
            }

            if (locals.TryGetValue(name, out var local))
            {
                return local;
            }

            return name.Equals("self", StringComparison.OrdinalIgnoreCase) ? Self : owner._variables.GetValueOrDefault(name);
        }

        /// <summary>Runs one instruction and returns how far the next one is.</summary>
        internal int Step(PexInstruction line)
        {
            var operands = line.Arguments;
            switch (line.OpCode)
            {
                case PexOpCode.Jump:
                    return Distance(operands[0]);
                case PexOpCode.JumpTrue:
                    return Holds(Read(operands[0])) ? Distance(operands[1]) : 1;
                case PexOpCode.JumpFalse:
                    return Holds(Read(operands[0])) ? 1 : Distance(operands[1]);
                case PexOpCode.CallMethod:
                    Write(operands[2], owner.Ask(Read(operands[1]), Name(operands[0]), [.. line.VariadicArguments.Select(Read)], depth));
                    return 1;
                case PexOpCode.PropertyGet:
                    Write(operands[2], ReferenceEquals(Read(operands[1]), Self)
                        ? owner._properties.GetValueOrDefault(Name(operands[0]))
                        : null);
                    return 1;
                default:
                    Compute(line.OpCode, operands);
                    return 1;
            }
        }

        private static int Distance(PexValue operand) => operand is PexIntegerValue { Value: not 0 and var lines } ? lines : 1;

        private static string Name(PexValue operand) => operand switch
        {
            PexIdentifierValue identifier => identifier.Identifier.Value,
            PexStringValue text => text.String.Value,
            _ => string.Empty
        };

        private void Compute(PexOpCode operation, IReadOnlyList<PexValue> operands)
        {
            if (operation is PexOpCode.Nop or PexOpCode.CallParent or PexOpCode.PropertySet || operands.Count < 2)
            {
                return;
            }

            if (operation == PexOpCode.CallStatic)
            {
                Write(operands[2], null);
                return;
            }

            var first = Read(operands[1]);
            var second = operands.Count > 2 ? Read(operands[2]) : null;
            Write(operands[0], operation switch
            {
                PexOpCode.Assign or PexOpCode.Cast => first,
                PexOpCode.Not => !Holds(first),
                PexOpCode.INegate or PexOpCode.FNegate => -Number(first),
                PexOpCode.IAdd or PexOpCode.FAdd => Number(first) + Number(second),
                PexOpCode.ISubtract or PexOpCode.FSubtract => Number(first) - Number(second),
                PexOpCode.IMultiply or PexOpCode.FMultiply => Number(first) * Number(second),
                PexOpCode.CompareEqual => Same(first, second),
                PexOpCode.CompareLessThan => Number(first) < Number(second),
                PexOpCode.CompareLessThanOrEqual => Number(first) <= Number(second),
                PexOpCode.CompareGreaterThan => Number(first) > Number(second),
                PexOpCode.CompareGreaterThanOrEqual => Number(first) >= Number(second),
                _ => null
            });
        }

        private void Write(PexValue target, object? value)
        {
            if (target is not PexIdentifierValue { Identifier.Value: var name })
            {
                return;
            }

            if (locals.ContainsKey(name))
            {
                locals[name] = value;
            }
            else
            {
                owner._variables[name] = value;
            }
        }
    }
}
