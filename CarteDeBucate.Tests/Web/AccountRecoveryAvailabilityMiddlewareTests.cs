using CarteDeBucate.Web.Services.Authorization;
using Microsoft.AspNetCore.Http;

public sealed class AccountRecoveryAvailabilityMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_WhenRegisterPublicationBecomesUncertain_ShouldBlockFurtherRequests()
    {
        using AccountRecoveryFixture fixture = new();
        fixture.Storage().Bootstrap();
        AccountRecoveryStorage storage = fixture.Storage(
            new AccountRecoveryStorageTests.PublicationProbe("directory sync"));
        using AccountRecoveryDeployment deployment = storage.OpenDeployment();
        int admissions = 0;
        AccountRecoveryAvailabilityMiddleware middleware = new(_ =>
        {
            admissions++;
            return Task.CompletedTask;
        }, deployment);

        DefaultHttpContext allowed = new();
        await middleware.InvokeAsync(allowed);
        Assert.Equal(1, admissions);

        DeletionRegister initial = await deployment.Register.ReadValidatedAsync(CancellationToken.None);
        Assert.Equal(DeletionRegisterUpdate.Uncertain, await deployment.Register.UpdateAsync(
            initial.Revision, DeletionRegisterTests.Append(initial, Guid.NewGuid()), CancellationToken.None));

        DefaultHttpContext denied = new();
        await middleware.InvokeAsync(denied);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, denied.Response.StatusCode);
        Assert.Equal(1, admissions);
    }
}
