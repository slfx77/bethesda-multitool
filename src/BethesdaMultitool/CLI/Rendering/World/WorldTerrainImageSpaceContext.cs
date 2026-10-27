// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Resolves an optional terrain display grade from the same records and precedence as the viewer.</summary>
/// <param name="Game">The selected source's game family.</param>
/// <param name="World">The explicitly selected world.</param>
/// <param name="Worlds">Retained worlds used for parent inheritance.</param>
/// <param name="ImageSpaces">Retained IMGS records in the selected source namespace.</param>
/// <param name="Selector">None (the existing neutral default), automatic, or an exact FormID/EditorID.</param>
internal sealed record WorldTerrainImageSpaceContext(BethesdaGame Game, WorldspaceRecord World,
    IReadOnlyList<WorldspaceRecord> Worlds, IReadOnlyList<ImageSpaceRecord> ImageSpaces, string Selector)
{
    /// <summary>Selects the projected focus CELL, then resolves authored or shipped fallback display settings.</summary>
    /// <param name="cells">Selected exterior cells and their context halo.</param>
    /// <param name="focus">Center of visible terrain, also used by the fitted projection.</param>
    /// <returns>Display parameters and the selected source identity; weather and runtime IMAD are not synthesized.</returns>
    internal WorldTerrainImageSpace Resolve(IReadOnlyDictionary<(int X, int Y), CellRecord> cells, Vector3 focus)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Selector);
        if (string.Equals(Selector, "none", StringComparison.OrdinalIgnoreCase))
        {
            return new(GpuTonemapSettings.GammaAcesDefaults, null, null, "neutral", null, false);
        }
        if (Game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim))
        {
            throw new NotSupportedException("Terrain imagespace selection supports Fallout 3, New Vegas and Skyrim.");
        }
        var cell = ImageSpaceSelectionResolver.ResolveExteriorCell(cells, focus.X, focus.Y, 4096f,
            ImageSpaceCellContextSource.ProjectionFocusGrid);
        var automatic = string.Equals(Selector, "automatic", StringComparison.OrdinalIgnoreCase);
        var selection = ImageSpaceSelectionResolver.Resolve(cell, World, Worlds, interior: false,
            useClassicDefault: Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas);
        var settings = GpuTonemapSettings.ForGame(Game);
        ImageSpaceRecord? imageSpace;
        uint? id;
        if (automatic)
        {
            if (selection.WorldspaceRouteStatus is "missing-parent" or "ambiguous-parent" or "parent-cycle")
            {
                throw new InvalidDataException($"Terrain imagespace inheritance is unresolved: {selection.WorldspaceRouteStatus}.");
            }
            id = selection.ImageSpaceFormId;
            var matches = ImageSpaces.Where(record => record.FormId == id).Take(2).ToArray();
            if (matches.Length > 1) { throw new InvalidDataException($"Terrain imagespace 0x{id:X8} is ambiguous."); }
            imageSpace = matches.SingleOrDefault();
            if (id is not null && imageSpace is null && selection.Source != ImageSpaceSelectionSource.DefaultExterior)
            {
                throw new InvalidDataException($"Authored terrain imagespace 0x{id:X8} is not retained in the selected source.");
            }
        }
        else
        {
            var requested = CliHelpers.ParseFormId(Selector);
            var matches = ImageSpaces.Where(record => requested is { } formId ? record.FormId == formId :
                string.Equals(record.EditorId, Selector, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            imageSpace = matches.Length switch
            {
                1 => matches[0],
                0 => throw new ArgumentException($"No imagespace matches the exact selector '{Selector}'."),
                _ => throw new ArgumentException($"The imagespace selector '{Selector}' is ambiguous; use an exact unique FormID.")
            };
            id = imageSpace.FormId;
        }
        if (imageSpace is not null)
        {
            settings = GpuTonemapSettings.ApplyImageSpace(settings, imageSpace, hdrEnabled: true);
        }
        // One offscreen image starts with fresh adaptation history. No elapsed gameplay is invented.
        return new(GpuTonemapSettings.ApplyOverrides(settings), id, imageSpace?.EditorId, automatic ? selection.SourceTelemetry : "explicit",
            cell.CellFormId, imageSpace is null);
    }
}
