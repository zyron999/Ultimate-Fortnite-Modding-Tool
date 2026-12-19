using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UFMT.u4Pak;
using RegistryData = UFMT.Helper.AssetRegistry;
using RegFString = UFMT.Helper.FString;
using RegFName = UFMT.Helper.FName;

namespace UFMT.Core
{
    internal sealed class BundleResult
    {
        public string OutputPath = string.Empty;
        public int PakCount;
        public int FileCount;
        public int RegistryAssetsMerged;
        public List<string> Warnings = new();
    }

    internal static class PakBundler
    {
        internal static BundleResult Bundle(IList<string> pakPaths, string outputPakPath, Action<string> progress = null)
        {
            if (pakPaths == null || pakPaths.Count < 2) throw new ArgumentException("Select at least two pak files to bundle.");
            string fullOutput = Path.GetFullPath(outputPakPath);
            foreach (string pak in pakPaths)
            {
                if (!File.Exists(pak)) throw new FileNotFoundException($"Pak file not found: {pak}");
                if (string.Equals(Path.GetFullPath(pak), fullOutput, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("The output pak cannot be one of the paks being bundled.");
            }

            var result = new BundleResult { OutputPath = fullOutput, PakCount = pakPaths.Count };
            string stagingRoot = Path.Combine(Path.GetTempPath(), "UFMT_Bundle_" + Guid.NewGuid().ToString("N"));
            string stagingFnGame = Path.Combine(stagingRoot, "FortniteGame");
            Directory.CreateDirectory(stagingFnGame);

            try
            {
                var registries = new List<(string PakName, string FileName, byte[] Data)>();
                var writtenHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var writtenBy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var conflicts = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

                foreach (string pakPath in pakPaths)
                {
                    string pakName = Path.GetFileName(pakPath);
                    progress?.Invoke($"Reading {pakName}...");

                    using var stream = new FileStream(pakPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    PakIndex index;
                    try
                    {
                        index = PakReader.ReadIndex(stream);
                    }
                    catch (Exception ex) when (ex is InvalidDataException || ex is NotSupportedException || ex is EndOfStreamException)
                    {
                        throw new InvalidDataException($"{pakName}: {ex.Message}");
                    }

                    string mount = index.MountPoint.Replace('\\', '/');
                    if (mount != "../../../") throw new InvalidDataException($"{pakName}: unexpected mount point \"{index.MountPoint}\".");

                    foreach (PakEntry entry in index.Entries)
                    {
                        string relative = NormalizeEntryPath(entry.Path, pakName);
                        byte[] data = PakReader.ReadEntry(stream, entry);

                        if (IsAssetRegistry(relative))
                        {
                            registries.Add((pakName, Path.GetFileName(relative), data));
                            continue;
                        }

                        string destination = Path.Combine(stagingRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                        string destinationDirectory = Path.GetDirectoryName(destination);
                        if (!string.IsNullOrEmpty(destinationDirectory)) Directory.CreateDirectory(destinationDirectory);

                        string hash = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(data));
                        if (writtenHashes.TryGetValue(relative, out string previousHash))
                        {
                            if (previousHash != hash)
                            {
                                if (!conflicts.TryGetValue(relative, out List<string> involved))
                                {
                                    involved = new List<string> { writtenBy[relative] };
                                    conflicts[relative] = involved;
                                }
                                if (!involved.Contains(pakName)) involved.Add(pakName);
                            }
                        }
                        else
                        {
                            result.FileCount++;
                        }

                        File.WriteAllBytes(destination, data);
                        writtenHashes[relative] = hash;
                        writtenBy[relative] = pakName;
                    }
                }

                foreach (var conflict in conflicts)
                {
                    result.Warnings.Add($"{conflict.Key} differs between {string.Join(", ", conflict.Value)}. Using the version from {conflict.Value[conflict.Value.Count - 1]}.");
                }

                if (registries.Count == 0)
                {
                    result.Warnings.Add("None of the selected paks contain an AssetRegistry file, so no registry was written.");
                }
                else
                {
                    progress?.Invoke("Merging asset registries...");
                    byte[] merged = MergeRegistries(registries, result);
                    File.WriteAllBytes(Path.Combine(stagingFnGame, registries[0].FileName), merged);
                }

                string outputDirectory = Path.GetDirectoryName(fullOutput);
                if (!string.IsNullOrEmpty(outputDirectory)) Directory.CreateDirectory(outputDirectory);

                progress?.Invoke("Creating the bundled pak...");
                U4Pak.Pack(stagingFnGame, fullOutput);

                if (conflicts.Count > 0) Log.Warning($"{conflicts.Count} file(s) were present in more than one pak with different content.");
                return result;
            }
            finally
            {
                try { Directory.Delete(stagingRoot, true); } catch { }
            }
        }

        private static byte[] MergeRegistries(List<(string PakName, string FileName, byte[] Data)> registries, BundleResult result)
        {
            var baseRegistry = new RegistryData();
            baseRegistry.Read(registries[0].Data);

            var canonical = new Dictionary<string, RegFString>();
            foreach (RegFString key in baseRegistry.keyValuePairs.Keys) canonical[StringKey(key)] = key;

            var known = new HashSet<string>(baseRegistry.fAssetDatas.Select(AssetKey));

            for (int i = 1; i < registries.Count; i++)
            {
                var registry = new RegistryData();
                registry.Read(registries[i].Data);

                if (!registry.Header.AsSpan().SequenceEqual(baseRegistry.Header))
                    throw new InvalidDataException($"{registries[i].PakName} was created for a different game version than {registries[0].PakName}. Only paks from the same Fortnite version can be bundled.");

                foreach (var asset in registry.fAssetDatas)
                {
                    if (!known.Add(AssetKey(asset))) continue;
                    asset.ObjectPath.Value = Canonical(asset.ObjectPath.Value, canonical);
                    asset.PackagePath.Value = Canonical(asset.PackagePath.Value, canonical);
                    asset.AssetClass.Value = Canonical(asset.AssetClass.Value, canonical);
                    asset.PackageName.Value = Canonical(asset.PackageName.Value, canonical);
                    asset.AssetName.Value = Canonical(asset.AssetName.Value, canonical);
                    for (int t = 0; t < asset.TagAndValue.Count; t++)
                    {
                        var tag = asset.TagAndValue[t];
                        asset.TagAndValue[t] = new Tuple<RegFString, RegFString>(Canonical(tag.Item1, canonical), tag.Item2);
                    }
                    baseRegistry.fAssetDatas.Add(asset);
                    result.RegistryAssetsMerged++;
                }
            }

            return baseRegistry.Make();
        }

        private static RegFString Canonical(RegFString value, Dictionary<string, RegFString> canonical)
        {
            string key = StringKey(value);
            if (canonical.TryGetValue(key, out RegFString existing)) return existing;
            canonical[key] = value;
            return value;
        }

        private static string StringKey(RegFString value)
        {
            return (value.Encoding == Encoding.Unicode ? "U:" : "A:") + value.Value;
        }

        private static string AssetKey(RegistryData.FAssetData asset)
        {
            return asset.PackageName.Value.Value + "|" + asset.AssetName.Value.Value + "|" + asset.AssetName.Number;
        }

        private static bool IsAssetRegistry(string relativePath)
        {
            if (!relativePath.StartsWith("FortniteGame/", StringComparison.OrdinalIgnoreCase)) return false;
            string rest = relativePath.Substring("FortniteGame/".Length);
            if (rest.Contains('/')) return false;
            return rest.StartsWith("AssetRegistry", StringComparison.OrdinalIgnoreCase) && rest.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeEntryPath(string entryPath, string pakName)
        {
            string path = entryPath.Replace('\\', '/').TrimStart('/');
            if (path.Length == 0 || Path.IsPathRooted(path) || path.Contains(':'))
                throw new InvalidDataException($"{pakName}: invalid file path \"{entryPath}\".");
            foreach (string segment in path.Split('/'))
            {
                if (segment == ".." || segment == "." || segment.Length == 0)
                    throw new InvalidDataException($"{pakName}: unsafe file path \"{entryPath}\".");
            }
            if (!path.StartsWith("FortniteGame/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"{pakName}: unexpected file path \"{entryPath}\". Only UFMT paks can be bundled.");
            return path;
        }
    }
}
