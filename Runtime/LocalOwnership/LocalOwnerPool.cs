using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace RiseOn.Localization.LocalOwnership {
    // No Unity types: a ResourceRequest cannot be canceled, so cancellation abandons
    // only this caller. The shared load is drained and its ownership always released.
    internal sealed class LocalOwnerPool<T> : IDisposable where T : class {
        internal sealed class Owned {
            internal readonly T Value;
            private Action release;
            internal Owned(T value, Action release) {
                Value = value ?? throw new ArgumentNullException(nameof(value));
                this.release = release ?? throw new ArgumentNullException(nameof(release));
            }
            internal void Release() => Interlocked.Exchange(ref release, null)?.Invoke();
        }
        internal sealed class Lease : IDisposable {
            private LocalOwnerPool<T> pool;
            private readonly Entry entry;
            internal T Value {
                get;
            }
            internal Lease(LocalOwnerPool<T> pool, Entry entry, T value) {
                this.pool = pool;
                this.entry = entry;
                Value = value;
            }
            public void Dispose() => Interlocked.Exchange(ref pool, null)?.Drop(entry);
        }
        internal sealed class Entry {
            internal readonly string Key;
            internal readonly TaskCompletionSource<Owned> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal readonly TaskCompletionSource<bool> Retired = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal int References;
            internal Owned Loaded;
            internal bool IsRetired;
            internal Action WaitLoad;
            internal Action Ready;
            internal Exception Error;
            internal bool IsComplete;
            internal Entry(string key) {
                Key = key;
                // All waiters can cancel before a failed load finishes.
                _ = Completion.Task.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
        private readonly object gate = new();
        private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);
        private readonly Func<string, Task<Owned>> load;
        private bool disposed;
        private readonly Func<string, Action<Owned, Exception>, Action> beginLoad;
        internal LocalOwnerPool(Func<string, Action<Owned, Exception>, Action> beginLoad) => this.beginLoad = beginLoad ?? throw new ArgumentNullException(nameof(beginLoad));
        internal LocalOwnerPool(Func<string, Task<Owned>> load) => this.load = load ?? throw new ArgumentNullException(nameof(load));

        internal async Task<Lease> Acquire(string key, CancellationToken token = default) {
            if (string.IsNullOrEmpty(key))
                throw new ArgumentException("Missing exact local owner identity.", nameof(key));
            token.ThrowIfCancellationRequested();
            Entry entry;
            bool start;
            lock (gate) {
                if (disposed)
                    throw new ObjectDisposedException(nameof(LocalOwnerPool<T>));
                start = !entries.TryGetValue(key, out entry);
                if (start)
                    entries.Add(key, entry = new Entry(key));
                checked {
                    entry.References++;
                }
            }
            if (start)
                Start(entry);
            var delivered = false;
            try {
                var canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using (token.Register(() => canceled.TrySetResult(true))) {
                    var winner = await Task.WhenAny(entry.Completion.Task, canceled.Task, entry.Retired.Task);
                    token.ThrowIfCancellationRequested();
                    if (winner == entry.Retired.Task)
                        throw new OperationCanceledException("Local ownership generation was reset.");
                    var owned = await entry.Completion.Task;
                    token.ThrowIfCancellationRequested();
                    lock (gate) {
                        if (entry.IsRetired)
                            throw new OperationCanceledException("Local ownership generation was reset.");
                        delivered = true;
                        return new Lease(this, entry, owned.Value);
                    }
                }
            } finally { if (!delivered) Drop(entry); }
        }

        // Provider completion is event driven, not a continuation on Unity's context.
        // A cold synchronous wait drives the same Entry and transfers exactly one lease.
        internal Func<bool> AcquireDirect(string key, Action<Lease, Exception> completed) {
            if (string.IsNullOrEmpty(key))
                throw new ArgumentException("Missing exact local owner identity.", nameof(key));
            if (completed == null)
                throw new ArgumentNullException(nameof(completed));
            Entry entry;
            bool start;
            bool done = false;
            lock (gate) {
                if (disposed)
                    throw new ObjectDisposedException(nameof(LocalOwnerPool<T>));
                start = !entries.TryGetValue(key, out entry);
                if (start)
                    entries.Add(key, entry = new Entry(key));
                checked {
                    entry.References++;
                }
                if (!entry.IsComplete)
                    entry.Ready += Ready;
            }
            if (start)
                Start(entry);
            else if (entry.IsComplete)
                Ready();
            return () => {
                if (!done)
                    entry.WaitLoad?.Invoke();
                return done;
            };
            void Ready() {
                Lease lease = null;
                Exception error;
                lock (gate) {
                    if (done)
                        return;
                    done = true;
                    error = entry.IsRetired ? new OperationCanceledException("Local ownership generation was reset.") : entry.Error;
                    if (error == null)
                        lease = new Lease(this, entry, entry.Loaded.Value);
                }
                if (error != null)
                    Drop(entry);
                completed(lease, error);
            }
        }
        private void Start(Entry entry) {
            if (beginLoad == null) {
                _ = Load(entry);
                return;
            }
            try {
                entry.WaitLoad = beginLoad(entry.Key, (owned, error) => Complete(entry, owned, error));
            } catch (Exception error) { Complete(entry, null, error); }
        }
        private async Task Load(Entry entry) {
            try {
                Complete(entry, await load(entry.Key), null);
            } catch (Exception error) { Complete(entry, null, error); }
        }
        private void Complete(Entry entry, Owned result, Exception error) {
            Owned release = null;
            Action ready;
            lock (gate) {
                if (entry.IsComplete)
                    return;
                error ??= result == null ? new InvalidOperationException("Local owner loader returned no ownership.") : null;
                entry.IsComplete = true;
                entry.Error = error;
                entry.Loaded = result;
                if (error != null) {
                    Remove(entry);
                    entry.Completion.TrySetException(error);
                } else {
                    if (entry.References == 0) {
                        Remove(entry);
                        entry.Loaded = null;
                        release = result;
                    }
                    entry.Completion.TrySetResult(result);
                }
                ready = entry.Ready;
                entry.Ready = null;
            }
            ready?.Invoke();
            release?.Release();
        }
        private void Remove(Entry entry) {
            if (entries.TryGetValue(entry.Key, out var current) && ReferenceEquals(current, entry))
                entries.Remove(entry.Key);
        }
        private void Drop(Entry entry) {
            Owned release = null;
            lock (gate) {
                if (entry.References <= 0)
                    throw new InvalidOperationException("Unbalanced local owner lease.");
                if (--entry.References == 0 && entry.Loaded != null) {
                    Remove(entry);
                    release = entry.Loaded;
                    entry.Loaded = null;
                }
            }
            release?.Release();
        }
        internal void Reset() => Retire(false);
        public void Dispose() => Retire(true);
        private void Retire(bool close) {
            var release = new List<Owned>();
            var notify = new List<Action>();
            lock (gate) {
                if (close)
                    disposed = true;
                foreach (var entry in entries.Values) {
                    entry.IsRetired = true;
                    if (entry.Ready != null) {
                        notify.Add(entry.Ready);
                        entry.Ready = null;
                    }
                    entry.Retired.TrySetResult(true);
                    if (entry.References == 0 && entry.Loaded != null) {
                        release.Add(entry.Loaded);
                        entry.Loaded = null;
                    }
                }
                entries.Clear();
            }
            // Existing leases remain usable until their own Dispose, including after reset.
            foreach (var callback in notify)
                callback();
            foreach (var owned in release)
                owned.Release();
        }
    }
}