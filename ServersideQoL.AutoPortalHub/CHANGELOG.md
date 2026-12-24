### Unreleased
- Added option `Layout` with the new portal hub layout `BiomeBays`: a central hall with a labeled bay for each biome and special bays for merchants, routes and mining. Bays, tags, colors and displayed items can be changed in `ArgusMagnus.{PluginName}.Advanced.yml`
- Added option `MainPortals` to place portals in the center of the portal hub (`BiomeBays` only)
- Added option `Decorations` to decorate the bays (`BiomeBays` only). The decorations of each bay can be changed in `ArgusMagnus.{PluginName}.Advanced.yml`
- Added options `Lighting` and `PortalTorches` to change or reduce the lights in the portal hub
- Fixed renaming portals in the hub not working after a config change until the hub was updated

### v2.6.1
- Minor fixes

### v2.6.0
- Fixed use of uninitialized peers, potentially leading to various issues [#402](https://github.com/ArgusMagnus/ValheimServersideQoL/issues/402)
- Added hanging braziers to portal hub [#406](https://github.com/ArgusMagnus/ValheimServersideQoL/issues/406)

### v2.4.0
- Added safety net for cases where players landed outside or fell through the portal hub [#359](https://github.com/ArgusMagnus/ValheimServersideQoL/issues/359)

### v2.1.0
- Added option `SignVerticalOffset` in `ArgusMagnus.{PluginName}.Advanced.yml` that controls the vertical offset of signs in the portal hub [#289](https://github.com/ArgusMagnus/ValheimServersideQoL/issues/289)

### v2.0.11
- Support for the new core options `UnifiedConfig` and `ConfigPerWorld`
- Fixed paired portal not renamed when renaming a portal in the hub [#221](https://github.com/ArgusMagnus/ValheimServersideQoL/issues/221)

### v2.0.0
- Initial release