using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using UI_Admin.Services;
using UI_Admin.Services.Admin;
using UI_Admin.Services.Manager;
using UI_Admin.Services.Accountant;
using UI_Admin.Services.Staff;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestHeadersTotalSize = 64 * 1024;
    options.Limits.MaxRequestHeaderCount = 100;
});

builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<ManagerContractApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ManagerOrderApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ManagerReportApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<AccountantOrderApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<StaffContractApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<StaffShiftApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<StaffOrderApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Auth/Login";
        options.AccessDeniedPath = "/Auth/AccessDenied";
        options.Cookie.Name = "WorkShift.Admin";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
    });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});
builder.Services.AddTransient<ApiConnectivityHandler>();
builder.Services.AddTransient<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<SalaryChangeApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<EmployeeAdjustmentApiService>(client => client.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<ApiBearerTokenHandler>();

builder.Services.AddHttpClient<AuthApiService>().AddHttpMessageHandler<ApiConnectivityHandler>();
builder.Services.AddHttpClient<PayrollApiService>(client => client.Timeout = TimeSpan.FromSeconds(15))
    .AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<WorkingTimeRuleApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<RegionApiService>().AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<EmployeeTypeApiService>(client => client.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<RoleTransferApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<RegionalMinimumWageApiService>().AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<DashboardApiService>(client => client.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ManagerDashboardApiService>(client => client.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ManagerScheduleApiService>(client => client.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ManagerShiftApiService>(client => client.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ManagerRequestLimitRuleApiService>(client => client.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ManagerTimesheetApiService>(client => client.Timeout = TimeSpan.FromSeconds(60)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ManagerTimesheetAdjustmentApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ManagerAttendanceApiService>(client => client.Timeout = TimeSpan.FromSeconds(60)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<AccountantDashboardApiService>(client => client.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<SalaryHistoryApiService>(client => client.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<PayrollPeriodApiService>(client => client.Timeout = TimeSpan.FromSeconds(60)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<PayrollPeriodReportApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<PayrollCalculationApiService>(client => client.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<PayrollDocumentsApiService>(client => client.Timeout = TimeSpan.FromSeconds(60)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<PayrollCalculationActionApiService>(client => client.Timeout = TimeSpan.FromMinutes(2)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<NotificationApiService>().AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<UserApiService>().AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<BranchApiService>().AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ShiftTemplateApiService>(client => client.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<CategoryApiService>().AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ProductApiService>().AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ManagerStaffApiService>().AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ManagerProductApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<AccountantProductApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ManagerCategoryApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<AccountantCategoryApiService>(client => client.Timeout = TimeSpan.FromSeconds(30)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<HolidayApiService>(client => client.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<EmploymentContractApiService>().AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<AttendanceRuleApiService>(client => client.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<EmployeeRequestApiService>(client => client.Timeout = TimeSpan.FromSeconds(20)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<ManagerEmployeeRequestApiService>(client => client.Timeout = TimeSpan.FromSeconds(20)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<StaffEmployeeRequestApiService>(client => client.Timeout = TimeSpan.FromSeconds(20)).AddHttpMessageHandler<ApiBearerTokenHandler>();
builder.Services.AddHttpClient<IVietMapService, VietMapService>(client => client.Timeout = TimeSpan.FromSeconds(10));

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (ApiUnavailableException) when (!context.Response.HasStarted)
    {
        context.Response.Clear();
        context.Response.Redirect("/Error/ServiceUnavailable");
    }
});

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Auth}/{action=Login}/{id?}");

app.Run();
