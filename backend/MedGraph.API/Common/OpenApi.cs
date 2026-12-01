using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace MedGraph.API.Common;

/// <summary>
/// Every property is always serialised, so the contract marks them all required; nullability stays on the type.
/// Generated client types then match what is actually on the wire.
/// </summary>
public class RequireAllPropertiesFilter : ISchemaFilter
{
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is OpenApiSchema { Properties.Count: > 0 } concrete)
        {
            concrete.Required = concrete.Properties.Keys.ToHashSet();
        }
    }
}
