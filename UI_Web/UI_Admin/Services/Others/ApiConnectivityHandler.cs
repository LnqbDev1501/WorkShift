using System.Net.Sockets;

namespace UI_Admin.Services;

/// <summary>
/// Translates backend connectivity failures into <see cref="ApiUnavailableException"/>
/// so the UI displays a unified service-unavailable page.
/// </summary>
public sealed class ApiConnectivityHandler : DelegatingHandler
{
    public const string DefaultMessage = "The service is temporarily unavailable. Please try again.";

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
        => SendWithConnectivityCheckAsync(() => base.SendAsync(request, cancellationToken), cancellationToken);

    internal static async Task<HttpResponseMessage> SendWithConnectivityCheckAsync(
        Func<Task<HttpResponseMessage>> sendAsync,
        CancellationToken cancellationToken)
    {
        try
        {
            return await sendAsync();
        }
        catch (HttpRequestException ex) when (ex.StatusCode is null || ex.InnerException is SocketException)
        {
            throw new ApiUnavailableException(DefaultMessage, ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ApiUnavailableException(DefaultMessage, ex);
        }
    }
}
