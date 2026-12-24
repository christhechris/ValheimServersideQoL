using UnityEngine;

namespace ServersideQoL.AutoPortalHub;

/// <summary>
/// Calculates the geometry of the biome bays layout: a central hall along the x-axis with bays on both sides.
/// All positions are relative to the center of the hall at floor level.
/// </summary>
sealed class BiomeBaysLayout
{
  public readonly record struct Placement(Vector3 Position, float Rotation);

  public sealed class Bay
  {
    /// <summary>Positions of the portals, starting at the entrance, alternating between the left and right wall</summary>
    public List<Placement> Portals { get; } = [];
    public Placement Label { get; set; }
    public List<Placement> LabelItems { get; } = [];
    /// <summary>Positions for lights at the back wall</summary>
    public List<Placement> Lights { get; } = [];
    /// <summary>Center of the back wall at floor level, facing the entrance. Not available if there are portals at the back wall</summary>
    public Placement? BackWall { get; set; }
    /// <summary>Positions in the middle of the floor, one for every two rows of portals</summary>
    public List<Placement> Centers { get; } = [];
    public int Depth { get; set; } = 1;
  }

  const int HallRegion = -1;
  const int BayWidth = 2;
  const float TileSize = 4f;
  const float WallPieceHeight = 2f;
  const float WallBaseHeight = 0.25f;
  /// <summary>Height of the surface of the floor</summary>
  const float FloorHeight = 0.25f;
  const float CeilingHeight = 6.5f;
  const float BrazierHeight = 4.5f;
  const int WallRows = 3;

  /// <summary>Distance between the center of a wall and the center of a portal</summary>
  const float PortalWallDistance = 0.5f;
  /// <summary>Distance between the center of a wall and pieces mounted on it</summary>
  const float MountWallDistance = 0.25f;
  const float LightWallDistance = 0.7f;
  const float LabelItemHeight = 5.25f;
  /// <summary>Hides the sign in the ceiling, only its text is moved down</summary>
  const float LabelHeight = CeilingHeight + 0.05f;
  const float LabelItemDistance = 3f;

  const int MaxMainPortalsPerSide = 2;
  public const int MaxMainPortals = 2 * MaxMainPortalsPerSide;

  readonly Dictionary<(int X, int Z), int> _regions = [];

  public List<Vector3> Floors { get; } = [];
  public List<Placement> Walls { get; } = [];
  public List<Vector3> HallBraziers { get; } = [];
  public List<Vector3> BayBraziers { get; } = [];
  public IReadOnlyList<Bay> Bays { get; }
  /// <summary>Bays in the center of the hall, with the portals at the back wall</summary>
  public IReadOnlyList<Bay> MainBays { get; }
  /// <summary>Largest distance from the center to an outer wall along the x- or z-axis</summary>
  public float Extent { get; }

  public static int GetDepth(int portalCount) => Math.Max(1, (portalCount + 1) / 2);

  public BiomeBaysLayout(IReadOnlyList<int> portalCounts, int mainPortalCount)
  {
    var columns = (portalCounts.Count + 1) / 2;
    var hasMainBays = mainPortalCount > 0;
    if (columns is 0 && !hasMainBays)
      columns = 1;

    // With main bays, the center column is reserved for them
    var columnsLeft = hasMainBays ? (columns + 1) / 2 : columns;
    var firstX = hasMainBays ? -1 - columnsLeft * BayWidth : -columns;
    var totalColumns = columns + (hasMainBays ? 1 : 0);
    var endX = firstX + totalColumns * BayWidth;

    for (int x = firstX; x < endX; x++)
    {
      _regions.Add((x, -1), HallRegion);
      _regions.Add((x, 0), HallRegion);
    }
    for (int column = 0; column < totalColumns; column++)
      HallBraziers.Add(new((firstX + column * BayWidth + 1) * TileSize, BrazierHeight, 0));

    var bays = new List<Bay>(portalCounts.Count);
    for (int i = 0; i < portalCounts.Count; i++)
    {
      var column = i / 2;
      if (hasMainBays && column >= columnsLeft)
        column++;
      bays.Add(CreateBay(i, portalCounts[i], firstX + column * BayWidth, GetSide(i)));
    }
    Bays = bays;

    var mainBays = new List<Bay>();
    for (int i = 0; i * MaxMainPortalsPerSide < Math.Min(mainPortalCount, MaxMainPortals); i++)
      mainBays.Add(CreateMainBay(portalCounts.Count + i, Math.Min(MaxMainPortalsPerSide, mainPortalCount - i * MaxMainPortalsPerSide), GetSide(i)));
    MainBays = mainBays;

    foreach (var (cell, region) in _regions)
    {
      var center = new Vector3((cell.X + 0.5f) * TileSize, 0, (cell.Z + 0.5f) * TileSize);
      Floors.Add(center);
      Floors.Add(center with { y = CeilingHeight });

      AddWall(cell, region, center, 1, 0);
      AddWall(cell, region, center, -1, 0);
      AddWall(cell, region, center, 0, 1);
      AddWall(cell, region, center, 0, -1);
    }

    Extent = Math.Max(-firstX, endX) * TileSize;
    foreach (var portalCount in portalCounts)
      Extent = Math.Max(Extent, (1 + GetDepth(portalCount)) * TileSize);
    if (hasMainBays)
      Extent = Math.Max(Extent, 2 * TileSize);

    static int GetSide(int index) => index % 2 is 0 ? 1 : -1;
  }

  void AddBayTiles(int region, int firstX, int side, int depth)
  {
    for (int d = 0; d < depth; d++)
    {
      var z = side > 0 ? 1 + d : -2 - d;
      for (int x = 0; x < BayWidth; x++)
        _regions.Add((firstX + x, z), region);
    }
  }

  static Bay CreateBay(float centerX, int side)
  {
    // Mounted above the entrance, facing the hall
    var z = side * (TileSize - MountWallDistance);
    var rotation = side > 0 ? 180 : 0;
    var bay = new Bay { Label = new(new(centerX, LabelHeight, z), rotation) };
    bay.LabelItems.Add(new(new(centerX - LabelItemDistance, LabelItemHeight, z), rotation));
    bay.LabelItems.Add(new(new(centerX + LabelItemDistance, LabelItemHeight, z), rotation));
    return bay;
  }

  Bay CreateMainBay(int region, int portalCount, int side)
  {
    AddBayTiles(region, -1, side, 1);
    var bay = CreateBay(0, side);
    var backWall = 2 * TileSize;
    var rotation = side > 0 ? 180 : 0;
    for (int i = 0; i < portalCount; i++)
      bay.Portals.Add(new(new((i - (portalCount - 1) / 2f) * TileSize, 0, side * (backWall - PortalWallDistance)), rotation));

    bay.Centers.Add(new(new(0, FloorHeight, side * 1.5f * TileSize), rotation));

    // There is only enough space next to a single portal
    if (portalCount is 1)
    {
      bay.Lights.Add(new(new(-LabelItemDistance, 0, side * (backWall - LightWallDistance)), rotation));
      bay.Lights.Add(new(new(LabelItemDistance, 0, side * (backWall - LightWallDistance)), rotation));
    }
    return bay;
  }

  Bay CreateBay(int region, int portalCount, int firstX, int side)
  {
    var depth = GetDepth(portalCount);
    AddBayTiles(region, firstX, side, depth);

    var left = firstX * TileSize;
    var right = left + BayWidth * TileSize;
    var centerX = (left + right) / 2;

    var rotation = side > 0 ? 180 : 0;
    var bay = CreateBay(centerX, side);
    bay.Depth = depth;
    bay.BackWall = new(new(centerX, FloorHeight, side * (1 + depth) * TileSize), rotation);

    // One brazier for every two rows
    for (int d = 0; d < depth; d += 2)
    {
      var z = side * (d + 1 < depth ? d + 2 : d + 1.5f) * TileSize;
      BayBraziers.Add(new(centerX, BrazierHeight, z));
      bay.Centers.Add(new(new(centerX, FloorHeight, z), rotation));
    }

    for (int i = 0; i < portalCount; i++)
    {
      var z = side * (i / 2 + 1.5f) * TileSize;
      bay.Portals.Add(i % 2 is 0
        ? new(new(left + PortalWallDistance, 0, z), 90)
        : new(new(right - PortalWallDistance, 0, z), 270));
    }

    bay.Lights.Add(new(new(centerX, 0, side * ((1 + depth) * TileSize - LightWallDistance)), rotation));
    return bay;
  }

  void AddWall((int X, int Z) cell, int region, Vector3 center, int dx, int dz)
  {
    var firstRow = 0;
    if (_regions.TryGetValue((cell.X + dx, cell.Z + dz), out var neighbour))
    {
      // Walls between two cells are only placed once
      if (neighbour == region || dx + dz < 0)
        return;
      // Only the top row is placed above the entrance of a bay
      if (region is HallRegion || neighbour is HallRegion)
        firstRow = WallRows - 1;
    }

    var pos = center + new Vector3(dx, 0, dz) * (TileSize / 2);
    for (int row = firstRow; row < WallRows; row++)
      Walls.Add(new(pos with { y = WallBaseHeight + row * WallPieceHeight }, dx is not 0 ? 90 : 0));
  }
}
