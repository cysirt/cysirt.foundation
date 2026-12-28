using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;

namespace cysirt.foundation
{
    /// <summary>
    /// Base class of thread-safe singleton caches.
    /// </summary>
    public abstract class CyCache<TCache, TKey, TValue>
        where TCache : CyCache<TCache, TKey, TValue>, new()
        where TKey : notnull
        where TValue : class?
    {
        private static readonly Lazy<TCache> LazyInstance = new(() => new TCache(), LazyThreadSafetyMode.ExecutionAndPublication);

        // Entries run the factory of a key only once, also for concurrent callers
        private readonly ConcurrentDictionary<TKey, Entry> _cache;

        /// <summary>
        /// The singleton instance.
        /// </summary>
        public static TCache Instance => LazyInstance.Value;

        /// <summary>
        /// Uses the default key comparer.
        /// </summary>
        protected CyCache() : this(null)
        {
        }

        /// <summary>
        /// Uses the given key comparer, the default if null.
        /// </summary>
        protected CyCache(IEqualityComparer<TKey>? keyComparer)
        {
            _cache = keyComparer != null
                ? new ConcurrentDictionary<TKey, Entry>(keyComparer)
                : new ConcurrentDictionary<TKey, Entry>();
        }

        // Creates its value once on first access, a failure is kept for all readers of the entry. Instead of Lazy<T>, which is
        // not trimming compatible for unconstrained type parameters.
        private sealed class Entry
        {
            private readonly object _lock = new();
            private Func<TValue>? _factory;
            private TValue? _value;
            private ExceptionDispatchInfo? _error;

            public Entry(Func<TValue> factory) => _factory = factory;

            public Entry(TValue value) => _value = value;

            public TValue Value
            {
                get
                {
                    // The factory is cleared after the value or the error is written
                    if (Volatile.Read(ref _factory) == null)
                    {
                        _error?.Throw();
                        return _value!;
                    }

                    lock (_lock)
                    {
                        if (_factory is { } factory)
                        {
                            try
                            {
                                _value = factory();
                            }
                            catch (Exception e)
                            {
                                _error = ExceptionDispatchInfo.Capture(e);
                            }

                            Volatile.Write(ref _factory, null);
                        }

                        _error?.Throw();
                        return _value!;
                    }
                }
            }

            // Without waiting or running the factory: false while not created or if the creation failed
            public bool TryGetCompleted([MaybeNullWhen(false)] out TValue value)
            {
                if (Volatile.Read(ref _factory) == null && _error == null)
                {
                    value = _value!;
                    return true;
                }

                value = default;
                return false;
            }
        }

        /// <summary>
        /// Gets or creates the value of a key. The factory runs once per key, concurrent callers wait for it; after a failure
        /// a later call tries again.
        /// </summary>
        public static TValue GetOrAdd(TKey key, Func<TKey, TValue> factory)
        {
            ArgumentNullException.ThrowIfNull(key);
            ArgumentNullException.ThrowIfNull(factory);

            var cache = Instance._cache;
            var entry = cache.GetOrAdd(key, static (k, f) => new Entry(() => f(k)), factory);

            try
            {
                return entry.Value;
            }
            catch
            {
                cache.TryRemove(new KeyValuePair<TKey, Entry>(key, entry));
                throw;
            }
        }

        /// <summary>
        /// Gets a cached value without waiting: a value still being created counts as not cached.
        /// </summary>
        public static bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
        {
            ArgumentNullException.ThrowIfNull(key);

            if (Instance._cache.TryGetValue(key, out var entry) && entry.TryGetCompleted(out value))
            {
                return true;
            }

            value = default;
            return false;
        }

        /// <summary>
        /// Checks for a cached value (see <see cref="TryGetValue"/>).
        /// </summary>
        public static bool ContainsKey(TKey key)
        {
            ArgumentNullException.ThrowIfNull(key);
            return Instance._cache.TryGetValue(key, out var entry) && entry.TryGetCompleted(out _);
        }

        /// <summary>
        /// Adds or replaces a value.
        /// </summary>
        public static void AddOrUpdate(TKey key, TValue value)
        {
            ArgumentNullException.ThrowIfNull(key);

            Instance._cache[key] = new Entry(value);
        }

        /// <summary>
        /// Removes all entries.
        /// </summary>
        public static void Clear()
        {
            Instance._cache.Clear();
        }
    }
}
