using System.Collections;
using System.Numerics;
using System.Reflection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Builds deterministic, fully populated ESM model graphs for the reflection-parity tests: every public settable
///     or init property (required ones included) and every constructor argument gets a value, so a walker that drops,
///     reorders or re-shares a member shows up as a difference.
///     <para>
///         Construction: a reference type is built through its public parameterless constructor, else through its
///         public constructor with the most parameters (a positional record's primary constructor); a value type
///         through its widest public constructor, else its default. Every public settable property the constructor did
///         not already take is then set.
///     </para>
///     <para>
///         Values: every <see cref="uint" /> is a distinct non-zero FormID from a seeded sequence; strings are
///         distinct, and a member whose name carries one of <see cref="AssetPathRules.PathLikePropertyTokens" /> gets a
///         unique relative path the collector accepts (<c>.dds</c> for texture and icon names, else <c>.nif</c>); other
///         numbers are distinct and non-zero, booleans are true and an enum takes a defined, preferably non-zero,
///         value. Lists hold <see cref="ItemCount" /> items and dictionaries <see cref="ItemCount" /> entries (always
///         built as <see cref="List{T}" /> and <see cref="Dictionary{TKey,TValue}" />). An abstract member type takes
///         each concrete derived type in turn, and a collection of one holds one item of each.
///     </para>
///     <para>
///         Open slots: a member declared as <see cref="object" /> cycles through the
///         <see cref="OpenSlotShapeCount" /> shapes the producers store there (every numeric primitive, a plain and a
///         path-like string, a byte array, value tuples of three, four and six floats and of four bytes,
///         <c>List&lt;uint&gt;</c>, <c>List&lt;string&gt;</c>, <c>List&lt;AlternateTextureEntry&gt;</c>,
///         <c>List&lt;LoadScreenLocationEntry&gt;</c>, a <see cref="DestructionData" /> whose stages carry
///         replacement-model paths, a <see cref="RuntimeTextureHashList" /> and a two-level
///         <c>Dictionary&lt;string, object?&gt;</c>), and a collection of <see cref="object" /> holds every shape once.
///     </para>
///     <para>
///         Bounds: models nest at most <see cref="MaxModelNesting" /> levels below the object being created (a record
///         of a populated collection is level 0), which reaches every model type the FormID rebaser can reach. Past the
///         bound a nullable member stays null, a collection of models stays empty and a non-nullable member is built
///         the same way. A <see cref="DecodedNode" /> tree carries two child levels below its roots.
///     </para>
/// </summary>
internal sealed class EsmModelGraphPopulator
{
    /// <summary>How many model levels nest below the object being created.</summary>
    internal const int MaxModelNesting = 4;

    /// <summary>The FormID <see cref="CreateSparse(Type)" /> gives a model when the caller passes none.</summary>
    internal const uint SparseFormId = 0x00000800;

    /// <summary>How many producer shapes an open <see cref="object" /> slot cycles through.</summary>
    internal const int OpenSlotShapeCount = 24;

    /// <summary>
    ///     How many items a list holds, or entries a dictionary, unless its elements are of an abstract model type.
    /// </summary>
    internal const int ItemCount = 2;

    private const int MaxDecodedTreeLevel = 2;
    private const int ForcedNestingAllowance = 8;
    private const int ProducerShapeNesting = MaxModelNesting - 2;
    private const string FormIdName = "FormId";
    private const string SlotText = "Slot";

    private static readonly Type[] ValueTupleDefinitions =
    [
        typeof(ValueTuple<>), typeof(ValueTuple<,>), typeof(ValueTuple<,,>), typeof(ValueTuple<,,,>),
        typeof(ValueTuple<,,,,>), typeof(ValueTuple<,,,,,>), typeof(ValueTuple<,,,,,,>)
    ];

    private readonly Dictionary<Type, Type[]> _concreteTypes = [];
    private readonly Dictionary<Type, ConstructorInfo?> _constructors = [];
    private readonly NullabilityInfoContext _nullability = new();
    private readonly Dictionary<string, int> _rotation = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, PropertyInfo[]> _settable = [];
    private uint _nextFormId;
    private int _nextOrdinal;

    private EsmModelGraphPopulator(int seed)
    {
        _nextFormId = 0x00100000u + (((uint)seed & 0x3Fu) * 0x00100000u);
        _nextOrdinal = 1 + ((seed & 0xFFF) * 0x1000);
    }

    /// <summary>
    ///     Builds a <see cref="RecordCollection" /> whose every member is populated (its records are level 0).
    /// </summary>
    /// <param name="seed">Selects the FormID range and the value sequence; equal seeds give equal graphs.</param>
    /// <returns>The populated collection.</returns>
    internal static RecordCollection PopulateCollection(int seed)
    {
        return (RecordCollection)new EsmModelGraphPopulator(seed).CreateObject(typeof(RecordCollection), -1, -1);
    }

    /// <summary>Builds one populated instance of <paramref name="type" /> (level 0).</summary>
    /// <param name="type">A concrete, closed type.</param>
    /// <param name="seed">Selects the FormID range and the value sequence; equal seeds give equal graphs.</param>
    /// <returns>The populated instance (boxed for a value type).</returns>
    internal static object Create(Type type, int seed)
    {
        RequireConstructible(type);
        return new EsmModelGraphPopulator(seed).CreateObject(type, 0, type == typeof(DecodedNode) ? 0 : -1);
    }

    /// <summary>
    ///     Builds a sparse instance of <paramref name="type" />: FormID <see cref="SparseFormId" />, <c>Offset</c> 0
    ///     and <c>IsBigEndian</c> false where the type has them, every other member at its declared default.
    /// </summary>
    /// <param name="type">A concrete, closed type.</param>
    /// <returns>The sparse instance (boxed for a value type).</returns>
    internal static object CreateSparse(Type type)
    {
        return CreateSparse(type, SparseFormId);
    }

    /// <summary>
    ///     Builds a sparse instance of <paramref name="type" />: FormID <paramref name="formId" />, <c>Offset</c> 0 and
    ///     <c>IsBigEndian</c> false where the type has them, every other member at its declared default. A type without
    ///     a public parameterless constructor is built through its widest one, with each parameter's default value and
    ///     <paramref name="formId" /> for a parameter named <c>FormId</c>.
    /// </summary>
    /// <param name="type">A concrete, closed type.</param>
    /// <param name="formId">The FormID to give the instance.</param>
    /// <returns>The sparse instance (boxed for a value type).</returns>
    internal static object CreateSparse(Type type, uint formId)
    {
        RequireConstructible(type);
        var populator = new EsmModelGraphPopulator(0);
        var instance = type.IsValueType || type.GetConstructor(Type.EmptyTypes) is not null
            ? Activator.CreateInstance(type)
            : populator.ConstructWithDefaults(type, formId);
        if (instance is null)
        {
            throw new InvalidOperationException($"{type.FullName} could not be instantiated.");
        }

        SetIfPresent(instance, FormIdName, formId);
        SetIfPresent(instance, "Offset", 0L);
        SetIfPresent(instance, "IsBigEndian", false);
        return instance;
    }

    private static void RequireConstructible(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (type.IsAbstract || type.IsInterface || type.ContainsGenericParameters)
        {
            throw new ArgumentException($"{type.FullName} cannot be instantiated; pass a concrete, closed type.",
                nameof(type));
        }
    }

    private static void SetIfPresent(object instance, string name, object value)
    {
        var property = Array.Find(instance.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance),
            candidate => candidate.Name == name && candidate.GetIndexParameters().Length == 0);
        if (property is null || property.SetMethod is not { IsPublic: true })
        {
            return;
        }

        var target = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (target == value.GetType())
        {
            property.SetValue(instance, value);
        }
    }

    private static object? SparseArgument(ParameterInfo parameter, uint formId)
    {
        var type = parameter.ParameterType;
        if (string.Equals(parameter.Name, FormIdName, StringComparison.OrdinalIgnoreCase)
            && (type == typeof(uint) || type == typeof(uint?)))
        {
            return formId;
        }

        if (parameter.HasDefaultValue)
        {
            return parameter.DefaultValue;
        }

        return type.IsValueType && Nullable.GetUnderlyingType(type) is null ? Activator.CreateInstance(type) : null;
    }

    private static bool IsGenericOf(Type type, Type definition)
    {
        return type.IsGenericType && type.GetGenericTypeDefinition() == definition;
    }

    private static bool IsValueTuple(Type type)
    {
        return type.IsGenericType && Array.IndexOf(ValueTupleDefinitions, type.GetGenericTypeDefinition()) >= 0;
    }

    private static bool IsNestedObject(Type type)
    {
        return type.Assembly == typeof(RecordCollection).Assembly && !type.IsEnum;
    }

    private static bool IsLeafMember(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        return underlying != typeof(object) && !IsNestedObject(underlying);
    }

    private static bool IsPathLike(string name)
    {
        return Array.Exists(AssetPathRules.PathLikePropertyTokens,
            token => name.Contains(token, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsTextureLike(string name)
    {
        return name.Contains("Texture", StringComparison.OrdinalIgnoreCase)
               || name.Contains("Icon", StringComparison.OrdinalIgnoreCase);
    }

    private object ConstructWithDefaults(Type type, uint formId)
    {
        var constructor = ChooseConstructor(type)
                          ?? throw new InvalidOperationException($"{type.FullName} has no public constructor.");
        var parameters = constructor.GetParameters();
        var arguments = new object?[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            arguments[i] = SparseArgument(parameters[i], formId);
        }

        return constructor.Invoke(arguments);
    }

    private object CreateObject(Type type, int nesting, int treeLevel)
    {
        if (nesting > MaxModelNesting + ForcedNestingAllowance)
        {
            throw new InvalidOperationException(
                $"{type.FullName}: non-nullable members nest more than {MaxModelNesting + ForcedNestingAllowance} "
                + "levels deep.");
        }

        var (instance, covered) = Construct(type, nesting, treeLevel);
        foreach (var property in SettableProperties(type))
        {
            if (covered.Contains(property.Name))
            {
                continue;
            }

            var value = CreateMember(property.PropertyType, property.Name, IsNullable(property), type, nesting,
                treeLevel);
            property.SetValue(instance, value);
        }

        return instance;
    }

    private (object Instance, HashSet<string> Covered) Construct(Type type, int nesting, int treeLevel)
    {
        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var constructor = ChooseConstructor(type);
        if (constructor is null)
        {
            var created = type.IsValueType ? Activator.CreateInstance(type) : null;
            return (created ?? throw new InvalidOperationException(
                $"{type.FullName} has no public constructor the populator can call."), covered);
        }

        var parameters = constructor.GetParameters();
        var arguments = new object?[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            var name = parameters[i].Name ?? string.Empty;
            arguments[i] = CreateMember(parameters[i].ParameterType, name, IsNullable(parameters[i]), type, nesting,
                treeLevel);
            covered.Add(name);
        }

        return (constructor.Invoke(arguments), covered);
    }

    private ConstructorInfo? ChooseConstructor(Type type)
    {
        if (_constructors.TryGetValue(type, out var cached))
        {
            return cached;
        }

        var candidates = Array.FindAll(type.GetConstructors(),
            candidate => Array.TrueForAll(candidate.GetParameters(), parameter => parameter.ParameterType != type));
        var chosen = type.IsValueType
            ? null
            : Array.Find(candidates, static candidate => candidate.GetParameters().Length == 0);
        chosen ??= candidates
            .OrderByDescending(static candidate => candidate.GetParameters().Length)
            .ThenBy(static candidate => candidate.ToString(), StringComparer.Ordinal)
            .FirstOrDefault();
        _constructors.Add(type, chosen);
        return chosen;
    }

    private PropertyInfo[] SettableProperties(Type type)
    {
        if (!_settable.TryGetValue(type, out var properties))
        {
            properties = Array.FindAll(type.GetProperties(BindingFlags.Public | BindingFlags.Instance),
                static property => property.SetMethod is { IsPublic: true }
                                   && property.GetIndexParameters().Length == 0);
            _settable.Add(type, properties);
        }

        return properties;
    }

    private Type[] ConcreteTypes(Type type)
    {
        if (!_concreteTypes.TryGetValue(type, out var concrete))
        {
            concrete =
            [
                .. type.Assembly.GetTypes()
                    .Where(candidate => !candidate.IsAbstract && !candidate.ContainsGenericParameters
                                        && type.IsAssignableFrom(candidate))
                    .OrderBy(candidate => candidate.FullName, StringComparer.Ordinal)
            ];
            _concreteTypes.Add(type, concrete);
        }

        return concrete;
    }

    private bool IsNullable(PropertyInfo property)
    {
        return _nullability.Create(property).WriteState == NullabilityState.Nullable;
    }

    private bool IsNullable(ParameterInfo parameter)
    {
        return _nullability.Create(parameter).WriteState == NullabilityState.Nullable;
    }

    private bool IsLeaf(Type type)
    {
        var constructor = ChooseConstructor(type);
        var parameterTypes = constructor is null
            ? Type.EmptyTypes
            : Array.ConvertAll(constructor.GetParameters(), static parameter => parameter.ParameterType);
        return Array.TrueForAll(parameterTypes, IsLeafMember)
               && Array.TrueForAll(SettableProperties(type), static property => IsLeafMember(property.PropertyType));
    }

    private object? CreateMember(Type declared, string name, bool nullable, Type owner, int nesting, int treeLevel)
    {
        var underlying = Nullable.GetUnderlyingType(declared);
        return underlying is null
            ? CreateValue(declared, name, nullable, owner, nesting, treeLevel)
            : CreateValue(underlying, name, true, owner, nesting, treeLevel);
    }

    private object? CreateValue(Type type, string name, bool nullable, Type owner, int nesting, int treeLevel)
    {
        if (TryCreateScalar(type, name, out var scalar))
        {
            return scalar;
        }

        if (type == typeof(object))
        {
            return CreateShape(NextRotation(owner.FullName + "." + name, OpenSlotShapeCount));
        }

        if (type.IsArray)
        {
            return CreateArray(type, name, owner, nesting, treeLevel);
        }

        if (EsmModelReachCensus.DictionaryArguments(type) is { } arguments)
        {
            return CreateDictionary(type, arguments, name, owner, nesting, treeLevel);
        }

        if (typeof(IEnumerable).IsAssignableFrom(type))
        {
            return CreateList(type, name, owner, nesting, treeLevel);
        }

        if (IsGenericOf(type, typeof(KeyValuePair<,>)) || IsValueTuple(type))
        {
            return CreateComposite(type, name, owner, nesting, treeLevel);
        }

        if (type == typeof(Vector2))
        {
            return new Vector2(NextFloat(), NextFloat());
        }

        if (type == typeof(Vector3))
        {
            return new Vector3(NextFloat(), NextFloat(), NextFloat());
        }

        if (IsNestedObject(type))
        {
            return CreateNested(type, owner.FullName + "." + name, nullable, nesting);
        }

        throw new NotSupportedException($"{owner.FullName}.{name}: the populator has no rule for {type.FullName}.");
    }

    private bool TryCreateScalar(Type type, string name, out object? value)
    {
        if (type.IsEnum)
        {
            value = NextEnum(type);
            return true;
        }

        value = Type.GetTypeCode(type) switch
        {
            TypeCode.String => IsPathLike(name) ? NextPath(name) : NextText(name),
            TypeCode.Boolean => true,
            TypeCode.Char => (char)('A' + (NextOrdinal() % 26)),
            TypeCode.SByte => NextSByte(),
            TypeCode.Byte => NextByte(),
            TypeCode.Int16 => NextInt16(),
            TypeCode.UInt16 => NextUInt16(),
            TypeCode.Int32 => NextOrdinal(),
            TypeCode.UInt32 => NextFormId(),
            TypeCode.Int64 => (long)NextOrdinal(),
            TypeCode.UInt64 => (ulong)NextOrdinal(),
            TypeCode.Single => NextFloat(),
            TypeCode.Double => NextOrdinal() + 0.25d,
            TypeCode.Decimal => (decimal)NextOrdinal(),
            _ => null
        };
        return value is not null;
    }

    private object? CreateNested(Type type, string memberKey, bool nullable, int nesting)
    {
        var childNesting = nesting + 1;
        var beyondBound = childNesting > MaxModelNesting;
        if (beyondBound && nullable)
        {
            return null;
        }

        var concrete = type.IsAbstract ? ChooseConcrete(type, memberKey, beyondBound) : type;
        return CreateObject(concrete, childNesting, concrete == typeof(DecodedNode) ? 0 : -1);
    }

    private Type ChooseConcrete(Type type, string memberKey, bool beyondBound)
    {
        var concrete = ConcreteTypes(type);
        if (concrete.Length == 0)
        {
            throw new InvalidOperationException($"{type.FullName} is abstract and has no concrete derived type.");
        }

        return beyondBound
            ? Array.Find(concrete, IsLeaf) ?? concrete[0]
            : concrete[NextRotation(memberKey, concrete.Length)];
    }

    private Array CreateArray(Type type, string name, Type owner, int nesting, int treeLevel)
    {
        var elementType = type.GetElementType() ?? typeof(object);
        if (type.GetArrayRank() == 2)
        {
            return CreateMatrix(type, elementType, name, owner, nesting, treeLevel);
        }

        if (type.GetArrayRank() != 1)
        {
            throw new NotSupportedException(
                $"{owner.FullName}.{name}: the populator builds arrays of rank 1 or 2 only.");
        }

        var items = CreateItems(elementType, name, owner, nesting, treeLevel);
        var array = Array.CreateInstanceFromArrayType(type, items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            array.SetValue(items[i], i);
        }

        return array;
    }

    private Array CreateMatrix(Type type, Type elementType, string name, Type owner, int nesting, int treeLevel)
    {
        var side = IsNestedObject(elementType) && nesting + 1 > MaxModelNesting ? 0 : ItemCount;
        var matrix = Array.CreateInstanceFromArrayType(type, side, side);
        for (var row = 0; row < side; row++)
        {
            for (var column = 0; column < side; column++)
            {
                matrix.SetValue(CreateItem(elementType, name, owner, nesting, treeLevel), row, column);
            }
        }

        return matrix;
    }

    private IDictionary CreateDictionary(Type declared, Type[] arguments, string name, Type owner, int nesting,
        int treeLevel)
    {
        var dictionaryType = typeof(Dictionary<,>).MakeGenericType(arguments);
        if (!declared.IsAssignableFrom(dictionaryType))
        {
            throw new NotSupportedException(
                $"{owner.FullName}.{name}: the populator cannot build a {declared.FullName}.");
        }

        var dictionary = (IDictionary)(Activator.CreateInstance(dictionaryType)
                                       ?? throw new InvalidOperationException(
                                           $"{dictionaryType.FullName} was not created."));
        var values = CreateItems(arguments[1], name, owner, nesting, treeLevel);
        for (var i = 0; i < values.Count; i++)
        {
            var key = arguments[0] == typeof(string) || arguments[0] == typeof(object)
                ? $"{name}{i}"
                : CreateValue(arguments[0], name, false, owner, nesting, treeLevel);
            dictionary[key ?? throw new InvalidOperationException($"{owner.FullName}.{name}: no key was built.")] =
                values[i];
        }

        return dictionary;
    }

    private IList CreateList(Type declared, string name, Type owner, int nesting, int treeLevel)
    {
        var elementType = EsmModelReachCensus.ItemType(declared);
        var listType = typeof(List<>).MakeGenericType(elementType);
        if (!declared.IsAssignableFrom(listType))
        {
            throw new NotSupportedException(
                $"{owner.FullName}.{name}: the populator cannot build a {declared.FullName}.");
        }

        var list = (IList)(Activator.CreateInstance(listType)
                           ?? throw new InvalidOperationException($"{listType.FullName} was not created."));
        foreach (var item in CreateItems(elementType, name, owner, nesting, treeLevel))
        {
            list.Add(item);
        }

        return list;
    }

    private List<object?> CreateItems(Type elementType, string name, Type owner, int nesting, int treeLevel)
    {
        var underlying = Nullable.GetUnderlyingType(elementType) ?? elementType;
        if (underlying == typeof(object))
        {
            return [.. Enumerable.Range(0, OpenSlotShapeCount).Select(CreateShape)];
        }

        if (!IsNestedObject(underlying))
        {
            return
            [
                .. Enumerable.Range(0, ItemCount).Select(_ => CreateItem(underlying, name, owner, nesting, treeLevel))
            ];
        }

        if (nesting + 1 > MaxModelNesting)
        {
            return [];
        }

        if (underlying.IsAbstract)
        {
            return [.. ConcreteTypes(underlying).Select(concrete => CreateObject(concrete, nesting + 1, -1))];
        }

        var level = -1;
        if (underlying == typeof(DecodedNode))
        {
            level = owner == typeof(DecodedNode) ? treeLevel + 1 : 0;
            if (level > MaxDecodedTreeLevel)
            {
                return [];
            }
        }

        return [.. Enumerable.Range(0, ItemCount).Select(_ => CreateObject(underlying, nesting + 1, level))];
    }

    private object? CreateItem(Type elementType, string name, Type owner, int nesting, int treeLevel)
    {
        return IsNestedObject(elementType)
            ? CreateObject(elementType, nesting + 1, -1)
            : CreateValue(elementType, name, false, owner, nesting, treeLevel);
    }

    private object CreateComposite(Type type, string name, Type owner, int nesting, int treeLevel)
    {
        var arguments = type.GetGenericArguments();
        var values = new object?[arguments.Length];
        for (var i = 0; i < arguments.Length; i++)
        {
            values[i] = CreateMember(arguments[i], name, false, owner, nesting, treeLevel);
        }

        return Activator.CreateInstance(type, values)
               ?? throw new InvalidOperationException($"{type.FullName} was not created.");
    }

    private object CreateShape(int index)
    {
        return index switch
        {
            0 => NextByte(),
            1 => NextSByte(),
            2 => NextInt16(),
            3 => NextUInt16(),
            4 => NextOrdinal(),
            5 => NextFormId(),
            6 => (long)NextOrdinal(),
            7 => (ulong)NextOrdinal(),
            8 => NextFloat(),
            9 => NextOrdinal() + 0.25d,
            10 => NextText(SlotText),
            11 => NextPath(SlotText + "Texture"),
            12 => new[] { NextByte(), NextByte() },
            13 => (NextFloat(), NextFloat(), NextFloat()),
            14 => (NextFloat(), NextFloat(), NextFloat(), NextFloat()),
            15 => (NextFloat(), NextFloat(), NextFloat(), NextFloat(), NextFloat(), NextFloat()),
            16 => (NextByte(), NextByte(), NextByte(), NextByte()),
            17 => new List<uint> { NextFormId(), NextFormId() },
            18 => new List<string> { NextText(SlotText), NextText(SlotText) },
            19 => ShapeItems<AlternateTextureEntry>(),
            20 => ShapeItems<LoadScreenLocationEntry>(),
            21 => CreateObject(typeof(DestructionData), ProducerShapeNesting, -1),
            22 => CreateObject(typeof(RuntimeTextureHashList), ProducerShapeNesting, -1),
            _ => NestedDictionary()
        };
    }

    private List<T> ShapeItems<T>()
        where T : struct
    {
        return
        [
            (T)CreateObject(typeof(T), ProducerShapeNesting, -1),
            (T)CreateObject(typeof(T), ProducerShapeNesting, -1)
        ];
    }

    private Dictionary<string, object?> NestedDictionary()
    {
        var inner = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Value"] = NextFloat(),
            ["Name"] = NextText("Inner")
        };
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Count"] = NextOrdinal(),
            ["Nested"] = inner
        };
    }

    private object NextEnum(Type type)
    {
        var values = Enum.GetValuesAsUnderlyingType(type);
        if (values.Length == 0)
        {
            return Enum.ToObject(type, 0);
        }

        var index = values.Length == 1 ? 0 : 1 + (NextOrdinal() % (values.Length - 1));
        return Enum.ToObject(type, values.GetValue(index) ?? 0);
    }

    private int NextRotation(string key, int modulo)
    {
        var current = _rotation.GetValueOrDefault(key);
        _rotation[key] = current + 1;
        return current % modulo;
    }

    private string NextPath(string name)
    {
        return $"populator\\{name}\\p{NextOrdinal():D7}{(IsTextureLike(name) ? ".dds" : ".nif")}";
    }

    private string NextText(string name)
    {
        return $"{name}_{NextOrdinal()}";
    }

    private uint NextFormId()
    {
        return _nextFormId++;
    }

    private int NextOrdinal()
    {
        return _nextOrdinal++;
    }

    private float NextFloat()
    {
        return NextOrdinal() + 0.5f;
    }

    private byte NextByte()
    {
        return (byte)(1 + (NextOrdinal() % 254));
    }

    private sbyte NextSByte()
    {
        return (sbyte)(1 + (NextOrdinal() % 126));
    }

    private short NextInt16()
    {
        return (short)(1 + (NextOrdinal() % 32000));
    }

    private ushort NextUInt16()
    {
        return (ushort)(1 + (NextOrdinal() % 65000));
    }
}
