using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Core.Identity;
using SIMS.Web.Infrastructure.Persistence;
using SIMS.Web.Infrastructure.Authentication;
using SIMS.Web.Infrastructure.Mvc;
using SIMS.Web.Modules.Attendance;
using SIMS.Web.Modules.Onboarding;
using SIMS.Web.Modules.Academics;
using SIMS.Web.Modules.Staff;
using SIMS.Web.Modules.Scheduling;

var bootstrapSchoolCommand = args.Contains("--bootstrap-school", StringComparer.Ordinal);
var applicationArgs = bootstrapSchoolCommand
    ? args.Where(x => !string.Equals(x, "--bootstrap-school", StringComparison.Ordinal)).ToArray()
    : args;
var builder = WebApplication.CreateBuilder(applicationArgs);

builder.Services.AddControllersWithViews(options =>
    options.Filters.AddService<SchoolContextViewDataFilter>());
builder.Services.AddScoped<SchoolContextViewDataFilter>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentRequestContext>(services => bootstrapSchoolCommand
    ? new BootstrapOperationContext()
    : new CurrentRequestContext(services.GetRequiredService<IHttpContextAccessor>()));
builder.Services.AddScoped<IAccessControlService, AccessControlService>();
builder.Services.AddScoped<IAttendanceService, AttendanceService>();
builder.Services.AddScoped<ITeachingSessionService, TeachingSessionService>();
builder.Services.AddScoped<SchoolProvisioningService>();
builder.Services.AddScoped<ISchoolProfileService, SchoolProfileService>();
builder.Services.AddScoped<IAcademicYearService, AcademicYearService>();
builder.Services.AddScoped<IAcademicMasterService, AcademicMasterService>();
builder.Services.AddScoped<IStudentEnrollmentService, StudentEnrollmentService>();
builder.Services.AddScoped<IStaffService, StaffService>();
builder.Services.AddScoped<ITeachingAssignmentService, TeachingAssignmentService>();
builder.Services.AddScoped<IScheduleService, ScheduleService>();
builder.Services.AddScoped<IActiveSchoolMembershipValidator, ActiveSchoolMembershipValidator>();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddDbContext<SimsDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("SIMS")));

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 12;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<SimsDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.LoginPath = "/Auth/Login";
    options.AccessDeniedPath = "/Auth/Login";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
});

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
    if (bootstrapSchoolCommand || app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
    {
        await dbContext.Database.MigrateAsync();
    }

    await RoleCatalogSeeder.SeedAsync(dbContext);

    if (bootstrapSchoolCommand)
    {
        var configuration = app.Configuration;
        var request = new FirstSchoolProvisioningRequest(
            configuration["Bootstrap:School:Name"] ?? string.Empty,
            configuration["Bootstrap:School:Npsn"],
            configuration["Bootstrap:School:TimeZoneId"] ?? "Asia/Jakarta",
            configuration["Bootstrap:Admin:DisplayName"] ?? string.Empty,
            configuration["Bootstrap:Admin:Email"] ?? string.Empty,
            configuration["Bootstrap:Admin:Password"] ?? string.Empty);
        var provisioning = scope.ServiceProvider.GetRequiredService<SchoolProvisioningService>();
        var result = await provisioning.ProvisionFirstSchoolAsync(request);
        Console.WriteLine($"Created school {result.SchoolId} and initial administrator {result.AdminEmail}.");
        return;
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

if (!app.Environment.IsDevelopment() || !string.IsNullOrWhiteSpace(app.Configuration["ASPNETCORE_HTTPS_PORT"]))
{
    app.UseHttpsRedirection();
}
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseMiddleware<ActiveSchoolMembershipMiddleware>();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();
