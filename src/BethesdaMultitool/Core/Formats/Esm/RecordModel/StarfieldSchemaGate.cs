namespace BethesdaMultitool.Core.Formats.Esm.RecordModel;

/// <summary>
///     The Starfield record types whose generated layout (<c>Generated/StarfieldSchema.g.cs</c>, from xEdit's
///     wbDefinitionsSF1.pas at e0e529a2) the records view decodes (SF-SCHEMA rule R-G1; owner question Q3: per-type
///     gating from the measurement). Every other Starfield type lists by EditorID and name only, with no field tree.
///     docs/formats/starfield-record-layouts-20261029.md holds the rules, counts and open items.
///     <para>
///         Source: the independent verifier's exact-consumption gate (SF-SCHEMA verify/gate_verify.json, 114 types at
///         its 64 KiB payload cap, plus SFTR from the uncapped rerun, verify/gate_verify_uncapped.json: 1,514 of 1,514;
///         C8, Measured): every record of these types, in every one of the 14 Starfield masters, has a reading under the
///         xEdit layouts that ends at each subrecord's length. Exact consumption refutes a wrong layout; it proves no
///         field value. Field names and meanings are xEdit's; no Starfield executable was read.
///     </para>
///     <para>
///         Admission (R-G2): a type stays here only while BMT's own decoder, over every record of the type in every
///         present master, reports no Unmatched, Leftover or Truncated issue (StarfieldSchemaParseIntegrationTests).
///         A type that fails is removed with its reason recorded in the docs file (owner call 7.4).
///     </para>
///     <para>
///         Held out, with their blockers: INFO, NPC_, LVLI, LVLN, PACK and TMLM fail only on VMAD, which no reader
///         settles yet (O-1); WTHR (PNAM from a sibling path) and PERS (DAT2 over the verifier's cap) need a real read
///         (O-2); STDT and PNDT hold HoudiniData PCCC blobs (STDT 3 of 124 exact); KYWD (19 records carry the
///         undeclared BGSAdaptiveTriggerData_Component), ARMA, ARMO, WEAP and PERK carry the 8 keys xEdit declares nowhere
///         (owner call 7.5); and the procedural families REFL, NVNM, RDIF, PCCC, PTCL, XNSE, WRLD CLSZ/OFST and LGDI,
///         with the component keys VLMS and STRD (O-3).
///     </para>
/// </summary>
internal static class StarfieldSchemaGate
{
    /// <summary>The gated record signatures (115 at design time; ordinal).</summary>
    public static readonly IReadOnlySet<string> Types = new HashSet<string>(StringComparer.Ordinal)
    {
        "AACT", "AAMD", "AAPD", "AFFE", "AMBS", "AMDL", "AMMO", "AOPF", "AOPS", "AORU",
        "AVIF", "AVMD", "BIOM", "BMOD", "BNDS", "BPTD", "CAMS", "CHAL", "CLAS", "CLFM",
        "CLMT", "CNDF", "COBJ", "COLL", "CPTH", "CSTY", "DEBR", "DFOB", "DIAL", "DLBR",
        "DMGT", "DOBJ", "EQUP", "FACT", "FLST", "FSTP", "FXPD", "GBFT", "GCVR", "GLOB",
        "GMST", "GPOF", "GPOG", "GRAS", "HDPT", "IDLE", "IDLM", "INNR", "IPDS", "IRES",
        "KEYM", "KSSM", "LAYR", "LCRT", "LCTN", "LENS", "LGTM", "LSCR", "LTEX", "LVLB",
        "LVLP", "LVSC", "MAAM", "MATT", "MESG", "MOVT", "MRPH", "MUSC", "MUST", "NAVI",
        "NOCM", "OMOD", "OSWP", "OTFT", "OVIS", "PCBN", "PCCN", "PCMT", "PGRE", "PHZD",
        "PMFT", "PTST", "RACE", "REGN", "REVB", "RSGD", "RSPJ", "SCCO", "SCOL", "SDLT",
        "SECH", "SFBK", "SFPC", "SFPT", "SFTR", "SMBN", "SMEN", "SMQN", "SOUN", "SPCH",
        "SPEL", "SPGD", "STAG", "STBH", "STMP", "STND", "TRAV", "TRNS", "TXST", "VTYP",
        "WATR", "WBAR", "WKMF", "WWED", "ZOOM"
    };
}
