namespace RutaWave.Presentation.Entity;

public abstract record EntityState
{
    private EntityState() { }

    public sealed record Loading : EntityState;
    public sealed record Loaded(EntityContent Content) : EntityState;

    /// <summary>The item is private, deleted or never existed.</summary>
    public sealed record NotAvailable : EntityState;
    public sealed record Failed : EntityState;
}
