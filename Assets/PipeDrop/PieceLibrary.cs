using UnityEngine;

// Maps each piece shape to the prefab used to spawn it. Create via Assets > Create > Pipe Drop > Piece Library,
// or let the "Pipe Drop > Create Default Prefabs And Library" menu make it for you.
[CreateAssetMenu(menuName = "Pipe Drop/Piece Library", fileName = "PieceLibrary")]
public class PieceLibrary : ScriptableObject
{
    public PipePiece straight, corner, tee, cross, ballTile, goalTile;

    public PipePiece Get(PieceShape shape) => shape switch
    {
        PieceShape.Straight => straight,
        PieceShape.Corner => corner,
        PieceShape.Tee => tee,
        PieceShape.Cross => cross,
        PieceShape.Ball => ballTile,
        _ => goalTile
    };
}