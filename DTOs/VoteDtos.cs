using System.ComponentModel.DataAnnotations;

namespace Netzwerk.DTOs;

public class VoteDto
{
    public int Id { get; set; }
    public int MarkerId { get; set; }
    public int UserId { get; set; }
    public short VoteValue { get; set; }
}

public class VoteRequest
{
    [Range(1, int.MaxValue)] public int MarkerId { get; set; }

    /// <summary>+1 (bestätigen) oder -1 (ablehnen).</summary>
    [Range(-1, 1)] public short VoteValue { get; set; }
}

public class VoteResultDto
{
    public VoteDto Vote { get; set; } = null!;
    public int Score { get; set; }
    public string MarkerStatus { get; set; } = string.Empty;
}
