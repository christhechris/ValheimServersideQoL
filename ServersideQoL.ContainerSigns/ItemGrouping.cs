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
  /// For groups of the form 'Group/Subgroup' the subgroup is used if it makes up most of the content on its own.
  /// </summary>
  public static string GetTitle(IReadOnlyCollection<string?> groups, string mixed)
  {
    if (groups.Count is 0)
      return "";

    const float SingleShare = 0.6f;
    const float PairShare = 0.75f;

    if (Rank(static x => x[(x.LastIndexOf('/') + 1)..]) is [var sub, ..] && sub.Count >= SingleShare * groups.Count)
      return sub.Name;

    var ranked = Rank(static x => x.Split('/')[0]);
    if (ranked is [var first, ..] && first.Count >= SingleShare * groups.Count)
      return first.Name;
    if (ranked is [var a, var b, ..] && a.Count + b.Count >= PairShare * groups.Count)
      return $"{a.Name} & {b.Name}";
    return mixed;

    List<(string Name, int Count)> Rank(Func<string, string> getName) => [.. groups
      .Where(static x => x is not null)
      .GroupBy(x => getName(x!), static (k, g) => (Name: k, Count: g.Count()))
      .OrderByDescending(static x => x.Count)
      .ThenBy(static x => x.Name, StringComparer.Ordinal)];
  }
}
