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
// (https://github.com/aaronsgiles/ymfm, commit 81aec25ccbb98f4873a255f7551ac4dadac59b4a, src/ymfm_fm.h and
// src/ymfm_fm.ipp).
// Modifications:
// - fm_engine_base<RegisterType> (ymfm_fm.h:345-459, ymfm_fm.ipp:1179-1590) is fixed to OplRegisters (no template,
//   no generics): CHANNELS 9, OPERATORS 18, EG_CLOCK_DIVIDER 1 (the envelope counter steps by 4), DYNAMIC_OPS false
//   (operators are assigned once, in the constructor).
// - Rhythm mode output is REFUSED: Output throws NotSupportedException while 0xBD bit 5 is set, instead of rendering
//   output_rhythm_ch6/7/8 (not ported). The rhythm key-on bookkeeping in write (ymfm_fm.ipp:1425-1431) and the noise
//   generator are ported, so the chip's state stays exact. Daggerfall's FM driver never sets the bit.
// - debug::GLOBAL_FM_CHANNEL_MASK (all channels), the YMFM_DEBUG_LOG_WAVFILES hooks, save_restore and the write log
//   are not ported; is4op is false on OPL2, so output_4op is never asked for.
// - clock's "m_modified_channels != 0 || m_prepare_count++ >= 4096" is written out so the count increments only when
//   nothing was modified, as C++'s short circuit does.
// - Debug getters added for tests: DebugEnvCounter, DebugPrepareCount.

namespace BethesdaMultitool.Core.Media.Opl.Ymfm;

/// <summary>
///     ymfm_fm.ipp:1179-1590: the OPL2 engine: nine channels of two operators, the envelope counter, the status
///     register and the timers' bookkeeping, and the prepare cadence (after any write, and every 4,097 idle clocks).
/// </summary>
internal sealed class FmEngine : IYmfmEngineCallbacks
{
    private readonly FmChannel[] _channel = new FmChannel[OplRegisters.Channels];
    private readonly YmfmInterface _intf;
    private readonly FmOperator[] _operator = new FmOperator[OplRegisters.Operators];
    private readonly OplRegisters _regs = new();
    private readonly byte[] _timerRunning = new byte[2];
    private uint _activeChannels = OplRegisters.AllChannels;
    private byte _clockPrescale = OplRegisters.DefaultPrescale;
    private uint _envCounter;
    private byte _irqMask = OplRegisters.StatusTimerA | OplRegisters.StatusTimerB;
    private byte _irqState;
    private uint _modifiedChannels = OplRegisters.AllChannels;
    private uint _prepareCount;
    private byte _status;
    private byte _totalClocks;

    /// <summary>ymfm_fm.ipp:1179-1210: build the channels and operators and assign them.</summary>
    public FmEngine(YmfmInterface intf)
    {
        _intf = intf;

        // inform the interface of their engine
        _intf.Engine = this;

        // create the channels
        for (uint chnum = 0; chnum < OplRegisters.Channels; chnum++)
        {
            _channel[chnum] = new FmChannel(_regs, OplRegisters.ChannelOffset(chnum));
        }

        // create the operators
        for (uint opnum = 0; opnum < OplRegisters.Operators; opnum++)
        {
            _operator[opnum] = new FmOperator(_regs, OplRegisters.OperatorOffset(opnum));
        }

        // do the initial operator assignment
        AssignOperators();
    }

    /// <summary>The host interface.</summary>
    public YmfmInterface Intf => _intf;

    /// <summary>The register class.</summary>
    public OplRegisters Regs => _regs;

    /// <summary>The clock prescale (4 on OPL2).</summary>
    public byte ClockPrescale => _clockPrescale;

    /// <summary>ymfm_fm.ipp:1218-1238: reset the status, the registers, the channels and the operators.</summary>
    public void Reset()
    {
        // reset all status bits
        SetResetStatus(0, 0xFF);

        // register type-specific initialization
        _regs.Reset();

        // explicitly write to the mode register since it has side-effects
        // QUESTION: old cores initialize this to 0x30 -- who is right?
        Write(OplRegisters.RegMode, 0);

        // reset the channels
        foreach (var chan in _channel)
        {
            chan.Reset();
        }

        // reset the operators
        foreach (var op in _operator)
        {
            op.Reset();
        }
    }

    /// <summary>
    ///     ymfm_fm.ipp:1279-1321: one sample's clock: prepare when something was modified or every 4,097 idle clocks,
    ///     step the envelope counter, the noise generator and the LFOs, then clock the channels in
    ///     <paramref name="chanmask" />. Returns the envelope counter.
    /// </summary>
    public uint Clock(uint chanmask)
    {
        // update the clock counter
        _totalClocks++;

        // if something was modified, prepare
        // also prepare every 4k samples to catch ending notes
        bool prepare;
        if (_modifiedChannels != 0)
        {
            prepare = true;
        }
        else
        {
            prepare = _prepareCount >= 4096;
            _prepareCount++;
        }

        if (prepare)
        {
            // call each channel to prepare
            _activeChannels = 0;
            for (var chnum = 0; chnum < OplRegisters.Channels; chnum++)
            {
                if (YmfmMath.Bitfield(chanmask, chnum) != 0 && _channel[chnum].Prepare())
                {
                    _activeChannels |= 1u << chnum;
                }
            }

            // reset the modified channels and prepare count
            _modifiedChannels = 0;
            _prepareCount = 0;
        }

        // if the envelope clock divider is 1, just increment by 4
        _envCounter += 4;

        // clock the noise generator
        var lfoRawPm = _regs.ClockNoiseAndLfo();

        // now update the state of all the channels and operators
        for (var chnum = 0; chnum < OplRegisters.Channels; chnum++)
        {
            if (YmfmMath.Bitfield(chanmask, chnum) != 0)
            {
                _channel[chnum].Clock(_envCounter, lfoRawPm);
            }
        }

        // return the envelope counter as it is used to clock ADPCM-A
        return _envCounter;
    }

    /// <summary>
    ///     ymfm_fm.ipp:1329-1391: add the active channels of <paramref name="chanmask" /> to
    ///     <paramref name="output" />, each shifted right by <paramref name="rshift" />. Refused while rhythm mode
    ///     (0xBD bit 5) is on: its output is not ported.
    /// </summary>
    public void Output(ref YmfmOutput output, int rshift, int clipmax, uint chanmask)
    {
        // mask out inactive channels
        chanmask &= _activeChannels;

        // handle the rhythm case, where some of the operators are dedicated
        // to percussion (this is an OPL-specific feature)
        if (_regs.RhythmEnable() != 0)
        {
            throw new NotSupportedException(
                "OPL rhythm mode (register 0xBD bit 5) is on: ymfm's rhythm output is not ported, so nothing is " +
                "rendered in its place.");
        }

        // sum over all the desired channels
        for (var chnum = 0; chnum < OplRegisters.Channels; chnum++)
        {
            if (YmfmMath.Bitfield(chanmask, chnum) != 0)
            {
                _channel[chnum].Output2Op(ref output, rshift, clipmax);
            }
        }
    }

    /// <summary>
    ///     ymfm_fm.ipp:1398-1433: a register write: the mode register through the interface, any other marks every
    ///     channel modified (prepared at the next clock) and a key-on register keys its operators.
    /// </summary>
    public void Write(ushort regnum, byte data)
    {
        // special case: writes to the mode register can impact IRQs;
        // schedule these writes to ensure ordering with timers
        if (regnum == OplRegisters.RegMode)
        {
            _intf.SyncModeWrite(data);
            return;
        }

        // for now just mark all channels as modified
        _modifiedChannels = OplRegisters.AllChannels;

        // most writes are passive, consumed only when needed
        if (!_regs.Write(regnum, data, out var keyonChannel, out var keyonOpmask))
        {
            return;
        }

        // handle writes to the keyon register(s)
        if (keyonChannel < OplRegisters.Channels)
        {
            // normal channel on/off
            _channel[keyonChannel].KeyOnOff(keyonOpmask, KeyonType.Normal);
        }
        else if (keyonChannel == FmRegisterConstants.RhythmChannel)
        {
            // special case for the OPL rhythm channels
            _channel[6].KeyOnOff(YmfmMath.Bitfield(keyonOpmask, 4) != 0 ? 3u : 0u, KeyonType.Rhythm);
            _channel[7].KeyOnOff(YmfmMath.Bitfield(keyonOpmask, 0) | (YmfmMath.Bitfield(keyonOpmask, 3) << 1),
                KeyonType.Rhythm);
            _channel[8].KeyOnOff(YmfmMath.Bitfield(keyonOpmask, 2) | (YmfmMath.Bitfield(keyonOpmask, 1) << 1),
                KeyonType.Rhythm);
        }
    }

    /// <summary>ymfm_fm.ipp:1441-1445: the status register (OPL has no busy bit).</summary>
    public byte Status()
    {
        return (byte)(_status & ~_regs.StatusMask());
    }

    /// <summary>ymfm_fm.h:385-390: set and clear status bits, then check the interrupts; returns the status.</summary>
    public byte SetResetStatus(byte set, byte reset)
    {
        _status = (byte)((_status | set) & ~(reset | OplRegisters.StatusBusy));
        _intf.SyncCheckInterrupts();
        return (byte)(_status & ~_regs.StatusMask());
    }

    /// <summary>ymfm_fm.h:393: set the IRQ mask, then check the interrupts.</summary>
    public void SetIrqMask(byte mask)
    {
        _irqMask = mask;
        _intf.SyncCheckInterrupts();
    }

    /// <summary>ymfm_fm.h:399: set the clock prescale.</summary>
    public void SetClockPrescale(byte prescale)
    {
        _clockPrescale = prescale;
    }

    /// <summary>ymfm_fm.h:402-409: the output rate for an input clock: clock / (prescale x 18 operators).</summary>
    public uint SampleRate(uint baseclock)
    {
        return baseclock / (uint)(_clockPrescale * OplRegisters.Operators);
    }

    /// <summary>ymfm_fm.h:418: mark every channel modified, so the next clock prepares.</summary>
    public void InvalidateCaches()
    {
        _modifiedChannels = OplRegisters.AllChannels;
    }

    /// <summary>Channel <paramref name="index" /> (ymfm_fm.h:421).</summary>
    public FmChannel DebugChannel(int index)
    {
        return _channel[index];
    }

    /// <summary>Operator <paramref name="index" /> (ymfm_fm.h:422).</summary>
    public FmOperator DebugOperator(int index)
    {
        return _operator[index];
    }

    /// <summary>The envelope counter, low 2 bits a sub-counter (for tests; not in ymfm).</summary>
    public uint DebugEnvCounter()
    {
        return _envCounter;
    }

    /// <summary>The idle clocks since the last prepare (for tests; not in ymfm).</summary>
    public uint DebugPrepareCount()
    {
        return _prepareCount;
    }

    /// <summary>ymfm_fm.ipp:1501-1525: a timer ran out: set its status bit, run CSM, restart it.</summary>
    public void EngineTimerExpired(uint timerNumber)
    {
        // update status
        if (timerNumber == 0 && OplRegisters.EnableTimerA != 0)
        {
            SetResetStatus(OplRegisters.StatusTimerA, 0);
        }
        else if (timerNumber == 1 && OplRegisters.EnableTimerB != 0)
        {
            SetResetStatus(OplRegisters.StatusTimerB, 0);
        }

        // if timer A fired in CSM mode, trigger CSM on all relevant channels
        if (timerNumber == 0 && _regs.Csm() != 0)
        {
            for (var chnum = 0; chnum < OplRegisters.Channels; chnum++)
            {
                if (YmfmMath.Bitfield(OplRegisters.CsmTriggerMask, chnum) != 0)
                {
                    _channel[chnum].KeyOnOff(0xF, KeyonType.Csm);
                    _modifiedChannels |= 1u << chnum;
                }
            }
        }

        // reset
        _timerRunning[timerNumber] = 0;
        UpdateTimer(timerNumber, 1, 0);
    }

    /// <summary>ymfm_fm.ipp:1532-1550: recompute the IRQ state from the status and the mask.</summary>
    public void EngineCheckInterrupts()
    {
        // update the state
        var oldState = _irqState;
        _irqState = (_status & _irqMask & ~_regs.StatusMask()) != 0 ? (byte)1 : (byte)0;

        // set the IRQ status bit
        if (_irqState != 0)
        {
            _status |= OplRegisters.StatusIrq;
        }
        else
        {
            _status = (byte)(_status & ~OplRegisters.StatusIrq);
        }

        // if changed, signal the new state
        if (oldState != _irqState)
        {
            _intf.UpdateIrq(_irqState != 0);
        }
    }

    /// <summary>
    ///     ymfm_fm.ipp:1557-1590: a mode-register write: reset the IRQ or the timer status bits, load the timers.
    /// </summary>
    public void EngineModeWrite(byte data)
    {
        // mark all channels as modified
        _modifiedChannels = OplRegisters.AllChannels;

        // actually write the mode register now
        _regs.Write(OplRegisters.RegMode, data, out _, out _);

        // reset IRQ status -- when written, all other bits are ignored
        // QUESTION: should this maybe just reset the IRQ bit and not all the bits?
        //   That is, check_interrupts would only set, this would only clear?
        if (_regs.IrqReset() != 0)
        {
            SetResetStatus(0, 0x78);
            return;
        }

        // reset timer status
        byte resetMask = 0;
        if (_regs.ResetTimerB() != 0)
        {
            resetMask |= OplRegisters.StatusTimerB;
        }

        if (_regs.ResetTimerA() != 0)
        {
            resetMask |= OplRegisters.StatusTimerA;
        }

        SetResetStatus(0, resetMask);

        // load timers; note that timer B gets a small negative adjustment because
        // the *16 multiplier is free-running, so the first tick of the clock
        // is a bit shorter
        UpdateTimer(1, _regs.LoadTimerB(), -(_totalClocks & 15));
        UpdateTimer(0, _regs.LoadTimerA(), 0);
    }

    // ymfm_fm.ipp:1453-1464: give each channel its operators from the register class's map
    private void AssignOperators()
    {
        var map = OplRegisters.OperatorMap();
        for (var chnum = 0; chnum < OplRegisters.Channels; chnum++)
        {
            for (var index = 0; index < 4; index++)
            {
                var opnum = YmfmMath.Bitfield(map[chnum], 8 * index, 8);
                _channel[chnum].Assign(index, opnum == 0xFF ? null : _operator[opnum]);
            }
        }
    }

    // ymfm_fm.ipp:1473-1494: start a timer that is enabled and not running, stop one that is not enabled
    private void UpdateTimer(uint timerNumber, uint enable, int deltaClocks)
    {
        // if the timer is live, but not currently enabled, set the timer
        if (enable != 0 && _timerRunning[timerNumber] == 0)
        {
            // period comes from the registers, and is different for each
            var period = timerNumber == 0 ? 1024 - _regs.TimerAValue() : 16 * (256 - _regs.TimerBValue());

            // caller can also specify a delta to account for other effects
            period = unchecked(period + (uint)deltaClocks);

            // reset it
            _intf.SetTimer(timerNumber, unchecked((int)(period * OplRegisters.Operators * _clockPrescale)));
            _timerRunning[timerNumber] = 1;
        }

        // if the timer is not live, ensure it is not enabled
        else if (enable == 0)
        {
            _intf.SetTimer(timerNumber, -1);
            _timerRunning[timerNumber] = 0;
        }
    }
}
