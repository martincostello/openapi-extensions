// Copyright (c) Martin Costello, 2024. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.OpenApi;

namespace MartinCostello.OpenApi.Transformers;

/// <summary>
/// A class containing allocation-free helper methods for use by transformers
/// which are invoked each time an OpenAPI document is generated.
/// </summary>
internal static class TransformerHelpers
{
    /// <summary>
    /// Gets the first <see cref="MethodInfo"/> in the endpoint metadata for the specified <see cref="ApiDescription"/>, if any.
    /// </summary>
    /// <param name="description">The <see cref="ApiDescription"/> to get the method for.</param>
    /// <returns>
    /// The <see cref="MethodInfo"/> associated with the endpoint, if any; otherwise <see langword="null"/>.
    /// </returns>
    public static MethodInfo? GetEndpointMethod(this ApiDescription description)
    {
        var metadata = description.ActionDescriptor.EndpointMetadata;

        for (int i = 0; i < metadata.Count; i++)
        {
            if (metadata[i] is MethodInfo method)
            {
                return method;
            }
        }

        return null;
    }

    /// <summary>
    /// Finds the first parameter with the specified name, if any.
    /// </summary>
    /// <param name="parameters">The parameters to search.</param>
    /// <param name="name">The name of the parameter to find.</param>
    /// <returns>
    /// The first parameter with the specified name, if any; otherwise <see langword="null"/>.
    /// </returns>
    public static IOpenApiParameter? FindByName(this IList<IOpenApiParameter> parameters, string? name)
    {
        for (int i = 0; i < parameters.Count; i++)
        {
            if (parameters[i] is { } parameter && parameter.Name == name)
            {
                return parameter;
            }
        }

        return null;
    }
}
