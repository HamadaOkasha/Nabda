using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nabda.Web.Host.Startup
{
    /// <summary>
    /// Describes the API so that the generated client code is right. Dates and times of day are plain texts there, as
    /// "2026-12-31" and "09:30:00": as moments they would shift with the time zone of the device, and a time of day is
    /// no valid moment at all. Enums keep their names.
    /// </summary>
    public class ClientFriendlySchemas : ISchemaFilter, IDocumentFilter
    {
        private const string NullableSuffix = "Nullable";

        public static void Configure(SwaggerGenOptions options)
        {
            options.MapType<DateOnly>(() => new OpenApiSchema { Type = "string", Example = new OpenApiString("2026-12-31") });
            options.MapType<DateOnly?>(() => new OpenApiSchema { Type = "string", Nullable = true, Example = new OpenApiString("2026-12-31") });
            options.MapType<TimeOnly>(() => new OpenApiSchema { Type = "string", Example = new OpenApiString("09:30:00") });
            options.MapType<TimeOnly?>(() => new OpenApiSchema { Type = "string", Nullable = true, Example = new OpenApiString("09:30:00") });
            options.SchemaFilter<ClientFriendlySchemas>();
            options.DocumentFilter<ClientFriendlySchemas>();
        }

        public void Apply(OpenApiSchema schema, SchemaFilterContext context)
        {
            var type = Nullable.GetUnderlyingType(context.Type) ?? context.Type;
            if (!type.IsEnum || schema.Enum == null || schema.Enum.Count == 0)
            {
                return;
            }

            // In the order in which the values are listed
            var names = new OpenApiArray();
            names.AddRange(schema.Enum.OfType<OpenApiInteger>()
                .Select(v => new OpenApiString(Enum.GetName(type, Enum.ToObject(type, v.Value)))));
            schema.Extensions["x-enumNames"] = names;
        }

        /// <summary>An enum that may be empty is not another enum.</summary>
        public void Apply(OpenApiDocument document, DocumentFilterContext context)
        {
            var schemas = document.Components.Schemas;
            var copies = schemas.Keys
                .Where(k => k.EndsWith(NullableSuffix) && schemas[k].Enum.Count > 0)
                .ToDictionary(k => k, k => k.Substring(0, k.Length - NullableSuffix.Length));

            foreach (var copy in copies)
            {
                if (!schemas.ContainsKey(copy.Value))
                {
                    schemas[copy.Value] = schemas[copy.Key];
                    schemas[copy.Value].Nullable = false;
                }

                schemas.Remove(copy.Key);
            }

            var operations = document.Paths.Values.SelectMany(p => p.Operations.Values).ToList();
            var used = schemas.Values
                .Concat(operations.SelectMany(o => o.Parameters).Select(p => p.Schema))
                .Concat(operations.Where(o => o.RequestBody != null)
                    .SelectMany(o => o.RequestBody.Content.Values).Select(c => c.Schema))
                .Concat(operations.SelectMany(o => o.Responses.Values)
                    .SelectMany(r => r.Content.Values).Select(c => c.Schema));
            foreach (var schema in used.ToList())
            {
                Rename(schema, copies);
            }
        }

        private static void Rename(OpenApiSchema schema, IDictionary<string, string> names)
        {
            if (schema == null)
            {
                return;
            }

            if (schema.Reference != null)
            {
                if (names.TryGetValue(schema.Reference.Id, out var name))
                {
                    schema.Reference.Id = name;
                }

                // What it refers to is in the list of schemas itself
                return;
            }

            foreach (var part in schema.Properties.Values.Concat(schema.AllOf).Append(schema.Items))
            {
                Rename(part, names);
            }
        }
    }
}
