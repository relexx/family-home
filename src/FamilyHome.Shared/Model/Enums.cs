namespace FamilyHome.Shared.Model;

public enum Role
{
    Parent = 0,
    Child = 1,
    /// <summary>No family role: only valid together with the admin privilege (docs/SPEZIFIKATION.md Kap. 5.1).
    /// Such an account administers the server and never receives content.</summary>
    None = 2,
}

public enum TodoListKind
{
    General = 0,
    Shopping = 1,
    Packing = 2,
    Project = 3,
}

/// <summary>German federal states by ISO 3166-2:DE, without the "DE-" prefix.</summary>
public enum FederalState
{
    BW, BY, BE, BB, HB, HH, HE, MV, NI, NW, RP, SL, SN, ST, SH, TH,
}
