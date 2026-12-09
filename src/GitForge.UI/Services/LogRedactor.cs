using System.Text.RegularExpressions;

namespace GitForge.UI.Services;

/// <summary>
/// Removes credentials from text before it is logged or shown as error details: passwords and tokens in URLs
/// (https://user:token@host), authorization headers, well-known token formats, and password= or token= values.
/// </summary>
public static partial class LogRedactor
{
    public const string Mask = "***";

    public static string Scrub(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
        var s = UrlUserInfo().Replace(text, m =>
        {
            var scheme = m.Groups["scheme"].Value;
            var userInfo = m.Groups["userinfo"].Value;

            // On web URLs the user name is often the token itself (https://<token>@github.com), so all of it goes.
            if (IsWebScheme(scheme)) return $"{scheme}://{Mask}@";
            var colon = userInfo.IndexOf(':', StringComparison.Ordinal);
            return colon < 0 ? m.Value : $"{scheme}://{userInfo[..colon]}:{Mask}@";
        });
        s = AuthorizationHeader().Replace(s, m => $"{m.Groups["name"].Value}{m.Groups["sep"].Value}{(m.Groups["scheme"].Success ? m.Groups["scheme"].Value + " " : null)}{Mask}");
        s = BareCredential().Replace(s, m => $"{m.Groups["scheme"].Value} {Mask}");
        s = KnownToken().Replace(s, Mask);
        s = SecretAssignment().Replace(s, m => $"{m.Groups["key"].Value}{m.Groups["sep"].Value}{Mask}");
        return s;
    }

    private static bool IsWebScheme(string scheme) =>
        scheme.Equals("http", StringComparison.OrdinalIgnoreCase) || scheme.Equals("https", StringComparison.OrdinalIgnoreCase)
        || scheme.Equals("ftp", StringComparison.OrdinalIgnoreCase) || scheme.Equals("ftps", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\b(?<scheme>[a-zA-Z][a-zA-Z0-9+.\-]*)://(?<userinfo>[^\s/@'""<>]+)@")]
    private static partial Regex UrlUserInfo();

    [GeneratedRegex(@"\b(?<name>(?:proxy-)?authorization)(?<sep>\s*[:=]\s*)(?:(?<scheme>basic|bearer|token|negotiate|ntlm|digest)\s+)?[^\s'""]+", RegexOptions.IgnoreCase)]
    private static partial Regex AuthorizationHeader();

    [GeneratedRegex(@"\b(?<scheme>bearer|basic)\s+[A-Za-z0-9._~+/\-]{12,}=*", RegexOptions.IgnoreCase)]
    private static partial Regex BareCredential();

    /// <summary>GitHub, GitLab, Bitbucket, and Slack token formats.</summary>
    [GeneratedRegex(@"\b(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|glpat-[A-Za-z0-9_\-]{20,}|ATBB[A-Za-z0-9]{20,}|xox[abprs]-[A-Za-z0-9\-]{10,})")]
    private static partial Regex KnownToken();

    [GeneratedRegex(@"\b(?<key>password|passwd|access_token|private_token|token|api_?key|client_secret|secret)(?<sep>""?\s*[=:]\s*""?)[^\s&'"",;]+", RegexOptions.IgnoreCase)]
    private static partial Regex SecretAssignment();
}
