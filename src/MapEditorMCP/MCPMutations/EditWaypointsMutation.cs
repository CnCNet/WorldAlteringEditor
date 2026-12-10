using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;

namespace MapEditorMCP.MCPMutations;

public sealed class WaypointMoveChange
{
    public WaypointMoveChange(Waypoint waypoint, Point2D oldPosition, Point2D newPosition)
    {
        Waypoint = waypoint;
        OldPosition = oldPosition;
        NewPosition = newPosition;
    }

    public Waypoint Waypoint { get; }
    public Point2D OldPosition { get; }
    public Point2D NewPosition { get; }
}

/// <summary>
/// Deletes and/or moves existing waypoints as one undoable action.
/// </summary>
public sealed class EditWaypointsMutation : Mutation
{
    public EditWaypointsMutation(IMutationTarget mutationTarget, List<Waypoint> deletions, List<WaypointMoveChange> moves) : base(mutationTarget)
    {
        this.deletions = deletions ?? throw new ArgumentNullException(nameof(deletions));
        this.moves = moves ?? throw new ArgumentNullException(nameof(moves));

        if (deletions.Count == 0 && moves.Count == 0)
            throw new ArgumentException("At least one waypoint must be deleted or moved.");
    }

    private readonly List<Waypoint> deletions;
    private readonly List<WaypointMoveChange> moves;

    public override string GetDisplayString()
    {
        return $"Delete {deletions.Count} and move {moves.Count} waypoint(s)";
    }

    public override void Perform()
    {
        foreach (var waypoint in deletions)
        {
            MutationTarget.Map.RemoveWaypoint(waypoint);
            MutationTarget.AddRefreshPoint(waypoint.Position, 1);
        }

        foreach (var move in moves)
        {
            MutationTarget.Map.MoveWaypoint(move.Waypoint, move.NewPosition);
            MutationTarget.AddRefreshPoint(move.OldPosition, 1);
            MutationTarget.AddRefreshPoint(move.NewPosition, 1);
        }
    }

    public override void Undo()
    {
        for (int i = moves.Count - 1; i >= 0; i--)
        {
            var move = moves[i];
            MutationTarget.Map.MoveWaypoint(move.Waypoint, move.OldPosition);
            MutationTarget.AddRefreshPoint(move.OldPosition, 1);
            MutationTarget.AddRefreshPoint(move.NewPosition, 1);
        }

        for (int i = deletions.Count - 1; i >= 0; i--)
        {
            var waypoint = deletions[i];
            MutationTarget.Map.AddWaypoint(waypoint);
            MutationTarget.AddRefreshPoint(waypoint.Position, 1);
        }
    }
}
