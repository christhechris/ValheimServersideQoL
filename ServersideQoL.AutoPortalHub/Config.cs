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
  public ConfigEntry<HubDecorations> Decorations { get; } = BindEx(cfg, HubDecorations.None, $"""
    Decorations matching the biome in each bay. Only applies to the layout {nameof(HubLayout.BiomeBays)}.
    {nameof(HubDecorations.None)}: No decorations.
    {nameof(HubDecorations.Light)}: Rugs and banners.
    {nameof(HubDecorations.Full)}: Additional objects at the back wall of the bays.
    """, AcceptableEnum<HubDecorations>.Default);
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

  public enum HubDecorations
  {
    None,
    Light,
    Full
  }

  public enum DecorationPosition
  {
    /// <summary>In the middle of the floor, repeated for every two rows of portals</summary>
    Center,
    /// <summary>Relative to the center of the back wall. Not used in the main bay, which has portals there</summary>
    BackWall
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

    public BayTheme MainBay { get; init; } = new() { Name = "Main", Item = "AxeIron", Color = "#FFFFFF", Light = "piece_groundtorch_wood", LightHeight = 0.9f, Decorations =
      [
        new() { Prefab = "jute_carpet", Position = DecorationPosition.Center, Z = 0.75f }
      ] };

    /// <summary>Tags are matched in order, before the biome is considered</summary>
    public List<SpecialBay> SpecialBays { get; init; } =
    [
      new() { Name = "Merchants", Tags = ["@*", "Haldor*", "Hildir*", "Bog Witch*", "BogWitch*"], Item = "Coins", Color = "#FFE566", Light = "piece_dvergr_lantern_pole", LightHeight = 3.2f, Decorations =
        [
          new() { Prefab = "jute_carpet", Position = DecorationPosition.Center },
          new() { Prefab = "piece_banner10", Position = DecorationPosition.BackWall, X = 1.7f, Y = 5.3f, Z = 0.35f, Rotation = 90, Mirror = true },
          new() { Prefab = "piece_chest_treasure", Position = DecorationPosition.BackWall, X = -1.9f, Z = 0.95f, Full = true },
          new() { Prefab = "treasure_stack", Position = DecorationPosition.BackWall, X = 1.6f, Z = 0.95f, Full = true }
        ] },
      new() { Name = "Routes", Tags = ["+*"], Item = "Torch", Color = "#FFFFFF", Light = "piece_groundtorch_wood", LightHeight = 0.9f, Decorations =
        [
          new() { Prefab = "rug_straw", Position = DecorationPosition.Center },
          new() { Prefab = "piece_banner03", Position = DecorationPosition.BackWall, X = 1.7f, Y = 5.3f, Z = 0.35f, Rotation = 90, Mirror = true },
          new() { Prefab = "darkwood_raven", Position = DecorationPosition.BackWall, Y = 3.8f, Z = 0.25f, Full = true }
        ] },
      new() { Name = "Mining", Tags = ["#*"], Item = "PickaxeIron", Color = "#FFC79A", Light = "piece_brazierfloor01", LightHeight = 1.3f, Decorations =
        [
          new() { Prefab = "piece_banner01", Position = DecorationPosition.BackWall, X = 1.7f, Y = 5.3f, Z = 0.35f, Rotation = 90, Mirror = true },
          new() { Prefab = "coal_pile", Position = DecorationPosition.BackWall, X = -1.6f, Y = 0.1f, Z = 0.95f, Full = true },
          new() { Prefab = "bar_iron_stack", Position = DecorationPosition.BackWall, X = 1.3f, Z = 0.95f, Full = true },
          new() { Prefab = "bar_copper_stack", Position = DecorationPosition.BackWall, X = 2, Z = 0.95f, Full = true }
        ] }
    ];

    public List<BiomeBay> BiomeBays { get; init; } =
    [
      new() { Biome = nameof(Heightmap.Biome.Meadows), Item = "AxeFlint", Color = "#C8FF9A", Light = "piece_groundtorch_wood", LightHeight = 0.9f, Decorations =
        [
          new() { Prefab = "rug_deer", Position = DecorationPosition.Center },
          new() { Prefab = "piece_banner05", Position = DecorationPosition.BackWall, X = 1.7f, Y = 5.3f, Z = 0.35f, Rotation = 90, Mirror = true },
          new() { Prefab = "piece_CelebrationGarland", Position = DecorationPosition.BackWall, Y = 5.3f, Z = 0.45f, Full = true },
          new() { Prefab = "flint_pile", Position = DecorationPosition.BackWall, X = 1.6f, Y = 0.1f, Z = 0.95f, Mirror = true, Full = true }
        ] },
      new() { Biome = nameof(Heightmap.Biome.BlackForest), Item = "SwordBronze", Color = "#9AE6B4", Light = "piece_jackoturnip", LightHeight = 0.25f, Decorations =
        [
          new() { Prefab = "rug_Bjorn", Position = DecorationPosition.Center, MinDepth = 2 },
          new() { Prefab = "piece_banner02", Position = DecorationPosition.BackWall, X = 1.7f, Y = 5.3f, Z = 0.35f, Rotation = 90, Mirror = true },
          new() { Prefab = "placeable_bigrock_01", Position = DecorationPosition.BackWall, X = -1.6f, Y = 0.1f, Z = 0.95f, Full = true },
          new() { Prefab = "placeable_bigrock_02", Position = DecorationPosition.BackWall, X = 1.6f, Y = 0.1f, Z = 0.95f, Full = true }
        ] },
      new() { Biome = nameof(Heightmap.Biome.Swamp), Item = "SwordIron", Color = "#E6D08A", Light = "piece_groundtorch_green", LightHeight = 0.9f, Decorations =
        [
          new() { Prefab = "rug_straw", Position = DecorationPosition.Center },
          new() { Prefab = "piece_banner01", Position = DecorationPosition.BackWall, X = 1.7f, Y = 5.3f, Z = 0.35f, Rotation = 90, Mirror = true },
          new() { Prefab = "skull_pile", Position = DecorationPosition.BackWall, X = -1.6f, Y = 0.1f, Z = 0.95f, Full = true },
          new() { Prefab = "bone_stack", Position = DecorationPosition.BackWall, X = 1.6f, Y = 0.1f, Z = 0.95f, Full = true }
        ] },
      new() { Biome = nameof(Heightmap.Biome.Mountain), Item = "SwordSilver", Color = "#E8F6FF", Light = "piece_brazierfloor02", LightHeight = 1.3f, Decorations =
        [
          new() { Prefab = "rug_wolf", Position = DecorationPosition.Center },
          new() { Prefab = "piece_banner11", Position = DecorationPosition.BackWall, X = 1.7f, Y = 5.3f, Z = 0.35f, Rotation = 90, Mirror = true },
          new() { Prefab = "darkwood_wolf", Position = DecorationPosition.BackWall, Y = 3.8f, Z = 0.25f, Full = true },
          new() { Prefab = "piece_icecube", Position = DecorationPosition.BackWall, X = 1.6f, Y = 0.1f, Z = 0.95f, Mirror = true, Full = true }
        ] },
      new() { Biome = nameof(Heightmap.Biome.Plains), Item = "SwordBlackmetal", Color = "#FFE27A", Light = "piece_brazierfloor01", LightHeight = 1.3f, Decorations =
        [
          new() { Prefab = "rug_fur", Position = DecorationPosition.Center },
          new() { Prefab = "piece_banner08", Position = DecorationPosition.BackWall, X = 1.7f, Y = 5.3f, Z = 0.35f, Rotation = 90, Mirror = true },
          new() { Prefab = "bar_blackmetal_stack", Position = DecorationPosition.BackWall, X = 1.6f, Z = 0.95f, Mirror = true, Full = true }
        ] },
      new() { Biome = nameof(Heightmap.Biome.Mistlands), Item = "SwordMistwalker", Color = "#D9BFFF", Light = "piece_dvergr_lantern_pole", LightHeight = 3.2f, Decorations =
        [
          new() { Prefab = "jute_carpet_blue", Position = DecorationPosition.Center },
          new() { Prefab = "piece_banner09", Position = DecorationPosition.BackWall, X = 1.7f, Y = 5.3f, Z = 0.35f, Rotation = 90, Mirror = true },
          new() { Prefab = "blackmarble_head01", Position = DecorationPosition.BackWall, X = -1.6f, Y = 0.5f, Z = 0.95f, Full = true },
          new() { Prefab = "blackmarble_head02", Position = DecorationPosition.BackWall, X = 1.6f, Y = 0.5f, Z = 0.95f, Full = true }
        ] },
      new() { Biome = nameof(Heightmap.Biome.AshLands), Item = "SwordNiedhogg", Color = "#FFA78F", Light = "piece_Lavalantern", LightHeight = 0.25f, Decorations =
        [
          new() { Prefab = "rug_asksvin", Position = DecorationPosition.Center },
          new() { Prefab = "piece_banner04", Position = DecorationPosition.BackWall, X = 1.7f, Y = 5.3f, Z = 0.35f, Rotation = 90, Mirror = true },
          new() { Prefab = "Piece_flametal_pillar", Position = DecorationPosition.BackWall, X = 1.6f, Z = 0.95f, Mirror = true, Full = true }
        ] },
      new() { Biome = nameof(Heightmap.Biome.DeepNorth), Item = "SwordGold", Color = "#BFF0FF", Light = "piece_groundtorch_blue", LightHeight = 0.9f, Decorations =
        [
          new() { Prefab = "rug_moose", Position = DecorationPosition.Center },
          new() { Prefab = "piece_banner07", Position = DecorationPosition.BackWall, X = 1.7f, Y = 5.3f, Z = 0.35f, Rotation = 90, Mirror = true },
          new() { Prefab = "piece_icecube", Position = DecorationPosition.BackWall, X = 1.6f, Y = 0.1f, Z = 0.95f, Mirror = true, Full = true }
        ] },
      new() { Biome = nameof(Heightmap.Biome.Ocean), Item = "KnifeChitin", Color = "#9CC8FF", Light = "piece_FairylightGarland", LightHeight = 3, Decorations =
        [
          new() { Prefab = "rug_seal", Position = DecorationPosition.Center },
          new() { Prefab = "piece_banner06", Position = DecorationPosition.BackWall, X = 1.7f, Y = 5.3f, Z = 0.35f, Rotation = 90, Mirror = true },
          new() { Prefab = "wood_dragon1", Position = DecorationPosition.BackWall, Y = 3.8f, Z = 0.25f, Full = true },
          new() { Prefab = "piece_chest_treasure", Position = DecorationPosition.BackWall, X = 1.6f, Z = 0.95f, Mirror = true, Full = true }
        ] }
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
    public List<Decoration> Decorations { get; init; } = [];
  }

  public sealed class Decoration
  {
    /// <summary>Prefab name, only building pieces are supported</summary>
    public string Prefab { get; init; } = "";
    public DecorationPosition Position { get; init; }
    /// <summary>Distance in meters to the side</summary>
    public float X { get; init; }
    /// <summary>Height in meters above the floor</summary>
    public float Y { get; init; }
    /// <summary>Distance in meters towards the entrance</summary>
    public float Z { get; init; }
    public float Rotation { get; init; }
    /// <summary>True to place a second one on the other side</summary>
    public bool Mirror { get; init; }
    /// <summary>True to only place it if <see cref="Config.Decorations"/> is <see cref="HubDecorations.Full"/></summary>
    public bool Full { get; init; }
    /// <summary>Only placed in bays with at least this many rows of portals</summary>
    public int MinDepth { get; init; } = 1;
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
