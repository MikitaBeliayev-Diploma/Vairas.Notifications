namespace Vairas.Notifications.Configuration;

/// <summary>Bearer authentication for user tokens issued by the Authentication service.</summary>
public static class AuthenticationConfiguration
{
    private static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    public static IServiceCollection AddBearerAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services
            .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwt) => Configure(bearer, jwt.Value));
        return services;
    }

    private static void Configure(JwtBearerOptions options, JwtOptions settings)
    {
        options.Authority = settings.Authority;
        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = true;
        options.TokenValidationParameters = new()
        {
            ValidateIssuer = true,
            ValidIssuer = settings.Issuer,
            ValidateAudience = true,
            ValidAudience = settings.UserAudience,
            ValidateIssuerSigningKey = true,
            RequireSignedTokens = true,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ClockSkew = ClockSkew,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            NameClaimType = SecurityConstants.SubjectClaim,
        };
        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.Headers.WWWAuthenticate = SecurityConstants.BearerScheme;
                await context.HttpContext.WriteProblemAsync(
                    StatusCodes.Status401Unauthorized,
                    ApiErrorCodes.AuthenticationRequired,
                    ApiConstants.AuthenticationRequiredTitle
                );
            },
            OnForbidden = context =>
                context.HttpContext.WriteProblemAsync(
                    StatusCodes.Status403Forbidden,
                    ApiErrorCodes.AccessDenied,
                    ApiConstants.AccessDeniedTitle
                ),
        };
    }
}
