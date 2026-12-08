namespace SIMS.Web.Modules.Schools;

public sealed class School
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string? Npsn { get; set; }
    public string TimeZoneId { get; set; } = "Asia/Jakarta";
    public DateTimeOffset CreatedAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
}