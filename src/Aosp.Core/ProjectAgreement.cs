namespace Aosp.Core;

public static class ProjectAgreement
{
    // Keep the bundled notice in sync with the bilingual document in the repository.
    public static string Text
    {
        get
        {
            using var stream = typeof(ProjectAgreement).Assembly.GetManifestResourceStream("Aosp.Core.Agreement.md")
                ?? throw new InvalidOperationException("Missing AGREEMENT.md");
            using var reader = new StreamReader(stream);
            var sections = reader.ReadToEnd().ReplaceLineEndings("\n").Split("\n---\n", 3);
            var section = Labels.Language switch
            {
                Labels.Chinese => sections[1],
                Labels.Japanese when sections.Length > 2 => sections[2],
                _ => sections[0]
            };
            var lines = section.Split('\n').Where(line => !line.StartsWith('['))
                .Select(line => line.StartsWith("- ") ? "• " + line[2..] : line.TrimStart('#', ' '))
                .Select(line => line.Replace("**", ""));
            return string.Join("\n", lines).Trim().Replace("\n\n\n", "\n\n");
        }
    }
}
