namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>How a piece of equipment is rigidly attached to an actor's skeleton when posing it.</summary>
internal enum EquipmentAttachmentMode
{
    None,
    LeftWristRigid,
    RightWristRigid,

    /// <summary>Rigid TES4 equipment attached to the exact parent named by its root Prn extra data.</summary>
    AuthoredParentRigid
}
