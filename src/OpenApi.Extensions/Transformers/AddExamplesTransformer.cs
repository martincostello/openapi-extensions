// Copyright (c) Martin Costello, 2024. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.OpenApi;

using OpenApiOperation = Microsoft.OpenApi.OpenApiOperation;
using OpenApiParameter = Microsoft.OpenApi.IOpenApiParameter;
using OpenApiRequestBody = Microsoft.OpenApi.IOpenApiRequestBody;
using OpenApiResponses = Microsoft.OpenApi.OpenApiResponses;
using OpenApiSchema = Microsoft.OpenApi.OpenApiSchema;

namespace MartinCostello.OpenApi.Transformers;

/// <summary>
/// A class that adds examples to the OpenAPI operations and schemas. This class cannot be inherited.
/// </summary>
/// <param name="examplesMetadata">Any explicitly configured example metadata.</param>
/// <param name="context">The <see cref="JsonSerializerContext"/> to use to generate the examples.</param>
internal sealed class AddExamplesTransformer(
    ICollection<IOpenApiExampleMetadata> examplesMetadata,
    JsonSerializerContext context) :
    IOpenApiOperationTransformer,
    IOpenApiSchemaTransformer
{
    private readonly ExamplesCache _cache = new(examplesMetadata);
    private readonly JsonSerializerContext _context = context;

    /// <inheritdoc/>
    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        Process(operation, context.Description);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        Process(schema, context.JsonTypeInfo.Type);

        return Task.CompletedTask;
    }

    private static IOpenApiExampleMetadata? FindExample(IOpenApiExampleMetadata[] examples, Type type)
    {
        foreach (var example in examples)
        {
            if (example.ExampleType == type)
            {
                return example;
            }
        }

        return null;
    }

    private static IOpenApiExampleMetadata[] GetExamples(ApiDescription description, MethodExamples? method)
    {
        // Get all the examples that may apply to the operation through attributes
        // configured globally, on an API group, or on a specific endpoint.
        var metadata = description.ActionDescriptor.EndpointMetadata;
        var methodExamples = method?.Metadata ?? [];

        List<IOpenApiExampleMetadata>? examples = null;

        for (int i = 0; i < metadata.Count; i++)
        {
            if (metadata[i] is IOpenApiExampleMetadata example)
            {
                examples ??= [];
                examples.Add(example);
            }
        }

        if (examples is null)
        {
            return methodExamples;
        }

        return [.. examples, .. methodExamples];
    }

    private void Process(OpenApiOperation operation, ApiDescription description)
    {
        // Find the method associated with the operation, if any
        var method = _cache.GetMethod(description);
        var examples = GetExamples(description, method);

        if (method is not null)
        {
            if (operation.Parameters is { Count: > 0 } parameters)
            {
                TryAddParameterExamples(parameters, method, examples);
            }

            if (operation.RequestBody is { } body)
            {
                TryAddRequestExamples(body, description, method, examples);
            }
        }

        if (operation.Responses is { } responses)
        {
            TryAddResponseExamples(responses, description, examples);
        }
    }

    private void Process(OpenApiSchema schema, Type type)
    {
        if (schema.Examples is not { Count: > 0 } &&
            _cache.TryGetMetadata(type, includeOptions: true) is { } metadata)
        {
            var example = metadata.GenerateExample(_context);

            if (example is not null)
            {
                schema.Examples ??= [];
                schema.Examples.Add(example);
            }
        }
    }

    private void TryAddParameterExamples(
        IList<OpenApiParameter> parameters,
        MethodExamples method,
        IOpenApiExampleMetadata[] examples)
    {
        foreach (var argument in method.Parameters)
        {
            if (TryGetMetadata(argument, examples) is { } metadata)
            {
                // Find the parameter that corresponds to the argument and set its example
                var parameter = parameters.FindByName(argument.Name);

                if (parameter is Microsoft.OpenApi.OpenApiParameter { Example: null } concrete)
                {
                    concrete.Example = metadata.GenerateExample(_context);
                }
            }
        }
    }

    private void TryAddRequestExamples(
        OpenApiRequestBody body,
        ApiDescription description,
        MethodExamples method,
        IOpenApiExampleMetadata[] examples)
    {
        if (body.Content is not { Count: > 0 } content)
        {
            return;
        }

        // The metadata to use is the same for all of the media types
        var bodyParameter = description.ParameterDescriptions.Single((p) => p.Source == BindingSource.Body);
        var argument = method.Parameters.Single((p) => p.Name == bodyParameter.Name);

        if (TryGetMetadata(argument, bodyParameter, examples) is not { } metadata)
        {
            return;
        }

        foreach (var mediaType in content.Values)
        {
            if (mediaType is Microsoft.OpenApi.OpenApiMediaType { Example: null } concrete)
            {
                concrete.Example = metadata.GenerateExample(_context);
            }
        }
    }

    private void TryAddResponseExamples(
        OpenApiResponses responses,
        ApiDescription description,
        IOpenApiExampleMetadata[] examples)
    {
        foreach (var schemaResponse in description.SupportedResponseTypes)
        {
            schemaResponse.Type ??= schemaResponse.ModelMetadata?.ModelType;

            if (schemaResponse.Type is not { } type)
            {
                continue;
            }

            // Try to find example metadata in the following order of precedence:
            // 1. From the endpoint metadata
            // 2. From the response's type
            // 3. From examples configured in the options
            var metadata =
                FindExample(examples, type) ??
                _cache.TryGetMetadata(type, includeOptions: true);

            if (metadata is null ||
                !responses.TryGetValue(schemaResponse.StatusCode.ToString(CultureInfo.InvariantCulture), out var response) ||
                response.Content is not { } content)
            {
                continue;
            }

            foreach (var responseFormat in schemaResponse.ApiResponseFormats)
            {
                if (content.TryGetValue(responseFormat.MediaType, out var mediaType) &&
                    mediaType is Microsoft.OpenApi.OpenApiMediaType { Example: null } concrete)
                {
                    concrete.Example = metadata.GenerateExample(_context);
                }
            }
        }
    }

    private IOpenApiExampleMetadata? TryGetMetadata(
        ParameterInfo argument,
        ApiParameterDescription bodyParameter,
        IOpenApiExampleMetadata[] examples)
    {
        // Try to find example metadata in the following order of precedence:
        // 1. From parameter attributes
        // 2. From the parameter's type
        // 3. From the endpoint metadata
        // 4. From examples configured in the options
        return
            _cache.TryGetMetadata(argument) ??
            _cache.TryGetMetadata(bodyParameter.Type, includeOptions: false) ??
            FindExample(examples, bodyParameter.Type) ??
            _cache.TryGetMetadata(bodyParameter.Type, includeOptions: true);
    }

    private IOpenApiExampleMetadata? TryGetMetadata(
        ParameterInfo argument,
        IOpenApiExampleMetadata[] examples)
    {
        // Try to find example metadata in the following order of precedence:
        // 1. From parameter attributes
        // 2. From the parameter's type
        // 3. From the endpoint metadata
        // 4. From examples configured in the options
        return
            _cache.TryGetMetadata(argument) ??
            _cache.TryGetMetadata(argument.ParameterType, includeOptions: false) ??
            FindExample(examples, argument.ParameterType) ??
            _cache.TryGetMetadata(argument.ParameterType, includeOptions: true);
    }

    private sealed class ExamplesCache(ICollection<IOpenApiExampleMetadata> examplesMetadata)
    {
        private readonly FrozenDictionary<Type, IOpenApiExampleMetadata> _typeMetadata = examplesMetadata.ToFrozenDictionary((p) => p.ExampleType, (v) => v);
        private readonly ConcurrentDictionary<MethodInfo, MethodExamples> _methodCache = [];
        private readonly ConcurrentDictionary<ParameterInfo, IOpenApiExampleMetadata?> _parameterMetadataCache = [];
        private readonly ConcurrentDictionary<(Type Type, bool IncludeOptions), IOpenApiExampleMetadata?> _typeMetadataCache = [];

        public MethodExamples? GetMethod(ApiDescription description)
        {
            if (description.GetEndpointMethod() is not { } method)
            {
                return null;
            }

            return _methodCache.GetOrAdd(method, static (p) => new([.. p.GetExampleMetadata()], p.GetParameters()));
        }

        public IOpenApiExampleMetadata? TryGetMetadata(Type type, bool includeOptions)
        {
            return _typeMetadataCache.GetOrAdd(
                (type, includeOptions),
                static (key, typeMetadata) =>
                {
                    if (key.Type.GetExampleMetadata() is { } metadata)
                    {
                        return metadata;
                    }

                    if (!key.IncludeOptions)
                    {
                        return null;
                    }

                    var targetType = key.Type;

                    while (targetType is not null)
                    {
                        if (typeMetadata.TryGetValue(targetType, out metadata))
                        {
                            return metadata;
                        }

                        targetType = targetType.BaseType;
                    }

                    return null;
                },
                _typeMetadata);
        }

        public IOpenApiExampleMetadata? TryGetMetadata(ParameterInfo parameter)
        {
            return _parameterMetadataCache.GetOrAdd(
                parameter,
                static (key) => key.GetExampleMetadata().FirstOrDefault((p) => p.ExampleType == key.ParameterType));
        }
    }

    /// <summary>
    /// Represents the cached reflection data for the method associated with an endpoint.
    /// </summary>
    /// <param name="Metadata">The example metadata declared on the method and its return value.</param>
    /// <param name="Parameters">The parameters of the method.</param>
    private sealed record MethodExamples(IOpenApiExampleMetadata[] Metadata, ParameterInfo[] Parameters);
}
