using System.Text.RegularExpressions;

namespace Aosp.Core;

public sealed record Repository(string Owner, string Name, string Host = "github.com")
{
    public string Key => Host == "github.com" ? $"{Owner}/{Name}" : $"{Host}/{Owner}/{Name}";
    public string Url => $"https://{Host}/{Owner}/{Name}";

    public static Repository Parse(string input)
    {
        string value = input?.Trim() ?? "";
        string host = "github.com";
        const string message = "请输入 GitHub、GitLab.com 或 Codeberg 的仓库地址，或使用「作者/仓库名」格式订阅 GitHub。";
        bool web = value.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        if (web || value.StartsWith("git@", StringComparison.OrdinalIgnoreCase))
        {
            value = web ? value[8..].Split('?', '#')[0] : value[4..];
            int separator = value.IndexOf(web ? '/' : ':');
            if (separator < 1) throw new FormatException(message);
            host = value[..separator].ToLowerInvariant();
            value = value[(separator + 1)..];
            if (web && host == "hachysu.github.io" && value.TrimEnd('/').Equals("iriscope", StringComparison.OrdinalIgnoreCase))
                return new Repository("hachysu", "iriscope");
            if (host is not ("github.com" or "gitlab.com" or "codeberg.org"))
                throw new FormatException(message);
        }

        value = value.TrimEnd('/');
        if (value.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            value = value[..^4];

        var parts = value.Split('/');
        if (parts.Length < 2 || (host != "gitlab.com" && parts.Length != 2)
            || parts.Any(p => p is "." or ".." or "-" || !Regex.IsMatch(p, @"\A[a-zA-Z0-9_.-]{1,100}\z"))
            || (host == "github.com" && !Regex.IsMatch(parts[0], @"\A[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,37}[a-zA-Z0-9])?\z")))
            throw new FormatException(message);
        return new Repository(value[..value.LastIndexOf('/')], parts[^1], host);
    }
}
