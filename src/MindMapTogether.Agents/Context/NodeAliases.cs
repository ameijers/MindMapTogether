namespace MindMapTogether.Agents.Context;

/// <summary>
/// Short names such as n12 for the long ids of nodes. They save tokens, and a model copies them
/// without mistakes. They are valid for one round.
/// </summary>
internal sealed class NodeAliases
{
    private readonly Dictionary<string, string> _aliasOfId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _idOfAlias = new(StringComparer.OrdinalIgnoreCase);

    public string Of(string nodeId)
    {
        if (!_aliasOfId.TryGetValue(nodeId, out var alias))
        {
            alias = $"n{_aliasOfId.Count + 1}";
            _aliasOfId.Add(nodeId, alias);
            _idOfAlias.Add(alias, nodeId);
        }

        return alias;
    }

    /// <summary>Null for an alias that has not been given out.</summary>
    public string? Find(string? alias) => alias is null ? null : _idOfAlias.GetValueOrDefault(alias.Trim());
}
