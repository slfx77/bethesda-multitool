using System.Xml.Linq;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Decoding.NifPackedStructTestSupport;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;

/// <summary>
///     The schema confirms the packed struct types the way it confirms the bulk element types: the embedded nif.xml
///     admits exactly BSVertexData and BSVertexDataSSE, whose conditions name only the argument. Controls: the same
///     schema with one field added to BSVertexData whose condition names another field, or one Ref field, no longer
///     admits it, and a Fallout 76 shape then decodes element by element to the same tree.
/// </summary>
public sealed class NifPackedStructAdmissionTests
{
    private static readonly string[] VertexStructs =
    [
        "BSVertexData",
        "BSVertexDataSSE"
    ];

    private static readonly string[] SseOnly =
    [
        "BSVertexDataSSE"
    ];

    /// <summary>The embedded schema admits exactly the two vertex structs; the empty set admits nothing.</summary>
    [Fact]
    public void EmbeddedSchema_AdmitsExactlyTheVertexStructs()
    {
        var admitted = NifPackedStructAdmission.Build(NifSchema.LoadEmbedded());

        Assert.Equal(VertexStructs, admitted.Order(StringComparer.Ordinal));
        Assert.Empty(NifPackedStructAdmission.None);
    }

    /// <summary>
    ///     A BSVertexData field whose condition names a field (never true: a normbyte is never above 255), or a Ref field
    ///     behind an attribute bit no shape sets, is refused; the shape then decodes element by element, to the tree of
    ///     the embedded schema's generic decode.
    /// </summary>
    [Theory]
    [InlineData("byte", "Bitangent Y #GT# 255")]
    [InlineData("Ref", "(#ARG# #BITAND# 0x800) != 0")]
    public void ExtraField_IsRefused_AndDecodesGenerically(string type, string condition)
    {
        var schema = SchemaWithExtraField(type, condition);
        Assert.Equal(SseOnly, NifPackedStructAdmission.Build(schema).Order(StringComparer.Ordinal));

        const int attributes = BsVertexAttributes.Vertex | BsVertexAttributes.Uvs | BsVertexAttributes.Normals |
                               BsVertexAttributes.Tangents;
        var bytes = Scene(155, attributes, 5, 3);
        var refused = OpenPacked(bytes, schema).Decode(ShapeBlock, NifDecodeMode.Strict);
        var generic = OpenGeneric(bytes).Decode(ShapeBlock, NifDecodeMode.Strict);

        Assert.IsNotType<NifPackedStructArray>(refused.Root.Get<NifArrayValue>("Vertex Data").Items);
        AssertSameBlock(generic, refused);
    }

    /// <summary>The embedded nif.xml with one field appended to BSVertexData.</summary>
    private static NifSchema SchemaWithExtraField(string type, string condition)
    {
        var assembly = typeof(NifSchema).Assembly;
        var resource = assembly.GetManifestResourceNames()
            .First(name => name.EndsWith("nif.xml", StringComparison.OrdinalIgnoreCase));
        XDocument document;
        using (var stream = assembly.GetManifestResourceStream(resource)!)
        {
            document = XDocument.Load(stream);
        }

        var vertexData = document.Root!.Elements("struct")
            .Single(element => (string?)element.Attribute("name") == "BSVertexData");
        vertexData.Add(new XElement("field",
            new XAttribute("name", "Probe"),
            new XAttribute("type", type),
            new XAttribute("cond", condition)));
        using var modified = new MemoryStream();
        document.Save(modified);
        modified.Position = 0;
        return NifSchema.LoadFromStream(modified);
    }
}
