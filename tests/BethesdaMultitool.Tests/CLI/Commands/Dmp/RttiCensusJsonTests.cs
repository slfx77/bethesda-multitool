using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using BethesdaMultitool.CLI.Commands.Dmp;
using BethesdaMultitool.Core.Minidump;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Dmp;

/// <summary>
///     Pins the <c>rtti --census-all</c> report after its move from reflection JSON to source-generated metadata
///     (Phase F P76, the IL2026 pair in <see cref="RttiCommand" />).
///     <para>
///         The oracle is the reflection serializer with the options the command used before: indented, camelCase,
///         nulls written. The fixture carries null build types, timestamps and base-class lists beside populated ones,
///         get-only dictionaries, nested per-dump entries and names that need escaping, so byte equality fails on a
///         dropped null, a skipped get-only property, a renamed or reordered member or a changed escape.
///     </para>
/// </summary>
public sealed class RttiCensusJsonTests
{
    private static readonly JsonSerializerOptions LegacyOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };

    [Fact]
    public void CensusReport_IsByteIdenticalToTheLegacyReflectionDocument()
    {
        var report = PopulatedReport();

        Assert.Equal(JsonSerializer.Serialize(report, LegacyOptions), RttiCommand.FormatCensusReportJson(report));
    }

    [Fact]
    public void CensusReport_WritesGetOnlyDictionariesAndNulls()
    {
        using var document = JsonDocument.Parse(RttiCommand.FormatCensusReportJson(PopulatedReport()));
        var classes = document.RootElement.GetProperty("classes");

        Assert.Equal(150_000, classes[0].GetProperty("instancesByBuildType").GetProperty("Release Beta").GetInt32());
        Assert.Equal(JsonValueKind.Null, classes[1].GetProperty("baseClassNames").ValueKind);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("dumps")[1].GetProperty("buildType").ValueKind);
        Assert.Equal(0x82041204u,
            document.RootElement.GetProperty("dumps")[0].GetProperty("entries")[0].GetProperty("rtti")
                .GetProperty("vtableVA").GetUInt32());
    }

    private static AggregatedCensusReport PopulatedReport()
    {
        var tesForm = new AggregatedCensusEntry { ClassName = "TESIdleForm", IsTesForm = true, TotalInstances = 150_123, DumpsPresent = 2, BaseClassNames = ["TESForm", "BaseFormComponent"] };
        tesForm.InstancesByBuildType["Release Beta"] = 150_000;
        tesForm.InstancesByBuildType["Debug"] = 123;
        tesForm.InstancesByDump["xex1.dmp"] = 150_000;
        tesForm.InstancesByDump["caf\u00e9 <2>.dmp"] = 123;

        var plain = new AggregatedCensusEntry { ClassName = "NiNode<\"T\">", TotalInstances = 7, DumpsPresent = 1, BaseClassNames = null };
        plain.InstancesByBuildType["Unknown"] = 7;
        plain.InstancesByDump["xex1.dmp"] = 7;

        var rtti = new RttiResult
        {
            VtableVA = 0x82041204,
            ClassName = "TESIdleForm",
            MangledName = ".?AVTESIdleForm@@",
            ObjectOffset = 0,
            BaseClasses =
            [
                new RttiBaseClass { ClassName = "TESIdleForm", MangledName = ".?AVTESIdleForm@@", MemberDisplacement = 0, NumContainedBases = 2 },
                new RttiBaseClass { ClassName = "TESForm", MangledName = ".?AVTESForm@@", MemberDisplacement = -4, NumContainedBases = 1 }
            ],
            HasMultipleInheritance = false
        };
        var orphan = new RttiResult { VtableVA = 0x82000010, ClassName = "Orphan", MangledName = ".?AVOrphan@@", BaseClasses = null, HasMultipleInheritance = true };

        return new AggregatedCensusReport
        {
            TotalDumps = 2,
            TotalClasses = 2,
            TotalInstances = 150_130,
            TesFormClasses = 1,
            Classes = [tesForm, plain],
            Dumps =
            [
                new DumpCensusResult
                {
                    FileName = "xex1.dmp", FilePath = "D:\\dumps\\xex1.dmp", BuildType = "Release Beta", PeTimestamp = 0x4C3F2A10,
                    ClassCount = 2, TotalInstances = 150_007,
                    Entries =
                    [
                        new CensusEntry { Rtti = rtti, InstanceCount = 150_000, IsTesForm = true },
                        new CensusEntry { Rtti = orphan, InstanceCount = 7 }
                    ]
                },
                new DumpCensusResult
                {
                    FileName = "caf\u00e9 <2>.dmp", FilePath = "D:\\dumps\\caf\u00e9 <2>.dmp", BuildType = null, PeTimestamp = null,
                    ClassCount = 1, TotalInstances = 123, Entries = []
                }
            ]
        };
    }
}
