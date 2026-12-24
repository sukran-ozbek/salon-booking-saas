using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace SalonSaas.Api.Infrastructure;

/// <summary>Turns <see cref="AppException"/> into ProblemDetails, and hides details of unexpected errors.</summary>
public sealed class AppExceptionHandler(IProblemDetailsService problemDetails, ILogger<AppExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        ProblemDetails problem;
        if (exception is AppException app)
        {
            context.Response.StatusCode = app.StatusCode;
            problem = new ProblemDetails
            {
                Status = app.StatusCode,
                Title = app.Message,
                Type = app.Code,
            };
        }
        else if (exception is SalonSaas.Api.Billing.BillingProviderException provider)
        {
            logger.LogWarning(exception, "Payment provider error {Status}", provider.ProviderStatusCode);
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            problem = new ProblemDetails
            {
                Status = 502,
                Title = $"The payment provider couldn't do that: {provider.Message}",
                Type = "billing_provider_error",
            };
        }
        else if (exception is BadHttpRequestException bad)
        {
            context.Response.StatusCode = bad.StatusCode;
            problem = new ProblemDetails
            {
                Status = bad.StatusCode,
                Title = "The request couldn't be read. Check the field names and formats.",
                Type = "invalid_request",
            };
        }
        else
        {
            logger.LogError(exception, "Unhandled error on {Path}", context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            problem = new ProblemDetails
            {
                Status = 500,
                Title = "Something went wrong on our side. Please try again.",
                Type = "server_error",
            };
        }

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problem,
            Exception = exception,
        });
    }
}
