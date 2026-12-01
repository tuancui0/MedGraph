using System.Globalization;
using System.Text.Json;
using FluentValidation;
using MedGraph.Shared;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Net.Http.Headers;

namespace MedGraph.API.Common;

/// <summary>Runs the FluentValidation validator, when one exists, for every action argument.</summary>
public class ValidationFilter(IServiceProvider services) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var errors = new Dictionary<string, List<string>>();
        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null) continue;
            var type = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (services.GetService(type) is not IValidator validator) continue;

            var result = await validator.ValidateAsync(new ValidationContext<object>(argument),
                context.HttpContext.RequestAborted);
            foreach (var failure in result.Errors)
            {
                var key = string.Join('.', failure.PropertyName.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
                if (!errors.TryGetValue(key, out var list)) errors[key] = list = [];
                list.Add(failure.ErrorMessage);
            }
        }

        if (errors.Count > 0)
        {
            throw new AppException(ErrorKind.Validation, "validation_failed", "One or more fields are invalid.",
                errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
        }

        await next();
    }
}

public static class ETags
{
    public static void SetETag(this ControllerBase controller, uint version) =>
        controller.Response.Headers[HeaderNames.ETag] = $"\"{version.ToString(CultureInfo.InvariantCulture)}\"";

    /// <summary>Reads the version the caller last saw. Writes to versioned resources must send it.</summary>
    public static uint RequireIfMatch(this ControllerBase controller)
    {
        var header = controller.Request.Headers[HeaderNames.IfMatch].ToString();
        if (string.IsNullOrWhiteSpace(header))
        {
            throw new AppException(ErrorKind.PreconditionRequired, "if_match_required",
                "Send the If-Match header with the ETag of the version you are changing.");
        }

        return uint.TryParse(header.Trim().Trim('"'), NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            ? version
            : throw new AppException(ErrorKind.PreconditionFailed, "stale_version", "The If-Match value is not current.");
    }
}

[ApiController]
[Produces("application/json")]
public abstract class ApiController : ControllerBase;
