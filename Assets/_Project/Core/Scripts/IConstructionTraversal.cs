namespace ProjectCE.Core
{
    public interface IConstructionTraversal
    {
        bool IsSolidConstruction { get; }
        bool IsWalkableConstruction { get; }
        bool IsLevelConstruction { get; }
    }
}
