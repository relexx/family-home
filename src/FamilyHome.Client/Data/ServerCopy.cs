namespace FamilyHome.Client.Data;

/// <summary>The state of one entity as the server last gave or confirmed it; the base of the visible row.</summary>
public class ServerCopy
{
    public string EntityType { get; set; } = "";
    public Guid EntityId { get; set; }
    public long Seq { get; set; }
    public string Json { get; set; } = "";
}
