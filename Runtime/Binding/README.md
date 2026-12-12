# Text and asset bindings

Developers attach [components](../../README.md#components), select text/font keys with the picker, and supply matching arguments. Call Bind when gameplay arguments change; scenes wait for Boot.

Each binding owns its subscription and asset lease. Disable/destroy restores the original references before releasing them; enabling receives the current state. Do not attach a raw Unity localizer to the same property.

Failures clear text and retain LastError without echoing a key or English fallback. The binding does not mirror layout. SDK/Notifications values remain logical Unicode; pseudo localization affects only tools presentation. TMP presentation enables mark and mkmk without removing game features, and restores the original feature list on release.
