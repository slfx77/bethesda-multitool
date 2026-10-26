using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Audio;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Playback;
using Slfx77.Multitool.Media.Playback;
using Slfx77.Multitool.WinUI.Playback;

namespace BethesdaMultitool;

/// <summary>Adopts independent Shared waveforms while keeping source ownership and the native media clock together.</summary>
internal static class AudioPreviewInput
{
    /// <summary>Offers installed FFmpeg decoding only after Windows declines playback or independent waveform PCM.</summary>
    private static readonly DecodedMediaProviderChain FallbackDecoders = new([new FfmpegDecoderProvider()]);

    /// <summary>Transfers a source lease on entry and prepares playback without starting it.</summary>
    /// <param name="bytes">The exact retained converted RIFF or pass-through source bytes.</param>
    /// <param name="name">Original display/detection basename, never a waveform cache identity.</param>
    /// <param name="convertedPcm">Whether the application produced canonical PCM RIFF through WavWriter.</param>
    /// <param name="sourceOwner">The exact browser source lease, transferred even when preparation fails.</param>
    /// <param name="cancellationToken">Cancels this selection and its preparation.</param>
    /// <returns>An owning input with an independent waveform cursor over the same immutable file.</returns>
    internal static async Task<PreparedMediaInput> CreateAsync(ReadOnlyMemory<byte> bytes, string name, bool convertedPcm,
        IAsyncDisposable sourceOwner, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sourceOwner);
        IAsyncDisposable? retirement = sourceOwner;
        try
        {
            var file = await PreparedMediaFile.CreateAsync(bytes, AudioContainerFormat.ExtensionFor(bytes.Span),
                cancellationToken);
            var owner = new MediaInputOwner(file, sourceOwner);
            retirement = owner;
            if (!convertedPcm)
            {
                var input = new MediaDecoderInput(file.FilePath, Path.GetFileName(name.Replace('\\', '/')));
                // WindowsFirstMediaInput transfers ownership at entry and preserves native catalog/decoder cache identity.
                retirement = null;
                return await WindowsFirstMediaInput.CreateAsync(input, owner, FallbackDecoders,
                    MediaWaveformCacheOptions.ForApplication("BethesdaMultitool"), cancellationToken);
            }

            retirement = null;
            var session = await ConvertedPcmAudioInput.OpenAsync(file.FilePath, owner, cancellationToken);
            retirement = session;
            var prepared = PreparedMediaInput.FromDecoded(session);
            retirement = prepared;
            var directory = WaveformDirectory();
            prepared.WithDecodedWaveformSource(
                token => ConvertedPcmAudioInput.OpenAsync(file.FilePath, owner.AcquireLease(), token),
                createCache: directory is null ? null : track =>
                    ConvertedPcmAudioInput.CreateCache(directory, file.FilePath, session.Description, track));
            cancellationToken.ThrowIfCancellationRequested();
            retirement = null;
            return prepared;
        }
        catch (Exception failure)
        {
            if (retirement is not null)
            {
                try
                {
                    await retirement.DisposeAsync();
                }
                catch (Exception cleanupFailure)
                {
                    failure.Data[ConvertedPcmAudioInput.CleanupFailureDataKey] = cleanupFailure;
                    failure.Data[ConvertedPcmAudioInput.RetirementDataKey] = retirement;
                    failure.Data[DecodedMediaProviderChain.RetirementDataKey] = retirement;
                    failure.Data[DecodedMediaProviderChain.CleanupFailureDataKey] = cleanupFailure;
                }
            }
            throw;
        }
    }

    /// <summary>Optional storage failure leaves waveform generation available without changing the thumbnail cache.</summary>
    private static string? WaveformDirectory()
    {
        try
        {
            return ApplicationCacheLocation.GetDirectory("BethesdaMultitool", "Waveforms");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }
}
