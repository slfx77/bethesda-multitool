using Slfx77.Multitool.WinUI.Shell;
using WinRT;

namespace BethesdaAudioTranscriber;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        ComWrappersSupport.InitializeComWrappers();
        WindowSynchronizationContext.Start(static () => _ = new App());
    }
}
