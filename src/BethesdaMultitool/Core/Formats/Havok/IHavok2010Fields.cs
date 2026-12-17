// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>
///     The fields of the objects of one Havok file as the reader has checked them: each pointer resolved through its
///     fixup or tag item, each array bounded by its extent and the file's decoding allowance.
/// </summary>
internal interface IHavok2010Fields
{
    /// <summary>Whether the file is a 2015.1 tag file (Fallout 76), whose objects carry 2015.1 layouts and declaration hashes.</summary>
    bool IsTagFile { get; }

    /// <summary>The object declared at an address.</summary>
    /// <exception cref="InvalidDataException">No object is declared there.</exception>
    Havok2010Object Object(Havok2010Address address);

    /// <summary>Requires an object's class, its signature (a tag file's declaration hash) and its fixed extent.</summary>
    /// <exception cref="NotSupportedException">The class or signature differs.</exception>
    void RequireClass(Havok2010Object item, string className, uint signature, int size);

    /// <summary>A nullable object pointer; a non-null one targets a declared object.</summary>
    Havok2010Address? ObjectPointer(Havok2010Address field);

    /// <summary>A nullable string.</summary>
    string? StringPointer(Havok2010Address field);

    /// <summary>An array's elements in their stored order.</summary>
    ImmutableArray<T> ReadArray<T>(Havok2010Address field, int stride, Func<Havok2010Address, T> read);

    /// <summary>An unsigned 32-bit value.</summary>
    uint U32At(Havok2010Address address);

    /// <summary>A signed 16-bit value.</summary>
    short I16At(Havok2010Address address);

    /// <summary>One byte.</summary>
    byte U8At(Havok2010Address address);

    /// <summary>A Float32 value.</summary>
    float FloatAt(Havok2010Address address);
}
