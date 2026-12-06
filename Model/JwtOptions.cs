namespace Netzwerk.Model;

public class JwtOptions
{
     public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; }  = string.Empty;
    public int ExpiresHours { get; set; } = 1;
    public int RefreshDays { get; set; } = 30;
}