using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>The sizes of the nearest query containers of an element, per physical axis, for container query length units (CSS Conditional 5 §7).</summary>
internal sealed class ContainerBox
{
    public double Width;
    public double Height;
    public bool HasWidth;
    public bool HasHeight;
}

public sealed partial class ComputedStyle
{
    private ContainerTraits? _traits;
    private ContainerBox? _container;

    /// <summary><c>container-type</c> and <c>container-name</c>, read once per style.</summary>
    internal ContainerTraits ContainerTraits
    {
        get
        {
            ContainerTraits? t = Volatile.Read(ref _traits);
            if (t is null)
            {
                t = ContainerTraits.Of(this);
                Volatile.Write(ref _traits, t);
            }

            return t;
        }
    }

    /// <summary>
    /// True when a declared value uses a container query length unit. Such a style is not shared with other elements, because the same text means
    /// another length under another query container; it is built once per element and carries its <see cref="Container"/>.
    /// </summary>
    internal bool UsesContainerUnits { get; set; }

    /// <summary>
    /// True when building this style evaluated an <c>env()</c>. Such a style is not shared with other elements or looked up again, because the same text is another
    /// value under other environment values, and it is the set a change of the values restyles.
    /// </summary>
    internal bool UsesEnvironment { get; set; }

    /// <summary>The query containers the element's <c>cq*</c> units are relative to; null when it has none, which means the small viewport. Set before the style is shared.</summary>
    internal ContainerBox? Container
    {
        get => _container;
        set => _container = value;
    }

    // The length context of a value of this style: the container of the element a cq unit is used on, else the viewport (CSS Conditional 5 §7).
    internal LengthContext WithContainer(LengthContext context) =>
        _container is not { } b
            ? context
            : context with
            {
                HasContainer = true,
                ContainerWidth = b.HasWidth ? b.Width : context.ViewportWidth,
                ContainerHeight = b.HasHeight ? b.Height : context.ViewportHeight,
            };
}
