# Weapon combat formulas

Scope: `CombatFormulas.cs`, 92 lines, SHA-256
`0449ab7ca6d976373d613082e5237aa556d4caa302ab697f4dee87b91acca22c`, at BethesdaMultitool `7f61fb08`. Five
internal helpers compute damage per second with and without criticals, the fire rate with reload time, sustained
damage per second and skill penalty steps for weapon records.

The method, as the file states it: formulas restated from decompiler output of the game. The class summary reads
"Pure calculation helpers derived from decompiled CombatFormulas.cpp (MemDebug XEX, Aug 22 2010 build)" and
names its source as `tools/GhidraProject/combat_formulas_decompiled_xenon.txt` ("19/19 functions decompiled from
CombatFormulas::* and Actor::*"). Each helper gives its formula in one line, and three name the engine function
they come from (`CalcWeaponDamagePerSecond`, `GetWeaponShotsPerSecond`, `GetWeaponSkillRequirementModifier`). The
helpers simplify the engine: they assume full weapon condition and no actor modifiers, and
`CalcDpsWithCriticals` uses the weapon's critical multiplier where the engine uses the actor's luck.

Evidence on this disk, outside git (`tools/*` is ignored by `.gitignore`, line 68):
`tools/GhidraProject/combat_formulas_decompiled_xenon.txt`, 148,749 bytes, SHA-256
`42589a479338ab15fd2cc73e6143daf13aa049734a9c1613bd0cb5dbcd0eff1f`. Its header names
`Fallout_Release_MemDebug.xex`, `PowerPC:BE:64:Xenon`, text base `0x82250000`, "Source: CombatFormulas.cpp",
and is dated April 10, 2026.

Not distributed: the executable, its symbols and the decompiler output. Ownership of the game's code is not
claimed. This notice adds no license term and changes none.
