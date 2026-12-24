<details open><summary><b>ContainerSigns</b></summary>

|Option|Default Value|Acceptable Values|Description|
|------|-------------|-----------------|-----------|
|Enabled|true|True/False|Enables/disables the entire mod|
|SignConnectText|•||If a sign text is set to this value, the sign is connected to the closest container|
|ChestSignsDefaultText|•||Default text for chest signs|
|ChestSignsContentListPlaceholder|•||If this value is found in the text of a chest sign, it will be replaced by a list of contained items in that chest|
|ChestSignsContentListMaxCount|3||Max number of entries to show in the content list on chest signs.|
|ChestSignsContentListSeparator|<br>||Separator to use for content lists on chest signs|
|ChestSignsContentListNameRest|Other||Text to show for the entry summarizing the rest of the items. If it contains '{0}', that is replaced by the number of item types not shown and the total number of items is omitted, e.g. '+{0} more'|
|ChestSignsContentListEntryFormat|{0} {1}|.NET Format strings for 2 arguments (String, Int32): https://learn.microsoft.com/en-us/dotnet/fundamentals/runtime-libraries/system-string-format#get-started-with-the-stringformat-method|Format string for entries in the content list, the first argument is the name of the item, the second is the total number of per item.|
|ChestSignsGroupTitles|false|True/False|True to show a title above the content list, based on what kind of items the chest contains (e.g. 'Metal' or 'Hides').<br>The groups can be changed in the advanced (yml) config.<br>Players can set their own title by writing it on the sign followed by the content list placeholder.|
|ChestSignsTitleFormat|<b>{0}</b><br><size=60%>{1}</size>|.NET Format strings for 2 arguments (String, String): https://learn.microsoft.com/en-us/dotnet/fundamentals/runtime-libraries/system-string-format#get-started-with-the-stringformat-method|Format string for chest signs with a title, the first argument is the title, the second is the content list|
|ChestSignsMixedTitle|Mixed||Title for chests whose content doesn't fit one or two groups|
|FindSignText|find||Write this on a sign to turn it into a find sign, optionally followed by a colon and a name for the area, e.g. 'find: Kitchen'.<br>Write (part of) an item name on a find sign to highlight the containers with that item.<br>Each container belongs to the closest find sign. Containers without a find sign in range are not searched.<br>Leave empty to disable this feature.|
|FindSignAreaRange|32||Max distance between a find sign and the containers belonging to it|
|FindSignSearchRange|64||The areas of other find signs within this distance are also searched|
|FindSignResultDuration|30||Time in seconds after which search results are removed from a find sign|
|FindSignHighlightDuration|15||Time in seconds for which containers with a searched item are highlighted. During this time their signs show the found items in alternating colors|
|FindSignEffect|fx_Potion_frostresist||Prefab name of the effect used to highlight containers. Leave empty to only show the text|
|FindSignTidy|true|True/False|True to allow players to write 'tidy' or 'tidy <item name>' on a find sign.<br>The signs of the affected containers show what will be moved. After confirmation, stackable items found in several containers of the area are moved to the container which has the most of them.<br>'tidyall' does the same across the areas of all find signs in search range.<br>Containers with an auto pickup range of 0 are ignored.|
|WoodChestSigns|None|Left, Right, Front, Back, TopLongitudinal, TopLateral|Options to automatically put signs on wood chests|
|ReinforcedChestSigns|None|Left, Right, Front, Back, TopLongitudinal, TopLateral|Options to automatically put signs on reinforced chests|
|BlackmetalChestSigns|None|Left, Right, Front, Back, TopLongitudinal, TopLateral|Options to automatically put signs on blackmetal chests|
|GraustenChestSigns|None|Left, Right, Front, Back, TopLongitudinal, TopLateral|Options to automatically put signs on grausten chests|
|WardrobeSigns|None|Left, Right, Front, Back, TopLongitudinal, TopLateral|Options to automatically put signs on wardrobes|
|BarrelSigns|None|Left, Right, Front, Back, TopLongitudinal, TopLateral|Options to automatically put signs on barrels|
|ObliteratorSigns|None|Front|Options to automatically put signs on obliterators|
|ManuallyConnectedSignsReplaceAutoSigns|false|True/False|If true, a player-placed sign that is connected to a chest via the SignConnectText option replaces automatically placed signs, <br>meaning the automatic signs will be removed from the chest until all manually connected signs are destroyed.|
