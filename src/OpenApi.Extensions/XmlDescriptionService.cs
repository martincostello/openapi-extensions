// Copyright (c) Martin Costello, 2024. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Reflection;
using System.Xml;
using System.Xml.XPath;

namespace MartinCostello.OpenApi;

internal sealed class XmlDescriptionService(Assembly assembly)
{
    private const string ParameterElement = "param";

    // Only the elements which are used to generate descriptions are indexed.
    private static readonly XPathExpression Members = XPathExpression.Compile("/doc/members/member[@name]");
    private static readonly XPathExpression Descriptions = XPathExpression.Compile($"summary|remarks|{ParameterElement}[@name]");

    private readonly Assembly _assembly = assembly;
    private readonly Lock _lock = new();
    private Dictionary<DescriptionKey, string>? _descriptions;

    /// <summary>
    /// Gets the description for the specified member from the assembly's XML documentation, if any.
    /// </summary>
    /// <param name="memberName">The XML documentation name of the member.</param>
    /// <param name="parameterName">The optional name of the parameter of the member to get the description for.</param>
    /// <param name="section">
    /// The name of the element to get the description from if <paramref name="parameterName"/>
    /// is not specified. Only <c>summary</c> and <c>remarks</c> are supported.
    /// </param>
    /// <returns>
    /// The description, if any; otherwise <see langword="null"/>.
    /// </returns>
    public string? GetDescription(string memberName, string? parameterName = null, string section = "summary")
    {
        var descriptions = Volatile.Read(ref _descriptions) ?? LoadDescriptions();

        var key = string.IsNullOrEmpty(parameterName)
            ? new DescriptionKey(memberName, section, IsParameter: false)
            : new DescriptionKey(memberName, parameterName, IsParameter: true);

        return descriptions.GetValueOrDefault(key);
    }

    private Dictionary<DescriptionKey, string> LoadDescriptions()
    {
        lock (_lock)
        {
            return _descriptions ??= ReadDescriptions();
        }
    }

    private Dictionary<DescriptionKey, string> ReadDescriptions()
    {
        // The XML document is only needed to build the index of descriptions, so is not
        // retained after it is read. This allows the document to be garbage collected and
        // makes each lookup a dictionary read rather than a scan of the entire document.
        var path = Path.Combine(AppContext.BaseDirectory, $"{_assembly.GetName().Name}.xml");

        XPathNavigator navigator;

        using (var reader = XmlReader.Create(path))
        {
            navigator = new XPathDocument(reader).CreateNavigator();
        }

        var descriptions = new Dictionary<DescriptionKey, string>();

        foreach (XPathNavigator member in navigator.Select(Members))
        {
            string memberName = member.GetAttribute("name", string.Empty);

            foreach (XPathNavigator node in member.Select(Descriptions))
            {
                bool isParameter = node.LocalName is ParameterElement;
                string name = isParameter ? node.GetAttribute("name", string.Empty) : node.LocalName;

                // The first matching element in the document takes precedence
                descriptions.TryAdd(new(memberName, name, isParameter), node.Value.Trim());
            }
        }

        descriptions.TrimExcess();

        return descriptions;
    }

    private readonly record struct DescriptionKey(string MemberName, string Name, bool IsParameter);
}
