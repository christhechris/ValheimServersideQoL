using BepInEx.Configuration;

namespace ServersideQoL.AutoPortalHub;

public sealed class Config(ConfigFile cfg, Logger logger) : ConfigBase<Config>(cfg, logger)
{
  public override ConfigEntry<bool> Enabled { get; } = BindEx(cfg, true, """
    Enables/disables the entire mod.
    True to automatically generate a portal hub.
    Placed portals which don't have a paired portal in the world will be connected to the portal hub.
    """);

  public ConfigEntry<HubLayout> Layout { get; } = BindEx(cfg, HubLayout.Square, $"""
    Layout of the portal hub.
    {nameof(HubLayout.Square)}: A single room with all portals along the walls, sorted by tag.
    {nameof(HubLayout.BiomeBays)}: A central hall with a separate, labeled bay for each biome. Portals with certain tags are put into special bays instead, by default @* (merchants), +* (routes) and #* (mining).
    Changes are applied as soon as there are no players in the portal hub.
    """, AcceptableEnum<HubLayout>.Default);

  public ConfigEntry<string> MainPortals { get; } = BindEx(cfg, "!*", $"""
    Portals with a tag that matches one of these comma-separated filters are placed in the center of the portal hub, e.g. for the portal of your main base.
    Up to 4 portals are supported. Only applies to the layout {nameof(HubLayout.BiomeBays)}.
    """);
  public ConfigEntry<HubLighting> Lighting { get; } = BindEx(cfg, HubLighting.Braziers, $"""
    Lighting of the portal hub.
    {nameof(HubLighting.Braziers)}: Hanging braziers everywhere.
    {nameof(HubLighting.BiomeThemed)}: A light matching the biome in each bay and a few hanging braziers in the hall. Same as {nameof(HubLighting.Minimal)} for the layout {nameof(HubLayout.Square)}.
    {nameof(HubLighting.Minimal)}: Only a few hanging braziers.
    {nameof(HubLighting.None)}: No lights, except for the portals themselves.
    """, AcceptableEnum<HubLighting>.Default);
  public ConfigEntry<bool> PortalTorches { get; } = BindEx(cfg, true,
    "True to place torches behind each portal in the portal hub. The combination of torches is unique to each portal");

  public ConfigEntry<string> Exclude { get; } = BindEx(cfg, "",
    "Portals with a tag that matches this filter are not connected to the portal hub");
  public ConfigEntry<string> Include { get; } = BindEx(cfg, "*",
    "Only portals with a tag that matches this filter are connected to the portal hub");
  public ConfigEntry<bool> AutoNameNewPortals { get; } = BindEx(cfg, false,
        "True to automatically name new portals");
  public ConfigEntry<string> AutoNameNewPortalsFormat { get; } = BindEx(cfg, "{0} {1:D2}",
    "Format string for auto-naming portals, the first argument is the biome name, the second is an automatically incremented integer",
    new AcceptableFormatString(["Test", 0]));

  public YamlConfigEntry<AdvancedConfig> Advanced { get; } = BindYaml<AdvancedConfig>(cfg);

  public enum HubLayout
  {
    Square,
    BiomeBays
  }

  public enum HubLighting
  {
    Braziers,
    BiomeThemed,
    Minimal,
    None
  }

  public sealed class AdvancedConfig
  {
    public float SignVerticalOffset { get; init; } = 2;
    public BiomeBaysConfig BiomeBays { get; init; } = new();
  }

  public sealed class BiomeBaysConfig
  {
    /// <summary>Bays with more portals are split</summary>
    public int MaxPortalsPerBay { get; init; } = 8;
    public float LabelFontSize { get; init; } = 10;
    /// <summary>Width of a letter relative to the font size</summary>
    public float LabelLetterSpacing { get; init; } = 0.48f;
    /// <summary>Distance in meters between the text of the label and its sign, which is hidden in the ceiling</summary>
    public float LabelTextOffset { get; init; } = 1.3f;
    /// <summary>Height of the item stands above the portals, 0 or less to disable</summary>
    public float ItemVerticalOffset { get; init; } = 4.6f;

    public BayTheme MainBay { get; init; } = new() { Name = "Main", Item = "AxeIron", Color = "#FFFFFF", Light = "piece_groundtorch_wood", LightHeight = 0.9f };

    /// <summary>Tags are matched in order, before the biome is considered</summary>
    public List<SpecialBay> SpecialBays { get; init; } =
    [
      new() { Name = "Merchants", Tags = ["@*", "Haldor*", "Hildir*", "Bog Witch*", "BogWitch*"], Item = "Coins", Color = "#FFE566", Light = "piece_dvergr_lantern_pole", LightHeight = 3.2f },
      new() { Name = "Routes", Tags = ["+*"], Item = "Torch", Color = "#FFFFFF", Light = "piece_groundtorch_wood", LightHeight = 0.9f },
      new() { Name = "Mining", Tags = ["#*"], Item = "PickaxeIron", Color = "#FFC79A", Light = "piece_brazierfloor01", LightHeight = 1.3f }
    ];

    public List<BiomeBay> BiomeBays { get; init; } =
    [
      new() { Biome = nameof(Heightmap.Biome.Meadows), Item = "AxeFlint", Color = "#C8FF9A", Light = "piece_groundtorch_wood", LightHeight = 0.9f },
      new() { Biome = nameof(Heightmap.Biome.BlackForest), Item = "SwordBronze", Color = "#9AE6B4", Light = "piece_jackoturnip", LightHeight = 0.25f },
      new() { Biome = nameof(Heightmap.Biome.Swamp), Item = "SwordIron", Color = "#E6D08A", Light = "piece_groundtorch_green", LightHeight = 0.9f },
      new() { Biome = nameof(Heightmap.Biome.Mountain), Item = "SwordSilver", Color = "#E8F6FF", Light = "piece_brazierfloor02", LightHeight = 1.3f },
      new() { Biome = nameof(Heightmap.Biome.Plains), Item = "SwordBlackmetal", Color = "#FFE27A", Light = "piece_brazierfloor01", LightHeight = 1.3f },
      new() { Biome = nameof(Heightmap.Biome.Mistlands), Item = "SwordMistwalker", Color = "#D9BFFF", Light = "piece_dvergr_lantern_pole", LightHeight = 3.2f },
      new() { Biome = nameof(Heightmap.Biome.AshLands), Item = "SwordNiedhogg", Color = "#FFA78F", Light = "piece_Lavalantern", LightHeight = 0.25f },
      new() { Biome = nameof(Heightmap.Biome.DeepNorth), Item = "SwordGold", Color = "#BFF0FF", Light = "piece_groundtorch_blue", LightHeight = 0.9f },
      new() { Biome = nameof(Heightmap.Biome.Ocean), Item = "KnifeChitin", Color = "#9CC8FF", Light = "piece_FairylightGarland", LightHeight = 3 }
    ];
  }

  public class BayTheme
  {
    /// <summary>Only used for special bays and the main bay</summary>
    public string Name { get; init; } = "";
    /// <summary>Prefab name of the item displayed above the entrance and the portals</summary>
    public string Item { get; init; } = "";
    public string Color { get; init; } = "white";
    /// <summary>Prefab name of the light used for <see cref="HubLighting.BiomeThemed"/></summary>
    public string Light { get; init; } = "";
    public float LightHeight { get; init; }
  }

  public sealed class SpecialBay : BayTheme
  {
    public List<string> Tags { get; init; } = [];
  }

  public sealed class BiomeBay : BayTheme
  {
    public string Biome { get; init; } = "";
  }
}
