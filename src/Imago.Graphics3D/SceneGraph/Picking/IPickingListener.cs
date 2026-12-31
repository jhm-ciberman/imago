namespace Imago.Graphics3D.SceneGraph.Picking;

/// <summary>
/// Defines something that is told what is under the cursor in the 3D scenes of its stage.
/// </summary>
/// <remarks>
/// It works for anything that can be mounted on the stage, like nodes, controls and screens.
/// </remarks>
public interface IPickingListener
{
    /// <summary>
    /// Called every frame while this object is mounted, and also when the object under the cursor is removed.
    /// </summary>
    /// <param name="target">The object under the cursor, or null if there is none.</param>
    /// <param name="hitInfo">Where the cursor hits the target. Only valid if there is a target.</param>
    public void HandlePicking(IPickableTarget? target, HitInfo hitInfo);
}
