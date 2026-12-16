using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     Reads a Redguard object's compiled script into instructions. The layout is RG.EXE's interpreter's: one command
///     byte (0 to 30, jump table 0x3464C2), then that command's operands, unaligned and little-endian.
///     <list type="bullet">
///         <item>
///             A call: the function's number (u16), the count of arguments (u8), and five bytes an argument: its type
///             and a value, which may leave the last of the five unused.
///         </item>
///         <item>
///             An object: a byte (0 this object, 1 the player, 2 the camera, 4 a name in the object's string list, 10
///             the object a local variable holds) and an index.
///         </item>
///         <item>
///             An expression: operands joined by operators from left to right, without precedence. A condition:
///             comparisons joined by <c>and</c> or <c>or</c>.
///         </item>
///     </list>
///     A byte the interpreter does not know there, or one that no shipped script has, is refused with its offset: after
///     it the place of the next instruction would be a guess. All 1,664 scripts of the retail game and the 268 of the
///     demo divide into instructions without a byte left over. Layout and traps: docs/formats/reference/redguard.md.
/// </summary>
internal static class RedguardScriptReader
{
    private const int PanicGroupAttribute = 44;

    private static readonly string[] Comparisons = ["=", "<>", "<", ">", "<=", ">="];
    private static readonly string[] Operators = ["", "+", "-", "*", "/", "<<", ">>", "&", "|", "^"];

    // Each takes an animation group's number: at the first argument, or at the three after the line it speaks.
    private static readonly HashSet<string> GroupFirst = new(StringComparer.OrdinalIgnoreCase)
    {
        "PushAnimation", "PushControlAnimation", "PlayAnimation", "WaitAnimFrame", "WaitPlayerAnimFrame"
    };

    private static readonly HashSet<string> GroupAfterLine = new(StringComparer.OrdinalIgnoreCase)
    {
        "rtxAnim", "RTXpAnim"
    };

    // Each looks its first argument up in the item list (RG.EXE 0x5FA19).
    private static readonly HashSet<string> ItemFirst = new(StringComparer.OrdinalIgnoreCase)
    {
        "HaveItem", "AddItem", "DropItem", "SelectItem", "HandItem", "ItemUsed", "PopItem", "DisplayHandItem"
    };

    // For these two, 0 is an empty hand, not item 0 (ITEM.INI's notes).
    private static readonly HashSet<string> HandItems = new(StringComparer.OrdinalIgnoreCase)
    {
        "HandItem", "DisplayHandItem"
    };

    /// <summary>Reads every instruction of a script.</summary>
    /// <param name="code">The object's script.</param>
    /// <param name="strings">The object's string list.</param>
    /// <param name="names">What its numbers stand for.</param>
    /// <returns>The instructions in stored order.</returns>
    /// <exception cref="InvalidDataException">
    ///     An instruction is unknown or runs past the end, or a target is not the start of an instruction.
    /// </exception>
    public static IReadOnlyList<RedguardScriptInstruction> Read(ReadOnlySpan<byte> code, IReadOnlyList<string> strings,
        RedguardScriptNames names)
    {
        ArgumentNullException.ThrowIfNull(strings);
        ArgumentNullException.ThrowIfNull(names);
        var instructions = new List<RedguardScriptInstruction>();
        var cursor = new Cursor(code, strings, names);
        while (cursor.Position < code.Length)
        {
            instructions.Add(cursor.ReadInstruction());
        }

        var starts = instructions.Select(static instruction => instruction.Offset).Append(code.Length).ToHashSet();
        foreach (var instruction in instructions)
        {
            if (instruction.Target is { } target && !starts.Contains(target))
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The script instruction at {instruction.Offset} names {target}, where no instruction starts."));
            }
        }

        return instructions;
    }

    private ref struct Cursor(ReadOnlySpan<byte> code, IReadOnlyList<string> strings, RedguardScriptNames names)
    {
        private readonly ReadOnlySpan<byte> _code = code;
        private readonly IReadOnlyList<string> _strings = strings;
        private readonly RedguardScriptNames _names = names;
        private List<string> _notes = [];

        public int Position { get; private set; }

        public RedguardScriptInstruction ReadInstruction()
        {
            var offset = Position;
            _notes = [];
            var command = Byte();
            var (flow, text) = command switch
            {
                0 or 2 => (RedguardScriptFlow.Next, Call()),
                1 => (RedguardScriptFlow.Next, "@" + Call()),
                3 => (RedguardScriptFlow.If, "if " + Condition()),
                4 => (RedguardScriptFlow.Goto, "goto"),
                5 => (RedguardScriptFlow.End, "end"),
                6 => (RedguardScriptFlow.Next, Flag() + " = " + Expression()),
                10 => (RedguardScriptFlow.Next, Local() + " = " + Expression()),
                11 => (RedguardScriptFlow.Next, Flag() + "++"),
                12 => (RedguardScriptFlow.Next, Flag() + "--"),
                13 => (RedguardScriptFlow.Next, Local() + "++"),
                14 => (RedguardScriptFlow.Next, Local() + "--"),
                15 => (RedguardScriptFlow.Next, Reference() + "++"),
                16 => (RedguardScriptFlow.Next, Reference() + "--"),
                17 => (RedguardScriptFlow.Gosub, "gosub"),
                18 => (RedguardScriptFlow.Return, "return"),
                19 => (RedguardScriptFlow.EndInterrupt, "endint"),
                20 => (RedguardScriptFlow.Next, Reference() + " = " + Expression()),
                // One script has it (SCB_ARML in DRINT): RG.EXE keeps the byte, and what reads it is not known.
                23 => (RedguardScriptFlow.Next, "command23 " + Number(Byte())),
                25 or 26 => (RedguardScriptFlow.Next, ObjectCall(command)),
                27 => (RedguardScriptFlow.Task, "stop"),
                28 => (RedguardScriptFlow.Task, "pause"),
                29 => (RedguardScriptFlow.Task, "resume"),
                30 => (RedguardScriptFlow.OnResult, OnResult()),
                _ => throw Unknown("command", command, offset)
            };
            var target = flow is RedguardScriptFlow.Next or RedguardScriptFlow.Return or RedguardScriptFlow.EndInterrupt
                ? (int?)null
                : Int();
            return new RedguardScriptInstruction(offset, Position, flow, text, _notes, target);
        }

        // Command 25 starts a task on another object (0 waits for it, 1 does not), command 26 calls a function on it.
        private string ObjectCall(byte command)
        {
            var target = Object();
            var kind = Byte();
            if (command == 26 ? kind != 2 : kind > 1)
            {
                throw Unknown("call kind", kind, Position - 1);
            }

            return (kind == 1 ? "@" : string.Empty) + target + "." + Call();
        }

        private string OnResult()
        {
            var result = Name(_names.Results, Byte(), string.Empty);
            var command = Byte();
            return "on " + result + command switch
            {
                4 => " goto",
                17 => " gosub",
                _ => throw Unknown("branch", command, Position - 1)
            };
        }

        private string Call()
        {
            var name = Name(_names.Functions, UShort() - 1, "function", 1);
            var arguments = new string[Byte()];
            int? first = null;
            for (var i = 0; i < arguments.Length; i++)
            {
                var end = Position + 5;
                Require(5);
                var type = Byte();
                if (type == 7)
                {
                    var value = Int();
                    arguments[i] = Literal(name, i, value, first);
                    first = i == 0 ? value : first;
                }
                else
                {
                    arguments[i] = type switch
                    {
                        6 => Flag(),
                        10 => Local(),
                        20 => Reference(),
                        21 => Text(Byte()),
                        22 => "&" + Flag(),
                        _ => throw Unknown("argument type", type, end - 5)
                    };
                }

                Position = end;
            }

            return name + "(" + string.Join(", ", arguments) + ")";
        }

        // A number is four characters that name a line, an attribute, an animation group, or just a number.
        private readonly string Literal(string function, int index, int value, int? first)
        {
            if (LineTag(value) is { } tag)
            {
                if (_names.Texts.TryGetValue(tag, out var line))
                {
                    _notes.Add(line);
                }

                return "'" + tag + "'";
            }

            var setsAttribute = function.Equals("SetAttribute", StringComparison.OrdinalIgnoreCase);
            if (setsAttribute && index == 0)
            {
                return Name(_names.Attributes, value, string.Empty);
            }

            if ((setsAttribute && index == 1 && first == PanicGroupAttribute) ||
                (index == 0 && GroupFirst.Contains(function)) ||
                (index is >= 1 and <= 3 && GroupAfterLine.Contains(function)))
            {
                return Name(_names.Groups, value, string.Empty);
            }

            if (index == 0 && ItemFirst.Contains(function) && (value != 0 || !HandItems.Contains(function)))
            {
                NoteItem(value);
            }

            return Number(value);
        }

        private readonly void NoteItem(int item)
        {
            if (_names.Items.TryGetValue(item, out var name))
            {
                _notes.Add(name);
            }
        }

        private static string? LineTag(int value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            return bytes.ContainsAnyExceptInRange((byte)'!', (byte)'~') || bytes.Contains((byte)'\'')
                ? null
                : Encoding.ASCII.GetString(bytes);
        }

        private string Condition()
        {
            var text = new StringBuilder();
            while (true)
            {
                var left = Operand(true, out _);
                var comparison = Byte();
                if (comparison >= Comparisons.Length)
                {
                    throw Unknown("comparison", comparison, Position - 1);
                }

                var right = Operand(true, out var number);
                if (number is { } item and not 0 && left.EndsWith("ActiveItem()", StringComparison.OrdinalIgnoreCase))
                {
                    NoteItem(item);
                }

                text.Append(left).Append(' ').Append(Comparisons[comparison]).Append(' ').Append(right);
                var join = Byte();
                if (join == 0)
                {
                    return text.ToString();
                }

                text.Append(join switch
                {
                    1 => " and ",
                    2 => " or ",
                    _ => throw Unknown("join", join, Position - 1)
                });
            }
        }

        private string Expression()
        {
            var text = new StringBuilder(Operand(false, out _));
            for (var operation = Byte(); operation != 0; operation = Byte())
            {
                if (operation >= Operators.Length)
                {
                    throw Unknown("operator", operation, Position - 1);
                }

                text.Append(' ').Append(Operators[operation]).Append(' ').Append(Operand(false, out _));
            }

            return text.ToString();
        }

        // In a condition a variable always has a byte for ++ or --, and a call or a number never. In an expression the
        // byte is there only when it says one of the two.
        private string Operand(bool condition, out int? number)
        {
            var type = Byte();
            number = type == 7 ? Int() : null;
            var text = type switch
            {
                2 => Call(),
                6 => Flag(),
                7 => Number(number.GetValueOrDefault()),
                10 => Local(),
                20 => Reference(),
                26 => Object() + "." + Call(),
                _ => throw Unknown("operand", type, Position - 1)
            };
            if (condition)
            {
                return type is 2 or 7 or 26 ? text : text + Step(Byte());
            }

            Require(1);
            return _code[Position] is 10 or 11 ? text + Step(Byte()) : text;
        }

        private readonly string Step(byte value)
        {
            return value switch
            {
                0 => string.Empty,
                10 => "++",
                11 => "--",
                _ => throw Unknown("suffix", value, Position - 1)
            };
        }

        private string Reference()
        {
            var target = Object();
            return target + "." + Name(_names.References, UShort(), "ref");
        }

        private string Object()
        {
            var kind = Byte();
            var index = Byte();
            return kind switch
            {
                0 => "me",
                1 => "player",
                2 => "camera",
                4 => Text(index),
                10 => "local" + Number(index),
                _ => throw Unknown("object kind", kind, Position - 2)
            };
        }

        private readonly string Text(byte index)
        {
            return index < _strings.Count ? "\"" + _strings[index] + "\"" : "string" + Number(index);
        }

        private string Flag() => Name(_names.Flags, UShort(), "flag");

        private string Local() => "local" + Number(Byte());

        private static string Name(IReadOnlyList<string> list, int index, string other, int firstNumber = 0)
        {
            return index >= 0 && index < list.Count ? list[index] : other + Number(index + firstNumber);
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        private byte Byte()
        {
            Require(1);
            return _code[Position++];
        }

        private ushort UShort()
        {
            Require(2);
            var value = BinaryPrimitives.ReadUInt16LittleEndian(_code[Position..]);
            Position += 2;
            return value;
        }

        private int Int()
        {
            Require(4);
            var value = BinaryPrimitives.ReadInt32LittleEndian(_code[Position..]);
            Position += 4;
            return value;
        }

        private readonly void Require(int bytes)
        {
            if (Position + bytes > _code.Length)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The script ends inside the instruction at {Position} of {_code.Length} bytes."));
            }
        }

        private static InvalidDataException Unknown(string what, byte value, int offset)
        {
            return new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"Unknown {what} {value} at {offset} of the script."));
        }
    }
}
