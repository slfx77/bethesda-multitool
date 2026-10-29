namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;

/// <summary>
///     The random stream Oblivion.exe 1.2.0416's grass code draws from: the MSVC CRT <c>rand()</c> at 0x009859DD
///     (<c>state = state * 214013 + 2531011</c>, then <c>(state &gt;&gt; 16) &amp; 0x7FFF</c>), whose state is the
///     per-thread data block's +0x14 (<c>_getptd</c> 0x0098C0F5), and <c>srand</c> at 0x009859D0. CreateGrass
///     0x004EA8A0 takes a chance draw through 0x0047E020(0x7FFF), which returns the draw unchanged, and each jitter
///     through 0x0047E140, which doubles ONE draw: <c>f32(2r / 32767 - 1)</c>. AddGrass 0x007C4F50 reseeds the stream
///     with every placed instance's position key (0x007C4FE4). Read and emulated, verified (OB-GRASS C6).
///     <para>
///         In the game the stream is seeded with the time on its first use (0x0047E020 and 0x0047E140 call
///         <c>_time64</c> and srand while the byte at 0x00B069C3 is set) and continues across every cell the camera
///         builds, in a camera-driven order (C7, partly verified: which thread runs grass and which other callers
///         share its state are Open). BMT restarts it at <see cref="CellStartState" /> for each cell (stated
///         approximation SA-1, owner call 7.1): only the draws before a cell's first placing area parameter depend on
///         that state, because AddGrass reseeds from the placed content after it.
///     </para>
/// </summary>
internal struct Tes4GrassRandom
{
    /// <summary>
    ///     The state BMT starts every cell's grass build from (SA-1): the S0 the verifier's rig ran the executable's
    ///     own grass code from, so the retail pins are the binary's own instance lists.
    /// </summary>
    internal const uint CellStartState = 0x12345678u;

    internal Tes4GrassRandom(uint state)
    {
        State = state;
        Calls = 0;
    }

    /// <summary>The CRT state word after the last draw.</summary>
    internal uint State { get; private set; }

    /// <summary>How many <see cref="Rand" /> calls this stream has made (the retail pins count them).</summary>
    internal int Calls { get; private set; }

    /// <summary><c>srand(seed)</c>: the state becomes the seed itself.</summary>
    internal void Srand(uint seed)
    {
        State = seed;
    }

    /// <summary>One <c>rand()</c> draw in [0, 32767].</summary>
    internal int Rand()
    {
        State = unchecked(State * 214013u + 2531011u);
        Calls++;
        return (int)((State >> 16) & 0x7FFFu);
    }

    /// <summary>
    ///     0x0047E020 with 0x7FFF: <c>(rand() * 0x7FFF) / 0x7FFF</c>, which is the draw itself. CreateGrass rejects a
    ///     candidate when this is at least its chance.
    /// </summary>
    internal int RandChance()
    {
        return Rand();
    }

    /// <summary>0x0047E140: <c>f32((r + r) / 32767.0 - 1.0)</c> from ONE draw (never two draws added).</summary>
    internal float SignedUnit()
    {
        var draw = Rand();
        return (float)((draw + draw) / 32767.0 - 1.0);
    }
}
