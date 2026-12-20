using System.Diagnostics;

namespace GRID2VR;

internal static partial class DownloadCleanup
{
    // Exact intermediates produced by the pinned converter in practice_entry.py, startup_movies.py
    // and instance_capacity_config.py. A different converter or a player edit leaves the XML intact.
    private static IEnumerable<(string Name, string Sha256)> CapacityXml(string binary) => binary switch
    {
        "e11fd1dc2c9b27a9fd5fdf4c2755999febdcdb3e20ad37bffae3f5fc60d51e3e" =>
        [
            ("source-ornament-system.xml", SourceOrnament),
            ("candidate-ornament-system.xml", "fac70e09789f74092f96ecafc0d6fb5c62d28588e8a2646520661d07d906f818"),
            ("roundtrip-ornament-system.xml", "87667f5449b16129228f40fd1161d3b4ae18e83b0d77cef7ff5580a7382fb251")
        ],
        "83adb11bc15e6669fb1abaa0b0b78c49098e56def320fe8c0537209d31de7f34" =>
        [
            ("source-ornament-system.xml", SourceOrnament),
            ("candidate-ornament-system.xml", "3b3e588c8c3b7cedffb89f88985fc745dd15ceb54b4c43b8756c84a91645b57d"),
            ("roundtrip-ornament-system.xml", "875b522d42ef656dc81463e31871b810fd091261059cc1661c5058a4c195a81f")
        ],
        _ => []
    };
    private const string SourceOrnament = "147545262db3facf9b59ece167fa2eb8fcfc7a80656d70d5a9828197c107796b";

    // Called only after Setup-Package verifies the game, final binaries and manifests. Never edit
    // a bank on the strength of the preparation cache alone, or delete an entire bank directory.
    internal static void CleanPreparedXml(string root)
    {
        try
        {
            if (PlayerData(root) is not { } data) return;
            var game = AppPaths.Game(root);
            using var lease = Lease(data, FileShare.None);
            if (!Idle(data, game)) return;
            void RetireXml(string bank, string file, string sha256)
            {
                var path = Path.Combine(data, bank, file);
                if (!File.Exists(path)) return;
                Updates.PlainPath(path);
                using var input = OpenPlainFile(path, forDeletion: true);
                if (input.Length <= 4 * 1024 * 1024 && Matches(input, sha256))
                    WhileIdle(data, game, CancellationToken.None, () => DeleteVerified(input));
            }
            foreach (var bank in new[] { "practice-flow-20261014", "practice-menus-20261106", "startup-movies" })
            {
                RetireXml(bank, "source-flow.xml", "e83f58bcddf57dc41a61baf76447e0080eff763e909d61be7a3c8a9f19336d35");
                RetireXml(bank, "source-states.xml", "8c66d44938d418d1b392bfc68825c6fdb14c5d0c927be21bda16a15107e24cd5");
            }
            RetireXml("practice-flow-20261014", "practice-flow.xml", "6194ace30911da4245eb87fe26e72e4d3727755236311cf0124e4d341edec168");
            RetireXml("practice-flow-20261014", "roundtrip-flow.xml", "2cb20a79adb15cf660403aa14503b2db9b60a6139e203d0b8409e2108bcaacfb");
            RetireXml("practice-menus-20261106", "practice-flow.xml", "ae22afab02ca90720dd7cda5260fc9ca986bf132269183c1af39d0913305a6fb");
            RetireXml("practice-menus-20261106", "roundtrip-flow.xml", "3bc9686e136941ebf693bc0c82e538b3909c05febf12af3bb87eafaba3b57c9c");
            RetireXml("startup-movies", "startup-states.xml", "0eec4b20212edb60ad8f24a9ba079138cb9221cc6b558bb7d86e8ba8920ccc1c");
            RetireXml("startup-movies", "roundtrip-states.xml", "6ebd75d2195373a9eaf6b096793c92245b265dd94a4d66598ead8fba40fbad11");
        }
        catch (Exception error) when (Unavailable(error)) { Debug.WriteLine("Conversion XML retained: " + error.Message); }
    }
}
