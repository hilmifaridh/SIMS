using SIMS.Web.Modules.Academics;

namespace SIMS.Web.Modules.Onboarding;

public sealed record SchoolProfileRequest(
    string Name,
    string? Npsn,
    string TimeZoneId);

public sealed record AcademicYearRequest(
    string Name,
    DateOnly StartsOn,
    DateOnly EndsOn);

public sealed record AcademicYearViewModel(
    Guid Id,
    string Name,
    DateOnly StartsOn,
    DateOnly EndsOn,
    AcademicYearStatus Status);
