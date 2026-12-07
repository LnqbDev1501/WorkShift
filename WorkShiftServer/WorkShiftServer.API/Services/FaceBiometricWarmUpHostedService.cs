using WorkShiftManagement.BLL.Interfaces.Staff;

namespace WorkShiftServer.API.Services;

/// <summary>
/// Warms up the ONNX biometric worker pool in the background on application startup
/// so initial check-in and face registration requests do not hit model cold-start latency.
/// </summary>
public sealed class FaceBiometricWarmUpHostedService : BackgroundService
{
    private readonly IFaceBiometricService _faceBiometricService;
    private readonly ILogger<FaceBiometricWarmUpHostedService> _logger;

    public FaceBiometricWarmUpHostedService(
        IFaceBiometricService faceBiometricService,
        ILogger<FaceBiometricWarmUpHostedService> logger)
    {
        _faceBiometricService = faceBiometricService;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await _faceBiometricService.WarmUpAsync(stoppingToken);
            _logger.LogInformation("ONNX biometric worker pool warm-up completed.");
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ONNX biometric worker pool warm-up failed; workers will initialize lazily on demand.");
        }
    }
}
