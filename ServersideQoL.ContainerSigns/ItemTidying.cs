namespace ServersideQoL.ContainerSigns;

/// <summary>
/// Inventory logic for consolidating items which are spread over several containers
/// </summary>
static class ItemTidying
{
  public readonly record struct Key(string Name, int Quality, int Variant, int WorldLevel)
  {
    public Key(ItemDrop.ItemData item) : this(item.m_shared.m_name, item.m_quality, item.m_variant, item.m_worldLevel) { }
  }

  public sealed record Move<T>(T From, T To, Key Key, int Amount);

  /// <summary>Only plain stackable items are moved, never equipment or items carrying custom data</summary>
  public static bool IsMovable(ItemDrop.ItemData item)
    => item.m_shared.m_maxStackSize > 1 && item.m_stack > 0 && item.m_customData is not { Count: > 0 };

  /// <summary>
  /// For each item found in several containers, plan to move all of it to the container which holds the most.
  /// </summary>
  public static List<Move<T>> Plan<T>(IEnumerable<(T Container, IReadOnlyList<ItemDrop.ItemData> Items)> containers)
  {
    Dictionary<Key, List<(T Container, int Amount, int Kinds)>> byKey = [];
    foreach (var (container, items) in containers)
    {
      var groups = items.Where(IsMovable).GroupBy(static x => new Key(x)).ToList();
      foreach (var group in groups)
      {
        if (!byKey.TryGetValue(group.Key, out var list))
          byKey.Add(group.Key, list = []);
        list.Add((container, group.Sum(static x => x.m_stack), groups.Count));
      }
    }

    List<Move<T>> result = [];
    foreach (var (key, list) in byKey)
    {
      if (list.Count < 2)
        continue;
      // on a tie prefer the container with less variety, as it's more likely to be the dedicated one
      var ordered = list.OrderByDescending(static x => x.Amount).ThenBy(static x => x.Kinds).ToList();
      foreach (var source in ordered.Skip(1))
        result.Add(new(source.Container, ordered[0].Container, key, source.Amount));
    }
    return result;
  }

  /// <summary>
  /// Tries the moves on copies of the inventories.
  /// </summary>
  /// <returns>The moves for which there is enough room, in the order in which they have to be executed</returns>
  public static List<Move<T>> Simulate<T>(IReadOnlyList<Move<T>> moves, Func<T, Inventory> getInventory)
    where T : notnull
  {
    Dictionary<T, Inventory> copies = [];
    Inventory GetCopy(T container)
    {
      if (!copies.TryGetValue(container, out var copy))
      {
        var inventory = getInventory(container);
        copies.Add(container, copy = new("", null, inventory.GetWidth(), inventory.GetHeight()));
        copy.m_inventory.AddRange(inventory.m_inventory.Select(static x => x.Clone()));
      }
      return copy;
    }

    List<Move<T>> result = [];
    var pending = moves.ToList();
    int count;
    do
    {
      // each move might free up space for others
      count = result.Count;
      pending.RemoveAll(move =>
      {
        var amount = TryMove(GetCopy(move.From), GetCopy(move.To), move.Key);
        if (amount is 0)
          return false;
        result.Add(move with { Amount = amount });
        return true;
      });
    } while (result.Count > count);
    return result;
  }

  static int GetFreeSpace(Inventory inventory, Key key, int maxStackSize)
  {
    var free = Math.Max(0, inventory.GetWidth() * inventory.GetHeight() - inventory.m_inventory.Count) * maxStackSize;
    foreach (var item in inventory.m_inventory)
    {
      if (IsMovable(item) && new Key(item) == key)
        free += Math.Max(0, maxStackSize - item.m_stack);
    }
    return free;
  }

  /// <summary>
  /// Moves all items matching <paramref name="key"/>, or none if they don't all fit.
  /// </summary>
  /// <returns>The number of moved items</returns>
  public static int TryMove(Inventory from, Inventory to, Key key)
  {
    var sources = from.m_inventory.Where(x => IsMovable(x) && new Key(x) == key).ToList();
    if (sources.Count is 0)
      return 0;

    var total = sources.Sum(static x => x.m_stack);
    var maxStackSize = sources[0].m_shared.m_maxStackSize;
    if (GetFreeSpace(to, key, maxStackSize) < total)
      return 0;

    // Determine the target slots first, so nothing is changed if there is a problem
    HashSet<Vector2i> used = [.. to.m_inventory.Select(static x => x.m_gridPos)];
    Queue<Vector2i> freeSlots = [];
    for (int y = 0; y < to.GetHeight(); y++)
    {
      for (int x = 0; x < to.GetWidth(); x++)
      {
        if (!used.Contains(new(x, y)))
          freeSlots.Enqueue(new(x, y));
      }
    }

    var remaining = total;
    List<(ItemDrop.ItemData Slot, int Amount)> fill = [];
    foreach (var slot in to.m_inventory)
    {
      if (remaining is 0)
        break;
      if (!IsMovable(slot) || new Key(slot) != key || slot.m_stack >= maxStackSize)
        continue;
      var amount = Math.Min(remaining, maxStackSize - slot.m_stack);
      fill.Add((slot, amount));
      remaining -= amount;
    }

    List<ItemDrop.ItemData> added = [];
    while (remaining > 0)
    {
      if (freeSlots.Count is 0)
        return 0;
      var clone = sources[0].Clone();
      clone.m_stack = Math.Min(remaining, maxStackSize);
      clone.m_gridPos = freeSlots.Dequeue();
      clone.m_equipped = false;
      added.Add(clone);
      remaining -= clone.m_stack;
    }

    foreach (var (slot, amount) in fill)
      slot.m_stack += amount;
    to.m_inventory.AddRange(added);
    foreach (var item in sources)
      from.m_inventory.Remove(item);
    return total;
  }
}
