namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The quest chest on the last level of a main-quest target (2294:0F11): the level's last TARG, taken off its list
///     (<c>dec byte [0xc765]</c>), names the voxel; MAP1 there becomes <c>0x8000 | ITEM[7]</c> (<c>mov ah, 0x80</c>,
///     <c>mov al, [0xc93b]</c>) and the plane offset is kept at [0FEE].
/// </summary>
/// <param name="Column">The voxel column.</param>
/// <param name="Row">The voxel row.</param>
/// <param name="Word">The MAP1 word written, <c>0x8000 | ITEM[7]</c>.</param>
/// <param name="ReplacedWord">The MAP1 word the chunk had put there, which the chest overwrites.</param>
internal sealed record ArenaRandomDungeonQuestChest(int Column, int Row, ushort Word, ushort ReplacedWord);
