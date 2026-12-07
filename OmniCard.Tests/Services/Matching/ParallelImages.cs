namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// Runs the per-image work of the whole-fixture-set tests (imaging / OCR baselines, scanner profile
/// verification) several images at a time. Each image is independent and the imaging + OCR services are
/// safe to share (stateless hashing, a pooled Tesseract engine per call), so the results are the same as a
/// one-at-a-time run, only in less wall-clock time. Results come back in input order.
/// </summary>
internal static class ParallelImages
{
    /// <summary>
    /// The xUnit trait CI uses to run these tests outside the code-coverage pass: coverage instruments
    /// every pixel loop and makes them 5-15x slower (see <c>.github/workflows/ci.yml</c>).
    /// </summary>
    internal const string SlowCategory = "Slow";

    // Capped so a many-core machine doesn't hold a dozen decoded 1200 dpi scans at once.
    private static int Workers => Math.Clamp(Environment.ProcessorCount, 2, 8);

    internal static async Task<TResult[]> MapAsync<T, TResult>(IReadOnlyList<T> items, Func<T, Task<TResult>> map)
    {
        var results = new TResult[items.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, items.Count),
            new ParallelOptions { MaxDegreeOfParallelism = Workers },
            async (i, _) => results[i] = await map(items[i]));
        return results;
    }

    internal static Task<TResult[]> Map<T, TResult>(IReadOnlyList<T> items, Func<T, TResult> map) =>
        MapAsync(items, item => Task.Run(() => map(item)));
}
