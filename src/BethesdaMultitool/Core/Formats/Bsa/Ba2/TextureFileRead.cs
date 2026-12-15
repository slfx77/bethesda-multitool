namespace BethesdaMultitool.Core.Formats.Bsa.Ba2;

/// <summary>Answers how many of a texture's largest mips a reader does without.</summary>
/// <param name="width">The texture's own width.</param>
/// <param name="height">The texture's own height.</param>
/// <param name="mipCount">How many mips it stores.</param>
internal delegate int TextureMipOmission(int width, int height, int mipCount);

/// <summary>The bytes of a texture read, which may start below the file's largest mip.</summary>
/// <param name="Bytes">A whole file, or the .dds of the smaller mips alone.</param>
/// <param name="OmittedMips">How many of the largest mips <paramref name="Bytes" /> leaves out.</param>
/// <param name="Width">The texture's own width when mips were left out, else 0.</param>
/// <param name="Height">The texture's own height when mips were left out, else 0.</param>
internal readonly record struct TextureFileRead(byte[] Bytes, int OmittedMips = 0, int Width = 0, int Height = 0);
