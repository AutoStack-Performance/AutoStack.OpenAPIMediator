namespace Store;

public static partial class StoreEndpointRegistration
{
    static partial void OnValidationError(HttpContext http, Dictionary<string, string[]> errors, ref IResult? result)
    {
        result = Microsoft.AspNetCore.Http.Results.ValidationProblem(errors, title: "Invalid store request",
            instance: http.Request.Path.Value);
    }
}
