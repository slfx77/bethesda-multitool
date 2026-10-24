using System.ComponentModel;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Lightweight NPC/creature descriptor for the GUI browser list.
///     Implements INotifyPropertyChanged for two-way binding of IsSelected.
/// </summary>
internal sealed class NpcListItem : INotifyPropertyChanged
{
    private bool _isSelected;

    public NpcListItem(uint formId, string? editorId, string? fullName, bool isFemale, uint? raceFormId)
    {
        FormId = formId;
        EditorId = editorId;
        FullName = fullName;
        IsFemale = isFemale;
        HasKnownSex = true;
        RaceFormId = raceFormId;
    }

    /// <summary>Creates a source header row without decoding its actor semantics or inventing a sex.</summary>
    public NpcListItem(uint formId, string? editorId, string? fullName)
    {
        FormId = formId;
        EditorId = editorId;
        FullName = fullName;
    }

    public NpcListItem(uint formId, string? editorId, string? fullName, string? modelPath, string creatureTypeName)
    {
        FormId = formId;
        EditorId = editorId;
        FullName = fullName;
        ModelPath = modelPath;
        CreatureTypeName = creatureTypeName;
        IsCreature = true;
    }

    public uint FormId { get; }

    public string? EditorId { get; }

    public string? FullName { get; }

    public bool IsFemale { get; }

    /// <summary>Whether the row's source actually supplied the sex used by its header presentation.</summary>
    public bool HasKnownSex { get; }

    public uint? RaceFormId { get; }

    public bool IsCreature { get; }

    /// <summary>
    ///     Whether the row takes part in batch GLB export and batch PNG render. Creatures stay out (reviewed for plan slice
    ///     A7): both batches compose NPC_ appearances only (NpcBrowserService.BatchExportGlbAsync and BatchRenderPngAsync
    ///     select from GetAllAppearances), so a checked creature would be skipped without a word. Creature thumbnails
    ///     compose one tile at a time through RenderCreatureSprite; a creature batch needs its own GLB and PNG loops and
    ///     file naming (NpcCreatureRenderer.SaveCreatureResult), which is a slice of its own.
    /// </summary>
    public bool CanBatchSelect => !IsCreature;

    public string? CreatureTypeName { get; }

    public string? ModelPath { get; }

    /// <summary>
    ///     When true, DisplayName shows EditorID (FormID) instead of FullName.
    ///     Toggled by the NPC browser's "Show Editor ID" checkbox.
    /// </summary>
    internal static bool ShowEditorId { get; set; }

    public string DisplayName
    {
        get
        {
            if (ShowEditorId)
                return $"{EditorId ?? "?"} (0x{FormId:X8})";
            if (IsCreature)
                return $"{FullName ?? EditorId ?? $"0x{FormId:X8}"} [{CreatureTypeName}]";
            return FullName ?? EditorId ?? $"0x{FormId:X8}";
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
            {
                return;
            }

            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public override string ToString()
    {
        return DisplayName;
    }
}
