using SharpGen.Runtime;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Only optional allocation/capability failures may select the direct draw fallback.</summary>
internal static class BlendedIndirectAllocationPolicy
{
    internal static bool CanFallback(Exception error)
    {
        var code = error is SharpGenException native ? native.ResultCode.Code : error.HResult;
        return error is OutOfMemoryException || code is
            unchecked((int)0x8007000E) or // E_OUTOFMEMORY
            unchecked((int)0x80004001) or // E_NOTIMPL
            unchecked((int)0x80004002) or // E_NOINTERFACE
            unchecked((int)0x887A0004);   // DXGI_ERROR_UNSUPPORTED
    }
}
