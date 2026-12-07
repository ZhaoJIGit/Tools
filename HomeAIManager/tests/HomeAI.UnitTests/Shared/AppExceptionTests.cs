using HomeAI.Shared.Exceptions;
using HomeAI.Shared.Results;

namespace HomeAI.UnitTests.Shared;

public sealed class AppExceptionTests
{
    [Fact]
    public void Validation_exception_maps_to_400_with_field_errors()
    {
        var ex = new ValidationException("参数错误", new Dictionary<string, string>
        {
            ["brightness"] = "必须在 1 到 100 之间"
        });

        Assert.Equal(ErrorCodes.ValidationFailed, ex.Code);
        Assert.Equal(400, ex.HttpStatus);
        Assert.Equal("brightness", Assert.Single(ex.Details!).Key);
        Assert.NotNull(ex.FieldErrors);
    }

    [Fact]
    public void Device_offline_exception_carries_device_id()
    {
        var deviceId = Guid.NewGuid();

        var ex = new DeviceOfflineException(deviceId, "客厅主灯");

        Assert.Equal(ErrorCodes.DeviceOffline, ex.Code);
        Assert.Equal(503, ex.HttpStatus);
        Assert.Equal(deviceId, ex.Details!["deviceId"]);
        Assert.Contains("客厅主灯", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Safety_violation_flags_confirmation_requirement()
    {
        var ex = new SafetyViolationException("需要确认", requiresConfirmation: true);

        Assert.Equal(ErrorCodes.SafetyDenied, ex.Code);
        Assert.True(ex.RequiresConfirmation);
        Assert.Equal(true, ex.Details!["requiresConfirmation"]);
    }

    [Fact]
    public void Provider_exception_preserves_retryable_and_inner()
    {
        var inner = new HttpRequestException("timeout");

        var ex = new ProviderException(
            ErrorCodes.AiProviderUnavailable,
            "模型服务不可用",
            providerKey: "deepseek",
            retryable: true,
            innerException: inner);

        Assert.True(ex.Retryable);
        Assert.Same(inner, ex.InnerException);
        Assert.Equal("deepseek", ex.Details!["providerKey"]);
    }

    [Fact]
    public void Feature_not_available_is_501()
    {
        var ex = new FeatureNotAvailableException("voice", "Phase 7");

        Assert.Equal(ErrorCodes.FeatureNotAvailable, ex.Code);
        Assert.Equal(501, ex.HttpStatus);
    }
}
