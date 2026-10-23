// BSD 3-Clause License
//
// Copyright (c) 2021, Aaron Giles
// All rights reserved.
//
// Redistribution and use in source and binary forms, with or without
// modification, are permitted provided that the following conditions are met:
//
// 1. Redistributions of source code must retain the above copyright notice, this
//    list of conditions and the following disclaimer.
//
// 2. Redistributions in binary form must reproduce the above copyright notice,
//    this list of conditions and the following disclaimer in the documentation
//    and/or other materials provided with the distribution.
//
// 3. Neither the name of the copyright holder nor the names of its
//    contributors may be used to endorse or promote products derived from
//    this software without specific prior written permission.
//
// THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
// AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
// IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
// DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
// FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
// DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
// SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
// CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
// OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
// OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
//
// C# port of ymfm 81aec25, OPL2 path, modified
// (https://github.com/aaronsgiles/ymfm, commit 81aec25ccbb98f4873a255f7551ac4dadac59b4a, src/ymfm.h).
// Modifications:
// - ymfm_interface (ymfm.h:494-562; the defaults at :515-548) keeps ymfm's default implementations as virtual
//   methods: a mode write and an interrupt check run at once, timers never fire, nothing is busy, the IRQ line goes
//   nowhere.
// - ymfm_external_read, ymfm_external_write and access_class are not ported: no OPL2 path reaches them.
// - m_engine becomes the Engine property, which the engine sets when it is built.

namespace BethesdaMultitool.Core.Media.Opl.Ymfm;

/// <summary>
///     ymfm.h:494-562: the host side of a chip. These are ymfm's defaults; a host that runs the chip's timers overrides
///     <see cref="SetTimer" /> and calls <see cref="IYmfmEngineCallbacks.EngineTimerExpired" /> when one runs out.
///     A music renderer needs none of that: the HMI driver never reads the status register.
/// </summary>
internal class YmfmInterface
{
    /// <summary>The engine this interface serves (ymfm's <c>m_engine</c>), set by the engine's constructor.</summary>
    public IYmfmEngineCallbacks? Engine { get; set; }

    /// <summary>ymfm.h:515: a mode-register write, applied at once.</summary>
    public virtual void SyncModeWrite(byte data)
    {
        RequireEngine().EngineModeWrite(data);
    }

    /// <summary>ymfm.h:521: an interrupt check, run at once.</summary>
    public virtual void SyncCheckInterrupts()
    {
        RequireEngine().EngineCheckInterrupts();
    }

    /// <summary>
    ///     ymfm.h:527: start timer <paramref name="timerNumber" /> for <paramref name="durationInClocks" /> input
    ///     clocks, or stop it when the duration is negative. ymfm's default does nothing, so its timers never fire.
    /// </summary>
    public virtual void SetTimer(uint timerNumber, int durationInClocks)
    {
        // ymfm's default: no timer runs.
    }

    /// <summary>
    ///     ymfm.h:533: the chip is busy for <paramref name="clocks" /> input clocks. ymfm's default ignores it.
    /// </summary>
    public virtual void SetBusyEnd(uint clocks)
    {
        // ymfm's default: busy is never tracked.
    }

    /// <summary>ymfm.h:539: whether the chip is busy; ymfm's default says never.</summary>
    public virtual bool IsBusy()
    {
        return false;
    }

    /// <summary>ymfm.h:548: the IRQ line changed. ymfm's default ignores it.</summary>
    public virtual void UpdateIrq(bool asserted)
    {
        // ymfm's default: no IRQ line.
    }

    private IYmfmEngineCallbacks RequireEngine()
    {
        return Engine ?? throw new InvalidOperationException("No ymfm engine is attached to this interface.");
    }
}
