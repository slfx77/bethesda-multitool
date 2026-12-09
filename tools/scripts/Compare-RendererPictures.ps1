#Requires -Version 7.0
<#
.SYNOPSIS
  Compares two renderer pictures pixel by pixel and reports how they differ, beside the exact rule of
  Compare-RendererProfiles.ps1.

.DESCRIPTION
  Renderer design v3, R0 instrument 3. The exact rule (identical BGRA bytes) stays the verdict wherever a gate asks
  for byte identity. This script adds what the picture rule of section 3.5 and R0's reproducibility census need when
  two pictures differ: the count and share of differing pixels, the largest difference, a histogram of pixels by
  their largest channel difference (levels 0 to 255), the bounding box of the differences, and a difference picture.

  A pixel differs when any of its four channels differs. Its level is the largest absolute difference over B, G, R
  and A. The difference picture is black where the pixels are equal; a differing pixel is drawn at 64 + level * 191
  / 255, so a one-level difference is visible.

  Both pictures must have the same size. Each is read as 32-bit BGRA, so an RGB PNG reads with alpha 255.

.PARAMETER Before
  The control picture (PNG).

.PARAMETER After
  The candidate picture (PNG).

.PARAMETER DifferencePicture
  Where to write the difference picture (PNG). Omitted: no picture is written.

.PARAMETER OutputPath
  Where to write the statistics as JSON. Omitted: the JSON goes to the pipeline only.

.EXAMPLE
  ./tools/scripts/Compare-RendererPictures.ps1 -Before a/00-noon.png -After b/00-noon.png `
    -DifferencePicture TestOutput/gate-a/fnv-e-noon.diff.png -OutputPath TestOutput/gate-a/fnv-e-noon.json
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory = $true)][ValidateNotNullOrEmpty()][string]$Before,
  [Parameter(Mandatory = $true)][ValidateNotNullOrEmpty()][string]$After,
  [string]$DifferencePicture = '',
  [string]$OutputPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not ('RendererPictureComparison' -as [type])) {
  # Newer runtimes move part of System.Drawing into System.Private.Windows.*; reference whatever it loaded.
  Add-Type -AssemblyName System.Drawing.Common
  $drawing = @('System.Drawing.Common', 'System.Drawing.Primitives', 'System.Security.Cryptography',
    'System.Runtime.InteropServices') + @([AppDomain]::CurrentDomain.GetAssemblies() |
    Where-Object { $_.GetName().Name -like 'System.Private.Windows.*' } | ForEach-Object { $_.Location })
  Add-Type -ReferencedAssemblies $drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

public sealed class RendererPictureStatistics
{
    public int Width;
    public int Height;
    public long PixelCount;
    public long DifferingPixels;
    public double DifferingShare;
    public int LargestDifference;
    public long[] Histogram = new long[256];
    public int[] DifferenceBounds;
    public string BeforePixelSha256;
    public string AfterPixelSha256;
}

public static class RendererPictureComparison
{
    public static byte[] ReadBgra(string path, out int width, out int height)
    {
        using var bitmap = new Bitmap(path);
        width = bitmap.Width;
        height = bitmap.Height;
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[checked(width * height * 4)];
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), bytes, y * width * 4, width * 4);
            }

            return bytes;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    public static RendererPictureStatistics Compare(string before, string after, string differencePath)
    {
        var a = ReadBgra(before, out var width, out var height);
        var b = ReadBgra(after, out var afterWidth, out var afterHeight);
        if (width != afterWidth || height != afterHeight)
        {
            throw new InvalidOperationException(
                $"The pictures differ in size: {width}x{height} and {afterWidth}x{afterHeight}.");
        }

        var result = new RendererPictureStatistics
        {
            Width = width,
            Height = height,
            PixelCount = (long)width * height,
            BeforePixelSha256 = Convert.ToHexString(SHA256.HashData(a)),
            AfterPixelSha256 = Convert.ToHexString(SHA256.HashData(b))
        };
        var difference = string.IsNullOrEmpty(differencePath) ? null : new byte[a.Length];
        int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
        for (var i = 0; i < a.Length; i += 4)
        {
            var level = Math.Max(
                Math.Max(Math.Abs(a[i] - b[i]), Math.Abs(a[i + 1] - b[i + 1])),
                Math.Max(Math.Abs(a[i + 2] - b[i + 2]), Math.Abs(a[i + 3] - b[i + 3])));
            result.Histogram[level]++;
            if (difference is not null)
            {
                difference[i + 3] = 255;
            }

            if (level == 0)
            {
                continue;
            }

            result.DifferingPixels++;
            result.LargestDifference = Math.Max(result.LargestDifference, level);
            var pixel = i / 4;
            int x = pixel % width, y = pixel / width;
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
            if (difference is not null)
            {
                var shade = (byte)(64 + level * 191 / 255);
                difference[i] = shade;
                difference[i + 1] = shade;
                difference[i + 2] = shade;
            }
        }

        result.DifferingShare = result.PixelCount == 0 ? 0 : (double)result.DifferingPixels / result.PixelCount;
        result.DifferenceBounds = maxX < 0 ? null : new[] { minX, minY, maxX, maxY };
        if (difference is not null)
        {
            WriteBgra(differencePath, difference, width, height);
        }

        return result;
    }

    private static void WriteBgra(string path, byte[] bgra, int width, int height)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(bgra, y * width * 4, IntPtr.Add(data.Scan0, y * data.Stride), width * 4);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        bitmap.Save(path, ImageFormat.Png);
    }
}
'@
}

$beforePath = (Resolve-Path -LiteralPath $Before).ProviderPath
$afterPath = (Resolve-Path -LiteralPath $After).ProviderPath
$differencePath = if ([string]::IsNullOrWhiteSpace($DifferencePicture)) { '' } else {
  [IO.Path]::GetFullPath($DifferencePicture)
}
if ($differencePath) {
  $null = New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($differencePath))
}

$statistics = [RendererPictureComparison]::Compare($beforePath, $afterPath, $differencePath)
$levels = [ordered]@{}
for ($level = 1; $level -lt 256; $level++) {
  if ($statistics.Histogram[$level] -gt 0) { $levels["$level"] = $statistics.Histogram[$level] }
}

$report = [ordered]@{
  schema = 'renderer-picture-comparison/1'
  before = $beforePath
  after = $afterPath
  width = $statistics.Width
  height = $statistics.Height
  identical = $statistics.DifferingPixels -eq 0
  beforePixelSha256 = $statistics.BeforePixelSha256
  afterPixelSha256 = $statistics.AfterPixelSha256
  pixelCount = $statistics.PixelCount
  differingPixels = $statistics.DifferingPixels
  differingShare = $statistics.DifferingShare
  largestDifference = $statistics.LargestDifference
  differingPixelsByLevel = $levels
  differenceBounds = $statistics.DifferenceBounds
  differencePicture = if ($differencePath) { $differencePath } else { $null }
}

if (-not [string]::IsNullOrWhiteSpace($OutputPath)) {
  $output = [IO.Path]::GetFullPath($OutputPath)
  $null = New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($output))
  $report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $output -Encoding utf8NoBOM
}

[pscustomobject]$report
