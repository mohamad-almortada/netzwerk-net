using System.ComponentModel.DataAnnotations;

namespace Netzwerk.DTOs;

public class MapDto
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsPublic { get; set; }
    public int UserId { get; set; }
}

public class MapRequest
{
    [Required, StringLength(64, MinimumLength = 1)] public string Title { get; set; } = string.Empty;
    [StringLength(128)] public string Description { get; set; } = string.Empty;
    public bool IsPublic { get; set; }
}
