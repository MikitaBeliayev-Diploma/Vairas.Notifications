namespace Vairas.Notifications.Configuration;

public static class ExceptionHandlingConfiguration
{
    public static IServiceCollection AddExceptionHandling(this IServiceCollection services)
    {
        services.Configure<ApiBehaviorOptions>(options =>
            options.InvalidModelStateResponseFactory = context =>
            {
                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = ApiConstants.RequestInvalidTitle,
                    Instance = context.HttpContext.Request.Path,
                };
                problem.Extensions[ApiConstants.ProblemCodeField] = ApiErrorCodes.ValidationFailed;
                problem.Extensions[ApiConstants.ProblemCorrelationIdField] = CorrelationMiddleware.GetId(
                    context.HttpContext
                );
                return new BadRequestObjectResult(problem) { ContentTypes = { ApiConstants.ProblemContentType } };
            }
        );
        services.AddProblemDetails();
        services.AddExceptionHandler<ApiExceptionHandler>();
        return services;
    }
}
