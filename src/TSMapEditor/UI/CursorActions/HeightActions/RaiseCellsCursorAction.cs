using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Mutations;
using MapEditorLibrary.Mutations.Classes.HeightMutations;
using Microsoft.Xna.Framework;

namespace TSMapEditor.UI.CursorActions.HeightActions;

internal class RaiseCellsCursorAction : ChangeCellHeightCursorAction
{
    public RaiseCellsCursorAction(ICursorActionTarget cursorActionTarget) : base(cursorActionTarget)
    {
    }

    public override string GetName() => Translate("Name", "Raise Cells");

    protected override Color PreviewColor => Color.Aquamarine;

    protected override Mutation CreateMutation(Point2D origin, BrushSize brush, bool applyOnArea) =>
        new RaiseCellsMutation(MutationTarget, origin, brush, applyOnArea);
}
