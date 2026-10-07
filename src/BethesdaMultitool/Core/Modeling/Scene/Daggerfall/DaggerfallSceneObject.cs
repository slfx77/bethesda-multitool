using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>One object of an RDB block as the scene orders it (<see cref="DaggerfallSceneBlock.Objects" />).</summary>
/// <param name="Ordinal">The object's index over every list of the block, in list order then chain order.</param>
/// <param name="List">The object list (root) it hangs from.</param>
/// <param name="Object">The parsed object: position, links and its model, flat or light resource.</param>
internal sealed record DaggerfallSceneObject(int Ordinal, int List, DaggerfallRdbObject Object);
