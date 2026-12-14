namespace MindMapTogether.Agents.Context;

/// <summary>
/// Short names such as n12 for the long ids of nodes. They save tokens, and a model copies them
/// without mistakes. They are valid for one round. Agents that work at the same time share them.
/// </summary>
internal sealed class NodeAliases(string prefix = "n")
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, string> _aliasOfId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _idOfAlias = new(StringComparer.OrdinalIgnoreCase);

    public string Of(string id)
    {
        lock (_lock)
        {
            if (!_aliasOfId.TryGetValue(id, out var alias))
            {
                alias = $"{prefix}{_aliasOfId.Count + 1}";
                _aliasOfId.Add(id, alias);
                _idOfAlias.Add(alias, id);
            }

            return alias;
        }
    }

    /// <summary>Null for an alias that has not been given out.</summary>
    public string? Find(string? alias)
    {
        lock (_lock)
        {
            return alias is null ? null : _idOfAlias.GetValueOrDefault(alias.Trim());
        }
    }
}
