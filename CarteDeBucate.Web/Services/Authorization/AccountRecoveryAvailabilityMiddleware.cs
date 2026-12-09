namespace CarteDeBucate.Web.Services.Authorization;

internal sealed class AccountRecoveryAvailabilityMiddleware(
    RequestDelegate next,
    AccountRecoveryDeployment deployment)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (deployment.IsPublicationUncertain)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return Task.CompletedTask;
        }

        return next(context);
    }
}
