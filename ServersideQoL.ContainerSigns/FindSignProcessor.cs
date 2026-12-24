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
  const float PulseInterval = 1.4f; // in world texts disappear after 1.5s
  const float TidyConfirmTimeout = 90f;

  // Clients update signs every 2s, so labels can't change faster than that
  static readonly string[] __foundColors = ["#FFFF00", "#FF6000"];
  const string InColor = "#60FF60";
  const string OutColor = "#FFA040";
  const float TidyInterval = 0.5f;
  const float TidyTimeout = 15f;

  const string TidyCommand = "tidy";
  const string ConfirmCommand = "yes";

  static readonly ServerVar<string> __areaName = ContainerSignsPlugin.RegisterServerVar<string>("FindSignAreaName");
  static readonly Regex __lineBreakRegex = new(@"<br>|\n", RegexOptions.IgnoreCase);
  static readonly Regex __tagRegex = new("<[^>]*>");

  static readonly Regex __tidyRegex = new($@"^{TidyCommand}(?<All>\s*all)?(?:\s+(?<Filter>.*))?$", RegexOptions.IgnoreCase);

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
    public Timestamp? HighlightUntil { get; set; }
    public int Pulse { get; set; }
    public Timestamp NextPulse { get; set; }
    /// <summary>The announced moves, waiting for confirmation</summary>
    public List<ItemTidying.Move<ServersideQoLZDO>>? PlannedMoves { get; set; }
    public TidyRun? Tidy { get; set; }
  }

  sealed class TidyRun(List<ItemTidying.Move<ServersideQoLZDO>> moves)
  {
    public List<ItemTidying.Move<ServersideQoLZDO>> Moves { get; } = moves;
    public Timestamp Deadline { get; } = Timestamp.Now.AddSeconds(TidyTimeout);
    public Timestamp NextStep { get; set; } = Timestamp.Now;
    public List<ItemTidying.Move<ServersideQoLZDO>> Done { get; } = [];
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
  void OnSignDestroyed(ServersideQoLZDO zdo)
  {
    if (_signs.Remove(zdo, out var state))
      ClearHighlights(state);
  }

  static void ClearHighlights(SignState state)
  {
    state.HighlightUntil = null;
    state.Highlights.Clear();
    Instance<ContainerAndSignProcessor>().RemoveTemporaryTexts(state);
  }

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

    if (state.HighlightUntil is { } highlightUntil && !(Timestamp.Now < highlightUntil))
      ClearHighlights(state);
    else if (state.Highlights.Count > 0 && !(Timestamp.Now < state.NextPulse))
    {
      state.NextPulse = Timestamp.Now.AddSeconds(PulseInterval);
      // the effect and the label last longer than the text
      var pulse = state.Pulse++;
      var color = __foundColors[pulse / 2 % __foundColors.Length];
      for (int i = 0; i < state.Highlights.Count; i++)
      {
        var (container, message) = state.Highlights[i];
        if (!container.ZDO.IsValid())
          continue;
        if (pulse % 2 is 0)
          Instance<ContainerAndSignProcessor>().ShowTemporaryText(container, state, $"<color={color}><b>{message.Replace(", ", "<br>")}</b></color>");
        if (i >= MaxHighlights)
          continue;
        ShowMessage(peers, container.ZDO.GetPosition() + Vector3.up * 0.5f, message, MessageTypes.InWorld, DamageText.TextType.Bonus);
        if (pulse % 2 is 0)
          SpawnEffect(container);
      }
    }

    if (state.Tidy is null && state.HighlightUntil is null && state.ResetAt is { } resetAt && !(Timestamp.Now < resetAt))
      SetText(zdo, state, state.Prompt);

    if (state.Tidy is not null)
      return ScheduleReprocessing(TidyInterval);
    if (state.Highlights.Count > 0)
      return ScheduleReprocessing(PulseInterval);
    if (state.HighlightUntil is not null || state.ResetAt is not null)
      return ScheduleReprocessing(1f);
    return default;
  }

  void SetText(ServersideQoLZDO zdo, SignState state, string text, float? resetAfter = null)
  {
    state.LastText = text;
    state.ResetAt = resetAfter is { } seconds ? Timestamp.Now.AddSeconds(seconds) : null;
    if (resetAfter is null)
      state.PlannedMoves = null;
    zdo.Vars.SetText(text);
  }

  static float ResultDuration => Math.Max(5, Config.Instance.FindSignResultDuration.Value);

  void ShowResult(ServersideQoLZDO zdo, SignState state, string input, IEnumerable<string> lines, float? duration = null)
    => SetText(zdo, state, string.Join("<br>", lines.Prepend($"{state.Prompt}{input}")), duration ?? ResultDuration);

  /// <summary>
  /// Show on the labels of the affected containers what goes in and out
  /// </summary>
  static void ShowMoves(SignState state, IEnumerable<ItemTidying.Move<ServersideQoLZDO>> moves, float duration)
  {
    const int MaxLines = 8;
    foreach (var container in moves
      .SelectMany(static x => (IEnumerable<(ServersideQoLZDO Container, string Name, int Amount)>)[(x.To, x.Key.Name, x.Amount), (x.From, x.Key.Name, -x.Amount)])
      .GroupBy(static x => x.Container))
    {
      var lines = container
        .GroupBy(static x => x.Name, static (k, g) => (Name: k, Amount: g.Sum(static x => x.Amount)))
        .Where(static x => x.Amount is not 0)
        .OrderByDescending(static x => x.Amount > 0)
        .ThenByDescending(static x => Math.Abs(x.Amount))
        .Select(static x => $"<color={(x.Amount > 0 ? InColor : OutColor)}>{(x.Amount > 0 ? "+" : "-")}{Math.Abs(x.Amount)} {Localization.instance.Localize(x.Name)}</color>")
        .ToList();
      if (lines.Count > MaxLines)
        lines = [.. lines.Take(MaxLines - 1), $"{lines.Count - MaxLines + 1} more"];
      Instance<ContainerAndSignProcessor>().ShowTemporaryText(container.Key, state, string.Join("<br>", lines));
    }
    state.HighlightUntil = Timestamp.Now.AddSeconds(duration);
  }

  void OnInput(ServersideQoLZDO zdo, SignState state, string input)
  {
    if (state.Tidy is not null)
    {
      // don't interrupt, restore the text
      SetText(zdo, state, state.LastText!, 1f);
      return;
    }

    var plannedMoves = input.Equals(ConfirmCommand, StringComparison.OrdinalIgnoreCase) ? state.PlannedMoves : null;
    state.PlannedMoves = null;
    ClearHighlights(state);

    if (input.Length is 0)
      SetText(zdo, state, state.Prompt);
    else if (plannedMoves is not null)
    {
      state.Tidy = new(plannedMoves);
      ShowResult(zdo, state, TidyCommand, ["Tidying..."]);
    }
    else if (Config.Instance.FindSignTidy.Value && TryParseTidy(input, out var allAreas, out var filter))
    {
      var moves = PlanTidy(zdo, allAreas, filter);
      if (moves.Count is 0)
        ShowResult(zdo, state, input, ["Nothing to tidy"]);
      else
      {
        ShowResult(zdo, state, input, [
          $"{moves.Sum(static x => x.Amount)} items of {moves.Select(static x => x.Key.Name).Distinct().Count()} kinds, see labels:",
          $"<color={InColor}>+ into {moves.Select(static x => x.To).Distinct().Count()} chests</color>, <color={OutColor}>- out of {moves.Select(static x => x.From).Distinct().Count()}</color>",
          $"Type: {ConfirmCommand}"], TidyConfirmTimeout);
        ShowMoves(state, moves, TidyConfirmTimeout);
        state.PlannedMoves = moves;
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
      .Select(static x => (x.Key, string.Join(", ", x.OrderByDescending(static x => x.Count).Take(3).Select(static x => $"{x.Item} {x.Count}")))));
    state.Pulse = 0;
    state.NextPulse = Timestamp.Now;
    state.HighlightUntil = Timestamp.Now.AddSeconds(Math.Max(3, Config.Instance.FindSignHighlightDuration.Value));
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

  List<ItemTidying.Move<ServersideQoLZDO>> PlanTidy(ServersideQoLZDO sign, bool allAreas, string filter)
  {
    List<(ServersideQoLZDO, IReadOnlyList<ItemDrop.ItemData>)> containers = [];
    foreach (var (container, area) in GetContainersByArea(sign))
    {
      // Range 0 on a container sign means that nothing should be stored there automatically
      if ((allAreas || area == sign)
        && Instance<ContainerRegistryProcessor>().GetState(container) is { AutoStorePickupRange: not 0f } state)
        containers.Add((container, state.GetInventory().Items));
    }
    var moves = ItemTidying.Plan(containers);
    if (filter.Length > 0)
      moves.RemoveAll(x => !Matches(Localization.instance.Localize(x.Key.Name), filter));
    return ItemTidying.Simulate(moves, static x => Instance<ContainerRegistryProcessor>().GetState(x)!.GetInventory().Inventory);
  }

  void ContinueTidy(ServersideQoLZDO zdo, SignState state)
  {
    var tidy = state.Tidy!;
    if (Timestamp.Now < tidy.NextStep)
      return;
    tidy.NextStep = Timestamp.Now.AddSeconds(TidyInterval);

    var registry = Instance<ContainerRegistryProcessor>();
    var waiting = false;
    for (int i = 0; i < tidy.Moves.Count; i++)
    {
      var move = tidy.Moves[i];
      if (!move.From.ZDO.IsValid() || !move.To.ZDO.IsValid() || registry.GetState(move.From) is not { } from || registry.GetState(move.To) is not { } to)
      {
        tidy.Moves.RemoveAt(i--);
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
      tidy.Moves.RemoveAt(i--);
      tidy.Done.Add(move with { Amount = count });
      waiting = true; // the freed space might allow for other moves
    }

    if (waiting && tidy.Moves.Count > 0 && Timestamp.Now < tidy.Deadline)
      return;

    state.Tidy = null;
    foreach (var container in tidy.Done.Select(static x => x.To).Distinct())
      SpawnEffect(container);
    if (tidy.Done.Count > 0)
      ShowMoves(state, tidy.Done, ResultDuration);

    List<string> lines = [$"Moved {tidy.Done.Sum(static x => x.Amount)} items"];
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

  /// <summary>'tidy' for the area of the sign or 'tidyall'/'tidy all' for all areas in range, optionally followed by an item name</summary>
  internal static bool TryParseTidy(string input, out bool allAreas, out string filter)
  {
    var match = __tidyRegex.Match(input);
    allAreas = match.Groups["All"].Success;
    filter = match.Groups["Filter"].Value.Trim();
    return match.Success;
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
