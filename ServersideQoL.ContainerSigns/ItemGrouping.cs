using System.Text.RegularExpressions;

namespace ServersideQoL.ContainerSigns;

/// <summary>
/// Assigns items to named groups and derives a title for a container from the groups of its content.
/// </summary>
public sealed class ItemGrouping
{
  const string TypePrefix = "type:";

  readonly Dictionary<string, string> _byName = new(StringComparer.OrdinalIgnoreCase);
  readonly List<(Regex Pattern, string Group)> _byPattern = [];
  readonly Dictionary<string, string> _byType = new(StringComparer.OrdinalIgnoreCase);
  readonly Dictionary<string, string?> _cache = [];

  /// <param name="groups">
  /// Group name -> entries. An entry is a prefab name, a prefab name pattern with wildcards (*) or 'type:ItemType'.
  /// Exact names take precedence over patterns, patterns over types. Within these, the first match wins.
  /// </param>
  public ItemGrouping(IEnumerable<KeyValuePair<string, List<string>>> groups)
  {
    foreach (var (group, entries) in groups)
    {
      foreach (var entry in entries ?? [])
      {
        if (entry.StartsWith(TypePrefix, StringComparison.OrdinalIgnoreCase))
          _byType.TryAdd(entry[TypePrefix.Length..].Trim(), group);
        else if (entry.Contains('*'))
          _byPattern.Add((new($"^{Regex.Escape(entry).Replace("\\*", ".*")}$", RegexOptions.IgnoreCase), group));
        else
          _byName.TryAdd(entry, group);
      }
    }
  }

  public string? GetGroup(string prefabName, string itemType)
  {
    if (_cache.TryGetValue(prefabName, out var group))
      return group;
    if (!_byName.TryGetValue(prefabName, out group))
    {
      group = _byPattern.FirstOrDefault(x => x.Pattern.IsMatch(prefabName)).Group;
      if (group is null)
        _byType.TryGetValue(itemType, out group);
    }
    _cache.Add(prefabName, group);
    return group;
  }

  /// <summary>
  /// Title for a container, given the group of the item in each used slot:
  /// one group if it makes up most of the content, two if they do so together, <paramref name="mixed"/> otherwise.
  /// </summary>
  public static string GetTitle(IReadOnlyCollection<string?> groups, string mixed)
  {
    if (groups.Count is 0)
      return "";

    var ranked = groups
      .Where(static x => x is not null)
      .GroupBy(static x => x!, static (k, g) => (Name: k, Count: g.Count()))
      .OrderByDescending(static x => x.Count)
      .ThenBy(static x => x.Name, StringComparer.Ordinal)
      .ToList();

    if (ranked.Count > 0 && ranked[0].Count >= 0.6f * groups.Count)
      return ranked[0].Name;
    if (ranked.Count > 1 && ranked[0].Count + ranked[1].Count >= 0.75f * groups.Count)
      return $"{ranked[0].Name} & {ranked[1].Name}";
    return mixed;
  }
}
