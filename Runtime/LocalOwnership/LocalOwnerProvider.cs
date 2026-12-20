using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.Scripting;

namespace RiseOn.Localization.LocalOwnership {
    // Catalog entries use exact persistent GUID:localID as InternalId. The generated
    // metadata is tiny; loading it does not eagerly load the held prefabs/fonts.
    [Preserve]
    internal sealed class LocalOwnerProvider : ResourceProviderBase {
        private LocalOwnerResources resources;
        private readonly Dictionary<string, List<LocalOwnerResources.AssetLease>> leases = new(StringComparer.Ordinal);
        private int pending;
        private bool disposed;
        private static string Identity(IResourceLocation location, Type requested) {
            if (LocalOwnerRoute.TryResolve(location.Data as string, location.InternalId, requested, out var identity))
                return identity;
            throw new InvalidOperationException("Local owner catalog routing was missing or rewritten. Rebuild catalog declarations.");
        }
        public override Type GetDefaultType(IResourceLocation location) => location.ResourceType;
        public override bool CanProvide(Type type, IResourceLocation location) =>
            !disposed && location != null && type != null && type.IsAssignableFrom(location.ResourceType) && LocalOwnerRoute.TryResolve(location.Data as string, location.InternalId, type, out _);
        public override void Provide(ProvideHandle handle) {
            string id = null;
            var finished = false;
            pending++;
            // Install before starting IO: completed may run synchronously on a warm
            // Resources load, and Addressables may wait before Unity pumps events.
            Func<bool> wait = null;
            handle.SetWaitForCompletionCallback(() => finished || (wait != null && wait()));
            try {
                id = Identity(handle.Location, handle.Type);
                if (disposed)
                    throw new ObjectDisposedException(nameof(LocalOwnerProvider));
                if (resources == null) {
                    var index = Resources.Load<LocalOwnerIndex>(LocalOwnerIndex.ResourcePath);
                    if (index == null)
                        throw new InvalidOperationException("Missing local-owner index. Run " + LocalizationApply.Label + ".");
                    resources = new LocalOwnerResources(index.Read().Manifest());
                }
                wait = resources.AcquireDirect(id, handle.Type, Complete);
            } catch (Exception error) { Complete(null, error); }
            void Complete(LocalOwnerResources.AssetLease acquired, Exception error) {
                if (finished) {
                    acquired?.Dispose();
                    return;
                }
                if (error == null && acquired != null && !handle.Type.IsInstanceOfType(acquired.Asset))
                    error = new InvalidOperationException("Prepared owner asset disagrees with the actual requested asset type.");
                if (error == null && disposed)
                    error = new ObjectDisposedException(nameof(LocalOwnerProvider));
                if (error != null)
                    acquired?.Dispose();
                else {
                    if (!leases.TryGetValue(handle.Location.InternalId, out var owners))
                        leases.Add(handle.Location.InternalId, owners = new());
                    owners.Add(acquired);
                }
                // ResourceManager may release/reenter inside Complete callbacks.
                finished = true;
                pending--;
                handle.Complete(error == null ? acquired.Asset : null, error == null, error);
            }
        }
        public override void Release(IResourceLocation location, object asset) {
            var identity = location.InternalId;
            if (!leases.TryGetValue(identity, out var owners))
                throw new InvalidOperationException("Unbalanced exact local-owner release.");
            var index = owners.FindIndex(lease => ReferenceEquals(lease.Asset, asset));
            if (index < 0)
                throw new InvalidOperationException("Local-owner release has a different object identity.");
            var owner = owners[index];
            owners.RemoveAt(index);
            if (owners.Count == 0)
                leases.Remove(identity);
            owner.Dispose();
        }
        // Keep this provider registered until ResourceManager has released every
        // handle. Reset only retires pending generations; it never destroys fonts.
        internal void ResetPending() {
            resources?.Reset();
        }
        internal void Shutdown() {
            if (pending != 0 || leases.Count != 0)
                throw new InvalidOperationException("Release Addressables and presentation owners before provider shutdown.");
            disposed = true;
            resources?.Dispose();
            resources = null;
        }
    }
}