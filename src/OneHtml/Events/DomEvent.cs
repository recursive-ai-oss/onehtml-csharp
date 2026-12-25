using System;

namespace RecursiveAI.OneHtml.Events;

/// <summary>The phase an event is in while it is dispatched (DOM 2.2 <c>eventPhase</c>).</summary>
public enum EventPhase : byte
{
    /// <summary>Not being dispatched.</summary>
    None = 0,

    /// <summary>Travelling down to the target.</summary>
    Capturing = 1,

    /// <summary>At the target, or at a host whose shadow tree contains the target.</summary>
    AtTarget = 2,

    /// <summary>Travelling back up.</summary>
    Bubbling = 3,
}

internal struct PathItem
{
    public EventTargetRef Invocation;
    public EventTargetRef ShadowAdjusted;
    public EventTargetRef Related;
    public bool InvocationInShadowTree;
    public bool RootOfClosedTree;
    public bool SlotInClosedTree;
}

/// <summary>
/// A DOM event (DOM 2.2). An event is an ordinary object the caller owns: build one, dispatch it, and call <see cref="Reset"/> to use
/// it again, which allocates nothing. Subclass it (or use <see cref="HostData"/>) to carry host payloads; the typed UI Events payloads
/// are subclasses in this namespace. Not thread-safe: use an event on the thread that dispatches it.
/// </summary>
public class DomEvent
{
    private string _type = string.Empty;
    private bool _bubbles;
    private bool _cancelable;
    private bool _composed;
    private bool _initialized;
    private bool _stopPropagation;
    private bool _stopImmediate;
    private bool _canceled;
    private bool _inPassiveListener;
    private bool _dispatching;
    private PathItem[] _path = [];
    private int _pathCount;

    // By path index, the lists that host objects own, and those objects, so that they live while the event is on its way. Beside the
    // path and not in it, so that a dispatch without such lists pays nothing for them.
    private (EventListenerList? List, IEventListenerOwner? Owner)[]? _owned;

    // Like the path's spare: a thread's next dispatch takes it over, so a dispatch allocates nothing.
    [ThreadStatic]
    private static (EventListenerList? List, IEventListenerOwner? Owner)[]? t_spareOwned;
    private EventTargetRef[] _touchPaths = [];

    /// <summary>An event that has no type yet; <see cref="Reset"/> or <see cref="InitEvent"/> must set one before it is dispatched.</summary>
    public DomEvent()
    {
    }

    /// <summary>The DOM <c>DomEvent(type, eventInitDict)</c> constructor.</summary>
    /// <param name="type">The event type, any string.</param>
    /// <param name="bubbles">Whether the event goes up through the path.</param>
    /// <param name="cancelable">Whether <see cref="PreventDefault"/> has an effect.</param>
    /// <param name="composed">Whether the event crosses shadow root boundaries.</param>
    public DomEvent(string type, bool bubbles = false, bool cancelable = false, bool composed = false)
    {
        Reset(type, bubbles, cancelable, composed);
    }

    /// <summary>The event type (DOM <c>type</c>), compared with listener types ordinally.</summary>
    public string Type => _type;

    /// <summary>The <c>bubbles</c> attribute.</summary>
    public bool Bubbles => _bubbles;

    /// <summary>The <c>cancelable</c> attribute.</summary>
    public bool Cancelable => _cancelable;

    /// <summary>The <c>composed</c> attribute: whether the event crosses a shadow root's boundary on the way out.</summary>
    public bool Composed => _composed;

    /// <summary>
    /// The <c>isTrusted</c> attribute. The DOM Standard sets it true for events the user agent makes and false for events a script
    /// makes. It is false after construction and <see cref="Reset"/>; the host sets it before dispatch.
    /// </summary>
    public bool IsTrusted { get; set; }

    /// <summary>
    /// The <c>timeStamp</c> attribute in milliseconds on the host's clock. The library never reads a clock: the host sets it before dispatch
    /// (zero when it does not).
    /// </summary>
    public double TimeStamp { get; set; }

    /// <summary>Anything the host wants to carry with the event, such as its script wrapper. Not cleared by <see cref="Reset"/>.</summary>
    public object? HostData { get; set; }

    /// <summary>The event's target (DOM <c>target</c>): the shadow-adjusted target while dispatching, and null after it for a target inside a shadow tree.</summary>
    public EventTargetRef Target { get; internal set; }

    /// <summary>The legacy <c>srcElement</c>: the same as <see cref="Target"/>.</summary>
    public EventTargetRef SrcElement => Target;

    /// <summary>The object whose listener is running, null outside dispatch.</summary>
    public EventTargetRef CurrentTarget { get; internal set; }

    /// <summary>
    /// The related target of a mouse, pointer, focus or drag event. The caller sets it before dispatch; the dispatcher retargets it for
    /// each path item and restores it afterwards, and does not dispatch when it retargets to the target itself (DOM 2.9).
    /// </summary>
    public EventTargetRef RelatedTarget { get; set; }

    /// <summary>The phase (DOM <c>eventPhase</c>).</summary>
    public EventPhase EventPhase { get; internal set; }

    /// <summary>The <c>defaultPrevented</c> attribute: the canceled flag.</summary>
    public bool DefaultPrevented => _canceled;

    /// <summary>The legacy <c>returnValue</c>: false once the event is canceled. Setting false cancels it (when cancelable and not in a passive listener); setting true does nothing.</summary>
    public bool ReturnValue
    {
        get => !_canceled;
        set
        {
            if (!value)
            {
                PreventDefault();
            }
        }
    }

    /// <summary>The legacy <c>cancelBubble</c>: the stop propagation flag. Setting true stops propagation; setting false does nothing.</summary>
    public bool CancelBubble
    {
        get => _stopPropagation;
        set
        {
            if (value)
            {
                _stopPropagation = true;
            }
        }
    }

    /// <summary>True while a dispatch of this event is running (the DOM dispatch flag).</summary>
    public bool IsDispatching => _dispatching;

    /// <summary>True when the event has been given a type by a constructor, <see cref="Reset"/> or <see cref="InitEvent"/> (the initialized flag).</summary>
    public bool IsInitialized => _initialized;

    /// <summary>True when a listener that was not passive has been called during the last dispatch. A host reads it for wheel and touch events to know whether scrolling had to wait.</summary>
    public bool NonPassiveListenerInvoked { get; internal set; }

    /// <summary>True while a passive listener is running.</summary>
    public bool InPassiveListener => _inPassiveListener;

    internal int TouchRows;

    internal void SetTypeInternal(string type) => _type = type;

    internal bool StopImmediate => _stopImmediate;

    internal bool StopPropagationFlag => _stopPropagation;

    internal void SetInPassive(bool value) => _inPassiveListener = value;

    internal void SetDispatching(bool value) => _dispatching = value;

    internal void ClearFlagsAfterDispatch()
    {
        _stopPropagation = false;
        _stopImmediate = false;
    }

    internal PathItem[] PathArray => _path;

    internal int PathCount => _pathCount;

    internal void ResetPath() => _pathCount = 0;

    internal void SetOwned(int index, EventListenerList list, IEventListenerOwner owner)
    {
        if (_owned is null || _owned.Length < _pathCount)
        {
            (EventListenerList?, IEventListenerOwner?)[]? spare = t_spareOwned;
            t_spareOwned = null;
            var owned = spare is not null && spare.Length >= _pathCount ? spare : new (EventListenerList?, IEventListenerOwner?)[Math.Max(8, _pathCount)];
            _owned?.CopyTo(owned, 0);
            _owned = owned;
        }

        _owned[index] = (list, owner);
    }

    internal EventListenerList? OwnedList(int index) => _owned is { } owned && index < owned.Length ? owned[index].List : null;

    [ThreadStatic]
    private static PathItem[]? t_sparePath;

    // Ends the path: the entries are cleared (they hold node handles, which must not stay reachable from a spare) and a modest array
    // is kept for the next dispatch on this thread.
    internal void ReleasePath()
    {
        if (_owned is { } owned)
        {
            _owned = null;
            Array.Clear(owned);
            if (owned.Length <= 64 && (t_spareOwned is null || t_spareOwned.Length < owned.Length))
            {
                t_spareOwned = owned;
            }
        }

        PathItem[] path = _path;
        if (path.Length == 0)
        {
            _pathCount = 0;
            return;
        }

        Array.Clear(path, 0, Math.Min(_pathCount, path.Length));
        _pathCount = 0;
        _path = [];
        if (path.Length <= 64 && (t_sparePath is null || t_sparePath.Length < path.Length))
        {
            t_sparePath = path;
        }
    }

    internal void AppendPath(in PathItem item)
    {
        if (_pathCount == _path.Length)
        {
            if (_pathCount == 0)
            {
                // The path exists only while an event is dispatched, so it comes from a per-thread spare and goes back in ReleasePath:
                // an event that is never dispatched carries none, and dispatching one allocates nothing once a spare exists.
                _path = t_sparePath ?? new PathItem[8];
                t_sparePath = null;
            }
            else
            {
                Array.Resize(ref _path, _pathCount * 2);
            }
        }

        _path[_pathCount++] = item;
    }

    /// <summary>
    /// Makes the event ready for another dispatch with a new type and flags (DOM "initialize"): clears the stop and canceled flags,
    /// the target, the related target and <see cref="IsTrusted"/>, and keeps <see cref="HostData"/> and the payload of subclasses (a
    /// subclass overrides <see cref="ResetPayload"/> to clear it). Allocates nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The event is being dispatched.</exception>
    /// <param name="type">The event type.</param>
    /// <param name="bubbles">Whether the event bubbles.</param>
    /// <param name="cancelable">Whether the event is cancelable.</param>
    /// <param name="composed">Whether the event is composed.</param>
    public void Reset(string type, bool bubbles = false, bool cancelable = false, bool composed = false)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (_dispatching)
        {
            throw new InvalidOperationException("The event is being dispatched.");
        }

        _type = type;
        _bubbles = bubbles;
        _cancelable = cancelable;
        _composed = composed;
        _initialized = true;
        _stopPropagation = false;
        _stopImmediate = false;
        _canceled = false;
        _inPassiveListener = false;
        IsTrusted = false;
        TimeStamp = 0;
        Target = default;
        CurrentTarget = default;
        RelatedTarget = default;
        EventPhase = EventPhase.None;
        NonPassiveListenerInvoked = false;
        ResetPayload();
    }

    /// <summary>Clears the payload fields of a subclass during <see cref="Reset"/>. The base does nothing.</summary>
    protected virtual void ResetPayload()
    {
    }

    /// <summary>
    /// The legacy <c>initEvent</c>: does nothing while the event is being dispatched, otherwise initializes the event like
    /// <see cref="Reset"/> (keeping composed as it was, as the DOM Standard says).
    /// </summary>
    /// <param name="type">The event type.</param>
    /// <param name="bubbles">Whether the event bubbles.</param>
    /// <param name="cancelable">Whether the event is cancelable.</param>
    public void InitEvent(string type, bool bubbles = false, bool cancelable = false)
    {
        if (_dispatching)
        {
            return;
        }

        bool composed = _composed;
        Reset(type, bubbles, cancelable, composed);
    }

    /// <summary>Sets the stop propagation flag: no later path item gets the event (DOM <c>stopPropagation</c>).</summary>
    public void StopPropagation() => _stopPropagation = true;

    /// <summary>Sets the stop propagation and stop immediate propagation flags: the remaining listeners of the current target are skipped too.</summary>
    public void StopImmediatePropagation()
    {
        _stopPropagation = true;
        _stopImmediate = true;
    }

    /// <summary>Sets the canceled flag when the event is cancelable and no passive listener is running (DOM "set the canceled flag").</summary>
    public void PreventDefault()
    {
        if (_cancelable && !_inPassiveListener)
        {
            _canceled = true;
        }
    }

    /// <summary>
    /// The path the event takes, as the DOM <c>composedPath()</c> reports it for the listener that is running: empty outside dispatch,
    /// and without the nodes inside closed shadow trees the current target cannot see (DOM 2.2).
    /// </summary>
    /// <param name="into">Receives the targets, nearest first as the DOM lists them: the target first, the window last.</param>
    /// <returns>The number of targets the path has; at most <c>into.Length</c> of them are written.</returns>
    public int ComposedPath(Span<EventTargetRef> into)
    {
        if (_pathCount == 0)
        {
            return 0;
        }

        // A faithful transcription of the DOM composedPath() steps, writing the result in order.
        EventTargetRef current = CurrentTarget;
        PathItem[] path = _path;
        int currentIndex = 0;
        int currentLevel = 0;
        for (int index = _pathCount - 1; index >= 0; index--)
        {
            if (path[index].RootOfClosedTree)
            {
                currentLevel++;
            }

            if (path[index].Invocation == current)
            {
                currentIndex = index;
                break;
            }

            if (path[index].SlotInClosedTree)
            {
                currentLevel--;
            }
        }

        int total = 1;
        int hidden = currentLevel;
        int maxHidden = currentLevel;
        for (int index = currentIndex - 1; index >= 0; index--)
        {
            if (path[index].RootOfClosedTree)
            {
                hidden++;
            }

            if (hidden <= maxHidden)
            {
                total++;
            }

            if (path[index].SlotInClosedTree)
            {
                hidden--;
                if (hidden < maxHidden)
                {
                    maxHidden = hidden;
                }
            }
        }

        hidden = currentLevel;
        maxHidden = currentLevel;
        for (int index = currentIndex + 1; index < _pathCount; index++)
        {
            if (path[index].SlotInClosedTree)
            {
                hidden++;
            }

            if (hidden <= maxHidden)
            {
                total++;
            }

            if (path[index].RootOfClosedTree)
            {
                hidden--;
                if (hidden < maxHidden)
                {
                    maxHidden = hidden;
                }
            }
        }

        // Second pass writes: the items before the current target (prepended in DOM, so they end up in path order), the target, then the rest.
        int before = total - 1;
        int afterCount = 0;
        {
            hidden = currentLevel;
            maxHidden = currentLevel;
            for (int index = currentIndex + 1; index < _pathCount; index++)
            {
                if (path[index].SlotInClosedTree)
                {
                    hidden++;
                }

                if (hidden <= maxHidden)
                {
                    afterCount++;
                }

                if (path[index].RootOfClosedTree)
                {
                    hidden--;
                    if (hidden < maxHidden)
                    {
                        maxHidden = hidden;
                    }
                }
            }
        }

        before -= afterCount;
        // The "before" items come out in reverse path order from the loop; fill from the back.
        int pos = before - 1;
        hidden = currentLevel;
        maxHidden = currentLevel;
        for (int index = currentIndex - 1; index >= 0; index--)
        {
            if (path[index].RootOfClosedTree)
            {
                hidden++;
            }

            if (hidden <= maxHidden)
            {
                if ((uint)pos < (uint)into.Length)
                {
                    into[pos] = path[index].Invocation;
                }

                pos--;
            }

            if (path[index].SlotInClosedTree)
            {
                hidden--;
                if (hidden < maxHidden)
                {
                    maxHidden = hidden;
                }
            }
        }

        if ((uint)before < (uint)into.Length)
        {
            into[before] = current;
        }

        int w = before + 1;
        hidden = currentLevel;
        maxHidden = currentLevel;
        for (int index = currentIndex + 1; index < _pathCount; index++)
        {
            if (path[index].SlotInClosedTree)
            {
                hidden++;
            }

            if (hidden <= maxHidden)
            {
                if ((uint)w < (uint)into.Length)
                {
                    into[w] = path[index].Invocation;
                }

                w++;
            }

            if (path[index].RootOfClosedTree)
            {
                hidden--;
                if (hidden < maxHidden)
                {
                    maxHidden = hidden;
                }
            }
        }

        return total;
    }

    /// <summary>The same as <see cref="ComposedPath(Span{EventTargetRef})"/> in a new array (the DOM <c>composedPath()</c>); allocates.</summary>
    public EventTargetRef[] ComposedPath()
    {
        int n = ComposedPath(Span<EventTargetRef>.Empty);
        if (n == 0)
        {
            return [];
        }

        var a = new EventTargetRef[n];
        ComposedPath(a);
        return a;
    }

    /// <summary>
    /// The number of touch targets this event carries (touch events only; zero otherwise). The dispatcher retargets each of them
    /// against every path item (DOM 2.9, "touch target list").
    /// </summary>
    protected internal virtual int TouchTargetCount => 0;

    /// <summary>Reads a touch target.</summary>
    /// <param name="index">0 to <see cref="TouchTargetCount"/> - 1.</param>
    protected internal virtual EventTargetRef GetTouchTarget(int index) => default;

    /// <summary>Replaces a touch target with its retargeted value for the listener that is about to run.</summary>
    /// <param name="index">0 to <see cref="TouchTargetCount"/> - 1.</param>
    /// <param name="target">The target to show.</param>
    protected internal virtual void SetTouchTarget(int index, EventTargetRef target)
    {
    }

    internal EventTargetRef[] TouchPaths(int needed)
    {
        if (_touchPaths.Length < needed)
        {
            _touchPaths = new EventTargetRef[Math.Max(needed, _touchPaths.Length * 2)];
        }

        return _touchPaths;
    }
}
