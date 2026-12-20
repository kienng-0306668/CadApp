using System.Windows;
using CadApp.Model;

namespace CadApp.Commands;

/// <summary>Make Current: chọn một đối tượng, layer của nó trở thành layer hiện hành.</summary>
public class LayerMakeCurrentCommand : CadCommand
{
    public override string Name => "LAYMCUR";
    public override bool UsesPoints => false;

    protected override void OnBegin()
    {
        if (Doc.Selection.Count > 0)
        {
            MakeCurrent(Doc.Selection.First());
            Finish();
        }
        else Prompt = "LAYMCUR Select object whose layer will be made the current layer:";
    }

    private void MakeCurrent(Entity e)
    {
        Doc.SetCurrentLayer(e.Layer);
        Say($"{e.Layer.Name} is now the current layer.");
    }

    public override void OnPoint(Point p) { }

    public override void OnPick(Point raw, Point snapped, bool shift, double tolerance)
    {
        Entity? hit = Doc.HitTest(raw, tolerance, selectableOnly: false);
        if (hit == null) return;
        MakeCurrent(hit);
        Finish();
    }
}

/// <summary>Match Layer: chọn các đối tượng cần đổi, rồi chọn một đối tượng ở layer đích.</summary>
public class LayerMatchCommand : ObjectsCommand
{
    public override string Name => "LAYMCH";
    protected override string SelectPrompt => "LAYMCH Select objects to be changed:";
    public override bool UsesPoints => false;

    protected override void BeginActive(bool fromPickFirst) =>
        Prompt = fromPickFirst ? "LAYMCH Select object on destination layer:"
                               : "Select object on destination layer:";

    protected override void OnActivePoint(Point p) { }

    public override void OnPick(Point raw, Point snapped, bool shift, double tolerance)
    {
        if (Selecting) return;

        Entity? dest = Doc.HitTest(raw, tolerance, selectableOnly: false);
        if (dest == null) return;

        foreach (Entity e in Doc.Selection) e.Layer = dest.Layer;
        Say($"{Doc.Selection.Count} object(s) changed to layer {dest.Layer.Name}.");
        Done();
    }
}
