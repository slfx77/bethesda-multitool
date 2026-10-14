using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>One class of an Oblivion PSP class registry and how many entities of it the entry holds.</summary>
/// <param name="Name">The class name, e.g. <c>CZone</c>, <c>CPlayerSpawner</c>.</param>
/// <param name="Count">The declared instance count.</param>
internal sealed record OblivionPspRegisteredClass(string Name, int Count);

/// <summary>
///     The class registry that opens an Oblivion PSP zone entry: the body of its first chunk, <c>0x071C</c>, read strictly.
/// </summary>
/// <remarks>
///     <code>
///     u32 classCount
///     per class: name (padded string, no length prefix), u32 instanceCount
///     terminator: 00 BF BF BF 00 00 00 00 (an empty name and a zero count), ending exactly at the body's end
///     </code>
///     <para>
///         Measured (both census reports, 2026-10-13): tiles 553 of 553 registries, and each count equals the number of
///         <c>0x0704</c> entities of that class in the entry, 553 of 553 (<see cref="OblivionPspEntryContent" /> checks
///         it). 25 April 2007 armour entries open with a resource instead and have no registry (no zone content).
///     </para>
/// </remarks>
internal sealed class OblivionPspClassRegistry
{
    private OblivionPspClassRegistry(IReadOnlyList<OblivionPspRegisteredClass> classes)
    {
        Classes = classes;
    }

    /// <summary>The classes in registry order.</summary>
    public IReadOnlyList<OblivionPspRegisteredClass> Classes { get; }

    /// <summary>The declared count of a class, or 0 when the registry does not name it.</summary>
    /// <param name="name">The class name, compared ordinally.</param>
    /// <returns>The count.</returns>
    public int Count(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (var registered in Classes)
        {
            if (string.Equals(registered.Name, name, StringComparison.Ordinal))
            {
                return registered.Count;
            }
        }

        return 0;
    }

    /// <summary>Reads a registry body (see the type remarks).</summary>
    /// <param name="body">The <c>0x071C</c> chunk's body.</param>
    /// <param name="error">Why the body is not a registry, or null.</param>
    /// <returns>The registry, or null.</returns>
    public static OblivionPspClassRegistry? TryParse(ReadOnlySpan<byte> body, out string? error)
    {
        if (body.Length < sizeof(uint))
        {
            error = "The class registry is shorter than its count.";
            return null;
        }

        var declared = BinaryPrimitives.ReadUInt32LittleEndian(body);

        // Each class takes at least eight bytes, so the count is bounded by the body before anything is allocated.
        if (declared > (uint)(body.Length / 8))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The class registry declares {declared} classes in a {body.Length}-byte body.");
            return null;
        }

        var classes = new List<OblivionPspRegisteredClass>((int)declared);
        var position = sizeof(uint);
        for (var index = 0; index <= declared; index++)
        {
            var nul = body[position..].IndexOf((byte)0);
            var fieldLength = nul < 0 ? -1 : OblivionPspPaddedText.FieldLength(nul);
            if (fieldLength < 0 || fieldLength > body.Length - position - sizeof(uint) ||
                !OblivionPspPaddedText.TryRead(body.Slice(position, fieldLength), out var name))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"Class {index} of the registry has no padded name followed by a count.");
                return null;
            }

            var count = BinaryPrimitives.ReadUInt32LittleEndian(body[(position + fieldLength)..]);
            position += fieldLength + sizeof(uint);
            if (index == declared)
            {
                // The terminator: an empty name and a zero count, ending the body.
                if (name.Length != 0 || count != 0 || position != body.Length)
                {
                    error = "The class registry does not end on its empty-name, zero-count terminator.";
                    return null;
                }

                break;
            }

            if (name.Length == 0 || count > int.MaxValue)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"Class {index} of the registry has an empty name or an impossible count.");
                return null;
            }

            classes.Add(new OblivionPspRegisteredClass(name, (int)count));
        }

        error = null;
        return new OblivionPspClassRegistry(classes.AsReadOnly());
    }
}
