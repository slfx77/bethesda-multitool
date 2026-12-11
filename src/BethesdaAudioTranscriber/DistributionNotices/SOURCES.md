# Bethesda Audio Transcriber dependencies

- NAudio 2.3.0 and its NAudio.Asio, NAudio.Core, NAudio.Midi, NAudio.Wasapi, NAudio.WinForms and NAudio.WinMM assemblies use the attached NAudio license. The restored NuGet packages identify this source revision. [NAudio license](https://github.com/naudio/NAudio/blob/c89fee940ee6f8d7374d18714a6b85d8b7a18ab0/license.txt)
- Whisper.net 1.9.0 includes the attached `LICENSE` file in the NuGet package. The native whisper.cpp and ggml binaries come from the `Whisper.net.Runtime` packages. Whisper.net’s source pins the native project to `4979e04f5dcaccb36057e059bbaed8a2f5288315`. [Whisper.net 1.9.0](https://www.nuget.org/packages/Whisper.net/1.9.0) · [whisper.cpp and ggml license](https://github.com/ggml-org/whisper.cpp/blob/4979e04f5dcaccb36057e059bbaed8a2f5288315/LICENSE)

Whisper’s Windows x64 libraries use the system-installed Microsoft Visual C++ v14 runtime. For Ogg playback, the app uses FFmpeg and FFprobe from PATH. Select a local Whisper model in the app. [Microsoft Visual C++ Redistributable](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist#latest-supported-redistributable-version)
