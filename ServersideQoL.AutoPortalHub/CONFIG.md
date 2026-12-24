<details open><summary><b>AutoPortalHub</b></summary>

|Option|Default Value|Acceptable Values|Description|
|------|-------------|-----------------|-----------|
|Enabled|true|True/False|Enables/disables the entire mod. <br>True to automatically generate a portal hub. <br>Placed portals which don't have a paired portal in the world will be connected to the portal hub.|
|Layout|Square|Square, BiomeBays|Layout of the portal hub. <br>Square: A single room with all portals along the walls, sorted by tag. <br>BiomeBays: A central hall with a separate, labeled bay for each biome. Portals with certain tags are put into special bays instead, by default @* (merchants), +* (routes) and #* (mining). <br>Changes are applied as soon as there are no players in the portal hub.|
|MainPortals|!*||Portals with a tag that matches one of these comma-separated filters are placed in the center of the portal hub, e.g. for the portal of your main base. <br>Up to 4 portals are supported. Only applies to the layout BiomeBays.|
|Lighting|Braziers|Braziers, BiomeThemed, Minimal, None|Lighting of the portal hub. <br>Braziers: Hanging braziers everywhere. <br>BiomeThemed: A light matching the biome in each bay and a few hanging braziers in the hall. Same as Minimal for the layout Square. <br>Minimal: Only a few hanging braziers. <br>None: No lights, except for the portals themselves.|
|Decorations|None|None, Light, Full|Decorations matching the biome in each bay. Only applies to the layout BiomeBays. <br>None: No decorations. <br>Light: Rugs and banners. <br>Full: Additional objects at the back wall of the bays.|
|PortalTorches|true|True/False|True to place torches behind each portal in the portal hub. The combination of torches is unique to each portal|
|Exclude|||Portals with a tag that matches this filter are not connected to the portal hub|
|Include|*||Only portals with a tag that matches this filter are connected to the portal hub|
|AutoNameNewPortals|false|True/False|True to automatically name new portals|
|AutoNameNewPortalsFormat|{0} {1:D2}|.NET Format strings for 2 arguments (String, Int32): https://learn.microsoft.com/en-us/dotnet/fundamentals/runtime-libraries/system-string-format#get-started-with-the-stringformat-method|Format string for auto-naming portals, the first argument is the biome name, the second is an automatically incremented integer|
