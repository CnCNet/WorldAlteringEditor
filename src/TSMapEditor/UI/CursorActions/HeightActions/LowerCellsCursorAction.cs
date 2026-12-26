using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Mutations;
using MapEditorLibrary.Mutations.Classes.HeightMutations;
using Microsoft.Xna.Framework;

namespace TSMapEditor.UI.CursorActions.HeightActions;

internal class LowerCellsCursorAction : ChangeCellHeightCursorAction
{
    public LowerCellsCursorAction(ICursorActionTarget cursorActionTarget) : base(cursorActionTarget)
    {
    }

    public override string GetName() => Translate("Name", "Lower Cells");

    protected override Color PreviewColor => Color.OrangeRed;

    protected override Mutation CreateMutation(Point2D origin, BrushSize brush, bool applyOnArea) =>
        new LowerCellsMutation(MutationTarget, origin, brush, applyOnArea);
}
