using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GRID2VR;

internal static partial class DownloadCleanup
{
    private sealed partial class RestoredSession
    {
        internal void SelectFiles(Dictionary<string, string> retainedSets, bool referenced)
        {
            var proxy = deployment.GetProperty("files").EnumerateArray().Single(item => Text(item, "name") == "d3d11.dll");
            Require(Text(proxy, "source") == Path.Combine(run, "diagnostic-proxy.dll"));
            Staged("diagnostic-proxy.dll", proxy);

            // Map the deployment journal to fixed session paths, never to the live game targets.
            var originals = new SortedDictionary<string, string>(StringComparer.Ordinal);
            void Asset(JsonElement item, string target, string applied, string original)
            {
                Require(Text(item, "name") == target && originals.TryAdd(original, Text(item, "originalSha256").ToLowerInvariant()));
                Staged(applied, item);
            }

            foreach (var field in deployment.EnumerateObject())
            {
                var item = field.Value;
                if (item.ValueKind == JsonValueKind.Null) continue;
                switch (field.Name)
                {
                    case "gameRoot" or "run" or "files": break;
                    case "practiceFlow":
                        Asset(item, "system/flow.bin", "practice-flow.bin", "practice-flow-original.bin");
                        break;
                    case "cinemaMatte":
                        Asset(item, "frontend/databases/overlayPersistent.pssg", "cinema-matte.pssg", "cinema-matte-original.pssg");
                        break;
                    case "startupMovies":
                        Asset(item, "system/states.bin", "startup-movies.bin", "startup-movies-original.bin");
                        break;
                    case "instanceCapacity":
                        Updates.PlainPath(Path.Combine(run, "instance-capacity-prepared"));
                        Asset(item, "tracks/generic/ornament_system_settings.xml",
                            @"instance-capacity-prepared\ornament-system-capacity.bin", "instance-capacity-original.bin");
                        foreach (var (name, hash) in CapacityXml(Text(item, "sha256").ToLowerInvariant()))
                            Staged(Path.Combine("instance-capacity-prepared", name), hash);
                        break;
                    case "devicePreset":
                        Asset(item, "input/paths.xml", "device-preset-paths.xml", "device-preset-paths-original.xml");
                        Require(Text(item, "presetName") == "input/grid2vr_device.xml");
                        Staged("device-preset.xml", item, "presetSha256");
                        break;
                    case "cockpitCamera":
                        Require(Text(item, "car") == "s20");
                        Asset(item, "cars/models/s20/cameras.xml", "cockpit-camera.xml", "cockpit-camera-original.xml");
                        break;
                    case "cockpitAssets":
                        Updates.PlainPath(Path.Combine(run, "cockpit-assets"));
                        Require(item.GetArrayLength() <= 65);
                        foreach (var camera in item.EnumerateArray())
                        {
                            var car = Text(camera, "car");
                            Require(Regex.IsMatch(car, @"\A(?:[a-z0-9]{3}|intro|startsequence)\z"));
                            var target = car switch
                            {
                                "intro" => "cutscene/intro_buildup.xml",
                                "startsequence" => "cutscene/startsequence.xml",
                                _ => $"cars/models/{car}/cameras.xml"
                            };
                            Asset(camera, target, $@"cockpit-assets\{car}-applied.xml", $@"cockpit-assets\{car}-original.xml");
                        }
                        break;
                    default: throw new IOException("Unknown deployment entry. Retaining session.");
                }
            }
            if (originals.Count == 0) return;

            // Unlike the save manifest, these backups live at the run root and in cockpit-assets.
            // Never combine partial sets from different runs. Keep one full, verified set per installation.
            var key = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(originals)));
            var marker = Path.Combine(run, "backup", "assets-duplicate-of.json");
            var prior = Path.Exists(marker);
            var duplicate = retainedSets.TryGetValue(key, out var retained) && !referenced;
            if (prior) Require(duplicate && ReadReceiptPath(marker, "retainedRun") == retained);
            if (duplicate) Updates.PlainPath(Path.Combine(retained!, "cockpit-assets"));
            long remaining = 100L * MiB;
            foreach (var (relative, hash) in originals)
            {
                long limit = remaining;
                if (duplicate)
                {
                    var witness = Open(Path.Combine(retained!, relative), remaining);
                    Require(Matches(witness, hash));
                    limit = witness.Length;
                    remaining -= witness.Length;
                }
                if (prior) continue;
                var file = Open(Path.Combine(run, relative), limit, delete: duplicate);
                Require(Matches(file, hash));
                if (duplicate) Remove.Add(file);
                else remaining -= file.Length;
            }
            if (!duplicate) retainedSets[key] = run;
            else if (!prior)
                outputs.Add(marker, JsonSerializer.SerializeToUtf8Bytes(new { schema = 1, retainedRun = retained, originals }));
        }
    }
}
