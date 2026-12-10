using System.ComponentModel.DataAnnotations;

namespace SIMS.Web.Core.Identity;

public sealed class LoginViewModel
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;
}

public sealed class SchoolChoiceViewModel
{
    public Guid MembershipId { get; init; }
    public string SchoolName { get; init; } = string.Empty;
    public string? Npsn { get; init; }
}

public sealed class SelectSchoolViewModel
{
    [Required]
    public Guid MembershipId { get; set; }

    [Required]
    public string Ticket { get; set; } = string.Empty;

    public IReadOnlyList<SchoolChoiceViewModel> Schools { get; init; } = [];
}