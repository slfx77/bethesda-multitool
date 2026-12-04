using System.Security.Cryptography;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>The executable-qualified conversation reader shared by the Records and Dialogue panes.</summary>
internal readonly record struct DaggerfallDialogueRelease(DaggerfallQbnBuild? Retail, bool October1995, bool November1995)
{
    internal bool IsDemo1995 => October1995 || November1995;

    internal static DaggerfallDialogueRelease ForDataRoot(string dataRoot)
    {
        var root = Directory.GetParent(dataRoot)?.FullName;
        if (root is null || HostPath.TryResolveExisting(root, "FALL.EXE") is not { } executable) return default;
        try
        {
            using var stream = File.OpenRead(executable);
            return FromDigest(Convert.ToHexString(SHA256.HashData(stream)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }

    private static DaggerfallDialogueRelease FromDigest(string digest)
    {
        var build = digest switch
        {
            "EE37D9E5AB6FDF052B6968C52E03E4149BBFE51A199613FB5E837F48CB062B53" => DaggerfallQbnBuild.Release10,
            "082F8895A5BDED329A21925973F454BC76DD6EABFF875C7C00AE2AF6BBA4EABF" => DaggerfallQbnBuild.Release10,
            "CE9DADCC3C8EF03E3A00D5A7A4DB1A0C0D6E91868B1E15B895300B451E765C79" => DaggerfallQbnBuild.Release10,
            "0C89487DC2E08F5A811C548D509D873FC7C868C6AB5B191CDCA087CCFF4C1BEA" => DaggerfallQbnBuild.Release107,
            _ => (DaggerfallQbnBuild?)null
        };
        return new DaggerfallDialogueRelease(build,
            digest == "46A09D11930E79455839F5BAC3B9EA043D24FF9FE32750BBB0221891767AF975",
            digest == "A80723517F6116E7F9ED9C9E123754874026E480B67EED47151016D5C8F825EA");
    }

    /// <summary>Use the edition's bounded quest reader, including its paired-file and text-table admission.</summary>
    internal List<DaggerfallQuestConversation> ReadConversations(string dataRoot, IReadOnlyList<string> quests,
        CancellationToken token)
    {
        if (IsDemo1995) return DaggerfallDemoConversations.Read(dataRoot, token);
        return Retail is { } build ? DaggerfallQuestConversation.ReadOffers(dataRoot, quests, build, token) : [];
    }
}
