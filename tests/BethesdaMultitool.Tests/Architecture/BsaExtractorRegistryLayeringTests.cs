using System.Reflection;
using System.Reflection.Emit;
using BethesdaMultitool.CLI.Commands.Bsa;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using Xunit;

namespace BethesdaMultitool.Tests.Architecture;

/// <summary>
///     IL guard for the M2.3 repair of the BsaExtractor to FormatRegistry crossing (Phase F P73).
///     <para>
///         The layering gate (<c>multitool-dev layering</c> against the Shared Bethesda policy) is a separate tool that
///         the default suite never runs, so between gate runs nothing else would stop the format-tier extractor from
///         naming the dispatch-tier registry again. This scan walks the IL of <see cref="BsaExtractor" /> and of every
///         type nested in it (async state machines, lambda closures) and fails on any method, field or type token that
///         resolves to <see cref="FormatRegistry" /> or a type nested in it.
///     </para>
/// </summary>
public sealed class BsaExtractorRegistryLayeringTests
{
    private const BindingFlags DeclaredMembers = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
                                                 BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OperandType> OperandTypes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(OpCode))
        .Select(field => (OpCode)field.GetValue(null)!)
        .GroupBy(opCode => opCode.Value)
        .ToDictionary(group => group.Key, group => group.First().OperandType);

    [Fact]
    public void BsaExtractor_ReferencesNoFormatRegistryMember()
    {
        var hits = RegistryReferences(typeof(BsaExtractor));

        Assert.True(hits.Count == 0,
            "BsaExtractor (format tier) names the dispatch-tier FormatRegistry again; take the converter through " +
            "the IFileConverterResolver its enabling methods receive instead:\n" + string.Join("\n", hits));
    }

    /// <summary>
    ///     Positive control: the archive-extract command passes the registry-backed resolver from inside an async
    ///     method, so a scanner that silently missed state machines or property getters would find nothing here and
    ///     the guard above would pass vacuously.
    /// </summary>
    [Fact]
    public void Scanner_FindsTheRegistryResolverInsideTheExtractCommandsAsyncBody()
    {
        var hits = RegistryReferences(typeof(BsaExtractCommand));

        Assert.Contains(hits, hit => hit.Contains("FormatRegistry.get_ConverterResolver", StringComparison.Ordinal));
    }

    private static List<string> RegistryReferences(Type root)
    {
        var hits = new List<string>();
        foreach (var type in WithNestedTypes(root))
        {
            var bodies = type.GetMethods(DeclaredMembers).Cast<MethodBase>()
                .Concat(type.GetConstructors(DeclaredMembers));
            foreach (var method in bodies)
            {
                var il = method.GetMethodBody()?.GetILAsByteArray();
                if (il is null)
                {
                    continue;
                }

                foreach (var token in MemberTokens(il))
                {
                    var member = Resolve(method, token);
                    var owner = member as Type ?? member?.DeclaringType;
                    if (owner is not null &&
                        (owner == typeof(FormatRegistry) || owner.DeclaringType == typeof(FormatRegistry)))
                    {
                        hits.Add($"{type.FullName}::{method.Name} -> {owner.Name}.{member!.Name}");
                    }
                }
            }
        }

        return hits;
    }

    private static IEnumerable<Type> WithNestedTypes(Type type)
    {
        yield return type;
        foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
        {
            foreach (var inner in WithNestedTypes(nested))
            {
                yield return inner;
            }
        }
    }

    private static MemberInfo? Resolve(MethodBase method, int token)
    {
        var typeArguments = method.DeclaringType is { IsGenericType: true } declaring
            ? declaring.GetGenericArguments()
            : null;
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        try
        {
            return method.Module.ResolveMember(token, typeArguments, methodArguments);
        }
        catch (ArgumentException)
        {
            // A token the runtime cannot bind outside its call site; a registry member always resolves, because it
            // is a definition in this same module.
            return null;
        }
    }

    /// <summary>
    ///     The method, field, type and ldtoken operands of one method body. Every other instruction is skipped by
    ///     its operand size; an unknown opcode fails the scan rather than desynchronizing it.
    /// </summary>
    private static IEnumerable<int> MemberTokens(byte[] il)
    {
        var offset = 0;
        while (offset < il.Length)
        {
            var start = offset;
            short code = il[offset++];
            if (code == 0xFE)
            {
                code = unchecked((short)(0xFE00 | il[offset++]));
            }

            if (!OperandTypes.TryGetValue(code, out var operandType))
            {
                throw new InvalidOperationException($"Unknown IL opcode 0x{code:X4} at IL offset {start}.");
            }

            switch (operandType)
            {
                case OperandType.InlineMethod:
                case OperandType.InlineField:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                {
                    yield return BitConverter.ToInt32(il, offset);
                    offset += 4;
                    break;
                }
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    offset += 1;
                    break;
                case OperandType.InlineVar:
                    offset += 2;
                    break;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    offset += 8;
                    break;
                case OperandType.InlineSwitch:
                {
                    var targets = BitConverter.ToInt32(il, offset);
                    offset += 4 + checked(targets * 4);
                    break;
                }
                default:
                    // InlineBrTarget, InlineI, InlineSig, InlineString and ShortInlineR: four bytes each.
                    offset += 4;
                    break;
            }
        }
    }
}
