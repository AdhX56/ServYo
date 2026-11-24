using System.Text.RegularExpressions;

namespace SimpleFtp.ViewModels;

// What a piece of a log line is. The view maps each kind to a colour / font style, so the colours stay a view concern.
enum TokenKind
{
    Text, Time, Badge, Ip, Port, Url, User, Path, Size, Verb, Good, Bad, Warn, Command, Hash, Arrow
}

readonly record struct LogToken(string Text, TokenKind Kind);

// Splits one log line into coloured pieces: protocol badge, IP:port, URLs, user names, file paths, sizes, verbs, commands...
// Pure string work with no UI types, so it can be unit tested. The tokens always join back to the original text.
static partial class LogTokenizer
{
    // order matters: earlier alternatives win when two could match at the same place
    [GeneratedRegex(
        @"(?<url>\b(?:ftp|sftp)://[^\s]+)" +
        @"|(?<cmd>\bnetsh\s[^\r\n]+)" +
        @"|(?<hash>\bSHA256:[A-Za-z0-9+/=]+)" +
        @"|(?<ipport>\b(?:\d{1,3}\.){3}\d{1,3}):(?<port>\d{1,5})\b" +
        @"|(?<ip>\b(?:\d{1,3}\.){3}\d{1,3}\b)" +
        @"|(?<size>\b\d+(?:\.\d+)?\s(?:B|KB|MB|GB|TB)\b)" +
        @"|(?<port2>\bport\s\d{1,5}\b)" +
        @"|(?<arrow>->)" +
        @"|(?<path>(?<![\w])/[^\s()]*)" +
        @"|(?<bad>\b(?:FAILED|failed|denied|error|declined|blocked)\b)" +
        @"|(?<warn>\b(?:cancelled|not changed|disconnect)\b)" +
        @"|(?<good>\b(?:ok|completed|started|allowed|enabled|added|removed)\b)" +
        @"|(?<verb>\b(?:login|upload|download|connect|delete|mkdir|rmdir|rename|stopped)\b)",
        RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    static readonly Regex Time = new(@"^\d{2}:\d{2}:\d{2}\s{2}", RegexOptions.Compiled);
    static readonly Regex Badge = new(@"\G(ftp|sftp|scp)\b\s?", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly Regex UserAfterLogin = new(@"(?<=login (?:ok|FAILED): )[^\s]+", RegexOptions.Compiled);
    static readonly Regex FileAfterXfer =
        new(@"(?<=(?:upload|download)(?: completed| cancelled| failed)?:? )(?!completed|cancelled|failed)[^\r\n]*?(?=\s\(\d|$)", RegexOptions.Compiled);

    public static IReadOnlyList<LogToken> Tokenize(string line)
    {
        var tokens = new List<LogToken>();
        if (line.Length == 0) return tokens;

        int pos = 0;
        var tm = Time.Match(line);
        if (tm.Success) { tokens.Add(new LogToken(tm.Value, TokenKind.Time)); pos = tm.Length; }

        // protocol badge at the start of the message ("ftp ..." / "sftp ..." / "scp ...")
        var bm = Badge.Match(line, pos);
        if (bm.Success && bm.Index == pos)
        {
            tokens.Add(new LogToken(bm.Value.TrimEnd(), TokenKind.Badge));
            if (bm.Value.EndsWith(' ')) tokens.Add(new LogToken(" ", TokenKind.Text));
            pos += bm.Length;
        }

        var rest = line[pos..];

        // marks that depend on context (the user name after "login ok:", the file name after "upload"/"download")
        var forced = new List<(int start, int len, TokenKind kind)>();
        var um = UserAfterLogin.Match(rest);
        if (um.Success) forced.Add((um.Index, um.Length, TokenKind.User));
        var fm = FileAfterXfer.Match(rest);
        if (fm.Success && fm.Length > 0) forced.Add((fm.Index, fm.Length, TokenKind.Path));

        var spans = new List<(int start, int len, TokenKind kind)>(forced);
        foreach (Match m in Pattern().Matches(rest))
        {
            if (forced.Any(f => m.Index < f.start + f.len && m.Index + m.Length > f.start)) continue;   // context mark wins
            if (m.Groups["url"].Success) spans.Add((m.Index, m.Length, TokenKind.Url));
            else if (m.Groups["cmd"].Success) spans.Add((m.Index, m.Length, TokenKind.Command));
            else if (m.Groups["hash"].Success) spans.Add((m.Index, m.Length, TokenKind.Hash));
            else if (m.Groups["ipport"].Success)
            {
                var ipLen = m.Groups["ipport"].Length;
                spans.Add((m.Index, ipLen, TokenKind.Ip));
                spans.Add((m.Index + ipLen, 1, TokenKind.Text));            // the colon
                spans.Add((m.Groups["port"].Index, m.Groups["port"].Length, TokenKind.Port));
            }
            else if (m.Groups["ip"].Success) spans.Add((m.Index, m.Length, TokenKind.Ip));
            else if (m.Groups["size"].Success) spans.Add((m.Index, m.Length, TokenKind.Size));
            else if (m.Groups["port2"].Success) spans.Add((m.Index, m.Length, TokenKind.Port));
            else if (m.Groups["arrow"].Success) spans.Add((m.Index, m.Length, TokenKind.Arrow));
            else if (m.Groups["path"].Success) spans.Add((m.Index, m.Length, TokenKind.Path));
            else if (m.Groups["bad"].Success) spans.Add((m.Index, m.Length, TokenKind.Bad));
            else if (m.Groups["warn"].Success) spans.Add((m.Index, m.Length, TokenKind.Warn));
            else if (m.Groups["good"].Success) spans.Add((m.Index, m.Length, TokenKind.Good));
            else if (m.Groups["verb"].Success) spans.Add((m.Index, m.Length, TokenKind.Verb));
        }

        spans.Sort((a, b) => a.start.CompareTo(b.start));
        int cur = 0;
        foreach (var (start, len, kind) in spans)
        {
            if (start < cur) continue;   // overlapping leftovers
            if (start > cur) tokens.Add(new LogToken(rest[cur..start], TokenKind.Text));
            tokens.Add(new LogToken(rest.Substring(start, len), kind));
            cur = start + len;
        }
        if (cur < rest.Length) tokens.Add(new LogToken(rest[cur..], TokenKind.Text));
        return tokens;
    }
}
