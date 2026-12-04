using BethesdaMultitool.Core.Semantic.LoadOrder;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Dialogue;

public sealed class DialogueViewRecordReferenceTests
{
    [Fact]
    public void FileAndLoadOrderInterpretationsMustAgreeWhenBothExist()
    {
        var primary = Path.GetFullPath("Primary.esp");
        var other = Path.GetFullPath("Other.esp");
        var order = PluginLoadOrder.Create([primary, other], true, path => path == primary ? ["Missing.esm"] : []);
        LoadOrderRecordVersion Version(string path, uint local, string editor, uint flags = 0)
        {
            var id = order.Map(path, local);
            return new(Path.GetFileName(path), path, local, id.LoadOrderFormId, "DIAL", editor, flags, 0, id.WasClamped);
        }
        var index = LoadOrderRecordIndex.Create(order, [
            Version(primary, 0x01000A00, "ExactOnly"), Version(primary, 0x01000B00, "Physical"),
            Version(other, 0x00000B00, "DifferentGlobal"), Version(other, 0x00000C00, "GlobalOnly"),
            Version(primary, 0x01000D00, "Deleted", 0x20), Version(primary, 0x01000E00, "Duplicate"),
            Version(primary, 0x01000E00, "DuplicateAgain"), Version(primary, 0x03000F00, "Clamped")]);
        Assert.Equal(0x00000A00u, DialogueViewRecordReference.Resolve(order, index, primary, 0x01000A00));
        Assert.Null(DialogueViewRecordReference.Resolve(order, index, primary, 0x01000B00));
        Assert.Equal(0x01000C00u, DialogueViewRecordReference.Resolve(order, index, primary, 0x01000C00));
        Assert.Null(DialogueViewRecordReference.Resolve(order, index, primary, 0x01000D00));
        Assert.Null(DialogueViewRecordReference.Resolve(order, index, primary, 0x01000E00));
        Assert.Null(DialogueViewRecordReference.Resolve(order, index, primary, 0x03000F00));
    }
}
