namespace Bearcat.Domain.Entities;

public class ReleaseExternalSubtitle
{
    public int Id { get; set; }

    public int ReleaseId { get; set; }

    public Release Release { get; set; } = null!;

    public string RelativePath { get; set; } = null!;

    public string? Language { get; set; }
}
