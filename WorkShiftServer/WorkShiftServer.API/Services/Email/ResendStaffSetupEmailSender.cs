using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using WorkShiftManagement.BLL.Interfaces.Auth;

namespace WorkShiftServer.API.Services;

public sealed class ResendStaffSetupEmailSender : IStaffSetupEmailSender
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;

    public ResendStaffSetupEmailSender(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _configuration = configuration;
    }

    public async Task SendAsync(StaffSetupEmailInfo info)
    {
        var apiKey = _configuration["Resend:ApiKey"];
        var templateId = _configuration["Resend:AccountSetupTemplateId"];
        var fromEmail = _configuration["Resend:FromEmail"];
        if (string.IsNullOrWhiteSpace(apiKey) ||
            (string.IsNullOrWhiteSpace(templateId) && string.IsNullOrWhiteSpace(fromEmail)))
        {
            throw new InvalidOperationException("Resend staff setup email configuration is missing.");
        }

        var dobDisplay = info.DateOfBirth?.ToString("dd/MM/yyyy") ?? "—";
        var identityDisplay = string.IsNullOrWhiteSpace(info.IdentityNo) ? "—" : info.IdentityNo;
        var addressDisplay = string.IsNullOrWhiteSpace(info.Address) ? "—" : info.Address;

        object payload;
        if (!string.IsNullOrWhiteSpace(fromEmail))
        {
            payload = new
            {
                from = fromEmail,
                to = new[] { info.Email },
                subject = "WorkShift - Confirm Your Account Information & Set Up Password",
                html = BuildHtmlBody(info, dobDisplay, identityDisplay, addressDisplay)
            };
        }
        else
        {
            var accountSummary =
                $"Full Name: {info.FullName} | Email: {info.Email} | CCCD: {identityDisplay} | " +
                $"Date of Birth: {dobDisplay} | Phone: {info.Phone} | Gender: {info.Gender} | Address: {addressDisplay}";

            payload = new
            {
                to = new[] { info.Email },
                template = new
                {
                    id = templateId,
                    variables = new Dictionary<string, object>
                    {
                        ["SETUP_LINK"] = info.SetupLink,
                        ["FULL_NAME"] = info.FullName,
                        ["EMAIL"] = info.Email,
                        ["IDENTITY_NO"] = identityDisplay,
                        ["DATE_OF_BIRTH"] = dobDisplay,
                        ["PHONE"] = info.Phone,
                        ["GENDER"] = info.Gender,
                        ["ADDRESS"] = addressDisplay,
                        ["ACCOUNT_INFO"] = accountSummary
                    }
                }
            };
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "emails")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using var response = await _httpClient.SendAsync(request);
        if (response.IsSuccessStatusCode)
            return;

        var body = await response.Content.ReadAsStringAsync();
        throw new HttpRequestException(
            $"Resend could not send the staff setup email: {GetErrorMessage(body)}",
            null,
            response.StatusCode);
    }

    private static string BuildHtmlBody(StaffSetupEmailInfo info, string dobDisplay, string identityDisplay, string addressDisplay)
    {
        var fullName = WebUtility.HtmlEncode(info.FullName);
        var email = WebUtility.HtmlEncode(info.Email);
        var identity = WebUtility.HtmlEncode(identityDisplay);
        var dob = WebUtility.HtmlEncode(dobDisplay);
        var phone = WebUtility.HtmlEncode(info.Phone);
        var gender = WebUtility.HtmlEncode(info.Gender);
        var address = WebUtility.HtmlEncode(addressDisplay);
        var setupLink = WebUtility.HtmlEncode(info.SetupLink);

        return $@"
<div style=""font-family: Arial, sans-serif; max-width: 600px; margin: 0 auto; padding: 24px; color: #1e293b;"">
  <h2 style=""margin-top: 0; color: #0f172a;"">Welcome to WorkShift, {fullName}</h2>
  <p>Your staff account has been created. Before setting up your password, please carefully review and confirm your personal information below:</p>
  <table style=""width: 100%; border-collapse: collapse; margin: 16px 0; background: #f8fafc; border: 1px solid #e2e8f0;"">
    <tr><td style=""padding: 8px 12px; border-bottom: 1px solid #e2e8f0; font-weight: 600;"">Full Name</td><td style=""padding: 8px 12px; border-bottom: 1px solid #e2e8f0;"">{fullName}</td></tr>
    <tr><td style=""padding: 8px 12px; border-bottom: 1px solid #e2e8f0; font-weight: 600;"">Email</td><td style=""padding: 8px 12px; border-bottom: 1px solid #e2e8f0;"">{email}</td></tr>
    <tr><td style=""padding: 8px 12px; border-bottom: 1px solid #e2e8f0; font-weight: 600;"">CCCD / Identity No</td><td style=""padding: 8px 12px; border-bottom: 1px solid #e2e8f0;"">{identity}</td></tr>
    <tr><td style=""padding: 8px 12px; border-bottom: 1px solid #e2e8f0; font-weight: 600;"">Date of Birth</td><td style=""padding: 8px 12px; border-bottom: 1px solid #e2e8f0;"">{dob}</td></tr>
    <tr><td style=""padding: 8px 12px; border-bottom: 1px solid #e2e8f0; font-weight: 600;"">Phone</td><td style=""padding: 8px 12px; border-bottom: 1px solid #e2e8f0;"">{phone}</td></tr>
    <tr><td style=""padding: 8px 12px; border-bottom: 1px solid #e2e8f0; font-weight: 600;"">Gender</td><td style=""padding: 8px 12px; border-bottom: 1px solid #e2e8f0;"">{gender}</td></tr>
    <tr><td style=""padding: 8px 12px; font-weight: 600;"">Address</td><td style=""padding: 8px 12px;"">{address}</td></tr>
  </table>
  <p>If all of the information above is correct, click the button below to set up your password:</p>
  <p style=""margin: 24px 0;"">
    <a href=""{setupLink}"" style=""display: inline-block; padding: 12px 24px; background: #4f46e5; color: #ffffff; text-decoration: none; border-radius: 8px; font-weight: 600;"">Set Up Password</a>
  </p>
  <p style=""color: #64748b; font-size: 13px;"">If any personal information above is incorrect, please do not set up your password yet and contact your Manager to have it updated.</p>
</div>";
    }

    private static string GetErrorMessage(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("message", out var message))
                return message.GetString() ?? body;
        }
        catch (JsonException)
        {
        }
        return body;
    }
}