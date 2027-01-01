namespace BeatSpiderSharp.Extensions;

public static class LinqExtensions
{
    public static IEnumerable<TValue> SelectNotNull<TValue>(this IEnumerable<TValue?> source) where TValue : struct
    {
        return source.Where(value => value.HasValue).Select(value => value!.Value);
    }

    public static IEnumerable<TValue> SelectNotNull<TValue>(this IEnumerable<TValue?> source) where TValue : class
    {
        return source.Where(value => value is not null).Cast<TValue>();
    }

    /// <summary>
    /// Runs <paramref name="action"/> on each element as it passes through.
    /// </summary>
    public static IAsyncEnumerable<TSource> Tap<TSource>(this IAsyncEnumerable<TSource> source, Action<TSource> action)
    {
        return source.Select(item =>
        {
            action(item);
            return item;
        });
    }

    /// <summary>
    /// Same result as <c>OrderByDescending(keySelector).Take(count)</c>, but holds only <paramref name="count"/>
    /// elements in memory instead of buffering the whole source.
    /// </summary>
    public static async Task<TSource[]> TakeTopByAsync<TSource, TKey>(this IAsyncEnumerable<TSource> source,
        int count, Func<TSource, TKey> keySelector, IComparer<TKey>? comparer = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(keySelector);

        // Match Take(0), yields nothing without touching the source.
        if (count <= 0) return [];

        var keyComparer = comparer ?? Comparer<TKey>.Default;

        // Orders keys worst-first, so we keep replacing the root when it is full
        var worstFirst = Comparer<(TKey Key, int Index)>.Create((x, y) =>
        {
            var byKey = keyComparer.Compare(x.Key, y.Key);
            return byKey != 0 ? byKey : y.Index.CompareTo(x.Index); // later element loses on equal key
        });

        // count can be far larger than the source, so cap what we reserve up front
        var heap = new PriorityQueue<TSource, (TKey Key, int Index)>(Math.Min(count, 1000), worstFirst);
        var index = 0;

        await foreach (var item in source.WithCancellation(ct))
        {
            var key = (keySelector(item), index++);
            if (heap.Count < count)
            {
                heap.Enqueue(item, key);
            }
            else
            {
                // replace the root if needed
                heap.EnqueueDequeue(item, key);
            }
        }

        // Dequeuing is worst first and sorted, so fill from the back
        var result = new TSource[heap.Count];
        for (var i = result.Length - 1; i >= 0; i--)
        {
            result[i] = heap.Dequeue();
        }

        return result;
    }
}
