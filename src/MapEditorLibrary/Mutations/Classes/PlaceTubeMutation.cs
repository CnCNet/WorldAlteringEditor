using MapEditorLibrary.Models;

namespace MapEditorLibrary.Mutations.Classes;

public class PlaceTubeMutation : Mutation
{
    public PlaceTubeMutation(IMutationTarget mutationTarget, Tube tube, bool bidirectional = false) : base(mutationTarget)
    {
        this.tube = tube;
        reversedTube = bidirectional ? tube.GetReversedTube() : null;
    }

    private readonly Tube tube;
    private readonly Tube reversedTube;

    public override string GetDisplayString()
    {
        return string.Format(Translate(this, "DisplayString", 
            "Place tunnel tube of length {0} at {1}"),
                tube.Directions.Count, tube.EntryPoint);
    }

    public override void Perform()
    {
        MutationTarget.Map.Tubes.Add(tube);

        if (reversedTube != null)
            MutationTarget.Map.Tubes.Add(reversedTube);

        MutationTarget.InvalidateMap();
    }

    public override void Undo()
    {
        MutationTarget.Map.Tubes.Remove(tube);

        if (reversedTube != null)
            MutationTarget.Map.Tubes.Remove(reversedTube);

        MutationTarget.InvalidateMap();
    }
}
