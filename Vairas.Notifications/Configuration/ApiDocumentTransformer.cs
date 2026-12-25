namespace Vairas.Notifications.Configuration;

public sealed class ApiDocumentTransformer : IOpenApiDocumentTransformer
{
    private const string UserSecurityScheme = "bearerAuth";
    private const string CreatedStatus = "201";
    private const string LocationHeader = "Location";

    /// <summary>The statuses every operation may answer with a problem response.</summary>
    private static readonly string[] ProblemStatuses = ["400", "401", "403", "404", "409", "415", "500", "503"];

    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken ct
    )
    {
        document.Info.Title = "Vairas Notifications API";
        document.Info.Version = "0.2.0";
        document.Info.Description =
            "School templates, authorized status and Pending cancellation. Durable Scheduling/Learning consumption, current owner/contact revalidation and Gmail API delivery run through configured background workers. Workers default to disabled until external credentials are supplied.";
        document.Components ??= new();
        document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
        {
            [UserSecurityScheme] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
            },
        };
        foreach (var path in document.Paths.Values)
        {
            foreach (var operation in path.Operations!.Values)
            {
                Describe(operation, document);
            }
        }

        return Task.CompletedTask;
    }

    private static void Describe(OpenApiOperation operation, OpenApiDocument document)
    {
        operation.Security = [new() { [new OpenApiSecuritySchemeReference(UserSecurityScheme, document)] = [] }];
        foreach (var parameter in operation.Parameters ?? [])
        {
            if (parameter is OpenApiParameter p && p.Name == ApiConstants.IdempotencyKeyHeader)
            {
                p.Required = true;
                p.Description =
                    "Nonempty UUID. School-scoped, bound to actor, command, target and payload. Replays reauthorize and return the original resource.";
            }
        }

        operation.Responses ??= new();
        foreach (var status in ProblemStatuses)
        {
            operation.Responses.TryAdd(status, CreateProblemResponse());
        }

        if (operation.Responses.TryGetValue(CreatedStatus, out var response) && response is OpenApiResponse created)
        {
            created.Headers = new Dictionary<string, IOpenApiHeader>
            {
                [LocationHeader] = new OpenApiHeader
                {
                    Description = "Created template URL",
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                },
            };
        }
    }

    private static OpenApiResponse CreateProblemResponse()
    {
        return new OpenApiResponse
        {
            Description = "ProblemDetails with stable code and correlationId.",
            Content = new Dictionary<string, OpenApiMediaType>
            {
                [ApiConstants.ProblemContentType] = new()
                {
                    Schema = new OpenApiSchema { Type = JsonSchemaType.Object },
                },
            },
        };
    }
}
