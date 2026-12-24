using System;
using System.Threading;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>
/// The token of the call that is computing styles on this thread. The work for one element is rules times their cost, which can
/// be seconds, so the loops inside it look here; a token passed down every matching method would cost the ordinary path.
/// </summary>
internal static class CallerStop
{
    [ThreadStatic]
    private static CancellationToken t_token;

    public static CancellationToken Token => t_token;

    public static Scope Use(CancellationToken token)
    {
        CancellationToken before = t_token;
        t_token = token;
        return new Scope(before);
    }

    public readonly struct Scope(CancellationToken before) : IDisposable
    {
        public void Dispose() => t_token = before;
    }
}
