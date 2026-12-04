using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>One draw world's 3dfx palette and named TEXBSI frame-zero images.</summary>
internal sealed class RedguardFxSceneArt
{
    private readonly IGameFileSystem _files;
    private readonly byte[]? _rgb;
    private readonly string _paletteNote;
    private readonly Dictionary<(int Archive, int Record), Picture> _pictures = [];
    private long _remainingPixels = RedguardSceneMemory.TextureWorkingAllowance / 32;
    private int _lastArchive = -1;
    private byte[]? _lastSet;

    public RedguardFxSceneArt(IGameFileSystem files, string? worldPalette)
    {
        _files = files;
        var name = EnginePath.FileName(worldPalette ?? string.Empty);
        if (name.EndsWith(".COL", StringComparison.OrdinalIgnoreCase) && !name.Contains(':') &&
            RedguardFxPalette.DecodeWorldRgb(files.TryReadAllBytesBounded(name, Palette.ColFileLength)?.Data) is { } rgb)
        {
            _rgb = rgb;
            _paletteNote = $"FXART {name}, selected by WORLD.INI";
        }
        else
        {
            var startup = files.TryReadAllBytesBounded("REDGUARD.COL", Palette.ColFileLength)?.Data;
            _rgb = RedguardFxPalette.DecodeStartupRgb(startup);
            _paletteNote = _rgb is null ? "no valid world or startup palette" : "fallback FXART REDGUARD.COL startup bank";
        }
    }

    internal RedguardFxSceneMaterials Bind((int Archive, int Record)[] keys, CancellationToken token)
    {
        foreach (var group in keys.Distinct().Where(key => key.Archive >= 0 && !_pictures.ContainsKey(key))
                     .GroupBy(key => key.Archive))
        {
            token.ThrowIfCancellationRequested();
            LoadSet(group.Key, group.Select(key => key.Record), token);
        }

        var materials = new List<SceneMaterial>(keys.Length);
        var images = new List<SceneImage>();
        var indices = new Dictionary<(int, int), int>();
        var sizes = new List<(int Width, int Height)>(keys.Length);
        var diagnostics = new List<SceneDiagnostic>();
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            var name = key.Archive >= 0 ? ImageName(key.Archive, key.Record)
                : string.Create(CultureInfo.InvariantCulture, $"flat-{unchecked((uint)key.Record):X8}");
            if (_pictures.TryGetValue(key, out var picture) && picture.Image is { } image)
            {
                if (!indices.TryGetValue(key, out var index))
                {
                    index = images.Count;
                    indices.Add(key, index);
                    images.Add(image);
                }
                materials.Add(new SceneMaterial(name, Vector4.One, new SceneTextureBinding(index, 0)));
                sizes.Add((picture.Width, picture.Height));
            }
            else
            {
                var color = key.Archive == Redguard3dfxMeshReader.FlatMaterialArchive
                    ? FlatColor(unchecked((uint)key.Record)) : null;
                materials.Add(new SceneMaterial(name, color ?? Vector4.One));
                sizes.Add((1, 1));
                if (color is null)
                {
                    missing.Add($"{name} ({picture?.Reason ?? _paletteNote})");
                }
            }
        }
        if (missing.Count > 0)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.FxMaterialMissing,
                $"No decoded appearance for {string.Join(", ", missing)}."));
        }

        if (materials.Count > 0)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.FxArt,
                $"{_paletteNote}. Textured surfaces show opaque frame zero. Per-draw chroma key and fog are unmeasured."));
        }
        IReadOnlyList<SceneSampler> samplers = images.Count == 0 ? [] :
            [new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat,
                SceneTextureFilter.Automatic, SceneTextureFilter.Automatic)];
        return new RedguardFxSceneMaterials(materials, sizes, images, samplers, diagnostics);
    }

    private void LoadSet(int archive, IEnumerable<int> records, CancellationToken token)
    {
        var names = records.ToDictionary(record => ImageName(archive, record), record => record,
            StringComparer.OrdinalIgnoreCase);
        var setName = string.Create(CultureInfo.InvariantCulture, $"TEXBSI.{archive:D3}");
        var setData = ReadTextureSet(archive);
        var reason = _rgb is null ? _paletteNote : $"missing image in {setName} or unreadable set";
        if (setData is not null && _rgb is not null)
        {
            try
            {
                var frames = RedguardTexBsiFile.ReadPreviewFrames(setData, setName,
                    names.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase), _remainingPixels, token);
                foreach (var frame in frames.Images)
                {
                    token.ThrowIfCancellationRequested();
                    var key = (archive, names[frame.Name]);
                    if (frame.Width <= 0 || frame.Height <= 0 || _pictures.ContainsKey(key))
                    {
                        continue;
                    }
                    var png = IndexedPngEncoder.Encode(frame.Width, frame.Height, frame.Frames[0].Indices, _rgb);
                    _pictures.Add(key, new Picture(new SceneImage(frame.Name, png), frame.Width, frame.Height, null));
                    _remainingPixels -= (long)frame.Width * frame.Height;
                }
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException)
            {
                reason = $"{setName}: {error.Message}";
            }
        }
        foreach (var record in names.Values)
        {
            _pictures.TryAdd((archive, record), new Picture(null, 1, 1, reason));
        }
    }

    internal (RedguardTexBsiImage? Source, SceneImage? Image, string Note) ReadBillboardImage(
        int archive, int record, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var setName = string.Create(CultureInfo.InvariantCulture, $"TEXBSI.{archive:D3}");
        var name = ImageName(archive, record);
        var set = ReadTextureSet(archive);
        if (_rgb is null || set is null)
        {
            return (null, null, $"{setName}/{name} unavailable ({_paletteNote})");
        }
        try
        {
            var selected = RedguardTexBsiFile.ReadPreviewFrames(set, setName,
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { name }, _remainingPixels, token);
            if (selected.Images.Count != 1 || selected.Images[0] is not { Width: > 0, Height: > 0 } source)
            {
                return (null, null, $"{setName} contains no unique drawable {name}");
            }
            if (source.BillboardScale < 0)
            {
                return (null, null, $"{setName}/{name} has unverified negative RGFX billboard scale {source.BillboardScale}");
            }
            token.ThrowIfCancellationRequested();
            var alpha = new byte[_rgb.Length / 3];
            for (var i = 0; i < alpha.Length; i++)
            {
                alpha[i] = _rgb.AsSpan(3 * i, 3).SequenceEqual(_rgb.AsSpan(0, 3)) ? (byte)0 : byte.MaxValue;
            }
            var png = IndexedPngEncoder.Encode(source.Width, source.Height, source.Frames[0].Indices, _rgb, alpha);
            _remainingPixels -= (long)source.Width * source.Height;
            return (source, new SceneImage(name, png), _paletteNote);
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
        {
            return (null, null, $"{setName}/{name}: {ex.Message}");
        }
    }

    private byte[]? ReadTextureSet(int archive)
    {
        if (_lastArchive != archive)
        {
            var fileName = string.Create(CultureInfo.InvariantCulture, $"TEXBSI.{archive:D3}");
            _lastSet = _rgb is null ? null :
                _files.TryReadAllBytesBounded(fileName, RedguardSceneMemory.CompanionEntryBytes)?.Data;
            _lastArchive = archive;
        }
        return _lastSet;
    }

    private Vector4? FlatColor(uint key)
    {
        byte red, green, blue;
        if (RedguardFxPalette.HasDirectColor(key))
        {
            (red, green, blue) = RedguardFxPalette.DirectColor(key);
        }
        else if (_rgb is { } rgb)
        {
            var offset = RedguardFxPalette.ColorIndex(key) * 3;
            (red, green, blue) = (rgb[offset], rgb[offset + 1], rgb[offset + 2]);
        }
        else
        {
            return null;
        }
        return new Vector4(XnGineModelTextures.SrgbToLinear(red), XnGineModelTextures.SrgbToLinear(green),
            XnGineModelTextures.SrgbToLinear(blue), 1f);
    }

    private static string ImageName(int archive, int record) =>
        string.Create(CultureInfo.InvariantCulture, $"{(char)('A' + archive / 100)}{archive % 100:D2}{record:D3}");

    private sealed record Picture(SceneImage? Image, int Width, int Height, string? Reason);
}

internal sealed record RedguardFxSceneMaterials(IReadOnlyList<SceneMaterial> Materials,
    IReadOnlyList<(int Width, int Height)> Sizes, IReadOnlyList<SceneImage> Images, IReadOnlyList<SceneSampler> Samplers,
    IReadOnlyList<SceneDiagnostic> Diagnostics);
