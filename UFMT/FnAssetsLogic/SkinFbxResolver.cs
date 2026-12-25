using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace UFMT.FnAssets
{
    // One skeletal mesh to import for a skin: a base character part piece or a mesh-style variant mesh.
    internal sealed class CharacterPartFbx
    {
        public string PartType { get; set; } = string.Empty;
        public string MeshName { get; set; } = string.Empty;
        // Full path without the .fbx extension.
        public string FbxPath { get; set; } = string.Empty;
        public bool IsPrimary { get; set; }
        // > 0 when the file is an exporter split file ({codename}_{partType}_V{n}.fbx).
        public int SplitNumber { get; set; }
        public List<string> PhysicsAssetJsonPaths { get; set; } = new();
    }

    // Resolves FBX files for skin character parts. The FortniteAssetExporter can write split part FBXs as
    // {codename}_{partType}_V1.fbx, {codename}_{partType}_V2.fbx, ... instead of one {codename}_{partType}.fbx.
    // Variant mesh FBXs are converted from Source\VariantMeshes\<PartType>\*.psk into the same folder and use the
    // same {codename}_{partType}_V{n}.fbx pattern, so variant slots must not reuse numbers taken by exporter split files.
    internal static class SkinFbxResolver
    {
        internal static List<string> FindBasePartFbxFiles(string fbxFolder, string codename, string partType)
        {
            List<string> files = new();
            if (!IsValidInput(fbxFolder, codename, partType)) return files;
            string exactPath = Path.Combine(fbxFolder, $"{codename}_{partType}.fbx");
            if (File.Exists(exactPath))
            {
                files.Add(exactPath);
                return files;
            }
            files.AddRange(FindSplitFbxFiles(fbxFolder, codename, partType).Select(split => split.Path));
            return files;
        }

        // Finds {codename}_{partType}_V<n>.fbx files sorted by n.
        internal static List<(int Number, string Path)> FindSplitFbxFiles(string fbxFolder, string codename, string partType)
        {
            List<(int Number, string Path)> splits = new();
            if (!IsValidInput(fbxFolder, codename, partType)) return splits;
            try
            {
                Regex splitRegex = new($"^{Regex.Escape(codename)}_{Regex.Escape(partType)}_V(\\d+)\\.fbx$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                foreach (string file in Directory.EnumerateFiles(fbxFolder))
                {
                    string fileName = Path.GetFileName(file);
                    Match match = splitRegex.Match(fileName);
                    if (!match.Success) continue;
                    if (!int.TryParse(match.Groups[1].Value, out int number) || number < 1) continue;
                    splits.Add((number, Path.Combine(fbxFolder, fileName)));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Could not scan FBX folder {fbxFolder}: {ex.Message}");
            }
            return splits.OrderBy(split => split.Number).ThenBy(split => split.Path, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Exact {codename}_{partType}.fbx -> one mesh named {codename}_{partType} (old behaviour).
        // Exporter split files -> the first file (lowest n) is the primary mesh {codename}_{partType} (the base
        // character part references that name); every other file becomes its own mesh named like the file
        // ({codename}_{partType}_V{n}), so all split pieces are imported into Unreal.
        internal static List<CharacterPartFbx> ResolveBasePartFbx(string fbxFolder, string codename, string partType)
        {
            List<CharacterPartFbx> result = new();
            if (!IsValidInput(fbxFolder, codename, partType)) return result;

            string exactBase = Path.Combine(fbxFolder, $"{codename}_{partType}");
            if (File.Exists($"{exactBase}.fbx"))
            {
                result.Add(new CharacterPartFbx
                {
                    PartType = partType,
                    MeshName = $"{codename}_{partType}",
                    FbxPath = exactBase,
                    IsPrimary = true
                });
                return result;
            }

            bool first = true;
            foreach ((int number, string path) in FindSplitFbxFiles(fbxFolder, codename, partType))
            {
                string baseName = Path.GetFileNameWithoutExtension(path);
                result.Add(new CharacterPartFbx
                {
                    PartType = partType,
                    MeshName = first ? $"{codename}_{partType}" : baseName,
                    FbxPath = Path.Combine(fbxFolder, baseName),
                    IsPrimary = first,
                    SplitNumber = number
                });
                first = false;
            }
            return result;
        }

        // Numbers of exporter split files in this part folder. When the exact {codename}_{partType}.fbx exists it
        // wins and split files are not used by the base part, so no numbers are reserved (old layout: _V1, _V2...
        // in that folder are variant mesh FBXs from earlier UFMT exports).
        internal static HashSet<int> GetReservedSplitNumbers(string fbxFolder, string codename, string partType)
        {
            HashSet<int> reserved = new();
            if (!IsValidInput(fbxFolder, codename, partType)) return reserved;
            if (File.Exists(Path.Combine(fbxFolder, $"{codename}_{partType}.fbx"))) return reserved;
            foreach ((int number, string _) in FindSplitFbxFiles(fbxFolder, codename, partType)) reserved.Add(number);
            return reserved;
        }

        // Picks the {codename}_{partType}_V<slot>.fbx slot for a mesh-style variant. Starts at the requested number
        // (variant index + 1, as before) and skips numbers reserved by exporter split base files and slots already
        // given to another variant of the same part type.
        internal static int AllocateVariantSlot(string fbxFolder, string codename, string partType, int requestedNumber, ISet<int> usedSlots)
        {
            HashSet<int> reserved = GetReservedSplitNumbers(fbxFolder, codename, partType);
            int slot = Math.Max(1, requestedNumber);
            while (reserved.Contains(slot) || (usedSlots != null && usedSlots.Contains(slot))) slot++;
            return slot;
        }

        private static bool IsValidInput(string fbxFolder, string codename, string partType)
        {
            return !string.IsNullOrEmpty(fbxFolder) && !string.IsNullOrEmpty(codename) && !string.IsNullOrEmpty(partType) && Directory.Exists(fbxFolder);
        }
    }
}
