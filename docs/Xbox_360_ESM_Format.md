# Xbox 360 ESM Format Research

This document captures our current understanding of the Xbox 360 ESM (Elder Scrolls Master) format as used in Fallout: New Vegas, and how it differs from the PC format.

## PDB Analysis: Game Internal Structures

The following structures were extracted from the Xbox 360 debug build PDB (`Fallout.pdb`) using the `PdbAnalyzer` tool. The game has **219 structures with `Endian()` methods** - these are the critical ones that need byte-swapping for conversion.

### Core ESM Structures

#### FORM Structure (24 bytes)

The record header structure, found at PDB type 0x1570e:

```c
struct FORM {
    uint32_t form;              // Offset 0: Record type (signature as uint32)
    uint32_t length;            // Offset 4: Data size
    uint32_t flags;             // Offset 8: Record flags
    uint32_t iFormID;           // Offset 12: Form ID
    uint32_t iVersionControl;   // Offset 16: Version control info
    uint16_t sFormVersion;      // Offset 20: Form version
    uint16_t sVCVersion;        // Offset 22: VC version

    void Endian();              // Built-in endian conversion method!
};
```

#### CHUNK Structure (6 bytes)

The subrecord header structure, found at PDB type 0x14dbc:

```c
struct CHUNK {
    uint32_t chunk;             // Offset 0: Subrecord type (signature as uint32)
    uint16_t length;            // Offset 4: Data size

    void Endian();              // Built-in endian conversion method!
};
```

#### FILE_HEADER Structure (12 bytes)

The TES4 header data (HEDR subrecord), found at PDB type 0x1ed43:

```c
struct FILE_HEADER {
    float    fVersion;          // Offset 0: ESM version (1.32 Xbox, 1.34 PC)
    uint32_t iFormCount;        // Offset 4: Total form count
    uint32_t iNextFormID;       // Offset 8: Next available FormID

    void Endian();              // Built-in endian conversion method!
};
```

### Weapon Data Structures

#### OBJ_WEAP Structure (204 bytes)

The weapon data subrecord (DNAM), found at PDB type 0x1739c. Contains 58 fields:

```c
struct OBJ_WEAP {
    int8_t   eType;                         // Offset 0: Weapon type
    float    fSpeed;                        // Offset 4: Attack speed
    float    fReach;                        // Offset 8: Weapon reach
    uint8_t  cFlags;                        // Offset 12: Flags
    uint8_t  cHandGripAnim;                 // Offset 13: Hand grip animation
    uint8_t  cAmmoPerShot;                  // Offset 14: Ammo consumed per shot
    uint8_t  cReloadAnim;                   // Offset 15: Reload animation
    float    fMinSpread;                    // Offset 16: Min spread
    float    fSpread;                       // Offset 20: Spread
    float    fDrift;                        // Offset 24: Drift (sway)
    float    fIronFOV;                      // Offset 28: Iron sights FOV
    uint8_t  cConditionLevel;               // Offset 32: Condition degradation
    uint32_t pProjectile;                   // Offset 36: Projectile FormID
    uint8_t  cVATSToHitChance;              // Offset 40: VATS to-hit bonus
    uint8_t  cAttackAnim;                   // Offset 41: Attack animation
    uint8_t  cNumProjectiles;               // Offset 42: Projectiles per shot
    uint8_t  cEmbeddedConditionValue;       // Offset 43: Embedded condition value
    float    fMinRange;                     // Offset 44: Min range
    float    fMaxRange;                     // Offset 48: Max range
    uint32_t eHitBehavior;                  // Offset 52: On-hit behavior
    uint32_t iFlagsEx;                      // Offset 56: Extended flags
    float    fAttackMult;                   // Offset 60: Attack multiplier
    float    fShotsPerSec;                  // Offset 64: Fire rate
    float    fActionPoints;                 // Offset 68: AP cost
    float    fFiringRumbleLeftMotorStrength;  // Offset 72
    float    fFiringRumbleRightMotorStrength; // Offset 76
    float    fFiringRumbleDuration;         // Offset 80
    float    fDamageToWeaponMult;           // Offset 84: Weapon degradation mult
    float    fAnimShotsPerSecond;           // Offset 88: Animation fire rate
    float    fAnimReloadTime;               // Offset 92: Reload animation time
    float    fAnimJamTime;                  // Offset 96: Jam animation time
    float    fAimArc;                       // Offset 100: Aim arc
    uint32_t eSkill;                        // Offset 104: Required skill
    uint32_t eRumblePattern;                // Offset 108: Rumble pattern
    float    fRumbleWavelength;             // Offset 112: Rumble wavelength
    float    fLimbDamageMult;               // Offset 116: Limb damage multiplier
    uint32_t eResistance;                   // Offset 120: Resistance type
    float    fIronSightUseMult;             // Offset 124: Iron sight use mult
    float    fSemiAutomaticFireDelayMin;    // Offset 128: Semi-auto delay min
    float    fSemiAutomaticFireDelayMax;    // Offset 132: Semi-auto delay max
    float    fCookTimer;                    // Offset 136: Grenade cook timer
    uint32_t eModActionOne;                 // Offset 140: Mod 1 action type
    uint32_t eModActionTwo;                 // Offset 144: Mod 2 action type
    uint32_t eModActionThree;               // Offset 148: Mod 3 action type
    float    fModActionOneValue;            // Offset 152: Mod 1 value
    float    fModActionTwoValue;            // Offset 156: Mod 2 value
    float    fModActionThreeValue;          // Offset 160: Mod 3 value
    uint8_t  cPowerAttackOverrideAnim;      // Offset 164: Power attack anim
    uint32_t iStrengthRequirement;          // Offset 168: STR requirement
    int8_t   iModReloadClipAnimation;       // Offset 172: Mod reload clip anim
    int8_t   iModFireAnimation;             // Offset 173: Mod fire animation
    float    fAmmoRegenRate;                // Offset 176: Ammo regen rate
    float    fKillImpulse;                  // Offset 180: Kill impulse
    float    fModActionOneValueTwo;         // Offset 184: Mod 1 value 2
    float    fModActionTwoValueTwo;         // Offset 188: Mod 2 value 2
    float    fModActionThreeValueTwo;       // Offset 192: Mod 3 value 2
    float    fKillImpulseDistance;          // Offset 196: Kill impulse distance
    uint32_t iSkillRequirement;             // Offset 200: Skill requirement

    void Endian();
};
```

#### OBJ_WEAP_CRITICAL Structure (16 bytes)

Critical hit data for weapons:

```c
struct OBJ_WEAP_CRITICAL {
    uint16_t sCriticalDamage;   // Offset 0: Critical damage
    float    fCriticalChanceMult; // Offset 4: Critical chance multiplier
    uint8_t  bEffectOnDeath;    // Offset 8: Effect on death flag
    uint32_t pEffect;           // Offset 12: Effect FormID

    void Endian();
};
```

#### OBJ_WEAP_VATS_SPECIAL Structure (20 bytes)

VATS special attack data:

```c
struct OBJ_WEAP_VATS_SPECIAL {
    uint32_t pVATSSpecialEffect;      // Offset 0: Effect FormID
    float    fVATSSpecialAP;          // Offset 4: AP cost
    float    fVATSSpecialMultiplier;  // Offset 8: Damage multiplier
    float    fVATSSkillRequired;      // Offset 12: Skill requirement
    uint8_t  bSilent;                 // Offset 16: Silent flag
    uint8_t  bModRequired;            // Offset 17: Mod required flag
    uint8_t  cFlags;                  // Offset 18: Additional flags

    void Endian();
};
```

### NPC Data Structures

#### NPC_DATA Structure (28 bytes)

```c
struct NPC_DATA {
    int32_t  iBaseHealthPoints;  // Offset 0: Base HP
    uint8_t  Stats[7];           // Offset 4: S.P.E.C.I.A.L. stats
    // ... additional fields ...

    void Endian();
};
```

### Object Data Structures

#### OBJ_ARMO Structure (12 bytes)

Armor data (DATA subrecord):

```c
struct OBJ_ARMO {
    int32_t  iValue;    // Offset 0: Value
    int32_t  iHealth;   // Offset 4: Health/durability
    float    fWeight;   // Offset 8: Weight

    void Endian();
};
```

#### OBJ_LIGH Structure (24 bytes)

Light data:

```c
struct OBJ_LIGH {
    int32_t  iTime;     // Offset 0: Duration
    uint32_t iRadius;   // Offset 4: Light radius
    uint32_t iColor;    // Offset 8: RGBA color
    uint32_t iFlags;    // Offset 12: Flags
    float    fFalloff;  // Offset 16: Falloff exponent
    float    fFOV;      // Offset 20: Spotlight FOV

    void Endian();
};
```

### NavMesh Structures

#### NavMeshTriangle Structure (16 bytes)

```c
struct NavMeshTriangle {
    uint16_t Vertices[3];    // Offset 0: Vertex indices
    uint16_t Triangles[3];   // Offset 6: Adjacent triangle indices
    uint32_t Flags;          // Offset 12: Navigation flags

    void Endian();
};
```

#### NavMeshVertex Structure (12 bytes)

```c
struct NavMeshVertex {
    float X, Y, Z;  // Position coordinates

    void Endian();
};
```

### Complete Structure List (25 ESM-Critical with Endian)

From PDB analysis, these structures have `Endian()` methods and map to ESM subrecords:

| Structure               | Size | Description                |
| ----------------------- | ---- | -------------------------- |
| FORM                    | 24   | Record header              |
| CHUNK                   | 6    | Subrecord header           |
| FILE_HEADER             | 12   | HEDR subrecord data        |
| OBJ_WEAP                | 204  | DNAM weapon data           |
| OBJ_WEAP_CRITICAL       | 16   | CRDT critical data         |
| OBJ_WEAP_VATS_SPECIAL   | 20   | VATS special attack        |
| OBJ_ARMO                | 12   | Armor DATA                 |
| OBJ_BOOK                | 2    | Book DATA                  |
| OBJ_LAND                | 4    | Land DATA                  |
| OBJ_LIGH                | 24   | Light DATA                 |
| OBJ_TREE                | 32   | Tree DATA                  |
| NPC_DATA                | 28   | NPC DATA                   |
| NavMeshTriangle         | 16   | NAVM triangle data         |
| NavMeshVertex           | 12   | NAVM vertex data           |
| NAVMESH_PORTAL          | 8    | NAVM portal data           |
| NavMeshSaveStruct       | 24   | NAVM save data             |
| BGSExplosionData        | 52   | Explosion DATA             |
| BGSProjectileData       | 84   | Projectile DATA            |
| BGSImpactData_DATA      | 24   | Impact DATA                |
| BGSSaveLoadFormHeader   | 9    | Save game form header      |
| CellData structures     | var  | Cell DATA variants         |
| ExteriorCellData        | var  | Exterior cell data         |
| InteriorCellInitialData | var  | Interior cell initial data |

**Full list**: The complete set of PDB structures is extracted on demand by `tools/PdbAnalyzer` (the `FindEsmStructures` command) from the debug PDB, rather than checked in as a static `.cs` file.

**Key Discovery**: The `FORM` struct (and its header siblings, `CHUNK` and `FILE_HEADER`, documented above) carry a built-in `Endian()` method, confirming the game does endian conversion at the struct level.

### TESFile Class (1068 bytes)

The main file handler class at PDB type 0x1d29d. Key fields relevant to conversion:

```c
class TESFile {
    // ... other fields ...

    FORM     m_currentform;             // Offset 576: Current record being processed
    uint32_t m_currentchunkID;          // Offset 600: Current subrecord type
    uint32_t m_actualChunkSize;         // Offset 604: Current subrecord size
    FILE_HEADER fileHeaderInfo;         // Offset 988: HEDR data (12 bytes)
    uint32_t m_Flags;                   // Offset 1000: File flags
    bool     bMustEndianConvert;        // Offset 665: Endian conversion flag!

    // Key methods:
    void SetLittleEndian(bool);         // Set endian mode
    bool GetLittleEndian();             // Query endian mode
    bool QEndian();                     // Query if endian swap needed
    void InitEndian();                  // Initialize endianness
    bool ReadFormHeader();              // Read record header
    bool ReadChunkHeader();             // Read subrecord header
};
```

**Key Discovery**: The `bMustEndianConvert` flag (offset 665) determines whether endian conversion is applied when reading.

### Implications for Conversion

1. **219 structures have `Endian()` methods** - The game handles endianness at the struct level
2. **Headers are always endian-converted** - FORM, CHUNK, and FILE_HEADER all have Endian methods
3. **`bMustEndianConvert` flag** - The TESFile class tracks whether conversion is needed
4. **Subrecord data conversion** - Must be done per-subrecord type (game knows the internal structure)

---

## References

### Sample Files

| File           | Location                                                         | Purpose                    |
| -------------- | ---------------------------------------------------------------- | -------------------------- |
| Xbox 360 ESM   | `Sample/Builds/Fallout - New Vegas (2010-8-22, X360 - Final)/Data/FalloutNV.esm` | Input for conversion |
| PC ESM         | `Sample/Builds/Fallout - New Vegas (2022-5-24, Steam - Final)/Data/FalloutNV.esm` | Reference for verification |
| Xbox 360 proto | `Sample/Builds/Fallout - New Vegas (2010-7-21, X360 - Prototype)/FalloutNV/Data/FalloutNV.esm` | Earlier Xbox build |
| Debug PDB      | `Sample/Builds/Fallout - New Vegas (2010-7-21, X360 - Prototype)/FalloutNV/Fallout.pdb` | Structure definitions |

The first two masters are byte-identical to the retired `Sample/ESM/360_final` and `pc_final` copies; the retired
`360_proto` copy was, by inference, the July 2010 prototype's (both hold all ten TREE records). Tests read the
builds, never extracted trees (owner ruling 2026-10-14).

### Related Documentation

- [UESP ESM Format](https://en.uesp.net/wiki/Skyrim_Mod:Mod_File_Format) - Community documentation (Skyrim, similar format)
- [FO3/FNV ESM Format](https://en.uesp.net/wiki/Tes5Mod:Mod_File_Format) - Fallout 3/NV specifics

### Tools

| Tool        | Location            | Purpose                                   |
| ----------- | ------------------- | ----------------------------------------- |
| EsmAnalyzer | `tools/EsmAnalyzer` | ESM comparison, conversion, diff analysis |
| PdbAnalyzer | `tools/PdbAnalyzer` | Extract structures from cvdump PDB output |

### PDB-Verified Subrecord Layouts

The following subrecord schemas have been cross-referenced against the Fallout New Vegas PDB debug symbols (`Sample/DebugSymbols/Fallout - New Vegas (X360)/2010-8-22 Fallout_Debug/types_full.txt`). These are authoritative — they come from the actual game engine source, not community reverse-engineering.

#### ACTOR_BASE_DATA (ACBS - 24 bytes)

PDB struct `ACTOR_BASE_DATA` (type 0x1B92E), embedded in `TESActorBaseData` at offset 4.

| Offset | Type      | PDB Field Name    | Schema Field    | Notes                                    |
| ------ | --------- | ----------------- | --------------- | ---------------------------------------- |
| 0      | int32     | iActorBaseFlags   | Flags (UInt32)  | Actor flags bitmask                      |
| 4      | uint16    | usFatigue         | Fatigue         |                                          |
| 6      | uint16    | usBartergold      | BarterGold      |                                          |
| 8      | uint16    | sLevel            | Level (Int16)   | `s` prefix suggests signed intent        |
| 10     | uint16    | usCalcLevelMin    | CalcMin         |                                          |
| 12     | uint16    | usCalcLevelMax    | CalcMax         |                                          |
| 14     | uint16    | usSpeedMult       | SpeedMultiplier |                                          |
| 16     | **float** | **fKarma**        | KarmaAlignment  | **Was incorrectly UInt32 TemplateFlags** |
| 20     | uint16    | usBaseDisposition | Disposition     |                                          |
| 22     | uint16    | sTemplateUseFlags | TemplateFlags   |                                          |

**Schema correction**: Offset 16 was previously `UInt32("TemplateFlags")`. PDB confirms it is `float fKarma` (karma alignment value). Offset 22 is the actual `TemplateFlags`.

#### AIDATA (AIDT - 20 bytes)

PDB struct `AIDATA` (type 0x1AA0D), embedded in `TESAIForm` at offset 4.

| Offset | Type   | PDB Field Name  | Schema Field        | Notes                                                   |
| ------ | ------ | --------------- | ------------------- | ------------------------------------------------------- |
| 0      | uint8  | cAggression     | Aggression          |                                                         |
| 1      | uint8  | cConfidence     | Confidence          |                                                         |
| 2      | uint8  | cEnergy         | Energy              |                                                         |
| 3      | uint8  | cResponsibility | Responsibility      |                                                         |
| 4      | uint8  | cMood           | Mood                |                                                         |
| 5-7    | —      | (padding)       | Padding(3)          |                                                         |
| 8      | uint32 | iServiceFlags   | ServiceFlags        |                                                         |
| 12     | uint8  | cTrainingSkill  | TrainingSkill       | **Was incorrectly Int32 — caused byte-swap corruption** |
| 13     | uint8  | cTrainingLevel  | TrainingLevel       |                                                         |
| 14     | uint8  | cAssistance     | Assistance          |                                                         |
| 15     | bool   | bAggroRadius    | AggroRadiusBehavior |                                                         |
| 16     | uint32 | uiAggroRadius   | AggroRadius         | **Was incorrectly Int32("TrainLevel")**                 |

**Schema correction**: Offsets 12-15 were previously a single `Int32("TrainSkill")`, which reversed all four uint8 fields during conversion. Now correctly four individual `UInt8` fields (no byte-swap needed for single bytes).

#### EffectItemData (EFIT - 20 bytes)

PDB struct `EffectItemData` (type 0x626172).

| Offset | Type      | PDB Field Name | Schema Field | Notes                                                     |
| ------ | --------- | -------------- | ------------ | --------------------------------------------------------- |
| 0      | **int32** | **iMagnitude** | Magnitude    | **Was incorrectly Float — same swap, different semantic** |
| 4      | int32     | iArea          | Area         |                                                           |
| 8      | int32     | iDuration      | Duration     |                                                           |
| 12     | int32     | iRange         | Type         | MagicSystem::Range enum                                   |
| 16     | int32     | iActorValue    | ActorValue   | ActorValue::Index enum                                    |

**Schema correction**: Magnitude was `Float` but PDB confirms all five fields are `T_INT4`. Byte-swap is identical (both 4 bytes), but semantic interpretation differs — value 50 should display as integer 50, not as denormalized float 7.0e-44.

#### BGSProjectileData (PROJ DATA - 84 bytes)

PDB struct `BGSProjectileData` (type 0x867895). Confirms `iFlags` at offset 0 is a **single UInt32**, not two independent UInt16s. The `BGSProjectile::BGSProjectileFlags` enum packs behavior flags in bits 0-11 and motion type in bits 16-20.

**Key insight**: Xbox stores this as one big-endian UInt32. A 4-byte swap produces the correct result. Two independent 2-byte swaps would produce wrong results (flags and type would be transposed).

A 68-byte DATA (every Fallout 3 projectile and some New Vegas PC records) is the same structure's first 68 bytes,
without the rotation and the bounce multiplier: +56, +60 and +64 are Sound - Countdown, Sound - Disable and Default
Weapon Source, little-endian on the Xbox 360 like the FormIDs before them (since `95be4c767`;
formats/reference/esm-xbox360.md).

#### Other PDB-Confirmed Schemas (No Corrections Needed)

| Subrecord | PDB Struct            | Size | Status                                            |
| --------- | --------------------- | ---- | ------------------------------------------------- |
| WEAP DNAM | OBJ_WEAP              | 204  | Perfect match                                     |
| WEAP CRDT | OBJ_WEAP_CRITICAL     | 16   | Perfect match                                     |
| WEAP VATS | OBJ_WEAP_VATS_SPECIAL | 20   | Perfect match                                     |
| ENCH ENIT | EnchantmentItemData   | 16   | Flags confirmed as UInt8+3pad                     |
| ALCH ENIT | AlchemyItemData       | 20   | Flags confirmed as UInt8+3pad                     |
| EXPL DATA | BGSExplosionData      | 52   | Perfect match                                     |
| RACE DATA | RACE_DATA             | 36   | SkillBoost[7] = 7×(char,char)                     |
| CLAS DATA | CLASS_DATA            | 28   | cClassFlags is 1 byte + 3 pad (swapped as UInt32) |

#### Script bytecode (SCHR / SCDA) - the bytecode is NOT in the container's byte order

Measured 2026-09-28 on the July 2010 X360 prototype and the X360 final `FalloutNV.esm` (a read-only
header walk of every SCPT, INFO, QUST, PACK and TERM script block; no record is compressed):

| Offset | Field                         | Byte order                     | Evidence                                                                                             |
| ------ | ----------------------------- | ------------------------------ | ---------------------------------------------------------------------------------------------------- |
| SCHR 0 | unused                        | -                              | not a count                                                                                          |
| SCHR 4 | RefCount (uint32)             | container (big-endian on X360) | equals the SCRO+SCRV count                                                                           |
| SCHR 8 | CompiledSize (uint32)         | container                      | equals the SCDA length read BE on 2,487/2,487 July SCPT (2,546/2,546 X360 final), read LE on 0       |
| SCHR 12| VariableCount (uint32)        | container                      | NOT always the SLSD count: 494 of the 2,487 July SCPT differ                                         |
| SCHR 16| Type (bytes 16-17)            | **never swapped** (byte flags) | PDB `SCRIPT_HEADER` bools `bIsQuestScript`@16, `bIsMagicEffectScript`@17, `bIsCompiled`@18          |
| SCHR 18| Flags (bytes 18-19)           | **never swapped** (byte flags) | read LE they agree with PC retail on 444/444 July Quest/Effect scripts (464/464 X360 final); BE on 0 |
| SCDA   | compiled bytecode             | **little-endian on every platform** | all 2,487 July SCPT and all 2,546 X360-final SCPT open with `1D 00 00 00` (ScriptName)           |
| SLSD/SCRO/SCRV | index / FormID / local ID | container                  | SCRO `00 0B 16 D0` = 0x000B16D0 in July SCPT 0x0011EB4D                                              |

July SCPT census (LE byte-flag reading): 2,487 scripts = Object 2,042 (`00 00 01 00`), Quest 300
(`01 00 01 00`), Effect 145 (`00 01 01 00`), every one compiled. Reading Type/Flags as container-order
u16s swaps Quest and Effect and clears the compiled bit; reading SCDA big-endian decodes the first
opcode as 0x1D00. 1,741 of the 2,441 July scripts that share a FormID with PC retail carry
byte-identical SCDA. The converter schema already encodes this layout (SCHR Type/Flags
`UInt16LittleEndian`, SCDA passthrough), so `esm convert` never swapped SCDA.

A runtime Script object read from an Xbox 360 memory dump is different: the engine swaps SCDA when it
loads the script, so dump-resident bytecode is big-endian. The parser therefore records two orders
per script - `ScriptRecord.IsBigEndian` (the container) and `ScriptRecord.IsBigEndianBytecode` (the
payload, chosen by `ScriptBytecodeByteOrderSelector` from the ScriptName anchor or a two-order walk,
with `BytecodeByteOrderEvidence` naming the rule) - and every bytecode consumer reads the latter.
