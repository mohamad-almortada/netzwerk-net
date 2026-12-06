using System.ComponentModel.DataAnnotations;

namespace Netzwerk.DTOs;

public class CategoryDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class CategoryRequest
{
    [Required, StringLength(128, MinimumLength = 1)] public string Name { get; set; } = string.Empty;
}
