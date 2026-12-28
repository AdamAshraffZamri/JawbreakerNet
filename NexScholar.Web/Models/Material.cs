using System.ComponentModel.DataAnnotations;

namespace NexScholar.Web.Models;

public class Material
{
    public int MaterialId { get; set; }
    public int EventId { get; set; }
    public int UploadedBy { get; set; }

    [Required, MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    [Required, MaxLength(500)]
    public string FilePath { get; set; } = string.Empty;

    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

    public Event? Event { get; set; }
    public User? Uploader { get; set; }
}
