namespace MoveStack.Domain;

public static class Identifiers
{
    public static Guid NewId() => Guid.CreateVersion7();
}
