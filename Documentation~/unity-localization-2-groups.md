# Unity Localization 2.0: preserve existing Addressables groups

Localization 2.0 removed `GroupResolver.RespectUserGroups`. Its default resolver moves an existing entry to the resolved group. The absence of that property must not be accepted as evidence that game ownership is preserved.

The pack now blocks authoring/content validation until every relevant resolver either advertises the enabled legacy flag or uses the configured preserving resolver. Localization 2.0's additional Resource Tables resolver is included when the public API exists.

## Explicit migration

1. Commit/back up the current Addressables settings, groups and active Localization Group Rules. If an earlier import already moved entries, restore the authoritative group membership first; migration preserves the current entries and cannot infer historical ownership.
2. Run `RiseOn > Tools > Preserve Existing Addressables Groups`, or the matching `Preserve Existing Groups` validation action.
3. The action creates a new persistent rules asset under `Assets/RiseOn/Localization`, copies the active rules, wraps all resolvers, and activates the copy through Unity's public `AddressableGroupRules.Instance` setter. The original asset remains unchanged. No entry, group schema, address, label or read-only flag is changed by this action.
4. Review and commit the new rules asset and `ProjectSettings/EditorBuildSettings.asset`. The latter is Unity's config-object registration, so it must accompany the new rules asset. Keep the package installed: serialized wrappers belong to its editor assembly.
5. Run the normal official Apply Languages/Create Tables actions only if the catalog needs them. Then Preview renames, Apply catalog declarations and the normal official content build. No CreateBackend/CreateAddressables reset is needed for an existing configured project.
6. Reopen the editor and rerun integration validation/content build. Compare entry GUID -> group GUID, address, labels, read-only and schema before/after. Run Unity's Localization Analyze rules: expected group names for existing entries must match the preserved groups.

The wrapper returns existing entries before calling the original rule, preventing even unused destination-group creation. For assets without an entry it delegates to the copied original resolver, including custom resolver fields and its read-only policy. Analyze uses the same preservation policy.

`Repair Localization Entries` still only repairs pack-created entries. Game-owned entry drift remains a validation error and must be restored from the game's authoritative source-control/snapshot; migration does not silently adopt or overwrite it.

## Evidence scope

The offline harness exercises the production wrapper/migration policy together with the exact Unity Localization 2.0 `GroupResolver.cs` and fake storage APIs. An independent compiler pass references real Unity 6000.7.0f1 / Localization 2.0 / Addressables assemblies. These checks do not prove native AssetDatabase serialization, domain reload, Apply/content build, player or device behavior. The three staged Editor tests cover those focused native resolver/serialization contracts and must run in Unity before publication.
