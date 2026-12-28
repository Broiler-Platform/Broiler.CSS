namespace Broiler.CSS.Dom.Tests;

public sealed class BoundedCacheTests
{
    [Fact]
    public void It_Keeps_The_First_Value()
    {
        var cache = new BoundedCache<string, string>(limit: 10);
        Assert.False(cache.TryGetValue("a", out _));

        cache.Add("a", "first");
        cache.Add("a", "second");
        Assert.True(cache.TryGetValue(new string('a', 1), out var value));
        Assert.Equal("first", value);
        Assert.False(cache.TryGetValue("A", out _));
    }

    /// <summary>A value that is there already does not count again.</summary>
    [Fact]
    public void It_Starts_Anew_When_It_Is_Full()
    {
        var cache = new BoundedCache<int, int>(limit: 3);
        int[] Kept() => [.. Enumerable.Range(1, 9).Where(key => cache.TryGetValue(key, out var value) && value == -key)];

        void Add(params int[] keys)
        {
            foreach (var key in keys)
                cache.Add(key, -key);
        }

        Add(1, 2, 2, 2, 3);
        Assert.Equal([1, 2, 3], Kept());

        Add(4);
        Assert.Empty(Kept());

        Add(5, 6, 7);
        Assert.Equal([5, 6, 7], Kept());
    }

    /// <summary>
    /// REGRESSION GUARD: the engine looked for the references in the value of a custom property again for each element that
    /// a rule gives it, which took a seventh of the time with a sheet that has many of them.
    /// </summary>
    [Fact]
    public void The_References_In_A_Value_Are_Looked_For_Once()
    {
        const string Value = "var(--once, var(--in-a-fallback)) 1px var(--behind)";
        var references = CssSubstitution.ReferencesIn(Value);

        Assert.Equal(["--once", "--in-a-fallback", "--behind"], references.Select(static reference => reference.Name));
        Assert.Same(references, CssSubstitution.ReferencesIn(new string(Value)));
    }

    [Fact]
    public void Threads_Can_Share_It()
    {
        var cache = new BoundedCache<int, string>(limit: 50);

        Parallel.For(0, 20_000, index =>
        {
            var key = index * 7 % 120;
            if (!cache.TryGetValue(key, out var value))
                cache.Add(key, value = $"{key}");
            Assert.Equal($"{key}", value);
        });
    }
}
