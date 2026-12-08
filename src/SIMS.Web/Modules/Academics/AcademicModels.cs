using SIMS.Web.Core;

namespace SIMS.Web.Modules.Academics;

public enum AcademicYearStatus { Draft, Active, Closed }
public enum EnrollmentStatus { Active, Transferred, Graduated, Withdrawn }

public sealed class AcademicYear : ISchoolOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public AcademicYearStatus Status { get; set; } = AcademicYearStatus.Draft;
}

public sealed class Student : ISchoolOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public string LocalStudentNumber { get; set; } = string.Empty;
    public string? Nisn { get; set; }
    public string FullName { get; set; } = string.Empty;
    public DateOnly? BirthDate { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ClassGroup : ISchoolOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int GradeLevel { get; set; }
}

public sealed class StudentEnrollment : ISchoolOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public Guid ClassGroupId { get; set; }
    public Guid StudentId { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public EnrollmentStatus Status { get; set; } = EnrollmentStatus.Active;
}

public sealed class Subject : ISchoolOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public sealed class TeachingAssignment : ISchoolOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public Guid ClassGroupId { get; set; }
    public Guid SubjectId { get; set; }
    public Guid TeacherMembershipId { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
}