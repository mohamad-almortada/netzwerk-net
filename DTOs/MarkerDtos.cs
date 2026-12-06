using System.ComponentModel.DataAnnotations;

namespace Netzwerk.DTOs;

public class MarkerDto
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lon { get; set; }
    public string Status { get; set; } = string.Empty;
    public int? VerifiedBy { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public int MapId { get; set; }
    public int UserId { get; set; }
    public string? OwnerUsername { get; set; }
    /// <summary>Summe der Stimmen (+1 / -1).</summary>
    public int Score { get; set; }
    public List<int> CategoryIds { get; set; } = [];
    public DateTime CreatedAt { get; set; }
}

/// <summary>Status, Verifizierung und Besitzer setzt ausschließlich der Server.</summary>
public class MarkerRequest
{
    [Required, StringLength(64, MinimumLength = 1)] public string Title { get; set; } = string.Empty;
    [StringLength(256)] public string Description { get; set; } = string.Empty;
    [Range(-90, 90)] public double Lat { get; set; }
    [Range(-180, 180)] public double Lon { get; set; }
    [Range(1, int.MaxValue)] public int MapId { get; set; }
    public List<int> CategoryIds { get; set; } = [];
}

public class MarkerQuery
{
    [Range(-90, 90)] public double? MinLat { get; set; }
    [Range(-90, 90)] public double? MaxLat { get; set; }
    [Range(-180, 180)] public double? MinLon { get; set; }
    [Range(-180, 180)] public double? MaxLon { get; set; }
    public int? CategoryId { get; set; }
    public string? Status { get; set; }
    public int? MapId { get; set; }
    /// <summary>Teilstring in Titel oder Beschreibung (ohne Groß-/Kleinschreibung), 2-100 Zeichen.</summary>
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Suchtext: 2-100 Zeichen.")]
    public string? Q { get; set; }
    /// <summary>oldest (Standard, nach Id) | newest | score (beste zuerst) | title (A-Z).</summary>
    [RegularExpression("^(newest|oldest|score|title)$", ErrorMessage = "sort: newest, oldest, score oder title.")]
    public string? Sort { get; set; }
    /// <summary>Nur eigene Marker.</summary>
    public bool Mine { get; set; }
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 500)] public int PageSize { get; set; } = 200;
}

public class StatusRequest
{
    /// <summary>pending | verified | rejected</summary>
    [Required, RegularExpression("^(pending|verified|rejected)$")]
    public string Status { get; set; } = string.Empty;
}
