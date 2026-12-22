using System.Runtime.CompilerServices;
using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>What a change to a document does to an engine that has styled it.</summary>
public sealed class CssStyleEngineInvalidationTests
{
    // A renderer builds an engine for each render tree of a document that changes, and drops it.
    [Fact]
    public void A_Document_Does_Not_Keep_Its_Engines_Alive()
    {
        var element = NewElement("div");
        var dropped = StyleOnce(element);

        Collect();

        Assert.False(dropped.TryGetTarget(out _));
        element.SetAttribute("class", "a");
        Assert.Equal("red", EngineWith(".a { color: red; }").GetComputedStyle(element).GetPropertyValue("color"));

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference<CssStyleEngine> StyleOnce(DomElement element)
        {
            var engine = EngineWith(".a { color: red; }");
            engine.GetComputedStyle(element);
            return new WeakReference<CssStyleEngine>(engine);
        }
    }

    [Fact]
    public void An_Engine_In_Use_Still_Hears_Of_Changes_After_A_Collection()
    {
        var element = NewElement("div");
        var engine = EngineWith("div { color: blue; } .a { color: red; }");
        Assert.Equal("blue", engine.GetComputedStyle(element).GetPropertyValue("color"));

        Collect();
        element.SetAttribute("class", "a");

        Assert.Equal("red", engine.GetComputedStyle(element).GetPropertyValue("color"));
    }

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static CssStyleEngine EngineWith(string css)
    {
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return engine;
    }

    /// <summary>An element in the body of a new document.</summary>
    private static DomElement NewElement(string name)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        var element = document.CreateElement(name);
        document.AppendChild(html);
        html.AppendChild(body);
        body.AppendChild(element);
        return element;
    }
}
