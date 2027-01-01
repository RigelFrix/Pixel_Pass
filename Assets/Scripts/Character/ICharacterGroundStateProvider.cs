namespace EtherealStar.Character
{
    /// <summary>
    /// Minimal locomotion-independent ground/traversal state contract consumed by reusable
    /// character visuals such as <see cref="CharacterContactShadow"/>.
    /// </summary>
    public interface ICharacterGroundStateProvider
    {
        bool IsInTraversal { get; }
        float HeightAboveGround { get; }
    }
}
