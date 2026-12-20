// Copyright (c) Martin Costello, 2024. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace MartinCostello.OpenApi.Transformers;

/// <summary>
/// A class that adds XML documentation for OpenAPI operations. This class cannot be inherited.
/// </summary>
/// <param name="service">The <see cref="IDescriptionService"/> to use.</param>
internal sealed class AddOperationXmlDocumentationTransformer(XmlDescriptionService service) : IOpenApiOperationTransformer
{
    private readonly ConcurrentDictionary<MemberInfo, string?> _memberNames = [];
    private readonly ConcurrentDictionary<MethodInfo, string?> _methodNames = [];
    private readonly XmlDescriptionService _service = service;

    /// <inheritdoc/>
    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        var methodName = GetXmlMethodName(context);

        ApplyOperationDescription(operation, methodName);
        ApplyParametersDescription(operation, context, methodName);

        return Task.CompletedTask;
    }

    private static MethodInfo? GetMethodInfo(ApiDescription description)
    {
        if (description.ActionDescriptor is ControllerActionDescriptor descriptor)
        {
            return descriptor.MethodInfo;
        }

        return description.GetEndpointMethod();
    }

    private static bool TryApplyParameterDescription(
        OpenApiOperation operation,
        ApiParameterDescription parameterDescription,
        string description)
    {
        var parameter = operation.Parameters?.FindByName(parameterDescription.Name);

        if (parameter is null)
        {
            return false;
        }

        parameter.Description ??= description;

        return true;
    }

    private string? GetXmlMethodName(OpenApiOperationTransformerContext context)
    {
        if (GetMethodInfo(context.Description) is { } methodInfo &&
            _methodNames.GetOrAdd(methodInfo, static (p) => XmlCommentsHelper.GetMemberName(p)) is { Length: > 0 } name)
        {
            return name;
        }

        return null;
    }

    private void ApplyOperationDescription(
        OpenApiOperation operation,
        string? methodName)
    {
        if (methodName is null)
        {
            return;
        }

        if (operation.Summary is null &&
            _service.GetDescription(methodName) is { Length: > 0 } summary)
        {
            operation.Summary = summary;
        }

        if (operation.Description is null &&
            _service.GetDescription(methodName, section: "remarks") is { Length: > 0 } remarks)
        {
            operation.Description = remarks;
        }
    }

    private void ApplyParametersDescription(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        string? methodName)
    {
        if (operation.Parameters is null)
        {
            return;
        }

        foreach (var description in context.Description.ParameterDescriptions)
        {
            if (TryApplyModelParameterDescription(operation, description))
            {
                continue;
            }

            TryApplyEndpointParameterDescription(operation, description, methodName);
        }
    }

    private bool TryApplyModelParameterDescription(
        OpenApiOperation operation,
        ApiParameterDescription description)
    {
        if (description.ParameterDescriptor is not IParameterInfoParameterDescriptor descriptor ||
            _memberNames.GetOrAdd(descriptor.ParameterInfo.Member, static (p) => XmlCommentsHelper.GetMemberName(p)) is not { Length: > 0 } name ||
            _service.GetDescription(name) is not { Length: > 0 } summary)
        {
            return false;
        }

        return TryApplyParameterDescription(operation, description, summary);
    }

    private bool TryApplyEndpointParameterDescription(
        OpenApiOperation operation,
        ApiParameterDescription description,
        string? methodName)
    {
        if (methodName is not null &&
            _service.GetDescription(methodName, description.Name) is { Length: > 0 } summary)
        {
            return TryApplyParameterDescription(operation, description, summary);
        }

        return false;
    }
}
