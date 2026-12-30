using System.ComponentModel.DataAnnotations;

namespace NexScholar.Web.Models;

public class Certificate
{
    public int CertificateId { get; set; }

    [Required, MaxLength(64)]
    public string CertificateCode { get; set; } = string.Empty;

    public int BookingId { get; set; }
    public DateTime IssuedAt { get; set; } = DateTime.UtcNow;

    [MaxLength(500)]
    public string? PdfPath { get; set; }

    public Booking? Booking { get; set; }
}
