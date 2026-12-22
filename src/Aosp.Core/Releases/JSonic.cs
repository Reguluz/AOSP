namespace Aosp.Core;

// The standalone projects use different repository, archive and installed bundle names.
internal static class JSonic
{
    public static readonly Repository Suite = new("javelinmaxx", "J-SONIC-Processor-Suite");
    public static bool IsSuite(Repository repo) =>
        repo.Key.Equals("javelinmaxx/Multi-Compressor", StringComparison.OrdinalIgnoreCase) ||
        repo.Key.Equals(Suite.Key, StringComparison.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> Products = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AngTuner"] = "ANG Vocal Tuner",
        ["KuoStereo"] = "Kuo Stereo",
        ["KuoVelvet"] = "Kuo Velvet",
        ["LanReverb"] = "Lan Reverb",
        ["NianSaturator"] = "Nian Saturator",
        ["QinSynth"] = "Qin Synth",
        ["RenTape"] = "Ren Tape",
        ["RenTransformer"] = "Ren Transformer",
        ["ShunDeEsser"] = "Shun De-Esser",
        ["TanTransient"] = "Tan Transient Shaper",
        ["XuanPhase"] = "Xuan Phase",
        ["YinyangCompressor"] = "Yinyang Compressor",
        ["ZaoDrive"] = "Zao Drive"
    };

    public static string? Product(Repository repo) =>
        repo.Key.StartsWith("javelinmaxx/J-SONIC-", StringComparison.OrdinalIgnoreCase)
            ? Products.GetValueOrDefault(repo.Name["J-SONIC-".Length..]) : null;

    public static string ArchivePrefix(Repository repo) => "J-Sonic-" + (Product(repo) switch
    {
        "ANG Vocal Tuner" => "ANG",
        "Tan Transient Shaper" => "Tan",
        _ => repo.Name["J-SONIC-".Length..]
    }) + "-";
}
