using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Worlds.Shadowkey;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>The <c>.ent</c> rows of one zone that name one <c>entities.txt</c> id, and how many.</summary>
/// <param name="Zone">The zone's stem.</param>
/// <param name="Rows">The rows of that zone naming the id.</param>
internal sealed record ShadowkeyPlacementZoneRows(string Zone, int Rows);

/// <summary>
///     The definition and shop records of a Shadowkey (2004, N-Gage) application directory: one <c>SDEF</c> per row of
///     <c>entities.txt</c> (plain text) and one <c>SPRD</c> per record of <c>products.dat</c> (LITTLE-endian, the
///     N-Gage's ARM; its bytes are read only by <see cref="ShadowkeyProductTable.Parse" />), joined to each other by the
///     id both carry and named through <c>stringtable.eng</c>.
///     <list type="bullet">
///         <item>
///             <c>SDEF</c>: FormID <see cref="ShadowkeyRecordSource.DefinitionDomain" /> and the row's id
///             (<see cref="ShadowkeyRecordSource.DefinitionFormId" />), EditorID <c>Entity</c> and the id in at least four
///             digits (<c>Entity0700</c>). Fields in this order: <c>Id</c> (uint), <c>ModelIndex</c>, <c>ModelFile</c>
///             (the global <c>models.txt</c> row's file, when it holds the slot), <c>Kind</c>, <c>KindName</c> (BMT's
///             name, measured from the scripts each kind points at: <see cref="ShadowkeyWorldLegend.KindName" />; only for
///             a kind it names), <c>Name</c> (column 4 verbatim, <c>!</c> kept), <c>IsPlaceholder</c>, <c>ScriptFound</c>
///             (only for a row that is not a placeholder: whether the script index holds a file of that path, by
///             <see cref="ShadowkeyScriptFiles.Normalize" />; InitLevel never loads an <c>entities.txt</c> name, so this
///             says only that the file exists), <c>PlacementCount</c> (the <c>.ent</c> rows of every zone naming the id,
///             the 42 retail start rows of id 1 included), <c>ZonesPlacing</c> (<c>stem rows</c> per zone, in visit order,
///             when there is one) and <c>ProductListed</c> (when <c>products.dat</c> was read). FULL: the English name of
///             the product of the same id when there is one and it is not empty, else <c>Name</c>.
///         </item>
///         <item>
///             <c>SPRD</c>: FormID <see cref="ShadowkeyRecordSource.ProductDomain" /> and the product's id
///             (<see cref="ShadowkeyRecordSource.ProductFormId" />), EditorID <c>Product</c> and the id in at least four
///             digits. Fields in this order: <c>Id</c> (int), <c>Type</c> (int), <c>TypeName</c> (<see cref="TypeName" />,
///             for the five known values), <c>Cost</c> (long), <c>Rating</c>, <c>ArmorSlot</c>, <c>NameStringId</c>,
///             <c>Name</c> (when the English table holds the id), <c>DescriptionStringId</c>, <c>Description</c> (the
///             same), <c>UsableBy</c> (<see cref="ClassNames" />); when <c>entities.txt</c> was read, <c>EntityFound</c>,
///             and for a found row <c>EntityName</c>, <c>EntityKind</c>, <c>EntityKindName</c> (when named) and
///             <c>KindMatchesType</c> (the row's kind is one of <see cref="KindsOf" /> the type). FULL: the English name
///             on one line, none when it is empty or not held.
///         </item>
///     </list>
///     <para>
///         The type-to-kind join is measured, not read from the program: on retail 279 of 279 products land on an
///         <c>entities.txt</c> row of the kinds <see cref="KindsOf" /> lists (2026-12-02; docs/formats/reference/shadowkey.md).
///         Merchants do not price from <c>products.dat</c> alone: their scripts pass their own price and quantity to
///         <c>AddProduct</c> (<see cref="ShadowkeyProductTable" />), which these records do not read.
///     </para>
/// </summary>
internal static class ShadowkeyDefinitionRecords
{
    /// <summary>The nine class names in the order the flag bytes are stored (string-table entries 32 to 40).</summary>
    private static readonly string[] ClassNameList =
        ["Assassin", "Barbarian", "Battlemage", "Knight", "Nightblade", "Rogue", "Spellsword", "Sorcerer", "Thief"];

    /// <summary>
    ///     The <c>entities.txt</c> kinds a product type lands on, measured on the 279 retail records: key item 3, weapon
    ///     4, spell 5 and 14, armor 6 and 15, consumable 9; none for any other value.
    /// </summary>
    /// <param name="type">The product's type.</param>
    /// <returns>The kinds.</returns>
    public static IReadOnlyList<int> KindsOf(ShadowkeyProductType type)
    {
        return type switch
        {
            ShadowkeyProductType.KeyItem => [3],
            ShadowkeyProductType.Weapon => [4],
            ShadowkeyProductType.Spell => [5, 14],
            ShadowkeyProductType.Armor => [6, 15],
            ShadowkeyProductType.Consumable => [9],
            _ => []
        };
    }

    /// <summary>The name of a product type, worded as the kind names are; null for a value retail does not use.</summary>
    /// <param name="type">The product's type.</param>
    /// <returns>The name, or null.</returns>
    public static string? TypeName(ShadowkeyProductType type)
    {
        return type switch
        {
            ShadowkeyProductType.KeyItem => "key item",
            ShadowkeyProductType.Weapon => "weapon",
            ShadowkeyProductType.Spell => "spell",
            ShadowkeyProductType.Armor => "armor",
            ShadowkeyProductType.Consumable => "consumable",
            _ => null
        };
    }

    /// <summary>
    ///     The classes a product is usable by: <c>all classes</c> when all nine are flagged, <c>none</c> when none is,
    ///     else the flagged names in stored order joined by ", ".
    /// </summary>
    /// <param name="classes">The flags.</param>
    /// <returns>The text.</returns>
    public static string ClassNames(ShadowkeyClasses classes)
    {
        if ((classes & ShadowkeyClasses.All) == ShadowkeyClasses.All)
        {
            return "all classes";
        }

        var names = new List<string>(ClassNameList.Length);
        for (var c = 0; c < ClassNameList.Length; c++)
        {
            if (((int)classes & (1 << c)) != 0)
            {
                names.Add(ClassNameList[c]);
            }
        }

        return names.Count == 0 ? "none" : string.Join(", ", names);
    }

    /// <summary>The EditorID of the definition record of <paramref name="id" />: <c>Entity</c> and the id in at least four digits.</summary>
    /// <param name="id">The row's id.</param>
    /// <returns>The EditorID, for example <c>Entity0700</c>.</returns>
    public static string DefinitionEditorIdOf(uint id)
    {
        return string.Create(CultureInfo.InvariantCulture, $"Entity{id:D4}");
    }

    /// <summary>The EditorID of the product record of <paramref name="id" />: <c>Product</c> and the id in at least four digits.</summary>
    /// <param name="id">The product's id.</param>
    /// <returns>The EditorID, for example <c>Product0700</c>.</returns>
    public static string ProductEditorIdOf(int id)
    {
        return string.Create(CultureInfo.InvariantCulture, $"Product{id:D4}");
    }

    /// <summary>One definition record per row of <paramref name="entities" />, in file order (see the type summary).</summary>
    /// <param name="entities">The parsed <c>entities.txt</c>.</param>
    /// <param name="models">The global <c>models.txt</c>, or null.</param>
    /// <param name="products">The parsed <c>products.dat</c>, or null when the install ships none.</param>
    /// <param name="english">The English texts by id, or null.</param>
    /// <param name="scriptKeys">The keys of the script index.</param>
    /// <param name="placements">Per id, the zones whose <c>.ent</c> rows name it, in visit order.</param>
    /// <param name="cancellationToken">Checked before each record.</param>
    /// <returns>The records.</returns>
    /// <exception cref="InvalidDataException">An id is past the 24-bit FormID index.</exception>
    public static List<GenericEsmRecord> BuildDefinitions(
        ShadowkeyEntityTable entities,
        ShadowkeyModelTable? models,
        ShadowkeyProductTable? products,
        IReadOnlyList<string>? english,
        IReadOnlySet<string> scriptKeys,
        IReadOnlyDictionary<uint, List<ShadowkeyPlacementZoneRows>> placements,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentNullException.ThrowIfNull(scriptKeys);
        ArgumentNullException.ThrowIfNull(placements);

        Dictionary<uint, ShadowkeyProduct>? productById = null;
        if (products is not null)
        {
            productById = new Dictionary<uint, ShadowkeyProduct>(products.Products.Count);
            foreach (var product in products.Products)
            {
                productById.TryAdd(product.Id, product);
            }
        }

        var records = new List<GenericEsmRecord>(entities.Entities.Count);
        foreach (var entity in entities.Entities)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Id"] = entity.Id,
                ["ModelIndex"] = entity.ModelIndex
            };

            if (models?.Find(entity.ModelIndex) is { } model)
            {
                fields["ModelFile"] = model.File;
            }

            fields["Kind"] = entity.Kind;
            if (ShadowkeyWorldLegend.KindName(entity.Kind) is { } kindName)
            {
                fields["KindName"] = kindName;
            }

            fields["Name"] = entity.Name;
            fields["IsPlaceholder"] = entity.IsPlaceholder;
            if (!entity.IsPlaceholder)
            {
                fields["ScriptFound"] = scriptKeys.Contains(ShadowkeyScriptFiles.Normalize(entity.Name));
            }

            var rows = placements.GetValueOrDefault(entity.Id);
            var count = rows?.Sum(static row => row.Rows) ?? 0;
            fields["PlacementCount"] = count;
            if (rows is { Count: > 0 })
            {
                fields["ZonesPlacing"] = string.Join(", ", rows.Select(static row =>
                    string.Create(CultureInfo.InvariantCulture, $"{row.Zone} {row.Rows}")));
            }

            string? productName = null;
            if (productById is not null)
            {
                var listed = productById.TryGetValue(entity.Id, out var product);
                fields["ProductListed"] = listed;
                if (listed && TextOf(english, product!.NameStringId) is { Length: > 0 } text)
                {
                    productName = ClassicRecordNaming.Summarize(text);
                }
            }

            records.Add(new GenericEsmRecord
            {
                FormId = ShadowkeyRecordSource.DefinitionFormId(entity.Id),
                RecordType = ShadowkeyRecordSource.DefinitionRecordType,
                EditorId = DefinitionEditorIdOf(entity.Id),
                FullName = productName is { Length: > 0 } ? productName : entity.Name,
                Fields = fields
            });
        }

        return records;
    }

    /// <summary>One product record per record of <paramref name="products" />, in file order (see the type summary).</summary>
    /// <param name="products">The parsed <c>products.dat</c>.</param>
    /// <param name="entities">The parsed <c>entities.txt</c>, or null.</param>
    /// <param name="english">The English texts by id, or null.</param>
    /// <param name="cancellationToken">Checked before each record.</param>
    /// <returns>The records.</returns>
    public static List<GenericEsmRecord> BuildProducts(
        ShadowkeyProductTable products,
        ShadowkeyEntityTable? entities,
        IReadOnlyList<string>? english,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(products);

        var records = new List<GenericEsmRecord>(products.Products.Count);
        foreach (var product in products.Products)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Id"] = (int)product.Id,
                ["Type"] = (int)product.Type
            };

            if (TypeName(product.Type) is { } typeName)
            {
                fields["TypeName"] = typeName;
            }

            fields["Cost"] = (long)product.Cost;
            fields["Rating"] = (int)product.Rating;
            fields["ArmorSlot"] = (int)product.ArmorSlot;
            fields["NameStringId"] = (int)product.NameStringId;
            var name = TextOf(english, product.NameStringId);
            if (name is not null)
            {
                fields["Name"] = name;
            }

            fields["DescriptionStringId"] = (int)product.DescriptionStringId;
            if (TextOf(english, product.DescriptionStringId) is { } description)
            {
                fields["Description"] = description;
            }

            fields["UsableBy"] = ClassNames(product.UsableBy);

            if (entities is not null)
            {
                var definition = entities.Find(product.Id);
                fields["EntityFound"] = definition is not null;
                if (definition is not null)
                {
                    fields["EntityName"] = definition.Name;
                    fields["EntityKind"] = definition.Kind;
                    if (ShadowkeyWorldLegend.KindName(definition.Kind) is { } kindName)
                    {
                        fields["EntityKindName"] = kindName;
                    }

                    fields["KindMatchesType"] = KindsOf(product.Type).Contains(definition.Kind);
                }
            }

            var summary = name is null ? string.Empty : ClassicRecordNaming.Summarize(name);
            records.Add(new GenericEsmRecord
            {
                FormId = ShadowkeyRecordSource.ProductFormId(product.Id),
                RecordType = ShadowkeyRecordSource.ProductRecordType,
                EditorId = ProductEditorIdOf(product.Id),
                FullName = summary.Length == 0 ? null : summary,
                Fields = fields
            });
        }

        return records;
    }

    /// <summary>The English text of <paramref name="id" />, or null when no table was read or it does not hold the id.</summary>
    private static string? TextOf(IReadOnlyList<string>? english, int id)
    {
        return english is not null && id >= 0 && id < english.Count ? english[id] : null;
    }
}
