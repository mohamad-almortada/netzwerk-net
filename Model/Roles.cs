namespace Netzwerk.Model;

public static class Roles
{
    public const string Admin = "Admin";
    public const string User = "User";
    public const string Guest = "Guest";

    /// <summary>Rollen, die schreiben dürfen (Gäste sind read-only).</summary>
    public const string Writers = "User,Admin";
}

public static class MarkerStatus
{
    public const string Pending = "pending";
    public const string Verified = "verified";
    public const string Rejected = "rejected";
}
