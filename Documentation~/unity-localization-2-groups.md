# Preserve Addressables group ownership

Unity Localization 2 can move existing entries when it resolves groups. Configure group ownership before editing the catalog. The resolver protects locales, string tables, asset tables, assets and resource tables. New entries follow the project's original group rules.

1. Check which groups own the existing entries.
2. Choose **RiseOn > Tools > Preserve Existing Addressables Groups** or the **Preserve Existing Groups** validation action.
3. Review the rules asset under `Assets/RiseOn/Localization` and commit it together with `ProjectSettings/EditorBuildSettings.asset`. The original rules asset stays unchanged.
4. Run catalog validation and build content. Check the group, address, labels and read-only flag for each entry. Unity's Localization Analyze rules should report the same group for each existing entry.
