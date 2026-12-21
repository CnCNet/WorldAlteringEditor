using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;

namespace MapEditorLibrary.Mutations.Classes;

/// <summary>
/// A mutation that allows placing overlay collections.
/// </summary>
public class PlaceOverlayCollectionMutation : Mutation, ICheckableMutation
{
    public PlaceOverlayCollectionMutation(IMutationTarget mutationTarget, OverlayCollection overlayCollection, Point2D cellCoords, int eventID)
        : this(mutationTarget, overlayCollection, cellCoords, mutationTarget.BrushSize)
    {
        EventID = eventID;
    }

    public PlaceOverlayCollectionMutation(IMutationTarget mutationTarget, OverlayCollection overlayCollection,
        Point2D cellCoords, BrushSize brush) : base(mutationTarget)
    {
        this.overlayCollection = overlayCollection;
        this.brush = brush ?? throw new ArgumentNullException(nameof(brush));
        this.cellCoords = cellCoords;
    }

    private readonly OverlayCollection overlayCollection;
    private readonly BrushSize brush;
    private readonly Point2D cellCoords;

    private readonly OverlayPlacement placement = new OverlayPlacement();

    public bool ShouldPerform() => true;

    public override string GetDisplayString()
    {
        return string.Format(Translate(this, "DisplayString", 
            "Place overlay collection {0} at {1} with a brush size of {2}"),
                overlayCollection.Name, cellCoords, brush);
    }

    public override void Perform()
    {
        var entries = overlayCollection.Entries;
        placement.PaintCollection(Map, brush, cellCoords, () => entries[MutationTarget.Randomizer.GetRandomNumber(0, entries.Length - 1)]);
        MutationTarget.AddRefreshPoint(cellCoords, brush.Max + 1);
    }

    public override void Undo()
    {
        placement.Undo(Map);
        MutationTarget.AddRefreshPoint(cellCoords, brush.Max + 1);
    }
}
