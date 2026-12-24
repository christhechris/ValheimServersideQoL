using ServersideQoL.Processors;
using ServersideQoL.Utilities;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ServersideQoL.AutoPortalHub;

[Processor("84c672f5-9701-4aa0-a27e-1c79a341dd4d")]
[DependsOn<PlayerRegistryProcessor>]
public sealed class PortalHubProcessor : Processor<PortalHubProcessor.PrefabInfo>
{
  public sealed record PrefabInfo(TeleportWorld? TeleportWorld, Sign? Sign, Player? Player) : ProcessorPrefabInfo;

  readonly Dictionary<ServersideQoLZDO, PortalState> _knownPortals = [];
  readonly Dictionary<ServersideQoLZDO, PlayerState> _playerStates = [];
  readonly IReadOnlyList<int> _torchPrefabs = [Prefabs.StandingIronTorch, Prefabs.StandingIronTorchBlue, Prefabs.StandingIronTorchGreen];
  static readonly int __itemStandPrefab = "itemstand".GetStableHashCode();
  bool _hubEnabled;
  float _hubRadius;
  float _hubChebyshevDistance;
  bool _updateHub;
  int _lastHubWidth;
  string? _lastBaysKey;
  Config.HubLayout _layout;
  Config.HubLighting _lighting;
  Config.HubDecorations _decorations;
  readonly Dictionary<ServersideQoLZDO, string> _bayLabels = [];
  /// <summary>Prefabs of the themed lights currently placed in the bays</summary>
  readonly HashSet<int> _placedLights = [];
  readonly HashSet<int> _placedDecorations = [];
  Regex? _includeRegex;
  Regex? _excludeRegex;

  bool _autoTag;

  readonly Vector3 _offset = new Func<Vector3>(static () =>
  {
    var pos = new Vector3(WorldGenerator.waterEdge + 5 * ZoneSystem.c_ZoneSize, 0, 0);
    while (!Character.InInterior(pos))
      pos.y += 1000;
    return pos;
  }).Invoke();

  static readonly ServerVar<int> __portalHubIdVar = AutoPortalHubPlugin.RegisterServerVar<int>("PortalHubId");

  protected override void Initialize()
  {
    var changed = _hubEnabled != Config.Instance.Enabled.Value;
    _hubEnabled = Config.Instance.Enabled.Value;
    _layout = Config.Instance.Layout.Value;
    if (_lighting != Config.Instance.Lighting.Value || _decorations != Config.Instance.Decorations.Value)
    {
      _lighting = Config.Instance.Lighting.Value;
      _decorations = Config.Instance.Decorations.Value;
      _lastHubWidth = 0;
      _lastBaysKey = null;
    }
    // The states of the known portals are recreated below, so the hub portals have to be recreated, too
    _updateHub = _hubEnabled && !changed;
    Config.Instance.Advanced.ValueChanged -= OnAdvancedConfigChanged;
    Config.Instance.Advanced.ValueChanged += OnAdvancedConfigChanged;
    _autoTag = _hubEnabled && Config.Instance.AutoNameNewPortals.Value;

    _knownPortals.Clear();
    if (_hubEnabled)
    {
      var filter = Config.Instance.Include.Value.Trim();
      _includeRegex = string.IsNullOrEmpty(filter.Trim(['*'])) ? null : new(ConvertToRegexPattern(filter));
      filter = Config.Instance.Exclude.Value.Trim();
      _excludeRegex = string.IsNullOrEmpty(filter) ? null : new(ConvertToRegexPattern(filter));

      foreach (var zdo in ZDOMan.instance.GetPortals().Values.SelectMany(static x => x.Select(static x => x.ServersideQoLZDO)))
      {
        string? tag = null;
        if (!zdo.IsModCreator() && CheckFilter(tag = zdo.Vars.GetTag()))
        {
          _knownPortals.Add(zdo, new() { Tag = tag, HubId = __portalHubIdVar.Get(zdo), Position = zdo.ZDO.GetPosition(), AllowAllItems = zdo.Fields<TeleportWorld>().GetBool(static () => x => x.m_allowAllItems) });
          zdo.Destroyed += OnKnownPortalDestroyed;
        }
      }
      var hubIds = _knownPortals.Values.Where(static x => !x.AllowAllItems).Select(static x => x.HubId).ToHashSet();
      var hubIdsAllItems = _knownPortals.Values.Where(static x => x.AllowAllItems).Select(static x => x.HubId).ToHashSet();
      int id = 0;
      foreach (var (zdo, state) in _knownPortals.Where(static x => x.Value.HubId is 0).OrderBy(static x => x.Value.Tag))
      {
        var ids = state.AllowAllItems ? hubIdsAllItems : hubIds;
        while (!ids.Add(++id)) ;
        __portalHubIdVar.Set(zdo, state.HubId = id);
      }
    }

    if (changed || !_hubEnabled)
      UpdatePortalHub();
  }

  void OnAdvancedConfigChanged(Config.YamlConfigEntry<Config.AdvancedConfig> entry)
  {
    _lastBaysKey = null;
    RequestReinitialization();
  }

  protected override void PreProcess(PeersEnumerable peers)
  {
    if (!_updateHub)
      return;

    foreach (var peer in peers)
    {
      if (InHubArea(peer.RefPos))
        return;
    }

    _updateHub = false;
    UpdatePortalHub();
    Game.instance.ConnectPortals();
  }

  protected override ProcessResult Process(ServersideQoLZDO zdo, IReadOnlyList<Peer> peers, PrefabInfo prefabInfo)
  {
    if (!_hubEnabled)
      return ProcessResult.UnregisterProcessor;

    if (prefabInfo.Player is not null)
    {
      const float WaterEdgeSqr = WorldGenerator.waterEdge * WorldGenerator.waterEdge;
      var pos = zdo.ZDO.GetPosition();
      if (pos.sqrMagnitude < WaterEdgeSqr)
      {
        if (!_playerStates.TryGetValue(zdo, out var state))
        {
          _playerStates.Add(zdo, state = new());
          zdo.Destroyed += zdo => _playerStates.Remove(zdo);
        }
        state.LastPosition = pos;
        state.LastRoration = zdo.ZDO.GetRotation();
        state.SaveCounter = 0;
      }
      else if (pos.y < _offset.y - 20 && InHubArea(pos) && _playerStates.TryGetValue(zdo, out var state))
      {
        if (++state.SaveCounter <= 3)
          zdo.RPC.Player.TeleportTo(_offset with { y = _offset.y + 2 }, zdo.ZDO.GetRotation(), false);
        else
          zdo.RPC.Player.TeleportTo(state.LastPosition, state.LastRoration, true);
      }
      return default;
    }
    else if (prefabInfo.Sign is not null && PlacedObjects.Contains(zdo))
    {
      if (_bayLabels.TryGetValue(zdo, out var label))
      {
        if (zdo.Vars.GetText() != label)
          zdo.Vars.SetText(label);
        return default;
      }

      var (portal, state) = _knownPortals.FirstOrDefault(x => x.Value.HubSign == zdo);
      if (state is not null && zdo.Vars.GetText().RemoveRichTextTags() is { } tag && state.Tag != tag)
      {
        state.Tag = tag;
        portal.Vars.SetTag(tag);
        ZDOMan.instance.SetDirtyPortals();
        ZDOMan.instance.ForceSendZDO(portal.ZDO.m_uid);
        state.HubPortal?.Vars.SetTag(tag);
        state.HubSign?.Vars.SetText($"<color=white>{tag}");
        _updateHub = true;
      }
      return default;
    }
    else if (prefabInfo.TeleportWorld is null)
    {
      return ProcessResult.UnregisterProcessor;
    }
    else if (PlacedObjects.Contains(zdo))
    {
      var (portal, state) = _knownPortals.FirstOrDefault(x => x.Value.HubPortal == zdo);
      if (state is not null && zdo.Vars.GetTag() is { } tag && state.Tag != tag)
      {
        state.Tag = tag;
        portal.Vars.SetTag(tag);
        ZDOMan.instance.SetDirtyPortals();
        ZDOMan.instance.ForceSendZDO(portal.ZDO.m_uid);
        state.HubSign?.Vars.SetText($"<color=white>{tag}");
        _updateHub = true;
      }
      return default;
    }
    else if (zdo.IsModCreator())
    {
      return ProcessResult.UnregisterProcessor;
    }
    else
    {
      var tag = zdo.Vars.GetTag();
      _knownPortals.TryGetValue(zdo, out var state);

      if (_autoTag && state is null && string.IsNullOrEmpty(tag))
      {
        var biome = GetBiome(zdo.ZDO.GetPosition());
        var biomeText = Localization.instance.Localize($"$biome_{biome.ToString().ToLowerInvariant()}");
        var knownTags = ZDOMan.instance.GetPortals().Values.SelectMany(static x => x).Select(static x => x.ServersideQoLZDO.Vars.GetTag()).ToHashSet();
        foreach (var i in Enumerable.Range(1, 1000))
        {
          var newTag = string.Format(Config.Instance.AutoNameNewPortalsFormat.Value, biomeText, i);
          if (!knownTags.Contains(newTag))
          {
            zdo.Vars.SetTag(tag = newTag);
            break;
          }
        }
      }

      if (!CheckFilter(tag))
      {
        if (_knownPortals.Remove(zdo))
          _updateHub = true;
        zdo.Destroyed -= OnKnownPortalDestroyed;
      }
      else if (state?.Tag != tag)
      {
        if (state is not null)
          state.Tag = tag;
        else
        {
          _knownPortals.Add(zdo, state = new() { Tag = tag, HubId = __portalHubIdVar.Get(zdo), Position = zdo.ZDO.GetPosition(), AllowAllItems = zdo.Fields<TeleportWorld>().GetBool(static () => x => x.m_allowAllItems) });
          zdo.Destroyed += OnKnownPortalDestroyed;

          if (state.HubId is 0)
          {
            var hubIds = _knownPortals.Values.Where(x => x.AllowAllItems == state.AllowAllItems).Select(static x => x.HubId).ToHashSet();
            int id = 0;
            while (!hubIds.Add(++id)) ;
            __portalHubIdVar.Set(zdo, state.HubId = id);
          }
        }
        _updateHub = true;
      }
      return default;
    }
  }

  void OnKnownPortalDestroyed(ServersideQoLZDO zdo)
  {
    if (_knownPortals.Remove(zdo) && _hubEnabled)
      _updateHub = true;
  }

  bool CheckFilter(string tag)
  {
    if ((_includeRegex ?? _excludeRegex) is null)
      return true;

    return _includeRegex?.IsMatch(tag) is not false && _excludeRegex?.IsMatch(tag) is not true;
  }

  bool InHubArea(Vector3 pos) => Utils.ChebyshevDistance(_offset with { y = 0 }, pos with { y = 0 }) < _hubChebyshevDistance;

  void UpdatePortalHub()
  {
    _bayLabels.Clear();
    IReadOnlyList<PortalState> states = [];
    if (_hubEnabled && _knownPortals.Count > 0)
    {
      states = [.. _knownPortals.Values
                .GroupBy(static x => x.Tag)
                .Where(static x => x.Count() % 2 is not 0)
                .Select(static x => x.First())
                //.Concat(Config.General.InWorldConfigRoom.Value ? [new PortalState() { Tag = InGameConfigProcessor.PortalHubTag, HubId = 0, AllowAllItems = true }] : [])
                .OrderBy(static x => x.Tag)];
    }

    if (states.Count is 0)
    {
      foreach (var zdo in PlacedObjects)
        zdo.Destroy();
      PlacedObjects.Clear();
      _lastHubWidth = 0;
      _lastBaysKey = null;
      _hubChebyshevDistance = Mathf.Max(ZoneSystem.c_ZoneSize, 2 * _lastHubWidth * 4);
      return;
    }

    if (_layout is Config.HubLayout.BiomeBays)
    {
      UpdateBiomeBays(states);
      return;
    }
    _lastBaysKey = null;

    // 4*(width-1) = count -> width = count/4 + 1
    var width = Math.Max(3, Mathf.CeilToInt(states.Count / 4f + 1));
    _hubRadius = (width + 1) * 4f * Mathf.Sqrt(2);

    var updatePortalsOnly = width == _lastHubWidth;
    _lastHubWidth = width;
    _hubChebyshevDistance = Mathf.Max(ZoneSystem.c_ZoneSize, 2 * _lastHubWidth * 4);
    if (updatePortalsOnly)
    {
      var portals = PlacedObjects
          .Where(x => x.ZDO.GetPrefab() == Prefabs.PortalWood || x.ZDO.GetPrefab() == Prefabs.Portal || x.ZDO.GetPrefab() == Prefabs.Sign || _torchPrefabs.Contains(x.ZDO.GetPrefab()))
          .ToList();
      foreach (var zdo in portals)
        DestroyObject(zdo);
    }
    else
    {
      foreach (var zdo in PlacedObjects)
        zdo.Destroy();
      PlacedObjects.Clear();

      //PlacePiece(_offset with { y = _offset.y - 2 }, Prefabs.DvergerGuardstone, 0)
      //    .Fields<PrivateArea>(true).Set(static () => x => x.m_radius, _hubRadius);

      for (int i = 0; i < width; i++)
      {
        var x = (i - width / 2f) * 4;
        for (int k = 0; k < width; k++)
        {
          var z = (k - width / 2f) * 4;

          var pos = _offset;
          pos.x += x;
          pos.z += z;

          PlacePiece(pos, Prefabs.GraustenFloor4x4, 0f);
          pos.y += 6.5f;
          PlacePiece(pos, Prefabs.GraustenFloor4x4, 0f);
          pos.y -= 2f;
          if (HasBrazier(i, k) && i != 0 && i != width - 1 && k != 0 && k != width - 1)
          {
            PlacePiece(pos, Prefabs.HangingBrazier, 0f).Fields<Fireplace>()
              .Set(static () => x => x.m_disableCoverCheck, true)
              .Set(static () => x => x.m_infiniteFuel, true);
          }
          pos.y -= 4.5f;
        }
      }
    }

    var statesEnumerator = states.GetEnumerator();
    for (int k = 0; k < width; k++)
      PlacePortalAndWalls(0, k, width, updatePortalsOnly, statesEnumerator, (_, k) => k < width - 1);
    for (int i = 0; i < width; i++)
      PlacePortalAndWalls(i, width - 1, width, updatePortalsOnly, statesEnumerator, (i, _) => i < width - 1);
    for (int k = width - 1; k >= 0; k--)
      PlacePortalAndWalls(width - 1, k, width, updatePortalsOnly, statesEnumerator, (_, k) => k > 0);
    for (int i = width - 1; i >= 0; i--)
      PlacePortalAndWalls(i, 0, width, updatePortalsOnly, statesEnumerator, (i, _) => i > 0);

    if (statesEnumerator.MoveNext())
      throw new Exception("Algorithm failed to place all portals");
  }

  bool HasBrazier(int i, int k) => _lighting switch
  {
    Config.HubLighting.Braziers => i % 2 == k % 2,
    Config.HubLighting.None => false,
    _ => i % 3 is 1 && k % 3 is 1
  };

  void PlaceLight(Vector3 pos, int prefab, float rot)
  {
    var light = PlacePiece(pos, prefab, rot);
    if (ZNetScene.instance.GetPrefab(prefab).GetComponent<Fireplace>() is null)
      return;
    light.Fields<Fireplace>()
      .Set(static () => x => x.m_disableCoverCheck, true)
      .Set(static () => x => x.m_infiniteFuel, true);
  }

  void UpdateBiomeBays(IReadOnlyList<PortalState> states)
  {
    _lastHubWidth = 0;

    var cfg = Config.Instance.Advanced.Value.BiomeBays;
    var mainFilters = Config.Instance.MainPortals.Value
      .Split([','], StringSplitOptions.RemoveEmptyEntries)
      .Select(static x => x.Trim())
      .Where(static x => x.Length > 0)
      .Select(static x => new Regex(ConvertToRegexPattern(x)))
      .ToList();
    var mainPortals = states.Where(x => mainFilters.Any(y => y.IsMatch(x.Tag))).Take(BiomeBaysLayout.MaxMainPortals).ToList();
    var bays = GetBays([.. states.Except(mainPortals)], cfg);
    var layout = new BiomeBaysLayout([.. bays.Select(static x => x.Portals.Count)], mainPortals.Count);
    _hubChebyshevDistance = Mathf.Max(ZoneSystem.c_ZoneSize, 2 * layout.Extent);

    // The rooms only depend on the order and depth of the bays
    var key = string.Join("|", bays.Select(static x => $"{x.Name}:{BiomeBaysLayout.GetDepth(x.Portals.Count)}").Prepend($"{mainPortals.Count}"));
    if (key == _lastBaysKey && !_placedLights.Contains(Prefabs.HangingBrazier))
    {
      var objects = PlacedObjects
          .Where(x => x.ZDO.GetPrefab() is var prefab && (prefab == Prefabs.PortalWood || prefab == Prefabs.Portal || prefab == Prefabs.Sign || prefab == __itemStandPrefab || _torchPrefabs.Contains(prefab) || _placedLights.Contains(prefab) || _placedDecorations.Contains(prefab)))
          .ToList();
      foreach (var zdo in objects)
        DestroyObject(zdo);
    }
    else
    {
      _lastBaysKey = key;
      foreach (var zdo in PlacedObjects)
        zdo.Destroy();
      PlacedObjects.Clear();

      foreach (var pos in layout.Floors)
        PlacePiece(_offset + pos, Prefabs.GraustenFloor4x4, 0f);
      foreach (var wall in layout.Walls)
        PlacePiece(_offset + wall.Position, Prefabs.GraustenWall4x2, wall.Rotation);
      if (_lighting is not Config.HubLighting.None)
      {
        for (int i = 0; i < layout.HallBraziers.Count; i++)
        {
          if (_lighting is Config.HubLighting.Braziers || i % 2 is 0)
            PlaceLight(_offset + layout.HallBraziers[i], Prefabs.HangingBrazier, 0f);
        }
      }
      if (_lighting is Config.HubLighting.Braziers)
      {
        foreach (var pos in layout.BayBraziers)
          PlaceLight(_offset + pos, Prefabs.HangingBrazier, 0f);
      }
    }

    var mainBays = layout.MainBays.Select((x, i) => (
      Bay: new BayContent(cfg.MainBay.Name, cfg.MainBay, [.. mainPortals.Skip(layout.MainBays.Take(i).Sum(static x => x.Portals.Count)).Take(x.Portals.Count)]),
      Layout: x));
    _placedLights.Clear();
    _placedDecorations.Clear();
    foreach (var (bay, bayLayout) in bays.Zip(layout.Bays, static (x, y) => (x, y)).Concat(mainBays))
    {
      PlaceLabel(bay.Name, bay.Theme.Color, bayLayout.Label, cfg);

      if (_lighting is Config.HubLighting.BiomeThemed && GetPiece(bay.Theme.Light) is not 0 and var light)
      {
        _placedLights.Add(light);
        foreach (var slot in bayLayout.Lights)
          PlaceLight(_offset + slot.Position with { y = bay.Theme.LightHeight }, light, slot.Rotation);
      }

      PlaceDecorations(bay.Theme, bayLayout);

      var item = GetDisplayItem(bay.Theme.Item);
      foreach (var stand in bayLayout.LabelItems)
        PlaceItemStand(_offset + stand.Position, stand.Rotation, item);

      foreach (var (state, slot) in bay.Portals.Zip(bayLayout.Portals, static (x, y) => (x, y)))
      {
        const float SignDistance = 0.25f;
        var pos = _offset + slot.Position;
        PlacePortal(state, pos, slot.Rotation, SignDistance);
        if (cfg.ItemVerticalOffset > 0)
        {
          pos -= Quaternion.Euler(0, slot.Rotation, 0) * Vector3.forward * SignDistance;
          pos.y += cfg.ItemVerticalOffset;
          PlaceItemStand(pos, slot.Rotation, item);
        }
      }
    }
  }

  /// <summary>
  /// The text area of a sign is only wide enough for a few large letters and wraps longer text.
  /// The label is therefore spread over multiple signs next to each other, using a fixed width for each letter to align them.
  /// </summary>
  void PlaceLabel(string text, string color, BiomeBaysLayout.Placement placement, Config.BiomeBaysConfig cfg)
  {
    // Size of one unit of the text of a sign in meters
    const float TextScale = 0.05f;
    // Width of the text area of a sign in text units
    const float TextWidth = 17.29f;
    // Upper limit for the width of a letter relative to the font size
    const float MaxLetterWidth = 0.65f;

    var fontSize = Math.Max(1, cfg.LabelFontSize);
    var letterSpacing = fontSize * Mathf.Clamp(cfg.LabelLetterSpacing, 0.1f, 2);
    var lettersPerSign = Math.Max(1, (int)((TextWidth - fontSize * MaxLetterWidth) / letterSpacing) + 1);

    // Reading direction, as seen by someone looking at the front of the sign
    var direction = Quaternion.Euler(0, placement.Rotation, 0) * Vector3.left;
    var firstOffset = (TextWidth - text.Length * letterSpacing) / 2;
    for (int i = 0; i < text.Length; i += lettersPerSign)
    {
      var letters = text.Substring(i, Math.Min(lettersPerSign, text.Length - i));
      if (string.IsNullOrWhiteSpace(letters))
        continue;
      var pos = _offset + placement.Position + direction * ((firstOffset + i * letterSpacing) * TextScale);
      var label = Invariant($"<align=left><voffset={-cfg.LabelTextOffset / TextScale:0.##}><size={fontSize:0.##}><mspace={letterSpacing:0.##}><color={color}><b>{letters}");
      var sign = PlacePiece(pos, Prefabs.Sign, placement.Rotation);
      sign.Vars.SetText(label);
      _bayLabels.Add(sign, label);
    }
  }

  static List<BayContent> GetBays(IReadOnlyList<PortalState> states, Config.BiomeBaysConfig cfg)
  {
    var specialBays = cfg.SpecialBays
      .Select(static x => (Content: new BayContent(x.Name, x, []), Filters: x.Tags.Select(static x => new Regex(ConvertToRegexPattern(x))).ToList()))
      .ToList();
    var biomeBays = new List<(Heightmap.Biome Biome, BayContent Content)>();
    foreach (var bay in cfg.BiomeBays)
    {
      if (Enum.TryParse<Heightmap.Biome>(bay.Biome, true, out var biome) && !biomeBays.Any(x => x.Biome == biome))
        biomeBays.Add((biome, new(GetBiomeName(biome), bay, [])));
    }

    foreach (var state in states)
    {
      var content = specialBays.FirstOrDefault(x => x.Filters.Any(x => x.IsMatch(state.Tag))).Content;
      if (content is null)
      {
        var biome = WorldGenerator.instance.GetBiome(state.Position);
        content = biomeBays.FirstOrDefault(x => x.Biome == biome).Content;
        if (content is null)
          biomeBays.Add((biome, content = new(GetBiomeName(biome), new(), [])));
      }
      content.Portals.Add(state);
    }

    var maxPortals = Math.Max(2, cfg.MaxPortalsPerBay);
    var result = new List<BayContent>();
    foreach (var bay in specialBays.Select(static x => x.Content).Concat(biomeBays.Select(static x => x.Content)))
    {
      if (bay.Portals.Count <= maxPortals)
      {
        if (bay.Portals.Count > 0)
          result.Add(bay);
        continue;
      }
      for (int i = 0; i * maxPortals < bay.Portals.Count; i++)
        result.Add(bay with { Name = $"{bay.Name} {i + 1}", Portals = [.. bay.Portals.Skip(i * maxPortals).Take(maxPortals)] });
    }
    return result;

    static string GetBiomeName(Heightmap.Biome biome) => Localization.instance.Localize($"$biome_{biome.ToString().ToLowerInvariant()}");
  }

  /// <returns>Hash of the item prefab or 0 if the item can't be displayed</returns>
  int GetDisplayItem(string name)
  {
    if (string.IsNullOrEmpty(name))
      return 0;
    var hash = name.GetStableHashCode();
    if (ObjectDB.instance.GetItemPrefab(hash) is { } prefab && ItemStand.GetAttachPrefab(prefab) is not null)
      return hash;
    Logger.LogWarning($"Item {name} does not exist or can't be displayed on an item stand");
    return 0;
  }

  /// <returns>Hash of the prefab or 0 if it can't be placed</returns>
  int GetPiece(string name)
  {
    if (string.IsNullOrEmpty(name))
      return 0;
    var hash = name.GetStableHashCode();
    if (ZNetScene.instance.GetPrefab(hash) is { } prefab && prefab.GetComponent<Piece>() is not null && prefab.GetComponent<WearNTear>() is not null)
      return hash;
    Logger.LogWarning($"Piece {name} does not exist or can't be placed");
    return 0;
  }

  void PlaceDecorations(Config.BayTheme theme, BiomeBaysLayout.Bay layout)
  {
    if (_decorations is Config.HubDecorations.None)
      return;

    foreach (var decoration in theme.Decorations)
    {
      if ((decoration.Full && _decorations is not Config.HubDecorations.Full) || layout.Depth < decoration.MinDepth)
        continue;

      IEnumerable<BiomeBaysLayout.Placement> anchors = layout.Centers;
      if (decoration.Position is Config.DecorationPosition.BackWall)
      {
        // Pieces mounted high in the center would collide with the hanging braziers
        if (layout.BackWall is not { } backWall || (_lighting is Config.HubLighting.Braziers && decoration is { X: 0, Y: > 2, Mirror: false }))
          continue;
        anchors = [backWall];
      }

      if (GetPiece(decoration.Prefab) is not (not 0 and var prefab))
        continue;

      _placedDecorations.Add(prefab);
      foreach (var anchor in anchors)
      {
        Place(anchor, decoration, prefab, 1);
        if (decoration.Mirror)
          Place(anchor, decoration, prefab, -1);
      }
    }

    void Place(BiomeBaysLayout.Placement anchor, Config.Decoration decoration, int prefab, int side)
    {
      var offset = Quaternion.Euler(0, anchor.Rotation, 0) * new Vector3(side * decoration.X, decoration.Y, decoration.Z);
      PlacePiece(_offset + anchor.Position + offset, prefab, anchor.Rotation + side * decoration.Rotation);
    }
  }

  void PlaceItemStand(Vector3 pos, float rot, int item)
  {
    if (item is 0)
      return;
    var stand = PlacePiece(pos, __itemStandPrefab, rot);
    // Prevent players from taking the item
    stand.Fields<ItemStand>().Set(static () => x => x.m_canBeRemoved, false);
    stand.ZDO.Set(ZDOVars.s_item, item);
  }

  IReadOnlyList<int> GetTorches(int hubId)
  {
    if (hubId is 0)
      return [];
    List<int> torches = [0];
    for (int i = 0; i < hubId; i++)
    {
      torches[0]++;
      for (int k = 0; k < torches.Count; k++)
      {
        if (torches[k] < 3)
          continue;
        torches[k] = 0;
        if (k == torches.Count - 1)
          torches.Add(1);
        else
          torches[k + 1]++;
      }
    }

    for (int k = 0; k < torches.Count; k++)
      torches[k] = _torchPrefabs[torches[k]];
    return torches;
  }

  /// <param name="signDistance">Distance of the sign and torches behind the portal</param>
  void PlacePortal(PortalState state, Vector3 pos, float rot, float signDistance)
  {
    const float TorchDistance = 0.25f;

    var rotation = Quaternion.Euler(0, rot, 0);
    var ofsY = state.AllowAllItems ? -0.25f : 0f;
    state.HubPortal = PlacePiece(pos with { y = pos.y + ofsY }, state.AllowAllItems ? Prefabs.Portal : Prefabs.PortalWood, rot);
    state.HubPortal.Fields<TeleportWorld>().Set(static () => x => x.m_allowAllItems, true);
    state.HubPortal.Vars.SetTag(state.Tag);

    pos -= rotation * Vector3.forward * signDistance;
    state.HubSign = PlacePiece(pos with { y = pos.y + Config.Instance.Advanced.Value.SignVerticalOffset }, Prefabs.Sign, rot);
    state.HubSign.Vars.SetText($"<color=white>{state.Tag}");

    pos.y += 0.5f;
    var torches = Config.Instance.PortalTorches.Value ? GetTorches(state.HubId) : [];
    for (var i = 0; i < torches.Count; i++)
    {
      var offset = (i - (torches.Count - 1) / 2f) * TorchDistance;
      PlacePiece(pos + rotation * Vector3.right * offset, torches[i], rot).Fields<Fireplace>()
        .Set(static () => x => x.m_infiniteFuel, true)
        .Set(static () => x => x.m_disableCoverCheck, true);
    }
  }

  void PlacePortalAndWalls(int i, int k, int width, bool updatePortalsOnly, IEnumerator<PortalState> statesEnumerator, Func<int, int, bool> placePortal)
  {
    var x = (i - width / 2f) * 4;
    var z = (k - width / 2f) * 4;

    var pos = _offset;
    pos.x += x;
    pos.z += z;

    var iIsEdge = i is 0 || i == width - 1;
    var kIsEdge = k is 0 || k == width - 1;
    if (!iIsEdge && !kIsEdge)
      throw new Exception("Unexpected values");

    var rot = 0f;
    if (iIsEdge && kIsEdge)
    {
      if (k is 0 && i is 0)
        rot = 45;
      else if (k is 0 && i is not 0)
        rot = 270 + 45;
      else if (k is not 0 && i is 0)
        rot = 90 + 45;
      else
        rot = 180 + 45;
    }
    else if (iIsEdge)
    {
      if (i is 0)
        rot += 90;
      else
        rot += 270;
    }
    else if (kIsEdge)
    {
      if (k is not 0)
        rot += 180;
    }

    if (!iIsEdge)
      pos.z += k is 0 ? -1.5f : 1.5f;
    else if (!kIsEdge)
      pos.x += i is 0 ? -1.5f : 1.5f;

    if (placePortal(i, k) && statesEnumerator.MoveNext())
      PlacePortal(statesEnumerator.Current, pos, rot, iIsEdge && kIsEdge ? 0.5f : 0.25f);

    if (updatePortalsOnly)
      return;

    if (iIsEdge)
    {
      pos = _offset;
      pos.x += x;
      pos.z += z;
      pos.y += 0.25f;
      rot = i is 0 ? 90 : 270;
      pos.x += i is 0 ? -2f : 2f;
      PlacePiece(pos, Prefabs.GraustenWall4x2, rot);
      pos.y += 2;
      PlacePiece(pos, Prefabs.GraustenWall4x2, rot);
      pos.y += 2;
      PlacePiece(pos, Prefabs.GraustenWall4x2, rot);
    }
    if (kIsEdge)
    {
      pos = _offset;
      pos.x += x;
      pos.z += z;
      pos.y += 0.25f;
      rot = k is 0 ? 0 : 180;
      pos.z += k is 0 ? -2f : 2f;
      PlacePiece(pos, Prefabs.GraustenWall4x2, rot);
      pos.y += 2;
      PlacePiece(pos, Prefabs.GraustenWall4x2, rot);
      pos.y += 2;
      PlacePiece(pos, Prefabs.GraustenWall4x2, rot);
    }
  }

  sealed class PortalState
  {
    public required string Tag { get; set; }
    public required int HubId { get; set; }
    public required bool AllowAllItems { get; init; }
    public required Vector3 Position { get; init; }
    public ServersideQoLZDO? HubPortal { get; set; }
    public ServersideQoLZDO? HubSign { get; set; }
  }

  sealed record BayContent(string Name, Config.BayTheme Theme, List<PortalState> Portals);

  sealed class PlayerState
  {
    public Vector3 LastPosition { get; set; }
    public Quaternion LastRoration { get; set; }
    public int SaveCounter { get; set; }
  }
}
