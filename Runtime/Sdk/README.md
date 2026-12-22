# SDK lifecycle

Developers read the [main guide](../../README.md) to configure Boot and handle results. APIs require Unity's main thread. Nothing loads implicitly before Boot; failures retain code/cause, and Value is readable only on Success.

`Snapshot` holds the current state; the `Changed` event delivers each subsequent Version once. Unsubscribe when the consumer stops. Busy retains committed text. Load/save failures retain the old state when restoration succeeds; failed restoration enters InvalidState. Recover through Boot/restart.

State acquires Unity table/cache operations; bindings acquire separate asset operations before assignment. Failed candidates release partial loads; old state is released after subscribers. The pack does not call ReleaseAllTables on game content. Boot and language switches await text preparation before committing a locale; Thai resource loading is asynchronous and dictionary decoding/trie construction run on a worker.
