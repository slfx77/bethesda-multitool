using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Reporting;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin.AssetPacking;

public class DialogueAudioCsvAssetCollectorTests
{
    [Theory]
    [InlineData(false, 0, "ExcludedUnbound")]
    [InlineData(true, 2, "UnboundRequested")]
    public async Task CollectAsync_UnboundAudioRequiresOptInAndPreservesSelectedIdentity(
        bool includeUnboundAudio, int expectedPaths, string expectedDisposition)
    {
        using var csv = new TempFile();
        const string voice = @"sound\voice\falloutnv.esm\maleadult01default\tempvdialogueulysses_greeting_00137139_1";
        File.WriteAllText(csv.Path,
            "File,FormID,Source,Text,ModelName,ModelSha256,ModelPath,ModelBytes\n" +
            $"{voice}.xma,00137139,whisper,Save the talk.,large-v3,abc123,C:\\models\\large.bin,123\n" +
            $"{voice}.ogg,00137139,whisper,Duplicate row.,small,def456,C:\\models\\small.bin,45\n");

        var result = await DialogueAudioCsvAssetCollector.CollectAsync(
            new RecordCollection(), null, [csv.Path], NullConversionProgressSink.Instance,
            CancellationToken.None, outputEspFileName: "converted.esp", includeUnboundAudio: includeUnboundAudio);

        Assert.Equal(expectedPaths, result.Paths.Count);
        Assert.Equal(0, result.RowsMatched);
        Assert.Equal(includeUnboundAudio ? 1 : 0, result.UnboundRowsIncluded);
        var row = Assert.Single(result.AuditRows!);
        Assert.Equal(1, row.RowOrdinal);
        Assert.False(row.IsBound);
        Assert.Equal(expectedDisposition, row.Disposition);
        Assert.Equal((uint)0x00137139, row.FormId);
        Assert.Equal((byte)1, row.ResponseNumber);
        Assert.Equal("abc123", row.ModelSha256);
        Assert.Equal("large-v3", row.ModelName);
        Assert.Equal("123", row.ModelBytes);
        var auditBase = csv.Path + ".archive";
        var auditPath = auditBase + ".dialogue-audio.json";
        try
        {
            new DialogueAudioPackingAudit(result.AuditRows!).Write(auditBase, "Complete");
            using var audit = System.Text.Json.JsonDocument.Parse(File.ReadAllText(auditPath));
            var identity = audit.RootElement.GetProperty("rows")[0].GetProperty("transcriptionModel");
            Assert.Equal(System.Text.Json.JsonValueKind.Null, identity.GetProperty("path").ValueKind);
            Assert.Equal("abc123", identity.GetProperty("sha256").GetString());
        }
        finally
        {
            File.Delete(auditPath);
        }
        Assert.Empty(result.PackPathRenames!);
        Assert.All(row.Requests, request => Assert.Equal(request.RequestedPath, request.PackPath));
        if (includeUnboundAudio)
        {
            Assert.Contains(voice + ".ogg", result.Paths);
            Assert.Contains(voice + ".lip", result.Paths);
        }
    }

    [Theory]
    [InlineData("Complete", "Packed")]
    [InlineData("Failed", "Prepared")]
    [InlineData("Cancelled", "Prepared")]
    public void AudioAudit_SeparatesPreparedBytesFromCompletedPacking(string status, string expectedOutcome)
    {
        using var csv = new TempFile();
        var output = csv.Path + ".dialogue-audio.json";
        try
        {
            const string request = @"sound\voice\falloutnv.esm\voice\topic_00137139_1.ogg";
            var audit = new DialogueAudioPackingAudit([
                new DialogueAudioPackingRow(csv.Path, 1, Path.ChangeExtension(request, ".xma"),
                    0x00137139, 1, "large-v3", "abc123", "123", false,
                    "UnboundRequested", [new DialogueAudioPackingRequest(request, request)])
            ]);
            audit.Record(request, new DataFolderResolution
            {
                Kind = AssetResolutionKind.ResolvedExact,
                ResolvedPath = Path.ChangeExtension(request, ".xma"),
                SourceFolderIndex = 0,
                Source = new LooseFileAssetSource
                {
                    AbsolutePath = "source.xma", NormalizedPath = Path.ChangeExtension(request, ".xma"),
                    IsXbox360 = true
                }
            }, "Prepared", request, [1, 2, 3]);
            audit.Write(csv.Path, status, status == "Complete" ? ["voices.bsa"] : []);

            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(output));
            var row = document.RootElement.GetProperty("rows")[0];
            Assert.Equal("Unbound", row.GetProperty("binding").GetString());
            Assert.Equal("abc123", row.GetProperty("transcriptionModel").GetProperty("sha256").GetString());
            var asset = row.GetProperty("assets")[0];
            Assert.Equal(expectedOutcome, asset.GetProperty("outcome").GetString());
            Assert.Equal("source.xma", asset.GetProperty("sourceContainer").GetString());
            Assert.Equal("039058c6f2c0cb492c533b0a4d14ef77cc0f78abccced5287d84a1a2011cfb81", asset.GetProperty("sha256").GetString());
        }
        finally
        {
            File.Delete(output);
        }
    }

    [Fact]
    public async Task CollectAsync_MissingPrototypeOverlayAudioCountsVanillaFallback()
    {
        var binding = new EmittedDialogueAudioBinding
        {
            SourceInfoFormId = 0x0010A1EC,
            SourceResponseNumber = 1,
            AllocatedInfoFormId = 0x0010A1EC,
            ResponseNumber = 1,
            ParentDialEditorId = "GREETING",
            IsRetailInfoOverlay = true
        };

        var result = await DialogueAudioCsvAssetCollector.CollectAsync(
            new RecordCollection(), null, [], NullConversionProgressSink.Instance,
            CancellationToken.None, audioBindings: [binding]);

        Assert.Equal(1, result.RetailOverlayFallbacks);
        Assert.Empty(result.Paths);
    }

    [Fact]
    public void CollectFromCsv_AddsOggAndLipRequestsForMatchedInfoFormIds()
    {
        using var csv = new TempFile();
        File.WriteAllText(csv.Path,
            """
            File,FormID,VoiceType,Speaker,Quest,Source,Text
            sound\voice\falloutnv.esm\maleadult01default\tempvdialogueulysses_greeting_00133fcd_1.xma,00133FCD,maleadult01default,,,whisper,"about time, a new face."
            sound\voice\falloutnv.esm\maleadult01default\tempvdialogueulysses_greeting_00137139_1.xma,00137139,maleadult01default,,,whisper,Save the talk.
            """);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = DialogueAudioCsvAssetCollector.CollectFromCsv(
            csv.Path,
            new HashSet<uint> { 0x00133FCD },
            paths);

        Assert.Equal(2, result.RowsRead);
        Assert.Equal(1, result.RowsMatched);
        Assert.Equal(2, result.PathsAdded);
        Assert.Contains(
            "sound\\voice\\falloutnv.esm\\maleadult01default\\tempvdialogueulysses_greeting_00133fcd_1.ogg",
            paths);
        Assert.Contains(
            "sound\\voice\\falloutnv.esm\\maleadult01default\\tempvdialogueulysses_greeting_00133fcd_1.lip",
            paths);
        Assert.DoesNotContain(
            "sound\\voice\\falloutnv.esm\\maleadult01default\\tempvdialogueulysses_greeting_00133fcd_1.xma",
            paths);
        Assert.DoesNotContain(
            "sound\\voice\\falloutnv.esm\\maleadult01default\\tempvdialogueulysses_greeting_00137139_1.ogg",
            paths);
    }

    [Fact]
    public void CollectFromCsv_RewritesPackPathForRemappedInfoFormId()
    {
        using var csv = new TempFile();
        File.WriteAllText(csv.Path,
            """
            File,FormID,VoiceType,Speaker,Quest,Source,Text
            sound\voice\falloutnv.esm\maleadult01default\tempvdialogueulysses_greeting_00133fcd_1.xma,00133FCD,maleadult01default,,,whisper,about time
            """);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // INFO with source FormID 0x00133FCD was remapped to allocated 0x01001234 — the
        // engine looks for the file under the output plugin's voice folder with the
        // allocated bottom-24-bit FormID 001234 in the filename.
        var remap = new Dictionary<uint, uint> { [0x00133FCDu] = 0x01001234u };
        var result = DialogueAudioCsvAssetCollector.CollectFromCsv(
            csv.Path,
            new HashSet<uint> { 0x00133FCD },
            paths,
            remap,
            "v37-xex43.esp",
            renames);

        Assert.Equal(1, result.RowsRead);
        Assert.Equal(1, result.RowsMatched);
        Assert.Equal(1, result.PathsRewrittenForNewEsp);

        // The resolveAs path stays master-shaped so the data-folder resolver still finds
        // the .xma bytes via extension swap.
        Assert.Contains(
            "sound\\voice\\falloutnv.esm\\maleadult01default\\tempvdialogueulysses_greeting_00133fcd_1.ogg",
            paths);

        // The pack-path rename redirects the BSA entry to the engine-shaped path.
        Assert.True(renames.TryGetValue(
            "sound\\voice\\falloutnv.esm\\maleadult01default\\tempvdialogueulysses_greeting_00133fcd_1.ogg",
            out var renamedOgg));
        Assert.Equal(
            "sound\\voice\\v37-xex43.esp\\maleadult01default\\tempvdialogueulysses_greeting_00001234_1.ogg",
            renamedOgg);
    }

    [Fact]
    public void RewritePathForNewEsp_PreservesNonRemappedPath()
    {
        // No remap, no ESP filename: paths pass through unchanged.
        var input = "sound\\voice\\falloutnv.esm\\maleadult01default\\tempvdialogueulysses_greeting_00133fcd_1.xma";
        var requests = DialogueAudioCsvAssetCollector.ExpandDialogueAudioRequests(input).ToList();

        Assert.Equal(2, requests.Count);
        foreach (var (resolveAs, packAs) in requests)
        {
            Assert.Equal(resolveAs, packAs);
        }
    }

    [Fact]
    public void RewritePathForNewEsp_OnlySwapsRecognizedFormIdToken()
    {
        // The filename's formid token must exactly match the source FormID — defensive
        // guard against rewriting filenames with a different shape (no underscore,
        // mismatched hex). Here the source FormID is 0xCAFE0BAD but the filename has
        // 0x00133FCD, so the rewriter should leave the filename alone (no rewrite).
        var result = DialogueAudioCsvAssetCollector.RewritePathForNewEsp(
            "sound\\voice\\falloutnv.esm\\voicetype\\stem_00133fcd_1.xma",
            0xCAFE0BADu,
            0x01005678u,
            "out.esp");

        // The dir gets rewritten (esm → esp), but the filename stays the same since the
        // source token doesn't match.
        Assert.Equal(
            "sound\\voice\\out.esp\\voicetype\\stem_00133fcd_1.xma",
            result);
    }

    [Fact]
    public void TryExtractTripleFromPath_ParsesCanonicalCsvPath()
    {
        // April-CSV shape: sound\voice\falloutnv.esm\<vt>\<topic_edid>_<fid8>_<resp>.xma
        var ok = DialogueAudioCsvAssetCollector.TryExtractTripleFromPath(
            "sound\\voice\\falloutnv.esm\\maleadult01default\\tempvdialogueulysses_greeting_00133fcd_1.xma",
            out var triple);

        Assert.True(ok);
        Assert.Equal("maleadult01default", triple.Voice);
        Assert.Equal("tempvdialogueulysses_greeting", triple.Topic);
        Assert.Equal((byte)1, triple.Resp);
    }

    [Fact]
    public void TryExtractTripleFromPath_RejectsMissingResponseNumber()
    {
        var ok = DialogueAudioCsvAssetCollector.TryExtractTripleFromPath(
            "sound\\voice\\falloutnv.esm\\maleadult01default\\stem.xma",
            out _);

        Assert.False(ok);
    }

    [Fact]
    public void TryExtractTripleFromPath_RejectsNonVoicePath()
    {
        var ok = DialogueAudioCsvAssetCollector.TryExtractTripleFromPath(
            "meshes\\armor\\armor_00133fcd_1.nif",
            out _);

        Assert.False(ok);
    }

    [Fact]
    public void CollectFromCsv_MatchesViaTripleKeyFallbackWhenFormIdDrifted()
    {
        // CSV references an April-era FormID (0x00133FCD) that doesn't exist in our remap
        // (no runtime ID from the captured dump matches). The triple-key index says the same line was
        // emitted under our allocated FormID 0x010040AB. The pack-path rewrite should
        // redirect onto the new ESP shape using the binding's allocated FormID.
        using var csv = new TempFile();
        File.WriteAllText(csv.Path,
            """
            File,FormID,VoiceType,Speaker,Quest,Source,Text
            sound\voice\falloutnv.esm\maleadult01default\tempvdialogueulysses_greeting_00133fcd_1.xma,00133FCD,maleadult01default,,,whisper,About time.
            """);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Empty dialogue FormID set + empty remap → the FormID-first path can't match.
        var dialogueFormIds = new HashSet<uint>();
        var bindings = new List<EmittedDialogueAudioBinding>
        {
            new()
            {
                AllocatedInfoFormId = 0x010040ABu,
                ParentDialEditorId = "tempvdialogueulysses_greeting",
                VoiceTypeEditorId = "maleadult01default",
                ResponseNumber = 1
            }
        };
        var tripleIndex = DialogueAudioCsvAssetCollector.BuildAudioBindingTripleIndex(bindings);

        var result = DialogueAudioCsvAssetCollector.CollectFromCsv(
            csv.Path, dialogueFormIds, paths,
            null,
            "v39-xex21.esp",
            renames,
            tripleIndex);

        Assert.Equal(1, result.RowsRead);
        Assert.Equal(1, result.RowsMatched);
        Assert.Equal(1, result.PathsRewrittenViaTriple);

        // resolveAs path stays master-shaped so the data-folder resolver finds bytes.
        Assert.Contains(
            "sound\\voice\\falloutnv.esm\\maleadult01default\\tempvdialogueulysses_greeting_00133fcd_1.ogg",
            paths);

        // pack rename redirects onto the output plugin's voice folder using the binding's
        // allocated FormID (bottom 24 bits = 0x0040AB → "000040ab").
        Assert.True(renames.TryGetValue(
            "sound\\voice\\falloutnv.esm\\maleadult01default\\tempvdialogueulysses_greeting_00133fcd_1.ogg",
            out var renamed));
        Assert.Equal(
            "sound\\voice\\v39-xex21.esp\\maleadult01default\\tempvdialogueulysses_greeting_000040ab_1.ogg",
            renamed);
    }

    [Fact]
    public void CollectFromCsv_PrefersFormIdMatchOverTripleFallback()
    {
        // When the CSV's FormID matches an emitted INFO directly via remap, we use that
        // path — the triple-key fallback only kicks in on FormID miss.
        using var csv = new TempFile();
        File.WriteAllText(csv.Path,
            """
            File,FormID,VoiceType,Speaker,Quest,Source,Text
            sound\voice\falloutnv.esm\maleadult01default\stem_aaaabbbb_1.xma,AAAABBBB,maleadult01default,,,,,
            """);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var dialogueFormIds = new HashSet<uint> { 0xAAAABBBBu };
        var remap = new Dictionary<uint, uint> { [0xAAAABBBBu] = 0x01001111u };
        // A binding exists for the same (vt, topic, resp) but with a DIFFERENT allocated
        // FormID. The FormID-first path must win and use 0x01001111, not 0x02002222.
        var bindings = new List<EmittedDialogueAudioBinding>
        {
            new()
            {
                AllocatedInfoFormId = 0x02002222u,
                ParentDialEditorId = "stem",
                VoiceTypeEditorId = "maleadult01default",
                ResponseNumber = 1
            }
        };

        var result = DialogueAudioCsvAssetCollector.CollectFromCsv(
            csv.Path, dialogueFormIds, paths,
            remap,
            "v39-out.esp",
            renames,
            DialogueAudioCsvAssetCollector.BuildAudioBindingTripleIndex(bindings));

        Assert.Equal(1, result.RowsMatched);
        Assert.Equal(0, result.PathsRewrittenViaTriple);
        Assert.True(renames.TryGetValue(
            "sound\\voice\\falloutnv.esm\\maleadult01default\\stem_aaaabbbb_1.ogg",
            out var renamed));
        // FormID-first remap used the allocated FormID 0x01001111 (bottom 24 = 0x001111).
        Assert.Contains("v39-out.esp", renamed);
        Assert.Contains("00001111", renamed);
    }

    [Fact]
    public void CollectFromCsv_HandlesQuotedMultilineText()
    {
        using var csv = new TempFile();
        File.WriteAllText(csv.Path,
            "File,FormID,VoiceType,Speaker,Quest,Source,Text\r\n" +
            "sound\\voice\\falloutnv.esm\\creatureghoul\\tempvdialoguej_greeting_0008d1b4_1.xma," +
            "0008D1B4,creatureghoul,,Jason Bright's Dialog,whisper,\"Hello,\r\nWanderer.\"\r\n");

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = DialogueAudioCsvAssetCollector.CollectFromCsv(
            csv.Path,
            new HashSet<uint> { 0x0008D1B4 },
            paths);

        Assert.Equal(1, result.RowsRead);
        Assert.Equal(1, result.RowsMatched);
        Assert.Contains(
            "sound\\voice\\falloutnv.esm\\creatureghoul\\tempvdialoguej_greeting_0008d1b4_1.ogg",
            paths);
    }

    [Fact]
    public void CollectFromCsv_MasterOverride_RewritesResolveAsToBaselineEngineShape()
    {
        // CSV row references a master INFO (FormID preserved through conversion, NOT
        // remapped). The proto-shape path uses the proto-era voice type folder
        // ("creaturesupermutant") and a "temp" prefix on the topic stem — neither
        // resolves against vanilla. The binding stores the engine-shape components
        // (creatureuniquemarcus + vdialoguejacobs), so the collector should swap the
        // resolveAs onto the master-baseline engine-shape path. The runtime engine
        // falls back to the master file's voice folder when our ESP doesn't ship audio,
        // so this is purely a noise-reduction in the missing report.
        using var csv = new TempFile();
        File.WriteAllText(csv.Path,
            """
            File,FormID,VoiceType,Speaker,Quest,Source,Text
            sound\voice\falloutnv.esm\creaturesupermutant\tempvdialoguej_vdialoguejacobs_0013de80_1.xma,0013DE80,creaturesupermutant,Marcus,Jacobstown NPC Dialogue,whisper,line.
            """);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var dialogueFormIds = new HashSet<uint> { 0x0013DE80u };
        // No remap: master-override case.
        var bindings = new List<EmittedDialogueAudioBinding>
        {
            new()
            {
                AllocatedInfoFormId = 0x0013DE80u,
                ParentDialEditorId = "vdialoguejacobs",
                VoiceTypeEditorId = "creatureuniquemarcus",
                QuestEditorId = "vdialoguej",
                ResponseNumber = 1
            }
        };
        var allocIndex = DialogueAudioCsvAssetCollector.BuildAudioBindingByAllocatedIndex(bindings);

        var result = DialogueAudioCsvAssetCollector.CollectFromCsv(
            csv.Path, dialogueFormIds, paths,
            null,
            "v58-xex22.esp",
            renames,
            bindingsByAllocated: allocIndex);

        Assert.Equal(1, result.RowsRead);
        Assert.Equal(1, result.RowsMatched);

        // The proto-shape resolveAs is gone — replaced with the master engine-shape path
        // that lives in FNV vanilla baseline.
        Assert.DoesNotContain(
            "sound\\voice\\falloutnv.esm\\creaturesupermutant\\tempvdialoguej_vdialoguejacobs_0013de80_1.ogg",
            paths);
        Assert.DoesNotContain(
            "sound\\voice\\falloutnv.esm\\creaturesupermutant\\tempvdialoguej_vdialoguejacobs_0013de80_1.lip",
            paths);

        // Engine-shape master path is requested instead — vanilla's BSA ships it here.
        Assert.Contains(
            "sound\\voice\\falloutnv.esm\\creatureuniquemarcus\\vdialoguej_vdialoguejacobs_0013de80_1.ogg",
            paths);
        Assert.Contains(
            "sound\\voice\\falloutnv.esm\\creatureuniquemarcus\\vdialoguej_vdialoguejacobs_0013de80_1.lip",
            paths);

        // packAs stays at the engine-shape under our ESP token — if baseline somehow
        // misses (e.g. FO3-routed binding), the packer still routes bytes correctly.
        Assert.True(renames.TryGetValue(
            "sound\\voice\\falloutnv.esm\\creatureuniquemarcus\\vdialoguej_vdialoguejacobs_0013de80_1.ogg",
            out var renamed));
        Assert.Equal(
            "sound\\voice\\v58-xex22.esp\\creatureuniquemarcus\\vdialoguej_vdialoguejacobs_0013de80_1.ogg",
            renamed);
    }

    [Fact]
    public void CollectFromCsv_NewInfoRemap_KeepsProtoShapeResolveAs()
    {
        // For NEW INFOs (FormID remapped from proto to our allocator's allocated FormID),
        // vanilla has nothing — the proto data folder is the only source. The proto-shape
        // resolveAs MUST stay so the data-folder resolver can find the bytes via the
        // April / July dialogue folder's actual proto-era files. Only the packAs gets
        // rewritten onto the engine-shape under our ESP token. Verifies the master-shape
        // rewrite is gated on sourceFormId == allocatedFormId.
        using var csv = new TempFile();
        File.WriteAllText(csv.Path,
            """
            File,FormID,VoiceType,Speaker,Quest,Source,Text
            sound\voice\falloutnv.esm\maleadult01default\tempvdialogueulysses_greeting_00133fcd_1.xma,00133FCD,maleadult01default,,,whisper,line.
            """);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var dialogueFormIds = new HashSet<uint> { 0x00133FCDu };
        var remap = new Dictionary<uint, uint> { [0x00133FCDu] = 0x01001234u };
        var bindings = new List<EmittedDialogueAudioBinding>
        {
            new()
            {
                AllocatedInfoFormId = 0x01001234u,
                ParentDialEditorId = "vdialogueulysses_greeting",
                VoiceTypeEditorId = "maleadult01default",
                QuestEditorId = "vdialogueulysses",
                ResponseNumber = 1
            }
        };
        var allocIndex = DialogueAudioCsvAssetCollector.BuildAudioBindingByAllocatedIndex(bindings);

        var result = DialogueAudioCsvAssetCollector.CollectFromCsv(
            csv.Path, dialogueFormIds, paths,
            remap,
            "v58-xex22.esp",
            renames,
            bindingsByAllocated: allocIndex);

        Assert.Equal(1, result.RowsRead);
        Assert.Equal(1, result.RowsMatched);

        // Proto-shape resolveAs stays for new INFOs — that's where the proto data folder
        // ships the bytes.
        Assert.Contains(
            "sound\\voice\\falloutnv.esm\\maleadult01default\\tempvdialogueulysses_greeting_00133fcd_1.ogg",
            paths);
        Assert.DoesNotContain(
            "sound\\voice\\falloutnv.esm\\maleadult01default\\vdialogueulysses_greeting_00001234_1.ogg",
            paths);
    }

    [Fact]
    public void CollectFromCsv_RetailOverlay_ResolvesPrototypeAudioAndPacksToRetailSlot()
    {
        using var csv = new TempFile();
        File.WriteAllText(csv.Path,
            "File,FormID,VoiceType,Speaker,Quest,Source,Text\n" +
            "sound\\voice\\falloutnv.esm\\femaleadult01default\\tempgreeting_0010a1ec_1.xma," +
            "0010A1EC,femaleadult01default,Sunny Smiles,VCG02,whisper,Prototype first meet\n");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var binding = new EmittedDialogueAudioBinding
        {
            SourceInfoFormId = 0x0010A1EC,
            SourceResponseNumber = 1,
            AllocatedInfoFormId = 0x0010A1EC,
            ResponseNumber = 1,
            ParentDialEditorId = "GREETING",
            VoiceTypeEditorId = "femaleadult01default",
            QuestEditorId = "VCG02",
            ResponseText = "Prototype first meet",
            IsRetailInfoOverlay = true
        };

        var result = DialogueAudioCsvAssetCollector.CollectFromCsv(
            csv.Path,
            new HashSet<uint> { 0x0010A1EC },
            paths,
            outputEspFileName: "v122.esp",
            packPathRenames: renames,
            bindingsBySource: DialogueAudioCsvAssetCollector.BuildAudioBindingBySourceIndex([binding]));

        Assert.Equal(1, result.RowsMatched);
        var prototypePath =
            "sound\\voice\\falloutnv.esm\\femaleadult01default\\tempgreeting_0010a1ec_1.ogg";
        Assert.Contains(prototypePath, paths);
        Assert.True(renames.TryGetValue(prototypePath, out var packPath));
        Assert.Contains("sound\\voice\\v122.esp\\femaleadult01default\\", packPath,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("0010a1ec_1.ogg", packPath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CollectFromCsv_RehomedResponse_UsesSourceSlotAndAllocatedTarget()
    {
        using var csv = new TempFile();
        File.WriteAllText(csv.Path,
            "File,FormID,Text\n" +
            "sound\\voice\\falloutnv.esm\\femaleadult01default\\tempgreeting_0010a1ec_7.xma," +
            "0010A1EC,Cut response\n");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var binding = new EmittedDialogueAudioBinding
        {
            SourceInfoFormId = 0x0010A1EC,
            SourceResponseNumber = 7,
            AllocatedInfoFormId = 0x01004567,
            ResponseNumber = 1,
            ParentDialEditorId = "DmpCut_0010A1EC",
            VoiceTypeEditorId = "femaleadult01default",
            QuestEditorId = "VCG02",
            ResponseText = "Cut response"
        };
        var sourceIndex = DialogueAudioCsvAssetCollector.BuildAudioBindingBySourceIndex([binding]);

        var result = DialogueAudioCsvAssetCollector.CollectFromCsv(
            csv.Path,
            new HashSet<uint> { 0x0010A1EC },
            paths,
            outputEspFileName: "v122.esp",
            packPathRenames: renames,
            bindingsBySource: sourceIndex);

        Assert.Equal(1, result.RowsMatched);
        Assert.Contains(
            "sound\\voice\\falloutnv.esm\\femaleadult01default\\tempgreeting_0010a1ec_7.ogg",
            paths);
        Assert.Contains(renames.Values, path =>
            path.Contains("v122.esp", StringComparison.OrdinalIgnoreCase)
            && path.Contains("00004567_1.ogg", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class TempFile : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"dialogue-audio-csv-{Guid.NewGuid():N}.csv");

        public void Dispose()
        {
            try
            {
                if (File.Exists(Path))
                {
                    File.Delete(Path);
                }
            }
            catch
            {
                // Best-effort cleanup.
            }
        }
    }
}
