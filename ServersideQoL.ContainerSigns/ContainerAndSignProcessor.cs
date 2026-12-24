extern alias Signs;
using ServersideQoL.Processors;
using ServersideQoL.Utilities;
using System.Text.RegularExpressions;
using UnityEngine;
using static ServersideQoL.ContainerSigns.Config;

namespace ServersideQoL.ContainerSigns;

[Processor(Id)]
[RunAfter<ContainerRegistryProcessor>]
//[RunBefore(Signs::ServersideQoL.Signs.SignProcessor.Id)]
public sealed class ContainerAndSignProcessor : Processor<ContainerAndSignProcessor.PrefabInfo>
{
  public const string Id = "bbbb47b4-3b9f-4d63-8bb2-a6f388ae1180";
  public sealed record PrefabInfo(Container? Container, Sign? Sign) : ProcessorPrefabInfo
  {
    public override bool IsValid => Sign is not null || (Container is not null && PrefabInfo.HasComponent<Piece>() && PrefabInfo.HasComponent<PieceTable>() && !PrefabInfo.HasComponent<ZSyncTransform>());
  }

  readonly Dictionary<ServersideQoLZDO, List<ServersideQoLZDO>> _signsByChests = [];
  readonly Dictionary<ServersideQoLZDO, List<ServersideQoLZDO>> _userSignsByChests = [];
  readonly Dictionary<ServersideQoLZDO, ServersideQoLZDO> _chestsBySigns = [];
  SectorDictionary<HashSet<ServersideQoLZDO>>? _containers;
  Regex? _chestAutoStorePickupRangeRegex;
  Regex? _chestAutoProcessFeedRangeRegex;
  Regex? _chestTameAssistFeedRangeRegex;

  //internal const string LinkEmoji = "🔗";
  //readonly Regex _incineratorTagRegex = new($@"{Regex.Escape(LinkEmoji)}\s*(?<T>\w*)");

  const string ContentListStart = "<i ls></i>";
  const string ContentListEnd = "<i le></i>";
  readonly Regex _contentListRegex = new($@"{ContentListStart}.*?{ContentListEnd}");
  Regex _contentListRegex2 = default!;

  readonly Dictionary<ServersideQoLZDO, uint> _chestDataRevisions = [];

  static readonly ServerVar<bool> __connectToChest = ContainerSignsPlugin.RegisterServerVar<bool>("ConnectToChest");

  internal bool IsConnectedToContainer(ServersideQoLZDO sign) => _chestsBySigns.ContainsKey(sign);

  /// <summary>
  /// Texts temporarily shown on the signs of a chest. They are never stored in the chest itself,
  /// so the regular text can always be restored.
  /// </summary>
  readonly Dictionary<ServersideQoLZDO, (object Owner, string Text)> _temporaryTexts = [];

  IEnumerable<ServersideQoLZDO> GetSigns(ServersideQoLZDO chest)
  {
    foreach (var dict in (IEnumerable<Dictionary<ServersideQoLZDO, List<ServersideQoLZDO>>>)[_signsByChests, _userSignsByChests])
    {
      if (dict.TryGetValue(chest, out var signs))
      {
        foreach (var sign in signs)
          yield return sign;
      }
    }
  }

  internal void ShowTemporaryText(ServersideQoLZDO chest, object owner, string text)
  {
    _temporaryTexts[chest] = (owner, text);
    foreach (var sign in GetSigns(chest))
      sign.Vars.SetText(text);
  }

  internal void RemoveTemporaryTexts(object owner)
  {
    foreach (var chest in _temporaryTexts.Where(x => ReferenceEquals(x.Value.Owner, owner)).Select(static x => x.Key).ToList())
    {
      _temporaryTexts.Remove(chest);
      if (!chest.ZDO.IsValid())
        continue;
      var text = chest.Vars.GetText(Config.Instance.ChestSignsDefaultText.Value);
      foreach (var sign in GetSigns(chest))
      {
        sign.Vars.SetText(text);
        ScheduleReprocessing(sign); // the content might have changed in the meantime
      }
    }
  }

  static string RemoveTags(string text) => Regex.Replace(text, "<[^>]*>", "");

  protected override void Initialize()
  {
    _temporaryTexts.Clear();
    foreach (var zdo in _chestsBySigns.Keys)
    {
      zdo.Destroyed -= OnAutoSignDestroyed;
      TryDestroyObject(zdo);
    }
    _signsByChests.Clear();
    _userSignsByChests.Clear();
    _chestsBySigns.Clear();

    if (Config.Instance.AutoStorePickupRangeSignPrefix is not null)
    {
      Config.Instance.AutoStorePickupRangeSignPrefix.SettingChanged -= OnConfigChanged;
      OnConfigChanged(null, null);
      Config.Instance.AutoStorePickupRangeSignPrefix.SettingChanged += OnConfigChanged;

      void OnConfigChanged(object? sender, EventArgs? e)
      {
        var str = Config.Instance.AutoStorePickupRangeSignPrefix?.Value ?? "";
        var str2 = str.Replace("\uFE0F", ""); // strip variation selector;
        _chestAutoStorePickupRangeRegex = str == str2 ?
          new($@"{Regex.Escape(str)}(?<R>\d+)") :
          new($@"(?:{Regex.Escape(str)}|{Regex.Escape(str2)})(?<R>\d+)");
      }
    }

    if (Config.Instance.AutoProcessFeedFromContainersRangeSignPrefix is not null)
    {
      Config.Instance.AutoProcessFeedFromContainersRangeSignPrefix.SettingChanged -= OnConfigChanged;
      OnConfigChanged(null, null);
      Config.Instance.AutoProcessFeedFromContainersRangeSignPrefix.SettingChanged += OnConfigChanged;

      void OnConfigChanged(object? sender, EventArgs? e)
      {
        var str = Config.Instance.AutoProcessFeedFromContainersRangeSignPrefix?.Value ?? "";
        var str2 = str.Replace("\uFE0F", ""); // strip variation selector;
        _chestAutoProcessFeedRangeRegex = str == str2 ?
          new($@"{Regex.Escape(str)}(?<R>\d+)") :
          new($@"(?:{Regex.Escape(str)}|{Regex.Escape(str2)})(?<R>\d+)");
      }
    }

    if (Config.Instance.TameAssistFeedFromContainersRangeSignPrefix is not null)
    {
      Config.Instance.TameAssistFeedFromContainersRangeSignPrefix.SettingChanged -= OnConfigChanged;
      OnConfigChanged(null, null);
      Config.Instance.TameAssistFeedFromContainersRangeSignPrefix.SettingChanged += OnConfigChanged;

      void OnConfigChanged(object? sender, EventArgs? e)
      {
        var str = Config.Instance.TameAssistFeedFromContainersRangeSignPrefix?.Value ?? "";
        var str2 = str.Replace("\uFE0F", ""); // strip variation selector;
        _chestTameAssistFeedRangeRegex = str == str2 ?
          new($@"{Regex.Escape(str)}(?<R>\d+)") :
          new($@"(?:{Regex.Escape(str)}|{Regex.Escape(str2)})(?<R>\d+)");
      }
    }

    // Always accept the default placeholder, so existing signs keep working if it is changed
    _contentListRegex2 = new(string.Join("|", ((IEnumerable<string>)[Config.Instance.ChestSignsContentListPlaceholder.Value, Config.DefaultPlaceholderString])
      .Where(static x => !string.IsNullOrEmpty(x)).Distinct().Select(Regex.Escape)));
    _chestDataRevisions.Clear();
    Instance<ContainerRegistryProcessor>().ContainerChanged -= OnContainerChanged;
    Instance<ContainerRegistryProcessor>().ContainerChanged += OnContainerChanged;

    _containers = null;
    if (!string.IsNullOrWhiteSpace(Config.Instance.SignConnectText.Value))
      _containers = new(ZoneSystem.c_ZoneSizeHalf);
  }

  protected override bool ClaimExclusive(ServersideQoLZDO zdo) => false; // let other processor process the signs

  protected override ProcessResult Process(ServersideQoLZDO zdo, IReadOnlyList<Peer> peers, PrefabInfo prefabInfo)
  {
    if (prefabInfo.Container is not null)
    {
      var result = ProcessResult.UnregisterProcessor;
      if (_containers is not null)
      {
        _containers.TryAdd(zdo);
        result |= ProcessResult.ReregisterOnRecreated;
      }

      var cfg = Config.Instance;
      var signOptions = cfg.GetSignOptions(zdo.ZDO.GetPrefab());
      if (signOptions is SignOptions.None || !cfg.Advanced.Value.ChestSignOffsets.TryGetValue(zdo.ZDO.GetPrefab(), out var signOffset) /*|| zdo.Vars.GetCreator() == default*/)
        return result;

      if (!_signsByChests.ContainsKey(zdo) && (!Config.Instance.ManuallyConnectedSignsReplaceAutoSigns.Value || !_userSignsByChests.TryGetValue(zdo, out var userSigns) || userSigns.Count is 0))
      {
        if (zdo.Vars.GetText(null!) is not { } text)
        {
          if (!zdo.IsOwnerOrUnassigned())
            return ScheduleReprocessing(Instance<ContainerRegistryProcessor>().RequestOwnership(zdo, default));
          zdo.Vars.SetText(text = cfg.ChestSignsDefaultText.Value);
        }
        var p = zdo.ZDO.GetPosition();
        var r = zdo.ZDO.GetRotation();
        var rot = r.eulerAngles.y + 90;
        var signs = new List<ServersideQoLZDO>();
        p.y += signOffset.VerticalOffset;
        if (signOptions.HasFlag(SignOptions.Left))
          signs.Add(PlacePiece(p + r * Vector3.right * signOffset.Left, Prefabs.Sign, rot));
        if (signOptions.HasFlag(SignOptions.Right))
          signs.Add(PlacePiece(p + r * Vector3.left * signOffset.Right, Prefabs.Sign, rot + 180));
        if (signOptions.HasFlag(SignOptions.Front))
          signs.Add(PlacePiece(p + r * Vector3.forward * signOffset.Front, Prefabs.Sign, rot + 270));
        if (signOptions.HasFlag(SignOptions.Back))
          signs.Add(PlacePiece(p + r * Vector3.back * signOffset.Back, Prefabs.Sign, rot + 90));
        p = zdo.ZDO.GetPosition();
        p.y += signOffset.Top;
        if (signOptions.HasFlag(SignOptions.TopLongitudinal))
          signs.Add(PlacePiece(p, Prefabs.Sign, Quaternion.Euler(-90, rot - 90, 0)));
        if (signOptions.HasFlag(SignOptions.TopLateral))
          signs.Add(PlacePiece(p, Prefabs.Sign, Quaternion.Euler(-90, rot, 0)));
        _signsByChests.Add(zdo, signs);
        foreach (var sign in signs)
        {
          _chestsBySigns.Add(sign, zdo);
          sign.Vars.SetText(text);
          sign.Fields<WearNTear>().Set(static () => x => x.m_supports, false);
          //sign.Fields<Piece>().Set(static () => x => x.m_canBeRemoved, true);
          //sign.Destroyed += _ => RPC.Remove(zdo);
          sign.Destroyed += OnAutoSignDestroyed;
        }
        zdo.Destroyed -= OnChestDestroyed;
        zdo.Destroyed += OnChestDestroyed;
        zdo.Recreated -= OnChestRecreated;
        zdo.Recreated += OnChestRecreated;
      }

      return result;
    }
    else if (prefabInfo.Sign is not null)
    {
      string? text = null;
      string? newText = null;
      if (!_chestsBySigns.TryGetValue(zdo, out var chest))
      {
        if (_containers is null)
          return ProcessResult.UnregisterProcessor;

        text ??= zdo.Vars.GetText();
        newText ??= text;

        if (!__connectToChest.Get(zdo) && text.RemoveRichTextTags() != Config.Instance.SignConnectText.Value)
          return default;

        chest = null;
        var minDistSqr = float.PositiveInfinity;
        foreach (var containers in _containers.EnumerateAdjacent(zdo.ZDO.GetPosition()))
        {
          foreach (var containerZdo in containers)
          {
            var distSqr = Utils.DistanceSqr(zdo.ZDO.GetPosition(), containerZdo.ZDO.GetPosition());
            if (distSqr >= minDistSqr)
              continue;
            minDistSqr = distSqr;
            chest = containerZdo;
          }
        }

        if (chest is null)
          return default;

        __connectToChest.Set(zdo, true);

        if (chest.Vars.GetText(null!) is { } containerText)
          newText = containerText;
        else
        {
          if (!chest.IsOwnerOrUnassigned())
            return ScheduleReprocessing(Instance<ContainerRegistryProcessor>().RequestOwnership(chest, default));
          chest.Vars.SetText(newText = Config.Instance.ChestSignsDefaultText.Value);
        }
        _chestsBySigns.Add(zdo, chest);
        if (!_userSignsByChests.TryGetValue(chest, out var list))
        {
          _userSignsByChests.Add(chest, list = []);
          chest.Destroyed -= OnChestDestroyed;
          chest.Destroyed += OnChestDestroyed;
          chest.Recreated -= OnChestRecreated;
          chest.Recreated += OnChestRecreated;
        }
        list.Add(zdo);
        zdo.Destroyed += zdo =>
        {
          list.Remove(zdo);
          if (_chestsBySigns.Remove(zdo, out var chest) && Config.Instance.ManuallyConnectedSignsReplaceAutoSigns.Value && list.Count is 0)
          {
            chest.ReregisterAll();
            ScheduleReprocessing(chest);
          }
        };

        if (Config.Instance.ManuallyConnectedSignsReplaceAutoSigns.Value && _signsByChests.Remove(chest, out var signs))
          DestroyAutoSigns(signs);
      }

      text ??= zdo.Vars.GetText();
      newText ??= text;

      if (_temporaryTexts.TryGetValue(chest, out var temporary))
      {
        // Edits are discarded, as they would be based on the temporary text. Other mods may add tags.
        if (RemoveTags(text) != RemoveTags(temporary.Text))
          zdo.Vars.SetText(temporary.Text);
        return default;
      }

      ContainerState? containerState = null;
      if (_chestAutoStorePickupRangeRegex is not null && Config.Instance is { AutoStorePickup: true, AutoStorePickupMaxRange: { } autoPickupMaxRange, AutoStorePickupRangeSignPrefix.Value: { } autoPickupPrefix })
      {
        containerState ??= Instance<ContainerRegistryProcessor>().GetState(chest)!;
        containerState.AutoStorePickupRange = null;
        newText = _chestAutoStorePickupRangeRegex.Replace(newText, match =>
        {
          var result = match.Value;
          var range = int.Parse(match.Groups["R"].Value);
          if (range > autoPickupMaxRange)
          {
            range = autoPickupMaxRange;
            result = Invariant($"{autoPickupPrefix}{range}");
          }
          containerState.AutoStorePickupRange = range;
          return result;
        });
      }
      if (_chestAutoProcessFeedRangeRegex is not null && Config.Instance is { AutoProcessFeedFromContainers: true, AutoProcessFeedFromContainersMaxRange: { } autoProcessMaxRange, AutoProcessFeedFromContainersRangeSignPrefix.Value: { } autoProcessPrefix })
      {
        containerState ??= Instance<ContainerRegistryProcessor>().GetState(chest)!;
        containerState.AutoProcessFeedRange = null;
        newText = _chestAutoProcessFeedRangeRegex.Replace(newText, match =>
        {
          var result = match.Value;
          var range = int.Parse(match.Groups["R"].Value);
          if (range > autoProcessMaxRange)
          {
            range = autoProcessMaxRange;
            result = Invariant($"{autoProcessPrefix}{range}");
          }
          containerState.AutoProcessFeedRange = range;
          return result;
        });
      }
      if (_chestTameAssistFeedRangeRegex is not null && Config.Instance is { TameAssistFeedFromContainers: true, TameAssistFeedFromContainersMaxRange: { } tameFeedMaxRange, TameAssistFeedFromContainersRangeSignPrefix.Value: { } tameFeedPrefix })
      {
        containerState ??= Instance<ContainerRegistryProcessor>().GetState(chest)!;
        containerState.TameAssistFeedRange = null;
        newText = _chestTameAssistFeedRangeRegex.Replace(newText, match =>
        {
          var result = match.Value;
          var range = int.Parse(match.Groups["R"].Value);
          if (range > tameFeedMaxRange)
          {
            range = tameFeedMaxRange;
            result = Invariant($"{tameFeedPrefix}{range}");
          }
          containerState.TameAssistFeedRange = range;
          return result;
        });
      }

      var found = false;
      string EvaluateMatch(Match match)
      {
        found = true;
        if (Config.Instance.ChestSignsContentListMaxCount.Value <= 0)
          return Config.Instance.ChestSignsContentListPlaceholder.Value;

        containerState ??= Instance<ContainerRegistryProcessor>().GetState(chest)!;
        if (containerState.GetInventory() is not { Items.Count: > 0 } inventory)
          return Config.Instance.ChestSignsContentListPlaceholder.Value;

        var list = inventory.Items
            .GroupBy(static x => x.m_shared.m_name, static (k, g) => (Name: Localization.instance.Localize(k), Count: g.Sum(static x => x.m_stack)))
            .OrderByDescending(static x => x.Count)
            .ToList();

        var items = list.AsEnumerable();
        if (list.Count > Config.Instance.ChestSignsContentListMaxCount.Value)
        {
          items = list
            .Take(Config.Instance.ChestSignsContentListMaxCount.Value - 1)
            .Append((Config.Instance.ChestSignsContentListNameRest.Value, list.Skip(Config.Instance.ChestSignsContentListMaxCount.Value - 1).Sum(static x => x.Count)));
        }

        var hiddenKinds = list.Count - Config.Instance.ChestSignsContentListMaxCount.Value + 1;
        var listStr = string.Join(Config.Instance.ChestSignsContentListSeparator.Value, items
            .Select((x, i) => hiddenKinds > 1 && i == Config.Instance.ChestSignsContentListMaxCount.Value - 1 && x.Name.Contains("{0}") ?
              x.Name.Replace("{0}", Invariant($"{hiddenKinds}")) :
              string.Format(Config.Instance.ChestSignsContentListEntryFormat.Value, x.Name, x.Count)));

        if (Config.Instance.ChestSignsGroupTitles.Value)
        {
          // A title written by a player takes precedence (only the layout is applied) and a single kind of item needs no title
          var title = HasCustomText(newText) ? "" : list.Count < 2 ? null :
            ItemGrouping.GetTitle([.. inventory.Items.Select(Config.Instance.GetItemGroup)], Config.Instance.ChestSignsMixedTitle.Value);
          if (title is not null)
            listStr = string.Format(Config.Instance.ChestSignsTitleFormat.Value, title, listStr);
        }

        return $"{ContentListStart}{listStr}{ContentListEnd}";
      }

      newText = _contentListRegex.Replace(newText, EvaluateMatch, 1);
      if (!found)
        newText = _contentListRegex2.Replace(newText, EvaluateMatch, 1);

      if (newText != text)
        zdo.Vars.SetText(text = newText);

      if (text != chest.Vars.GetText())
      {
        if (!chest.IsOwnerOrUnassigned())
          return ScheduleReprocessing(Instance<ContainerRegistryProcessor>().RequestOwnership(chest, default));

        chest.Vars.SetText(text);
      }

      return default;
    }
    else
    {
      Logger.DevLog($"Unexpected ZDO ({prefabInfo.PrefabInfo.PrefabName})");
      return ProcessResult.UnregisterProcessor;
    }
  }

  /// <summary>
  /// True if the text contains anything besides the content list and range settings
  /// </summary>
  bool HasCustomText(string text)
  {
    text = _contentListRegex.Replace(text, "");
    text = _contentListRegex2.Replace(text, "");
    foreach (var regex in (IEnumerable<Regex?>)[_chestAutoStorePickupRangeRegex, _chestAutoProcessFeedRangeRegex, _chestTameAssistFeedRangeRegex])
      text = regex?.Replace(text, "") ?? text;
    return !string.IsNullOrWhiteSpace(RemoveTags(text));
  }

  void OnChestDestroyed(ServersideQoLZDO zdo)
  {
    _temporaryTexts.Remove(zdo);
    if (_signsByChests.Remove(zdo, out var signs))
      DestroyAutoSigns(signs);
    if (_userSignsByChests.Remove(zdo, out signs))
    {
      foreach (var sign in signs)
        __connectToChest.Remove(sign);
    }
  }

  void OnChestRecreated(ServersideQoLZDO oldChest, ServersideQoLZDO newChest)
  {
    if (_signsByChests.Remove(oldChest, out var signs))
    {
      _signsByChests[newChest] = signs;
      foreach (var sign in signs)
        _chestsBySigns[sign] = newChest;
    }
    if (_userSignsByChests.Remove(oldChest, out signs))
    {
      _userSignsByChests[newChest] = signs;
      foreach (var sign in signs)
        _chestsBySigns[sign] = newChest;
    }
  }

  void OnAutoSignDestroyed(ServersideQoLZDO sign)
  {
    if (!_chestsBySigns.Remove(sign, out var chest) || !_signsByChests.TryGetValue(chest, out var signs))
      return;
    signs.Remove(sign);
    if (signs.Count is 0)
      _signsByChests.Remove(chest);
  }

  void DestroyAutoSigns(List<ServersideQoLZDO> signs)
  {
    foreach (var sign in signs)
    {
      sign.Destroyed -= OnAutoSignDestroyed;
      _chestsBySigns.Remove(sign);
      TryDestroyObject(sign);
    }
  }

  void OnContainerChanged(ServersideQoLZDO zdo, ContainerState state)
  {
    if (!_signsByChests.TryGetValue(zdo, out var signs) && !_userSignsByChests.TryGetValue(zdo, out signs))
      return;

    var dataRevision = zdo.ZDO.DataRevision;
    if (!_chestDataRevisions.TryGetValue(zdo, out var lastRevision))
    {
      _chestDataRevisions.Add(zdo, dataRevision);
      zdo.Destroyed += x => _chestDataRevisions.Remove(x);
    }
    else if (lastRevision != dataRevision)
      _chestDataRevisions[zdo] = dataRevision;
    else
      return;

    if (_temporaryTexts.ContainsKey(zdo))
      return; // updated once the temporary text is removed

    var text = zdo.Vars.GetText();
    foreach (var sign in signs)
    {
      sign.Vars.SetText(text);
      ScheduleReprocessing(sign);
    }
  }
}
