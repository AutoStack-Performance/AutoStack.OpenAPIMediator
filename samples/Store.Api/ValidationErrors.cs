namespace Store;

public static partial class StoreEndpointRegistration
{
    public sealed record UserCache(int Seconds);

    internal static partial void ConfigureUserCache(RouteHandlerBuilder endpoint, int seconds)
    {
        endpoint.WithMetadata(new UserCache(seconds));
    }

    static partial void OnValidationError(HttpContext http, Dictionary<string, string[]> errors, ref IResult? result)
    {
        result = Microsoft.AspNetCore.Http.Results.ValidationProblem(errors, title: "Invalid store request",
            instance: http.Request.Path.Value);
    }
}
