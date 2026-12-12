# Typed keys

Developers use [Apply catalog declarations and rename](../../README.md#data-validation), rather than typing GUIDs. Shop/Buy generates TextKeys.Shop.Buy; Languages and AssetKeys are independent roots. Serialized references retain identity through renames.

Arguments support only string/integer/decimal/Count. Call Bind or resolve again when gameplay data changes; locale events do not read gameplay objects through reflection.
