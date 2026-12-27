using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// The engine is re-entered from multiple threads: the HtmlBridge's <c>GetComputedProps</c> routes
/// through the engine's sparse projection, and JS continuations dispatched on ThreadPool threads run
/// that computed-style/geometry work concurrently with the main-thread layout pass. Before the
/// engine's caches were synchronised, that race corrupted the plain <see cref="Dictionary{TKey,TValue}"/>
/// backing stores and aborted the process with "Operations that change non-concurrent collections
/// must have exclusive access" — the crash that gated the css-view-transitions WPT tests in issue
/// #1445. These tests hammer every public query path concurrently with cache-invalidating stylesheet
/// mutations; they must complete without any collection-corruption throw.
/// </summary>
public sealed class CssStyleEngineConcurrencyTests
{
    [Fact]
    public void Concurrent_Style_Queries_And_Invalidations_Do_Not_Corrupt_Caches()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        document.AppendChild(html);
        html.AppendChild(body);

        var elements = new List<DomElement>();
        for (var i = 0; i < 64; i++)
        {
            var div = document.CreateElement("div");
            div.ClassName = i % 2 == 0 ? "even" : "odd";
            div.Id = $"n{i}";
            body.AppendChild(div);
            elements.Add(div);
        }

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            "div { color: red; } .even { color: green; } .odd { color: blue; } #n0 { color: purple; }"));

        const int workers = 12;
        const int iterations = 150;
        var errors = new ConcurrentQueue<Exception>();
        using var start = new Barrier(workers);

        Parallel.For(0, workers, worker =>
        {
            start.SignalAndWait();
            try
            {
                for (var iteration = 0; iteration < iterations; iteration++)
                {
                    foreach (var element in elements)
                    {
                        // Exercise all four cache-backed public paths: the computed-style cache,
                        // the sparse projection cache, and the declared-cascade cache (twice).
                        engine.GetComputedStyle(element);
                        engine.GetSparseComputedStyle(element, sparseInheritance: true);
                        engine.GetCascadedStyle(element, includeInlineStyle: true);
                        engine.GetCascadedDeclaredValues(element);
                    }

                    // A minority of workers keep clearing and re-populating the caches mid-query,
                    // which is what turns concurrent reads/writes into a corrupting race.
                    if (worker % 4 == 0)
                    {
                        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
                            $".even {{ background-color: rgb(0, 0, {iteration % 256}); }}"));
                        engine.InvalidateComputedStyleCaches();
                    }
                }
            }
            catch (Exception ex)
            {
                errors.Enqueue(ex);
            }
        });

        Assert.Empty(errors);
    }

    /// <summary>
    /// Multithreading item #12's exit gate at the engine level: resolving a document's cascade on
    /// many threads must produce exactly what resolving it on one thread produces.
    /// </summary>
    /// <remarks>
    /// The crash test above says the caches survive concurrency; it does not say the <em>answers</em>
    /// do, and it cannot — it never compares a value. That distinction is the whole risk of the
    /// renderer's warm pass: the cascade recurses into ancestors, so two threads can race the same
    /// ancestor, and "both computed something valid" is only good enough if they computed the same
    /// thing. Here the sequential result is taken first, on a pristine engine, and a second engine
    /// with an identical sheet set is driven from every thread at once and compared property by
    /// property.
    /// </remarks>
    [Fact]
    public void Parallel_Cascade_Matches_The_Sequential_Cascade_Property_For_Property()
    {
        const string sheet =
            "div { color: red; padding: 2px } .even { color: green; font-weight: bold }"
            + ".odd { color: blue } #n0 { color: purple } section div { margin-left: 3px }"
            + "div[data-k='1'] { border-left: 1px solid black } section > div em { font-style: italic }";

        var (sequentialDocument, sequentialElements) = BuildDocument();
        var sequentialEngine = new CssStyleEngine();
        sequentialEngine.AddStyleSheet(new CssParser().ParseStyleSheet(sheet));

        var expected = new List<IReadOnlyDictionary<string, string>>(sequentialElements.Count);
        foreach (var element in sequentialElements)
            expected.Add(sequentialEngine.GetCascadedStyle(element, includeInlineStyle: true));

        // A second, structurally identical document: reusing the first would compare a parallel run
        // against a cache the sequential run had already filled, which proves nothing.
        var (parallelDocument, parallelElements) = BuildDocument();
        var parallelEngine = new CssStyleEngine();
        parallelEngine.AddStyleSheet(new CssParser().ParseStyleSheet(sheet));

        // Eight, which is the thread count the roadmap's exit gate names, and deliberately more than
        // this machine's core count: oversubscription is what interleaves the ancestor recursion.
        var actual = new IReadOnlyDictionary<string, string>[parallelElements.Count];
        Parallel.For(
            0,
            parallelElements.Count,
            new ParallelOptions { MaxDegreeOfParallelism = 8 },
            i => actual[i] = parallelEngine.GetCascadedStyle(parallelElements[i], includeInlineStyle: true));

        Assert.Equal(expected.Count, actual.Length);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal(
                expected[i].OrderBy(pair => pair.Key, StringComparer.Ordinal).ToArray(),
                actual[i].OrderBy(pair => pair.Key, StringComparer.Ordinal).ToArray());
        }

        // The sheet has to be doing something, or the comparison above is a tautology over empty maps.
        Assert.Contains(expected, style => style.ContainsKey("color"));
        GC.KeepAlive(sequentialDocument);
        GC.KeepAlive(parallelDocument);
    }

    /// <summary>
    /// A result computed across an invalidation must not be memoized, on any of the engine's cache
    /// paths. The cascade reads inline style through the host's provider in the middle of a
    /// computation, and a host that re-syncs its stylesheets from there invalidates the engine while
    /// the result is still in flight — the single-threaded form of the race in which another thread
    /// adds a sheet between a computation's start and its store.
    /// </summary>
    /// <remarks>
    /// Before the fix, the computed-style, ancestor and sparse paths stored that stale result
    /// unguarded, so every later query kept answering from the sheets that had just been replaced.
    /// The cascaded path was already guarded and is the control.
    /// </remarks>
    [Theory]
    [InlineData("computed")]
    [InlineData("computed-ancestor")]
    [InlineData("sparse")]
    [InlineData("cascaded")]
    public void A_Result_Computed_Across_An_Invalidation_Is_Not_Cached(string path)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        var child = document.CreateElement("div");
        document.AppendChild(html);
        html.AppendChild(body);
        body.AppendChild(child);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("body { color: red; }"));

        var resynced = false;
        engine.SetInlineStyleSource(element =>
        {
            if (!resynced && ReferenceEquals(element, body))
            {
                resynced = true;
                engine.AddStyleSheet(new CssParser().ParseStyleSheet("body { color: green; }"));
            }
            return null;
        });

        Func<string?> bodyColor = path switch
        {
            "computed" => () => engine.GetComputedStyle(body).GetPropertyValue("color"),
            // The child's computation resolves body through the ancestor recursion, which is where
            // the invalidation lands; the stale body entry was then read back by a direct query.
            "computed-ancestor" => () =>
            {
                engine.GetComputedStyle(child);
                return engine.GetComputedStyle(body).GetPropertyValue("color");
            },
            "sparse" => () => engine.GetSparseComputedStyle(body, sparseInheritance: true).GetValueOrDefault("color"),
            "cascaded" => () => engine.GetCascadedStyle(body, includeInlineStyle: true).GetValueOrDefault("color"),
            _ => throw new ArgumentOutOfRangeException(nameof(path)),
        };

        bodyColor();
        Assert.True(resynced);

        Assert.Equal("green", bodyColor());
        GC.KeepAlive(document);
    }

    /// <summary>
    /// The same, for the inline declaration block itself. It is read before the sheets are, so the
    /// invalidation that announces a new block can land between the two: here from the host's provider,
    /// in general from another thread. The result holds the old block and must not be memoized.
    /// </summary>
    [Fact]
    public void Inline_Style_Replaced_While_It_Is_Read_Is_Not_Cached()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);

        var engine = new CssStyleEngine();
        var inline = "color: red";
        engine.SetInlineStyleSource(_ =>
        {
            var read = inline;
            if (inline != "color: green")
            {
                inline = "color: green";
                engine.InvalidateComputedStyleCaches();
            }
            return read;
        });

        engine.GetCascadedStyle(html, includeInlineStyle: true);
        Assert.Equal("color: green", inline);

        Assert.Equal("green", engine.GetCascadedStyle(html, includeInlineStyle: true)["color"]);
        GC.KeepAlive(document);
    }

    [Fact]
    public void Renderer_Uses_The_Same_Cascade_For_Values_And_Corner_Metadata()
    {
        var document = new DomDocument();
        var element = document.CreateElement("div");
        document.AppendChild(element);

        var engine = new CssStyleEngine();
        const string replacement = "border-radius: 9px; border-top-left-radius: 3px";
        var inline = "border-radius: 7px";
        engine.SetInlineStyleSource(_ =>
        {
            var current = inline;
            if (current != replacement)
            {
                inline = replacement;
                engine.InvalidateComputedStyleCaches();
            }

            return current;
        });

        var first = engine.GetCascadedStyle(element, includeInlineStyle: true);
        Assert.Equal("7px", first["border-radius"]);
        Assert.False(first.ContainsKey("border-top-left-radius"));

        var next = engine.GetCascadedStyle(element, includeInlineStyle: true);
        Assert.Equal("3px", next["border-top-left-radius"]);
    }

    private static (DomDocument Document, List<DomElement> Elements) BuildDocument()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        document.AppendChild(html);
        html.AppendChild(body);

        var elements = new List<DomElement> { html, body };
        for (var section = 0; section < 12; section++)
        {
            var host = document.CreateElement("section");
            body.AppendChild(host);
            elements.Add(host);

            for (var i = 0; i < 24; i++)
            {
                var div = document.CreateElement("div");
                div.ClassName = i % 2 == 0 ? "even" : "odd";
                div.Id = $"s{section}n{i}";
                div.SetAttribute("data-k", (i % 3).ToString(System.Globalization.CultureInfo.InvariantCulture));
                host.AppendChild(div);
                elements.Add(div);

                var em = document.CreateElement("em");
                div.AppendChild(em);
                elements.Add(em);
            }
        }

        return (document, elements);
    }
}
