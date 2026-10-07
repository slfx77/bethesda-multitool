using System.Collections;
using System.Reflection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     A declared-type walk that mirrors the asset-path collector's descent over a record graph, so a test can name
///     every model type, element shape, key/value pair and open <see cref="object" /> slot the collector can be handed,
///     without building a graph.
///     <para>
///         The rules are the collector's. The root's public enumerable properties (strings and
///         <see cref="Dictionary{TKey,TValue}" /> rows excepted) hand their elements over at depth 0. An element or a
///         nested value is walked through its public readable properties: a string or primitive ends the branch, an
///         enumerable property's items are walked one level deeper, and any other value is descended into, one level
///         deeper, only when its type sits in the ESM model namespace and is not an enum. Nothing deeper than
///         <see cref="MaxDepth" /> is walked. A model is a non-enum type in that namespace, or
///         <see cref="DecodedNode" />, which only ever arrives as a list element; an abstract model stands for every
///         concrete type derived from it.
///     </para>
///     <para>
///         An element is classified by its container: a dictionary's element is its
///         <see cref="KeyValuePair{TKey,TValue}" />, whose <c>Key</c> and <c>Value</c> are walked as members of the
///         pair at the pair's own depth; any other enumerable's element is its <c>IEnumerable&lt;T&gt;</c> argument;
///         an array element is walked through <c>SyncRoot</c> and a dictionary element through <c>Keys</c> and
///         <c>Values</c>, as the collector's reflection would; and a member or item declared as
///         <see cref="object" /> is an open slot whose shape only the runtime value can tell. Every path can be
///         resolved against a populated graph with <see cref="ResolvePath" />.
///     </para>
/// </summary>
internal sealed class EsmModelReachCensus
{
    /// <summary>
    ///     The namespace prefix the asset-path collector and the FormID rebaser use to recognize a model.
    /// </summary>
    internal const string ModelsNamespace = "BethesdaMultitool.Core.Formats.Esm.Models";

    /// <summary>The deepest level the collector walks; it returns at once on anything deeper.</summary>
    internal const int MaxDepth = 3;

    private const string ElementStep = "[]";

    private readonly Dictionary<Type, Type[]> _concreteTypes = [];
    private readonly List<ReachShape> _elementShapes = [];
    private readonly List<ReachShape> _keyValuePairs = [];
    private readonly HashSet<Type> _modelTypes = [];
    private readonly List<ReachSlot> _openSlots = [];
    private readonly Dictionary<Type, PropertyInfo[]> _properties = [];

    private EsmModelReachCensus(Type rootType)
    {
        RootType = rootType;
    }

    /// <summary>How a container holds its elements.</summary>
    internal enum ReachContainer
    {
        /// <summary>A list, array or other enumerable: the element is the enumerable's item type.</summary>
        List,

        /// <summary>A dictionary: the element is its key/value pair.</summary>
        Dictionary
    }

    /// <summary>The type the walk started from.</summary>
    internal Type RootType { get; }

    /// <summary>Every model type the walk reaches, as concrete runtime types.</summary>
    internal IReadOnlySet<Type> ModelTypes => _modelTypes;

    /// <summary>
    ///     Every element that is neither a model, a string, a primitive nor a key/value pair, with its container.
    /// </summary>
    internal IReadOnlyList<ReachShape> ElementShapes => _elementShapes;

    /// <summary>Every key/value pair element, with its container.</summary>
    internal IReadOnlyList<ReachShape> KeyValuePairs => _keyValuePairs;

    /// <summary>Every member or item declared as <see cref="object" />, with the member that declares it.</summary>
    internal IReadOnlyList<ReachSlot> OpenSlots => _openSlots;

    /// <summary>
    ///     Walks from <see cref="RecordCollection" />, the root the collector and the rebaser are handed.
    /// </summary>
    /// <returns>The census.</returns>
    internal static EsmModelReachCensus ForRecordCollection()
    {
        return Walk(typeof(RecordCollection));
    }

    /// <summary>
    ///     Walks from <paramref name="rootType" />, whose enumerable properties play the record lists' part.
    /// </summary>
    /// <param name="rootType">The root type.</param>
    /// <returns>The census.</returns>
    internal static EsmModelReachCensus Walk(Type rootType)
    {
        ArgumentNullException.ThrowIfNull(rootType);
        var census = new EsmModelReachCensus(rootType);
        foreach (var property in census.ReadableProperties(rootType))
        {
            var type = property.PropertyType;
            if (type == typeof(string) || !typeof(IEnumerable).IsAssignableFrom(type) || IsDictionaryClass(type))
            {
                continue;
            }

            census.VisitElements(type, rootType, property.Name, 0, property.Name + ElementStep);
        }

        return census;
    }

    /// <summary>
    ///     True for a type the collector treats as a model: a non-enum type in <see cref="ModelsNamespace" /> (the
    ///     namespace test is the collector's and the rebaser's own) or <see cref="DecodedNode" />.
    /// </summary>
    /// <param name="type">The type to classify.</param>
    /// <returns>Whether the type is a model.</returns>
    internal static bool IsModelType(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type == typeof(DecodedNode) || (InModelsNamespace(type) && !type.IsEnum);
    }

    /// <summary>
    ///     The collector's and the rebaser's namespace test: the namespace starts with
    ///     <see cref="ModelsNamespace" />.
    /// </summary>
    /// <param name="type">The type to classify.</param>
    /// <returns>Whether the type's namespace starts with the model namespace.</returns>
    internal static bool InModelsNamespace(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.Namespace?.StartsWith(ModelsNamespace, StringComparison.Ordinal) == true;
    }

    /// <summary>
    ///     The element type an enumerable yields: an array's element, else its <c>IEnumerable&lt;T&gt;</c> argument,
    ///     else object.
    /// </summary>
    /// <param name="enumerable">An enumerable type.</param>
    /// <returns>The element type.</returns>
    internal static Type ItemType(Type enumerable)
    {
        ArgumentNullException.ThrowIfNull(enumerable);
        if (enumerable.IsArray)
        {
            return enumerable.GetElementType() ?? typeof(object);
        }

        if (IsGenericOf(enumerable, typeof(IEnumerable<>)))
        {
            return enumerable.GetGenericArguments()[0];
        }

        var generic = Array.Find(enumerable.GetInterfaces(),
            static candidate => IsGenericOf(candidate, typeof(IEnumerable<>)));
        return generic?.GetGenericArguments()[0] ?? typeof(object);
    }

    /// <summary>
    ///     The key and value types of a dictionary type (generic <see cref="IDictionary{TKey,TValue}" /> or
    ///     <see cref="IReadOnlyDictionary{TKey,TValue}" />, or object and object for a non-generic
    ///     <see cref="IDictionary" />), or null when the type is not a dictionary.
    /// </summary>
    /// <param name="type">The type to classify.</param>
    /// <returns>The key and value types, or null.</returns>
    internal static Type[]? DictionaryArguments(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        foreach (var candidate in type.GetInterfaces().Prepend(type))
        {
            if (IsGenericOf(candidate, typeof(IDictionary<,>))
                || IsGenericOf(candidate, typeof(IReadOnlyDictionary<,>)))
            {
                return candidate.GetGenericArguments();
            }
        }

        if (typeof(IDictionary).IsAssignableFrom(type))
        {
            return [typeof(object), typeof(object)];
        }

        return null;
    }

    /// <summary>
    ///     Resolves a census path against a populated graph: each segment is a public property name, and a trailing
    ///     <c>[]</c> enumerates the property's value. Null values, absent properties and throwing getters drop out.
    /// </summary>
    /// <param name="root">The graph root the path starts from.</param>
    /// <param name="path">A path from <see cref="ReachShape.Path" /> or <see cref="ReachSlot.Path" />.</param>
    /// <returns>Every non-null value at the end of the path.</returns>
    internal static IReadOnlyList<object> ResolvePath(object root, string path)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentException.ThrowIfNullOrEmpty(path);
        List<object> current = [root];
        foreach (var segment in path.Split('.'))
        {
            current = ResolveSegment(current, segment);
        }

        return current;
    }

    private static List<object> ResolveSegment(List<object> current, string segment)
    {
        var enumerate = segment.EndsWith(ElementStep, StringComparison.Ordinal);
        var name = enumerate ? segment[..^ElementStep.Length] : segment;
        var next = new List<object>();
        foreach (var value in current)
        {
            var member = ReadMember(value, name);
            if (member is null)
            {
                continue;
            }

            if (enumerate)
            {
                AddItems(member, next);
            }
            else
            {
                next.Add(member);
            }
        }

        return next;
    }

    private static void AddItems(object member, List<object> next)
    {
        if (member is string || member is not IEnumerable items)
        {
            return;
        }

        foreach (var item in items)
        {
            if (item is not null)
            {
                next.Add(item);
            }
        }
    }

    private static object? ReadMember(object value, string name)
    {
        var property = Array.Find(value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance),
            candidate => candidate.Name == name && candidate.GetIndexParameters().Length == 0);
        if (property is null)
        {
            return null;
        }

        try
        {
            return property.GetValue(value);
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }

    private static bool IsGenericOf(Type type, Type definition)
    {
        return type.IsGenericType && type.GetGenericTypeDefinition() == definition;
    }

    private static bool IsDictionaryClass(Type type)
    {
        return IsGenericOf(type, typeof(Dictionary<,>));
    }

    private void VisitElements(Type enumerable, Type owner, string member, int depth, string path)
    {
        var kind = DictionaryArguments(enumerable) is null ? ReachContainer.List : ReachContainer.Dictionary;
        VisitItem(ItemType(enumerable), enumerable, kind, owner, member, depth, path);
    }

    private void VisitItem(Type declared, Type container, ReachContainer kind, Type owner, string member, int depth,
        string path)
    {
        if (depth > MaxDepth)
        {
            return;
        }

        var type = Nullable.GetUnderlyingType(declared) ?? declared;
        if (type == typeof(string) || type.IsPrimitive)
        {
            return;
        }

        if (type == typeof(object))
        {
            _openSlots.Add(new ReachSlot(owner, member, path, depth));
            return;
        }

        if (IsModelType(type))
        {
            VisitModel(type, depth, path);
            return;
        }

        if (IsGenericOf(type, typeof(KeyValuePair<,>)))
        {
            _keyValuePairs.Add(new ReachShape(type, container, kind, path, depth));
            var arguments = type.GetGenericArguments();
            VisitMember(arguments[0], owner, member, depth, path + ".Key");
            VisitMember(arguments[1], owner, member, depth, path + ".Value");
            return;
        }

        _elementShapes.Add(new ReachShape(type, container, kind, path, depth));
        VisitCollectionElement(type, owner, member, depth, path);
    }

    private void VisitCollectionElement(Type type, Type owner, string member, int depth, string path)
    {
        if (type.IsArray)
        {
            VisitElements(type, owner, member, depth + 1, path + ".SyncRoot" + ElementStep);
            return;
        }

        if (DictionaryArguments(type) is { } arguments)
        {
            VisitItem(arguments[0], type, ReachContainer.List, owner, member, depth + 1,
                path + ".Keys" + ElementStep);
            VisitItem(arguments[1], type, ReachContainer.List, owner, member, depth + 1,
                path + ".Values" + ElementStep);
        }
    }

    private void VisitModel(Type type, int depth, string path)
    {
        if (depth > MaxDepth)
        {
            return;
        }

        foreach (var concrete in ConcreteTypes(type))
        {
            _modelTypes.Add(concrete);
            foreach (var property in ReadableProperties(concrete))
            {
                VisitMember(property.PropertyType, concrete, property.Name, depth, path + "." + property.Name);
            }
        }
    }

    private void VisitMember(Type declared, Type owner, string member, int depth, string path)
    {
        var type = Nullable.GetUnderlyingType(declared) ?? declared;
        if (type == typeof(string) || type.IsPrimitive)
        {
            return;
        }

        if (type == typeof(object))
        {
            _openSlots.Add(new ReachSlot(owner, member, path, depth));
            return;
        }

        if (typeof(IEnumerable).IsAssignableFrom(type))
        {
            VisitElements(type, owner, member, depth + 1, path + ElementStep);
            return;
        }

        if (InModelsNamespace(type) && !type.IsEnum)
        {
            VisitModel(type, depth + 1, path);
        }
    }

    private Type[] ConcreteTypes(Type type)
    {
        if (!type.IsAbstract || type.IsInterface)
        {
            return [type];
        }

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

    private PropertyInfo[] ReadableProperties(Type type)
    {
        if (!_properties.TryGetValue(type, out var properties))
        {
            properties = Array.FindAll(type.GetProperties(BindingFlags.Public | BindingFlags.Instance),
                static property => property.CanRead && property.GetIndexParameters().Length == 0);
            _properties.Add(type, properties);
        }

        return properties;
    }

    /// <summary>One non-model element (or key/value pair) and where the walk met it.</summary>
    /// <param name="ElementType">The element's declared type, with a nullable value type unwrapped.</param>
    /// <param name="Container">The declared type of the enumerable that holds the element.</param>
    /// <param name="Kind">Whether the container is a dictionary or another enumerable.</param>
    /// <param name="Path">The declared path from the root; each <c>[]</c> marks one element step.</param>
    /// <param name="Depth">The collector depth at which the element is handed to its walk.</param>
    internal sealed record ReachShape(Type ElementType, Type Container, ReachContainer Kind, string Path, int Depth);

    /// <summary>One open slot: a member or item declared as <see cref="object" />.</summary>
    /// <param name="Owner">
    ///     The type that declares the slot's member; for a dictionary value or a list item, the type that declares the
    ///     collection.
    /// </param>
    /// <param name="Member">The declaring member's name.</param>
    /// <param name="Path">The declared path of the slot from the root.</param>
    /// <param name="Depth">The collector depth of the object that holds the slot.</param>
    internal sealed record ReachSlot(Type Owner, string Member, string Path, int Depth);
}
