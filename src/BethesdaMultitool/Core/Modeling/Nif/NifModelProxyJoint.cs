namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     A proxy joint (cut-2 package K5): a skin palette slot that names a bone already used by an earlier slot of the
///     same palette with a different NiSkinData Skin Transform. Shared's skin carries one joint per node, so the slot
///     gets its own node: a Helper child of the bone's occurrence with the identity local transform, whose world is the
///     bone's world at every pose, and whose inverse bind is the slot's. Skinning through it is Gamebryo's
///     (bone world times the slot's Skin Transform), slot for slot. The node is not in the file and is said so.
/// </summary>
/// <param name="NodeIndex">The appended node's index (after every walked occurrence).</param>
/// <param name="ParentNode">The bone's occurrence the proxy is a child of.</param>
/// <param name="Name">The node name: the bone's name, <see cref="NifModelSkinReader.ProxyNameSlotSeparator" />, the slot.</param>
/// <param name="BoneBlock">The bone's block.</param>
/// <param name="SkinInstanceBlock">The skin instance whose palette names the slot.</param>
/// <param name="Slot">The palette slot.</param>
/// <param name="FirstSlot">The bone's first palette slot (the joint on the bone's own occurrence).</param>
/// <param name="Partitions">The partitions whose bone list names the slot (empty without decoded partitions).</param>
/// <param name="SameRotationAndScale">
///     True when the slot's Skin Transform differs from the first slot's in translation alone (rotation and scale
///     bit-identical): measured on every retail case.
/// </param>
internal sealed record NifModelProxyJoint(
    int NodeIndex,
    int ParentNode,
    string Name,
    int BoneBlock,
    int SkinInstanceBlock,
    int Slot,
    int FirstSlot,
    IReadOnlyList<int> Partitions,
    bool SameRotationAndScale);
