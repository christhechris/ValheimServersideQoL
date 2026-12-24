using ServersideQoL.Processors;
using ServersideQoL.Utilities;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ServersideQoL.ContainerSigns;

/// <summary>
/// Signs which search the containers around them and can consolidate their content.
/// Each container belongs to the closest find sign, which divides a base into areas.
/// </summary>
[Processor("0c1f7b52-52d5-4c0c-9b0e-6f3b0a0a7c1d")]
[RunAfter<ContainerRegistryProcessor>]
[RunAfter<ContainerAndSignProcessor>]
public sealed class FindSignProcessor : Processor<FindSignProcessor.PrefabInfo>
{
  public sealed record PrefabInfo(Container? Container, Sign? Sign) : ProcessorPrefabInfo
  {
    public override bool IsValid => Sign is not null || (Container is not null && Container.m_privacy is not Container.PrivacySetting.Private
      && PrefabInfo.HasComponent<Piece>() && PrefabInfo.HasComponent<PieceTable>() && !PrefabInfo.HasComponent<ZSyncTransform>());
  }

  const int MaxNameLength = 12; // the prompt has to leave room for typing (signs are limited to 50 characters)
  const int MaxHighlights = 20;
  const int Pulses = 6;
  const float PulseInterval = 1.4f; // in world texts disappear after 1.5s
  const float TidyInterval = 0.5f;
  const float TidyTimeout = 15f;

  const string TidyCommand = "tidy";
  const string ConfirmCommand = "yes";

  static readonly ServerVar<string> __areaName = ContainerSignsPlugin.RegisterServerVar<string>("FindSignAreaName");
  static readonly Regex __lineBreakRegex = new(@"<br>|\n", RegexOptions.IgnoreCase);
  static readonly Regex __tagRegex = new("<[^>]*>");

  readonly HashSet<ServersideQoLZDO> _containers = [];
  readonly Dictionary<ServersideQoLZDO, SignState> _signs = [];
  int _effectPrefab;

  sealed class SignState(string name)
  {
    public string Name { get; } = name;
    public string Prompt { get; } = name.Length is 0 ? "Find: " : $"Find {name}: ";
    public string? LastText { get; set; }
    public Timestamp? ResetAt { get; set; }
    public List<(ServersideQoLZDO Container, string Text)> Highlights { get; } = [];
    public int PulsesLeft { get; set; }
    public Timestamp NextPulse { get; set; }
    public bool ConfirmTidy { get; set; }
    public TidyRun? Tidy { get; set; }
  }

  sealed class TidyRun(List<ItemTidying.Move<ServersideQoLZDO>> moves)
  {
    public List<ItemTidying.Move<ServersideQoLZDO>> Moves { get; } = moves;
    public Timestamp Deadline { get; } = Timestamp.Now.AddSeconds(TidyTimeout);
    public Timestamp NextStep { get; set; } = Timestamp.Now;
    public HashSet<ServersideQoLZDO> Modified { get; } = [];
    public int MovedItems { get; set; }
    public int MovedStacks { get; set; }
  }

  protected override void Initialize()
  {
    foreach (var zdo in _containers)
      zdo.Destroyed -= OnContainerDestroyed;
    foreach (var zdo in _signs.Keys)
      zdo.Destroyed -= OnSignDestroyed;
    _containers.Clear();
    _signs.Clear();

    _effectPrefab = 0;
    if (Config.Instance.FindSignEffect.Value.Trim() is { Length: > 0 } prefabName)
    {
      var hash = prefabName.GetStableHashCode();
      if (ZNetScene.instance.GetPrefab(hash)?.GetComponent<TimedDestruction>() is null)
        Logger.LogWarning($"Prefab '{prefabName}' does not have the {nameof(TimedDestruction)} component and is not suitable as effect");
      else
        _effectPrefab = hash;
    }
  }

  protected override bool ClaimExclusive(ServersideQoLZDO zdo) => false;

  void OnContainerDestroyed(ServersideQoLZDO zdo) => _containers.Remove(zdo);
  void OnSignDestroyed(ServersideQoLZDO zdo) => _signs.Remove(zdo);

  protected override ProcessResult Process(ServersideQoLZDO zdo, IReadOnlyList<Peer> peers, PrefabInfo prefabInfo)
  {
    if (string.IsNullOrWhiteSpace(Config.Instance.FindSignText.Value))
      return ProcessResult.UnregisterProcessor;

    if (prefabInfo.Sign is null)
    {
      if (zdo.ZDO.GetPrefab() != Prefabs.Incinerator && zdo.Vars.GetCreator().Value is not 0 && _containers.Add(zdo))
        zdo.Destroyed += OnContainerDestroyed;
      return ProcessResult.UnregisterProcessor | ProcessResult.ReregisterOnRecreated;
    }

    if (Instance<ContainerAndSignProcessor>().IsConnectedToContainer(zdo))
      return default;

    var text = zdo.Vars.GetText();
    if (!_signs.TryGetValue(zdo, out var state))
    {
      if (__areaName.Get(zdo, null) is not { } name)
      {
        if (!TryParseAreaName(GetFirstLine(text), Config.Instance.FindSignText.Value, out name))
          return default;
        __areaName.Set(zdo, name);
      }
      _signs.Add(zdo, state = new(name));
      zdo.Destroyed += OnSignDestroyed;
      SetText(zdo, state, state.Prompt);
      return default;
    }

    if (RemoveTags(text) != RemoveTags(state.LastText!))
      OnInput(zdo, state, ParseInput(GetFirstLine(text), state.Prompt, Config.Instance.FindSignText.Value));

    if (state.Tidy is not null)
      ContinueTidy(zdo, state);

    if (state.PulsesLeft > 0 && !(Timestamp.Now < state.NextPulse))
    {
      state.NextPulse = Timestamp.Now.AddSeconds(PulseInterval);
      // the effect lasts longer than the text
      var showEffect = state.PulsesLeft % 2 is 0;
      state.PulsesLeft--;
      foreach (var (container, message) in state.Highlights)
      {
        if (!container.ZDO.IsValid())
          continue;
        ShowMessage(peers, container.ZDO.GetPosition() + Vector3.up * 0.5f, message, MessageTypes.InWorld, DamageText.TextType.Bonus);
        if (showEffect)
          SpawnEffect(container);
      }
    }

    if (state.Tidy is null && state.PulsesLeft is 0 && state.ResetAt is { } resetAt && !(Timestamp.Now < resetAt))
      SetText(zdo, state, state.Prompt);

    if (state.Tidy is not null)
      return ScheduleReprocessing(TidyInterval);
    if (state.PulsesLeft > 0)
      return ScheduleReprocessing(PulseInterval);
    if (state.ResetAt is not null)
      return ScheduleReprocessing(1f);
    return default;
  }

  void SetText(ServersideQoLZDO zdo, SignState state, string text, float? resetAfter = null)
  {
    state.LastText = text;
    state.ResetAt = resetAfter is { } seconds ? Timestamp.Now.AddSeconds(seconds) : null;
    if (resetAfter is null)
      state.ConfirmTidy = false;
    zdo.Vars.SetText(text);
  }

  void ShowResult(ServersideQoLZDO zdo, SignState state, string input, IEnumerable<string> lines)
    => SetText(zdo, state, string.Join("<br>", lines.Prepend($"{state.Prompt}{input}")), Math.Max(5, Config.Instance.FindSignResultDuration.Value));

  void OnInput(ServersideQoLZDO zdo, SignState state, string input)
  {
    if (state.Tidy is not null)
    {
      // don't interrupt, restore the text
      SetText(zdo, state, state.LastText!, 1f);
      return;
    }

    var confirmed = state.ConfirmTidy && input.Equals(ConfirmCommand, StringComparison.OrdinalIgnoreCase);
    state.ConfirmTidy = false;
    state.Highlights.Clear();
    state.PulsesLeft = 0;

    if (input.Length is 0)
      SetText(zdo, state, state.Prompt);
    else if (confirmed)
    {
      state.Tidy = new(PlanTidy(zdo));
      ShowResult(zdo, state, TidyCommand, ["Tidying..."]);
    }
    else if (Config.Instance.FindSignTidy.Value && input.Equals(TidyCommand, StringComparison.OrdinalIgnoreCase))
    {
      var moves = PlanTidy(zdo);
      if (moves.Count is 0)
        ShowResult(zdo, state, input, ["Nothing to tidy"]);
      else
      {
        ShowResult(zdo, state, input, [
          $"Move {moves.Select(static x => x.Key.Name).Distinct().Count()} kinds of items",
          $"out of {moves.Select(static x => x.From).Distinct().Count()} containers?",
          $"Type: {ConfirmCommand}"]);
        state.ConfirmTidy = true;
      }
    }
    else
      Search(zdo, state, input);
  }

  void Search(ServersideQoLZDO zdo, SignState state, string input)
  {
    List<(string Area, ServersideQoLZDO Container, string Item, int Count)> found = [];
    foreach (var byGroup in (IEnumerable<bool>)[false, true])
    {
      foreach (var (container, area) in GetContainersByArea(zdo))
      {
        if (Instance<ContainerRegistryProcessor>().GetState(container) is not { } containerState)
          continue;
        foreach (var items in containerState.GetInventory().Items.GroupBy(static x => x.m_shared.m_name))
        {
          var name = Localization.instance.Localize(items.Key);
          if (Matches(byGroup ? (Config.Instance.GetItemGroup(items.First()) ?? "") : name, input))
            found.Add((_signs[area].Name, container, name, items.Sum(static x => x.m_stack)));
        }
      }
      if (found.Count > 0)
        break;
    }

    if (found.Count is 0)
    {
      ShowResult(zdo, state, input, ["Nothing found"]);
      return;
    }

    const int MaxItemsPerArea = 4;
    ShowResult(zdo, state, input, found
      .GroupBy(static x => x.Area)
      .OrderByDescending(x => x.Key == state.Name)
      .ThenBy(static x => x.Key)
      .Select(static area =>
      {
        var items = area
          .GroupBy(static x => x.Item, static (k, g) => (Name: k, Count: g.Sum(static x => x.Count)))
          .OrderByDescending(static x => x.Count)
          .ToList();
        var list = string.Join(", ", items.Take(MaxItemsPerArea).Select(static x => $"{x.Name} {x.Count}"));
        if (items.Count > MaxItemsPerArea)
          list = $"{list}, +{items.Count - MaxItemsPerArea} more";
        return area.Key.Length is 0 ? list : $"{area.Key}: {list}";
      }));

    state.Highlights.AddRange(found
      .GroupBy(static x => x.Container)
      .OrderByDescending(static x => x.Sum(static x => x.Count))
      .Take(MaxHighlights)
      .Select(static x => (x.Key, string.Join(", ", x.OrderByDescending(static x => x.Count).Take(3).Select(static x => $"{x.Item} {x.Count}")))));
    state.PulsesLeft = Pulses;
    state.NextPulse = Timestamp.Now;
  }

  /// <summary>
  /// Containers in search range together with the find sign whose area they belong to
  /// </summary>
  IEnumerable<(ServersideQoLZDO Container, ServersideQoLZDO Sign)> GetContainersByArea(ServersideQoLZDO sign)
  {
    var searchRangeSqr = Config.Instance.FindSignSearchRange.Value * Config.Instance.FindSignSearchRange.Value;
    foreach (var container in _containers)
    {
      if (container.ZDO.IsValid() && GetArea(container) is { } area &&
        (area == sign || Utils.DistanceSqr(sign.ZDO.GetPosition(), area.ZDO.GetPosition()) <= searchRangeSqr))
        yield return (container, area);
    }
  }

  ServersideQoLZDO? GetArea(ServersideQoLZDO container)
  {
    ServersideQoLZDO? result = null;
    var minDistSqr = Config.Instance.FindSignAreaRange.Value * Config.Instance.FindSignAreaRange.Value;
    foreach (var sign in _signs.Keys)
    {
      if (!sign.ZDO.IsValid())
        continue;
      var distSqr = Utils.DistanceSqr(sign.ZDO.GetPosition(), container.ZDO.GetPosition());
      if (distSqr > minDistSqr)
        continue;
      minDistSqr = distSqr;
      result = sign;
    }
    return result;
  }

  List<ItemTidying.Move<ServersideQoLZDO>> PlanTidy(ServersideQoLZDO sign)
  {
    List<(ServersideQoLZDO, IReadOnlyList<ItemDrop.ItemData>)> containers = [];
    foreach (var container in _containers)
    {
      // Range 0 on a container sign means that nothing should be stored there automatically
      if (container.ZDO.IsValid() && GetArea(container) == sign
        && Instance<ContainerRegistryProcessor>().GetState(container) is { AutoStorePickupRange: not 0f } state)
        containers.Add((container, state.GetInventory().Items));
    }
    return ItemTidying.Plan(containers);
  }

  void ContinueTidy(ServersideQoLZDO zdo, SignState state)
  {
    var tidy = state.Tidy!;
    if (Timestamp.Now < tidy.NextStep)
      return;
    tidy.NextStep = Timestamp.Now.AddSeconds(TidyInterval);

    var registry = Instance<ContainerRegistryProcessor>();
    var waiting = false;
    for (int i = tidy.Moves.Count - 1; i >= 0; i--)
    {
      var move = tidy.Moves[i];
      if (!move.From.ZDO.IsValid() || !move.To.ZDO.IsValid() || registry.GetState(move.From) is not { } from || registry.GetState(move.To) is not { } to)
      {
        tidy.Moves.RemoveAt(i);
        continue;
      }

      if (move.From.Vars.GetInUse() || move.To.Vars.GetInUse())
      {
        waiting = true;
        continue;
      }

      // Containers must only be modified while no client owns them, otherwise items can get lost
      var owned = true;
      foreach (var container in (IEnumerable<ContainerState>)[from, to])
      {
        if (container.ZDO.IsOwnerOrUnassigned())
          continue;
        owned = false;
        registry.RequestOwnership(container, default);
      }
      if (!owned)
      {
        waiting = true;
        continue;
      }

      var fromInventory = from.GetInventory();
      var toInventory = to.GetInventory();
      var count = ItemTidying.TryMove(fromInventory.Inventory, toInventory.Inventory, move.Key);
      if (count is 0)
        continue; // no space (yet), other moves might free some up

      toInventory.Save();
      fromInventory.Save();
      tidy.Moves.RemoveAt(i);
      tidy.MovedItems += count;
      tidy.MovedStacks++;
      tidy.Modified.Add(move.To);
      waiting = true; // the freed space might allow for other moves
    }

    if (waiting && tidy.Moves.Count > 0 && Timestamp.Now < tidy.Deadline)
      return;

    state.Tidy = null;
    foreach (var container in tidy.Modified)
      SpawnEffect(container);

    List<string> lines = [$"Moved {tidy.MovedItems} items"];
    if (tidy.Moves.Count > 0)
    {
      var busy = tidy.Moves.Count(static x => x.From.Vars.GetInUse() || x.To.Vars.GetInUse() || !x.From.IsOwnerOrUnassigned() || !x.To.IsOwnerOrUnassigned());
      if (busy > 0)
        lines.Add($"{busy} skipped: in use");
      if (tidy.Moves.Count > busy)
        lines.Add($"{tidy.Moves.Count - busy} skipped: no room");
    }
    ShowResult(zdo, state, TidyCommand, lines);
    Logger.LogInfo($"Find sign '{state.Name}': {string.Join(", ", lines)}");
  }

  void SpawnEffect(ServersideQoLZDO container)
  {
    if (_effectPrefab is 0)
      return;
    var zdo = Spawn(_effectPrefab, container.ZDO.GetPosition(), container.ZDO.GetRotation());
    if (GetPrefabInfo(zdo).HasComponent<ZSFX>())
      zdo.Fields<ZSFX>().Set(static () => x => x.m_playOnAwake, false);
  }

  static string RemoveTags(string text) => __tagRegex.Replace(text, "").Trim();

  // Signs show several lines and the Signs mod adds color tags, only the first line can be user input
  static string GetFirstLine(string text) => RemoveTags(__lineBreakRegex.Split(text).Select(RemoveTags).FirstOrDefault(static x => x.Length > 0) ?? "");

  internal static bool TryParseAreaName(string line, string keyword, out string name)
  {
    name = "";
    keyword = keyword.Trim();
    if (line.Equals(keyword, StringComparison.OrdinalIgnoreCase))
      return true;
    if (!line.StartsWith($"{keyword}:", StringComparison.OrdinalIgnoreCase))
      return false;
    name = line[(keyword.Length + 1)..].Replace(":", "").Trim();
    if (name.Length > MaxNameLength)
      name = name[..MaxNameLength].Trim();
    return true;
  }

  internal static string ParseInput(string line, string prompt, string keyword)
  {
    prompt = prompt.Trim();
    if (line.StartsWith(prompt, StringComparison.OrdinalIgnoreCase))
      return line[prompt.Length..].Trim();
    keyword = keyword.Trim();
    if (line.StartsWith(keyword, StringComparison.OrdinalIgnoreCase) && (line.Length == keyword.Length || line[keyword.Length] is ' ' or ':'))
      return line[keyword.Length..].TrimStart(':', ' ').Trim();
    return line;
  }

  internal static bool Matches(string name, string input)
  {
    foreach (var word in input.Split([' '], StringSplitOptions.RemoveEmptyEntries))
    {
      if (name.Contains(word, StringComparison.OrdinalIgnoreCase))
        continue;
      // plural
      if (word.Length > 3 && word[^1] is 's' or 'S' && name.Contains(word[..^1], StringComparison.OrdinalIgnoreCase))
        continue;
      return false;
    }
    return true;
  }
}
