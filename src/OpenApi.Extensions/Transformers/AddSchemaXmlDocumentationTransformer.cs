// Copyright (c) Martin Costello, 2024. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace MartinCostello.OpenApi.Transformers;

/// <summary>
/// A class that adds XML documentation to OpenAPI schemas. This class cannot be inherited.
/// </summary>
/// <param name="assembly">The assembly to add XML documentation to the types of.</param>
/// <param name="service">The <see cref="IDescriptionService"/> to use.</param>
internal sealed class AddSchemaXmlDocumentationTransformer(Assembly assembly, XmlDescriptionService service)
    : IOpenApiSchemaTransformer
{
    private readonly Assembly _assembly = assembly;
    private readonly ConcurrentDictionary<DescriptionKey, string?> _descriptions = [];
    private readonly XmlDescriptionService _service = service;

    /// <inheritdoc/>
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        if (schema.Description is null &&
            GetDescription(context.JsonTypeInfo, context.JsonPropertyInfo) is { Length: > 0 } description)
        {
            schema.Description = description;
        }

        return Task.CompletedTask;
    }

    private static string GetMemberName(DescriptionKey key)
    {
        if (key.PropertyName is { } propertyName)
        {
            var typeName = key.Type.FullName;
            var memberName = key.AttributeProvider is MemberInfo member
                ? member.Name
                : $"{char.ToUpperInvariant(propertyName[0])}{propertyName[1..]}";

            var memberType = key.AttributeProvider is PropertyInfo ? "P" : "F";

            return $"{memberType}:{typeName}{Type.Delimiter}{memberName}";
        }
        else
        {
            return $"T:{key.Type.FullName}";
        }
    }

    private string? GetDescription(JsonTypeInfo typeInfo, JsonPropertyInfo? propertyInfo)
    {
        if (typeInfo.Type.Assembly != _assembly &&
            propertyInfo?.DeclaringType.Assembly != _assembly)
        {
            return null;
        }

        var key = propertyInfo is null
            ? new DescriptionKey(typeInfo.Type, null, null)
            : new DescriptionKey(propertyInfo.DeclaringType, propertyInfo.Name, propertyInfo.AttributeProvider);

        return _descriptions.GetOrAdd(
            key,
            static (key, service) => service.GetDescription(GetMemberName(key)),
            _service);
    }

    private readonly record struct DescriptionKey(Type Type, string? PropertyName, ICustomAttributeProvider? AttributeProvider);
}
