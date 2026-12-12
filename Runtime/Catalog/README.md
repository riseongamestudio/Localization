# Catalog and ownership

Content authors use [settings](../../README.md#quick-start). Unity Tables hold text; settings hold schema, references, and hashes. Direct table edits/imports require accepting changes and Apply catalog declarations. Recover missing tables/metadata from source control.

Assets that are not yet Addressable are registered in the pack group. Existing game assets retain their group/address. Removing a mapping does not delete a file or game entry. Pack entries remain until all external consumers are proven absent; developers clean them explicitly with Unity tools after checking usages.
