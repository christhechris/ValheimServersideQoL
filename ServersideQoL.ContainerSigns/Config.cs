using BepInEx.Configuration;
using ServersideQoL.Utilities;
using YamlDotNet.Serialization;

namespace ServersideQoL.ContainerSigns;

public sealed class Config(ConfigFile cfg, Logger logger) : ConfigBase<Config>(cfg, logger)
{
  public override ConfigEntry<bool> Enabled { get; } = BindEx(cfg, true,
    "Enables/disables the entire mod");

  internal const string DefaultPlaceholderString = "•";
  public ConfigEntry<string> SignConnectText { get; } = BindEx(cfg, DefaultPlaceholderString,
    "If a sign text is set to this value, the sign is connected to the closest container");
  public ConfigEntry<string> ChestSignsDefaultText { get; } = BindEx(cfg, DefaultPlaceholderString, "Default text for chest signs");
  public ConfigEntry<string> ChestSignsContentListPlaceholder { get; } = BindEx(cfg, DefaultPlaceholderString,
    "If this value is found in the text of a chest sign, it will be replaced by a list of contained items in that chest");
  public ConfigEntry<int> ChestSignsContentListMaxCount { get; } = BindEx(cfg, 3,
    "Max number of entries to show in the content list on chest signs.");
  public ConfigEntry<string> ChestSignsContentListSeparator { get; } = BindEx(cfg, "<br>",
    "Separator to use for content lists on chest signs");
  public ConfigEntry<string> ChestSignsContentListNameRest { get; } = BindEx(cfg, "Other",
    "Text to show for the entry summarizing the rest of the items. If it contains '{0}', that is replaced by the number of item types not shown and the total number of items is omitted, e.g. '+{0} more'");
  public ConfigEntry<string> ChestSignsContentListEntryFormat { get; } = BindEx(cfg, "{0} {1}",
    $"Format string for entries in the content list, the first argument is the name of the item, the second is the total number of per item.",
  new AcceptableFormatString(["Test", 0]));

  public ConfigEntry<bool> ChestSignsGroupTitles { get; } = BindEx(cfg, false, """
    True to show a title above the content list, based on what kind of items the chest contains (e.g. 'Metal' or 'Hides').
    The groups can be changed in the advanced (yml) config.
    Players can set their own title by writing it on the sign followed by the content list placeholder.
    """);
  public ConfigEntry<string> ChestSignsTitleFormat { get; } = BindEx(cfg, "<b>{0}</b><br><size=60%>{1}</size>",
    "Format string for chest signs with a title, the first argument is the title, the second is the content list",
    new AcceptableFormatString(["Test", "Test"]));
  public ConfigEntry<string> ChestSignsMixedTitle { get; } = BindEx(cfg, "Mixed",
    "Title for chests whose content doesn't fit one or two groups");

  public ConfigEntry<string> FindSignText { get; } = BindEx(cfg, "find", """
    Write this on a sign to turn it into a find sign, optionally followed by a colon and a name for the area, e.g. 'find: Kitchen'.
    Write (part of) an item name on a find sign to highlight the containers with that item.
    Each container belongs to the closest find sign. Containers without a find sign in range are not searched.
    Leave empty to disable this feature.
    """);
  public ConfigEntry<float> FindSignAreaRange { get; } = BindEx(cfg, 32f,
    "Max distance between a find sign and the containers belonging to it");
  public ConfigEntry<float> FindSignSearchRange { get; } = BindEx(cfg, 64f,
    "The areas of other find signs within this distance are also searched");
  public ConfigEntry<float> FindSignResultDuration { get; } = BindEx(cfg, 30f,
    "Time in seconds after which search results are removed from a find sign");
  public ConfigEntry<float> FindSignHighlightDuration { get; } = BindEx(cfg, 15f,
    "Time in seconds for which containers with a searched item are highlighted. During this time their signs show the found items in alternating colors");
  public ConfigEntry<string> FindSignEffect { get; } = BindEx(cfg, "fx_Potion_frostresist",
    "Prefab name of the effect used to highlight containers. Leave empty to only show the text");
  public ConfigEntry<bool> FindSignTidy { get; } = BindEx(cfg, true, """
    True to allow players to write 'tidy' or 'tidy <item name>' on a find sign.
    The signs of the affected containers show what will be moved. After confirmation, stackable items found in several containers of the area are moved to the container which has the most of them.
    'tidyall' does the same across the areas of all find signs in search range.
    Containers with an auto pickup range of 0 are ignored.
    """);

  public bool AutoStorePickup => Shared.AutoStorePickup?.Value ?? false;
  public int? AutoStorePickupMaxRange => Shared.AutoStorePickupMaxRange?.Value;
  public ConfigEntry<string>? AutoStorePickupRangeSignPrefix => Shared.AutoStorePickupRangeSignPrefix;
  public bool AutoProcessFeedFromContainers => Shared.AutoProcessFeedFromContainers?.Value ?? false;
  public int? AutoProcessFeedFromContainersMaxRange => Shared.AutoProcessFeedFromContainersMaxRange?.Value;
  public ConfigEntry<string>? AutoProcessFeedFromContainersRangeSignPrefix => Shared.AutoProcessFeedFromContainersRangeSignPrefix;
  public bool TameAssistFeedFromContainers => Shared.TameAssistFeedFromContainers?.Value ?? false;
  public int? TameAssistFeedFromContainersMaxRange => Shared.TameAssistFeedFromContainersMaxRange?.Value;
  public ConfigEntry<string>? TameAssistFeedFromContainersRangeSignPrefix => Shared.TameAssistFeedFromContainersRangeSignPrefix;

  public ConfigEntry<SignOptions> WoodChestSigns { get; } = BindEx(cfg, SignOptions.None,
    "Options to automatically put signs on wood chests", AcceptableEnum<SignOptions>.Default);
  public ConfigEntry<SignOptions> ReinforcedChestSigns { get; } = BindEx(cfg, SignOptions.None,
    "Options to automatically put signs on reinforced chests", AcceptableEnum<SignOptions>.Default);
  public ConfigEntry<SignOptions> BlackmetalChestSigns { get; } = BindEx(cfg, SignOptions.None,
    "Options to automatically put signs on blackmetal chests", AcceptableEnum<SignOptions>.Default);
  public ConfigEntry<SignOptions> GraustenChestSigns { get; } = BindEx(cfg, SignOptions.None,
    "Options to automatically put signs on grausten chests", AcceptableEnum<SignOptions>.Default);
  public ConfigEntry<SignOptions> WardrobeSigns { get; } = BindEx(cfg, SignOptions.None,
    "Options to automatically put signs on wardrobes", AcceptableEnum<SignOptions>.Default);
  public ConfigEntry<SignOptions> BarrelSigns { get; } = BindEx(cfg, SignOptions.None,
    "Options to automatically put signs on barrels", AcceptableEnum<SignOptions>.Default);
  public ConfigEntry<SignOptions> ObliteratorSigns { get; } = BindEx(cfg, SignOptions.None,
    "Options to automatically put signs on obliterators", new AcceptableEnum<SignOptions>([SignOptions.Front]));
  public ConfigEntry<bool> ManuallyConnectedSignsReplaceAutoSigns { get; } = BindEx(cfg, false, $"""
    If true, a player-placed sign that is connected to a chest via the {nameof(SignConnectText)} option replaces automatically placed signs,
    meaning the automatic signs will be removed from the chest until all manually connected signs are destroyed.
    """);    

  internal SignOptions GetSignOptions(int prefab)
  {
    if (prefab == Prefabs.WoodChest)
      return WoodChestSigns.Value;
    if (prefab == Prefabs.ReinforcedChest)
      return ReinforcedChestSigns.Value;
    if (prefab == Prefabs.BlackmetalChest)
      return BlackmetalChestSigns.Value;
    if (prefab == Prefabs.GraustenChest)
      return GraustenChestSigns.Value;
    if (prefab == Prefabs.Wardrobe)
      return WardrobeSigns.Value;
    if (prefab == Prefabs.Barrel)
      return BarrelSigns.Value;
    if (prefab == Prefabs.Incinerator)
      return ObliteratorSigns.Value;
    return default;
  }

  internal string? GetItemGroup(ItemDrop.ItemData item)
    => Advanced.Value.ItemGrouping.GetGroup(item.m_dropPrefab?.name ?? "", $"{item.m_shared.m_itemType}");

  public YamlConfigEntry<AdvancedConfig> Advanced { get; } = BindYaml<AdvancedConfig>(cfg, static x => x.Reset());

  [Flags]
  public enum SignOptions
  {
    None,
    Left = 1 << 0,
    Right = 1 << 1,
    Front = 1 << 2,
    Back = 1 << 3,
    TopLongitudinal = 1 << 4,
    TopLateral = 1 << 5
  }

  public sealed class AdvancedConfig
  {
    public sealed record ChestSignOffset(float Left, float Right, float Front, float Back, float VerticalOffset, float Top) { ChestSignOffset() : this(float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, float.NaN) { } }

    [YamlMember(Alias = nameof(ChestSignOffsets))]
    Dictionary<string, ChestSignOffset> ChestSignOffsetsYaml { get; init; } = new()
    {
      [PrefabNames.WoodChest] = new(0.8f, 0.8f, 0.4f, 0.4f, 0.4f, 0.8f),
      [PrefabNames.ReinforcedChest] = new(0.85f, 0.85f, 0.5f, 0.5f, 0.55f, 1.1f),
      [PrefabNames.BlackmetalChest] = new(0.95f, 0.95f, 0.7f, 0.7f, 0.95f/2, 0.95f),
      [PrefabNames.GraustenChest] = new(0.8f, 0.8f, 0.5f, 0.5f, 0.5f, 1.2f),
      [PrefabNames.Wardrobe] = new(0.8f, 0.8f, 0.5f, 0.5f, 1f, 2.7f),
      [PrefabNames.Barrel] = new(0.4f, 0.4f, 0.4f, 0.4f, 0.45f, 0.9f),
      [PrefabNames.Incinerator] = new(float.NaN, float.NaN, 0.1f, float.NaN, 1.75f, float.NaN)
    };

    [YamlMember(Alias = "ItemGroups", Description = "Groups for chest sign titles. Entries are prefab names, patterns with * or type:<ItemType>.\nExact names take precedence over patterns, patterns over types.\nA group can be divided by writing 'Group/Subgroup'. The subgroup is shown if it makes up most of the content, otherwise the group.")]
    Dictionary<string, List<string>> ItemGroupsYaml { get; init; } = new()
    {
      ["Casts & Moulds"] = ["Mold*", "Armor*Uncooked", "*GoldUncooked", "GenericMoldUncooked", "Staff*Uncooked"],
      ["Wood"] = ["Wood", "FineWood", "RoundLog", "ElderBark", "YggdrasilWood", "Blackwood", "Frostwood", "BarkaBranch", "Root", "WrithanRoots"],
      ["Stone"] = ["Stone", "StoneRock", "Flint", "Obsidian", "Crystal", "BlackMarble", "Grausten", "SulfurStone", "Ice"],
      ["Metal"] = ["Copper*", "Tin", "TinOre", "Bronze*", "Iron*", "Silver", "SilverOre", "BlackMetal*", "Flametal*", "Gold", "GoldOre", "Chain"],
      ["Fuel"] = ["Coal", "Resin", "Tar", "CharcoalResin", "FrozenFuel", "MemorialCoal"],
      ["Hides"] = ["*Hide", "*Pelt", "LeatherScraps", "Leatherstraps", "SerpentScale", "BonemawSerpentScale", "WolfHairBundle", "ElakingHairBundle", "Carapace"],
      ["Cloth"] = ["Flax", "LinenThread", "Jute*", "NornThread"],
      ["Creature Parts/Meadows Parts"] = ["Feathers", "HardAntler", "QueenBee"],
      ["Creature Parts/Forest Parts"] = ["GreydwarfEye", "BoneFragments", "Ectoplasm", "BjornPaw"],
      ["Creature Parts/Swamp Parts"] = ["Entrails", "Ooze", "Guck", "Bloodbag", "WitheredBone"],
      ["Creature Parts/Ocean Parts"] = ["Chitin"],
      ["Creature Parts/Mountain Parts"] = ["WolfFang", "WolfClaw"],
      ["Creature Parts/Plains Parts"] = ["Needle", "UndeadBjornRibcage"],
      ["Creature Parts/Mistlands Parts"] = ["Mandible", "Bilebag"],
      ["Creature Parts/Ashlands Parts"] = ["Charred*", "Asksvin*", "AskBladder", "BonemawSerpentTooth", "Morgen*", "CelestialFeather"],
      ["Creature Parts/Deep North Parts"] = ["MoleClaws", "MooseSinew", "OozeMork"],
      ["Creature Parts"] = ["YmirRemains", "Voidplasm"],
      ["Cores"] = ["SurtlingCore", "BlackCore", "MoltenCore", "FrostCore", "ShieldCore"],
      ["Magic"] = ["Eitr", "Sap", "Softtissue", "Wisp", "Thunderstone", "Orb*", "ProustitePowder", "FaderEmber"],
      ["Components"] = ["BarrelRings", "SharpeningStone", "CandleWick", "MechanicalSpring", "DvergrNeedle", "CeramicPlate", "Hook", "ScytheHandle", "BlobVial", "Fireworks*", "Ironpit"],
      ["Raw Meat"] = ["*Meat", "NeckTail", "FishRaw", "FishAnglerRaw", "SealBlubber"],
      ["Seeds"] = ["*Seeds", "FirCone*", "PineCone", "Acorn", "AncientSeed"],
      ["Ingredients"] = ["Carrot", "Turnip", "Onion", "Barley*", "Oat", "OatFlour", "OatMilk", "Kale", "Mushroom", "MushroomBlue", "MushroomYellow", "MushroomJotunPuffs", "MushroomMagecap",
        "MushroomSmokePuff", "MushroomBzerker", "Raspberry", "Blueberries", "Cloudberry", "Lingonberry", "Vineberry", "Pukeberries", "Fiddleheadfern", "Dandelion", "Thistle", "Honey", "RoyalJelly", "Poteitr",
        "GiantBloodSack", "FreezeGland", "ChickenEgg", "VoltureEgg", "FreshSeaweed", "FragrantBundle", "PowderedDragonEgg", "PungentPebbles", "CuredSquirrelHamstring", "Spice*", "GlowWorm", "BreadDough"],
      ["Meads"] = ["Mead*", "BarleyWine", "BarleyWineBase"],
      ["Meals"] = ["Cooked*", "*Uncooked", "Feast*", "NeckTailGrilled", "SerpentMeatCooked", "SmokedMooseMeat", "type:Consumable"],
      ["Fishing"] = ["FishingBait*", "FishingRod", "HelmetFishingHat", "type:Fish"],
      ["Arrows"] = ["type:Ammo", "type:AmmoNonEquipable", "Catapult_*"],
      ["Trophies"] = ["type:Trophy"],
      ["Valuables"] = ["Coins", "AncientCoin", "Amber", "AmberPearl", "Ruby", "SilverNecklace", "Gemstone*", "AncientGemstone*", "CrownJewel"],
      ["Idols"] = ["Upgrader*"],
      ["Relics"] = ["CryptKey", "Dvergr*Key*", "HildirKey*", "BloodGoldKey", "DragonEgg", "DragonTear", "YagluthDrop", "GoblinTotem", "QueenDrop", "FaderDrop", "FrozenKingDrop", "Bell*",
        "Dyrnwyn*", "AxeHead*", "chest_hildir*", "HealthUpgrade_*", "StaminaUpgrade_*", "MorgenHeart", "HatefulBlood"],
      ["Tools"] = ["Pickaxe*", "KnifeButcher", "Scythe", "Shovel", "Saddle*", "BarberKit", "type:Tool", "type:Torch"],
      ["Armor"] = ["type:Helmet", "type:Chest", "type:Legs", "type:Shoulder", "type:Utility", "type:Trinket", "type:Shield"],
      ["Weapons"] = ["type:OneHandedWeapon", "type:TwoHandedWeapon", "type:TwoHandedWeaponLeft", "type:Bow"],
    };

    [YamlIgnore]
    public ItemGrouping ItemGrouping
    {
      get => field ??= new(ItemGroupsYaml);
      private set => field = value;
    }

    [YamlIgnore]
    public IReadOnlyDictionary<int, ChestSignOffset> ChestSignOffsets
    {
      get => field ??= ChestSignOffsetsYaml.ToDictionary(static x => x.Key.GetStableHashCode(), static x => x.Value);
      private set => field = value;
    }

    internal void Reset()
    {
      ChestSignOffsets = default!;
      ItemGrouping = default!;
    }
  }
}
