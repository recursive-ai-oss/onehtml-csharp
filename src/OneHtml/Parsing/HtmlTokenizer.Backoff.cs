using System;

namespace RecursiveAI.OneHtml.Parsing;

// A very long unfinished token is not read again for every few characters that arrive: that would be quadratic. It is
// read again when the characters that could end it have arrived, so a complete token is never left waiting, and each
// arriving character is searched once. Reading it again when it has grown a good deal keeps the limits on a token
// (attributes per tag) firing while it is still open.
public sealed partial class HtmlTokenizer
{
    private const int BackoffThreshold = 4096;

    private enum Awaited
    {
        None,
        GreaterThan,
        CommentEnd,
        TagEnd,
        NotLetter,
        NotLetterOrDigit,
        NotDigit,
        NotHexDigit,
    }

    // Where a tag's end search is: only a '>' outside a quoted attribute value ends a tag (HTML 13.2.5.8 to 13.2.5.40).
    private enum TagPart
    {
        TagName,
        BeforeName,
        Name,
        AfterName,
        BeforeValue,
        DoubleQuoted,
        SingleQuoted,
        Unquoted,
    }

    private Awaited _awaited;
    private TagPart _tagPart;

    // How many of the characters from _pos on have been searched.
    private int _searched;

    private void ResetBackoff()
    {
        _backoffUntil = 0;
        _awaited = Awaited.None;
    }

    // Written text is searched like any other, unless there is nothing known to search for.
    private void LookAgainIfUnclassified()
    {
        if (_awaited == Awaited.None)
        {
            _backoffUntil = 0;
        }
    }

    // Called when the token at _pos, `pending` characters long so far, turned out to be unfinished.
    private void BackOff(int pending)
    {
        if (pending <= BackoffThreshold)
        {
            ResetBackoff();
            return;
        }

        if (_awaited == Awaited.None)
        {
            Classify();
        }

        // Read again because the token has grown: the new characters still go through the search.
        if (_awaited != Awaited.None && pending > _searched)
        {
            Search(pending);
        }

        int again = _awaited == Awaited.None ? pending >> 3 : pending;
        _backoffUntil = (int)Math.Min((long)pending + again, int.MaxValue);
    }

    private bool TerminatorArrived()
    {
        int pending = _slen - _pos;
        return _awaited != Awaited.None && pending > _searched && Search(pending);
    }

    // What can end the construct at _pos; _searched is set to where the search for it starts.
    private void Classify()
    {
        ReadOnlySpan<char> t = Text[_pos..];
        int at = 0;

        // "</>" and an empty CDATA section produce no token, so the unfinished one may come after them.
        while (true)
        {
            if (t[at..].StartsWith("</>", StringComparison.Ordinal))
            {
                at += 3;
            }
            else if (_foreign && t[at..].StartsWith("<![CDATA[]]>", StringComparison.Ordinal))
            {
                at += 12;
            }
            else
            {
                break;
            }
        }

        t = t[at..];
        if (t.Length < 4)
        {
            return;
        }

        _tagPart = TagPart.TagName;
        if (t[0] == '&')
        {
            bool hex = t[1] == '#' && t[2] is 'x' or 'X';
            _awaited = t[1] != '#' ? Awaited.NotLetterOrDigit : hex ? Awaited.NotHexDigit : Awaited.NotDigit;
            _searched = at + (t[1] != '#' ? 1 : hex ? 3 : 2);
        }
        else if (t[0] != '<')
        {
            return;
        }
        else if (t[1] == '/')
        {
            _awaited = IsAsciiAlpha(t[2]) ? Awaited.TagEnd : Awaited.GreaterThan;
            _searched = at + 2;
        }
        else if (IsAsciiAlpha(t[1]))
        {
            // In the escaped states of script data a "<" and letters wait only for the character after them.
            _awaited = _state is State.Data ? Awaited.TagEnd : Awaited.NotLetter;
            _searched = at + 1;
        }
        else if (t[1] is '!' or '?')
        {
            _awaited = t[1] == '!' && t[2] == '-' && t[3] == '-' ? Awaited.CommentEnd : Awaited.GreaterThan;
            _searched = at + 2;
        }
    }

    // Searches the characters from _searched to `pending`; true when what is awaited is among them.
    private bool Search(int pending)
    {
        ReadOnlySpan<char> t = Text.Slice(_pos, pending);
        bool found = false;
        for (int i = _searched; i < t.Length; i++)
        {
            char c = t[i];
            switch (_awaited)
            {
                case Awaited.GreaterThan:
                    found |= c == '>';
                    break;
                case Awaited.CommentEnd:
                    // HTML 13.2.5.50 to 13.2.5.52: "-->" or "--!>".
                    found |= c == '>' && i >= 3 && ((t[i - 1] == '-' && t[i - 2] == '-') || (t[i - 1] == '!' && t[i - 2] == '-' && t[i - 3] == '-'));
                    break;
                case Awaited.TagEnd:
                    found |= EndsTag(c);
                    break;
                case Awaited.NotLetter:
                    found |= !IsAsciiAlpha(c);
                    break;
                case Awaited.NotLetterOrDigit:
                    found |= !IsAsciiAlnum(c);
                    break;
                case Awaited.NotDigit:
                    found |= !char.IsAsciiDigit(c);
                    break;
                case Awaited.NotHexDigit:
                    found |= !char.IsAsciiHexDigit(c);
                    break;
            }
        }

        _searched = t.Length;
        return found;
    }

    private bool EndsTag(char c)
    {
        if (_tagPart is TagPart.DoubleQuoted or TagPart.SingleQuoted)
        {
            if (c == (_tagPart == TagPart.DoubleQuoted ? '"' : '\''))
            {
                _tagPart = TagPart.BeforeName;
            }

            return false;
        }

        if (c == '>')
        {
            _tagPart = TagPart.BeforeName;
            return true;
        }

        bool space = IsTagWhitespace(c);
        _tagPart = _tagPart switch
        {
            TagPart.TagName => space || c == '/' ? TagPart.BeforeName : TagPart.TagName,
            TagPart.BeforeName => space || c == '/' ? TagPart.BeforeName : TagPart.Name,
            TagPart.Name => space ? TagPart.AfterName : c == '/' ? TagPart.BeforeName : c == '=' ? TagPart.BeforeValue : TagPart.Name,
            TagPart.AfterName => space ? TagPart.AfterName : c == '/' ? TagPart.BeforeName : c == '=' ? TagPart.BeforeValue : TagPart.Name,
            TagPart.BeforeValue => space ? TagPart.BeforeValue : c == '"' ? TagPart.DoubleQuoted : c == '\'' ? TagPart.SingleQuoted : TagPart.Unquoted,
            _ => space ? TagPart.BeforeName : TagPart.Unquoted,
        };
        return false;
    }
}
