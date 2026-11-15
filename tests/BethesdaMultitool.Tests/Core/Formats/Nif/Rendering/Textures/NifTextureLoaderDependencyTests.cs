using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.Loader;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Textures;

/// <summary>Exercises ordinary DDS loading while the optional Xbox conversion assembly is unavailable.</summary>
public sealed class NifTextureLoaderDependencyTests
{
    /// <summary>A one-pixel RGBA DDS decodes without attempting to load the Xbox converter.</summary>
    [Fact]
    public void DecodeTextureData_DdsDoesNotRequireDdxConv()
    {
        using var context = new DdxUnavailableContext();

        var decoded = context.Invoke(nameof(NifTextureLoader.DecodeTextureData), CreateRgbaDds());

        Assert.NotNull(decoded);
        Assert.Equal(1, ReadProperty<int>(decoded, "Width"));
        Assert.Equal(1, ReadProperty<int>(decoded, "Height"));
        Assert.Equal(1, ReadProperty<int>(decoded, "MipCount"));
        Assert.Equal(new byte[] { 0x12, 0x34, 0x56, 0x78 }, ReadProperty<byte[]>(decoded, "Pixels"));
        Assert.Equal(0, context.DdxLoadAttempts);
    }

    /// <summary>A PC normal texture remains a single source without companion lookup or Xbox conversion.</summary>
    [Fact]
    public void ConvertDdxNormalPairIfNeeded_PcDdsRemainsSingleSource()
    {
        using var context = new DdxUnavailableContext();
        var dds = CreateRgbaDds();
        var companionCalls = 0;
        var observations = new List<string>();
        Func<string, byte[]?> loadCompanion = _ =>
        {
            companionCalls++;
            return dds;
        };
        Action<string> observePair = observations.Add;

        var result = context.Invoke(nameof(NifTextureLoader.ConvertDdxNormalPairIfNeeded),
            dds, "textures/fixture_n.dds", loadCompanion, observePair);

        Assert.Same(dds, result);
        Assert.Equal("single-source", Assert.Single(observations));
        Assert.Equal(0, companionCalls);
        Assert.Equal(0, context.DdxLoadAttempts);
    }

    /// <summary>DDX magic reaches the refused dependency and retains the original bytes through the fallback.</summary>
    [Fact]
    public void ConvertDdxIfNeeded_DdxAttemptsUnavailableConverterAndPreservesBytes()
    {
        using var context = new DdxUnavailableContext();
        var ddx = "3XDO"u8.ToArray();

        var result = context.Invoke(nameof(NifTextureLoader.ConvertDdxIfNeeded), ddx);

        Assert.Same(ddx, result);
        Assert.True(context.DdxLoadAttempts > 0, "DDX input must exercise the dependency refusal.");
    }

    /// <summary>Builds a legacy DDS header with a single independently specified RGBA8 pixel.</summary>
    /// <returns>A one-pixel, one-mip DDS containing RGBA bytes 12, 34, 56 and 78 in hexadecimal.</returns>
    private static byte[] CreateRgbaDds()
    {
        var data = new byte[132];
        "DDS "u8.CopyTo(data);
        WriteUInt32(data, 4, 124); // DDS_HEADER size.
        WriteUInt32(data, 8, 0x100F); // Caps, height, width, pitch and pixel format.
        WriteUInt32(data, 12, 1);
        WriteUInt32(data, 16, 1);
        WriteUInt32(data, 20, 4);
        WriteUInt32(data, 28, 1);
        WriteUInt32(data, 76, 32); // DDS_PIXELFORMAT size.
        WriteUInt32(data, 80, 0x41); // RGB with alpha pixels.
        WriteUInt32(data, 88, 32);
        WriteUInt32(data, 92, 0x000000FF);
        WriteUInt32(data, 96, 0x0000FF00);
        WriteUInt32(data, 100, 0x00FF0000);
        WriteUInt32(data, 104, 0xFF000000);
        WriteUInt32(data, 108, 0x1000); // DDSCAPS_TEXTURE.
        data[128] = 0x12;
        data[129] = 0x34;
        data[130] = 0x56;
        data[131] = 0x78;
        return data;
    }

    /// <summary>Writes one little-endian fixture header field.</summary>
    /// <param name="data">The destination DDS bytes.</param>
    /// <param name="offset">The byte offset of the field.</param>
    /// <param name="value">The authored field value.</param>
    private static void WriteUInt32(byte[] data, int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset, sizeof(uint)), value);
    }

    /// <summary>Reads a framework-valued property without casting across assembly load contexts.</summary>
    /// <typeparam name="T">The property's expected framework type.</typeparam>
    /// <param name="instance">The isolated decoded texture.</param>
    /// <param name="name">The public property name.</param>
    /// <returns>The property's value.</returns>
    private static T ReadProperty<T>(object instance, string name)
    {
        var property = instance.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        Assert.NotNull(property);
        return Assert.IsType<T>(property.GetValue(instance));
    }

    /// <summary>Loads a separate BMT assembly and refuses DDXConv before default-context fallback can occur.</summary>
    private sealed class DdxUnavailableContext : AssemblyLoadContext, IDisposable
    {
        private readonly Type _loader;

        /// <summary>Loads the texture loader into a collectible context without changing installed files.</summary>
        public DdxUnavailableContext() : base(nameof(DdxUnavailableContext), isCollectible: true)
        {
            var assembly = LoadFromAssemblyPath(typeof(NifTextureLoader).Assembly.Location);
            Assert.Same(this, GetLoadContext(assembly));
            _loader = assembly.GetType(typeof(NifTextureLoader).FullName!, throwOnError: true)!;
        }

        /// <summary>Gets the number of refused Xbox converter assembly requests.</summary>
        public int DdxLoadAttempts { get; private set; }

        /// <summary>Invokes an internal static texture-loader method in the isolated assembly.</summary>
        /// <param name="name">The method name.</param>
        /// <param name="arguments">Framework-valued method arguments.</param>
        /// <returns>The method's result, retaining its isolated type identity.</returns>
        public object? Invoke(string name, params object?[] arguments)
        {
            var method = _loader.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(method);
            return method.Invoke(null, arguments);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Unload();
            GC.SuppressFinalize(this);
        }

        /// <inheritdoc />
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (string.Equals(assemblyName.Name, "DDXConv", StringComparison.OrdinalIgnoreCase))
            {
                DdxLoadAttempts++;
                throw new FileLoadException("DDXConv is unavailable in this test.", assemblyName.FullName);
            }

            return null;
        }
    }
}
