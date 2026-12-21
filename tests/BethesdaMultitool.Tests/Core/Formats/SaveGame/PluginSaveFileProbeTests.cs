using BethesdaMultitool.Core.Formats.SaveGame.Plugin;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

public sealed class PluginSaveFileProbeTests
{
    [Fact]
    public void RejectsAnUnrelatedLargeSaveWithoutReadingItsBody()
    {
        var path = Path.GetTempFileName();
        try
        {
            using (var file = File.OpenWrite(path))
            {
                file.Write("BCPS"u8);
                file.SetLength(2 * 1024 * 1024);
            }

            Assert.Null(PluginSaveFile.TryRead(path));
            var before = GC.GetAllocatedBytesForCurrentThread();
            var result = PluginSaveFile.TryRead(path);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Null(result);
            Assert.InRange(allocated, 0, 128 * 1024);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
