using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace RiseOn.Localization.LocalOwnership {
    internal sealed class LocalOwnerResources : IDisposable {
        internal sealed class AssetLease : IDisposable {
            private LocalOwnerPool<LocalOwnerHolder>.Lease owner;
            internal UnityEngine.Object Asset {
                get;
            }
            internal AssetLease(LocalOwnerPool<LocalOwnerHolder>.Lease owner, UnityEngine.Object asset) {
                this.owner = owner;
                Asset = asset;
            }
            public void Dispose() => Interlocked.Exchange(ref owner, null)?.Dispose();
        }
        private readonly int thread;
        private readonly SynchronizationContext context;
        private readonly LocalOwnerManifest manifest;
        private readonly LocalOwnerPool<LocalOwnerHolder> pool;
        private readonly Dictionary<LocalOwnerHolder, int> holderReferences = new();
        internal LocalOwnerResources(LocalOwnerManifest manifest) {
            // Construct on Unity's thread. No synchronization context means unload
            // marshaling could be unsafe, so fail before any ResourceRequest starts.
            context = SynchronizationContext.Current ?? throw new InvalidOperationException("Create local owners on Unity's main thread.");
            thread = Environment.CurrentManagedThreadId;
            this.manifest = manifest ?? throw new ArgumentNullException(nameof(manifest));
            pool = new LocalOwnerPool<LocalOwnerHolder>(BeginLoad);
        }
        internal async Task<AssetLease> Acquire(string identity, Type requiredType, CancellationToken token = default) {
            CheckThread();
            if (requiredType == null || !typeof(UnityEngine.Object).IsAssignableFrom(requiredType))
                throw new ArgumentException("Require a Unity asset type.", nameof(requiredType));
            _ = manifest.ResourceFor(identity); // Unknown identities fail before any IO.
            var lease = await pool.Acquire(identity, token);
            try {
                CheckThread();
                if (!requiredType.IsInstanceOfType(lease.Value.asset))
                    throw new InvalidOperationException("Prepared local asset type does not match the request.");
                return new AssetLease(lease, lease.Value.asset);
            } catch { lease.Dispose(); throw; }
        }
        internal Func<bool> AcquireDirect(string identity, Type requiredType, Action<AssetLease, Exception> completed) {
            CheckThread();
            if (requiredType == null || !typeof(UnityEngine.Object).IsAssignableFrom(requiredType))
                throw new ArgumentException("Require a Unity asset type.", nameof(requiredType));
            _ = manifest.ResourceFor(identity);
            return pool.AcquireDirect(identity, (lease, error) => {
                if (error != null) {
                    completed(null, error);
                    return;
                }
                try {
                    CheckThread();
                    if (!requiredType.IsInstanceOfType(lease.Value.asset))
                        throw new InvalidOperationException("Prepared local asset type does not match the request.");
                } catch (Exception failure) { lease.Dispose(); completed(null, failure); return; }
                completed(new AssetLease(lease, lease.Value.asset), null);
            });
        }
        private Action BeginLoad(string identity, Action<LocalOwnerPool<LocalOwnerHolder>.Owned, Exception> completed) {
            CheckThread();
            var path = manifest.ResourceFor(identity);
            var request = Resources.LoadAsync<LocalOwnerHolder>(path);
            LocalOwnerHolder ownedHolder = null;
            var resolved = false;
            var drained = false;
            var releaseRequested = false;
            // Native ResourceRequest cannot cancel. A synchronous Resources.Load may
            // finish the holder before its async event is dispatched. Keep the container
            // pinned until that original request is drained, even if every lease left.
            void ReleaseWhenDrained() {
                // Lease.Dispose is valid on workers. Serialize drain/release state
                // on Unity's thread as well as the final Resources.UnloadAsset.
                if (Environment.CurrentManagedThreadId != thread) {
                    context.Post(_ => ReleaseWhenDrained(), null);
                    return;
                }
                releaseRequested = true;
                if (drained && ownedHolder != null) {
                    var holder = ownedHolder;
                    ownedHolder = null;
                    Release(holder);
                }
            }
            void Resolve(LocalOwnerHolder holder) {
                if (resolved)
                    return;
                resolved = true;
                if (holder != null) {
                    holderReferences.TryGetValue(holder, out var references);
                    holderReferences[holder] = checked(references + 1);
                    ownedHolder = holder;
                }
                if (holder == null || holder.asset == null || holder.guid + ":" + holder.localId.ToString(System.Globalization.CultureInfo.InvariantCulture) != identity) {
                    ReleaseWhenDrained();
                    completed(null, new InvalidOperationException("Missing or mismatched exact local owner: " + identity));
                } else
                    completed(new LocalOwnerPool<LocalOwnerHolder>.Owned(holder, ReleaseWhenDrained), null);
            }
            void NativeCompleted() {
                if (drained)
                    return;
                drained = true;
                var holder = request.asset as LocalOwnerHolder;
                if (resolved && ownedHolder == null && holder != null) {
                    // A failed synchronous attempt can still be followed by a
                    // successful native completion. Drain its generated container.
                    holderReferences.TryGetValue(holder, out var references);
                    holderReferences[holder] = checked(references + 1);
                    Release(holder);
                }
                Resolve(holder);
                if (releaseRequested)
                    ReleaseWhenDrained();
            }
            if (request.isDone)
                NativeCompleted();
            else
                request.completed += _ => NativeCompleted();
            return () => {
                CheckThread();
                if (resolved)
                    return;
                if (request.isDone)
                    NativeCompleted();
                else {
                    // Public synchronous Resources API. Never spin on a Task whose
                    // continuation needs the blocked UnitySynchronizationContext.
                    try {
                        Resolve(Resources.Load<LocalOwnerHolder>(path));
                    } catch (Exception error) { if (!resolved) { resolved = true; completed(null, error); } }
                }
            };
        }
        private void Release(LocalOwnerHolder holder) {
            // Only unload our generated container, never the shared TMP/source/font,
            // material, prefab, live instance or a Resources asset owned by the game.
            if (Environment.CurrentManagedThreadId == thread)
                Unload();
            else
                context.Post(_ => Unload(), null);
            void Unload() {
                if (holder == null)
                    return;
                // A stale generation's queued release must not unload a holder
                // already reacquired by the new generation from Resources.
                if (!holderReferences.TryGetValue(holder, out var references) || references <= 0)
                    throw new InvalidOperationException("Unbalanced generated holder ownership.");
                if (references > 1)
                    holderReferences[holder] = references - 1;
                else {
                    holderReferences.Remove(holder);
                    Resources.UnloadAsset(holder);
                }
            }
        }
        private void CheckThread() {
            if (Environment.CurrentManagedThreadId != thread)
                throw new InvalidOperationException("Use local asset acquisition on Unity's main thread.");
        }
        internal void Reset() {
            CheckThread();
            pool.Reset();
        }
        public void Dispose() {
            CheckThread();
            pool.Dispose();
        }
    }
}