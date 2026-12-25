using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UFMT.Core;
using UFMT.FnAssets;
using Windows.ApplicationModel.Store;

namespace UFMT.FnAssetsLogic
{
    internal class SkinFolderScanner
    {
        internal static List<CharacterPart> FindCharacterParts(string meshesPath, string physicsPath, List<CharacterPart> allCharacterParts)
        {
            try
            {
                List<string> pskPaths = new();
                List<CharacterPart> characterParts = new();

                foreach (string meshFolder in Directory.GetDirectories(meshesPath))
                {
                    string[] pskFiles = Directory.GetFiles(meshFolder, "*.psk");
                    if (pskFiles.Length == 1)
                    {
                        Console.WriteLine($"{Path.GetFileName(pskFiles[0])} is a {Path.GetFileName(meshFolder)} CharactePart Type!");
                        pskPaths.Add(pskFiles[0]);
                    }
                    else if (pskFiles.Length > 1)
                    {
                        Log.Error($"{meshFolder} contains more than 1 .psk files, cannot get the correct {Path.GetFileName(meshFolder)} " +
                        $"Character Part Type!");
                        return null;
                    }


                }

                foreach (string pskPath in pskPaths)
                {
                    string pskCpType = Path.GetFileName(Path.GetDirectoryName(pskPath));
                    CharacterPart currentPskCp = allCharacterParts.FirstOrDefault(cp => cp.Type == pskCpType);
                    currentPskCp.Psk = Path.GetFileNameWithoutExtension(pskPath);
                    currentPskCp.PskPath = pskPath;

                    // Heads and charms can't really have physics since they use base head skeleton and base tail skeleton
                    if (pskCpType != "Head" && pskCpType != "Charm")
                    {
                        currentPskCp.PhysicsAssetJsonPaths = Directory.GetFiles(Path.Combine(physicsPath, pskCpType), "*.json").ToList();
                        currentPskCp.PhysicsAssets = currentPskCp.PhysicsAssetJsonPaths.Select(phys => Path.GetFileNameWithoutExtension(phys)).ToList();
                        currentPskCp.PhysicsAssetJsonPaths.ForEach(json => Console.WriteLine($"Added {Path.GetFileNameWithoutExtension(json)} to {Path.GetFileNameWithoutExtension(pskPath)}"));
                    }

                    characterParts.Add(currentPskCp);
                    Log.Success($"{Path.GetFileName(pskPath)} is a {currentPskCp.Type} character part type!");
                }

                if (characterParts.FirstOrDefault(cp => cp.Type == "Body") == null)
                {
                    Log.Error($"Cannot find a body .psk file in {meshesPath}\nThe character must have at least a body and a head!");
                    return null;
                }
                if (characterParts.FirstOrDefault(cp => cp.Type == "Head") == null)
                {
                    Log.Error($"Cannot find a head .psk file in {meshesPath}\nThe character must have at least a body and a head!");
                    return null;
                }

                return characterParts;
            }
            catch (Exception ex)
            {
                Log.Error($"An error occured while trying to find skin's character parts! {ex}");
                return null;
            }
        }

        internal static readonly string[] VariantMeshPartTypes = { "Body", "Head", "Faceacc", "Hat", "Charm" };

        // Variant meshes for Mesh-Style variants live in Source\VariantMeshes\<PartType>\*.psk; returns keys in the form "<PartType>/<file name>".
        internal static List<string> FindVariantMeshes(string variantMeshesPath, IReadOnlyList<string> partTypes)
        {
            List<string> options = new();
            try
            {
                if (string.IsNullOrEmpty(variantMeshesPath) || !Directory.Exists(variantMeshesPath)) return options;
                foreach (string pskPath in Directory.GetFiles(variantMeshesPath, "*.psk"))
                {
                    Log.Warning($"Ignored \"{Path.GetFileName(pskPath)}\" in {variantMeshesPath}: skin variant meshes must be inside a part type folder (e.g. VariantMeshes\\Hat\\MyMesh.psk).");
                }
                foreach (string folder in Directory.GetDirectories(variantMeshesPath))
                {
                    string folderName = Path.GetFileName(folder);
                    string partType = partTypes?.FirstOrDefault(t => string.Equals(t, folderName, StringComparison.OrdinalIgnoreCase));
                    if (partType == null)
                    {
                        Log.Warning($"VariantMeshes folder \"{folderName}\" is not a supported character part type and is ignored. Supported: {string.Join(", ", partTypes ?? Array.Empty<string>())}");
                        continue;
                    }
                    foreach (string pskPath in Directory.GetFiles(folder, "*.psk").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                    {
                        string meshName = Path.GetFileNameWithoutExtension(pskPath);
                        if (meshName.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
                        {
                            Log.Warning($"Variant mesh \"{meshName}.psk\" is ignored: only letters, numbers and underscores are allowed in the file name.");
                            continue;
                        }
                        string key = $"{partType}/{meshName}";
                        if (!options.Contains(key)) options.Add(key);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error($"An error occured while trying to find the skin's variant meshes! {ex.Message}");
            }
            return options;
        }

        internal static (bool isValid, string psaName, string jsonPath) FindLobbyAnimationFiles(string lobbyAnimationPath)
        {
            string psaName = string.Empty;
            string jsonName = string.Empty;
            string[] lobbyAnimationFiles = Directory.GetFiles(lobbyAnimationPath, "*.psa");
            if (lobbyAnimationFiles.Length > 1)
            {
                Log.Error($"Multiple .psa files in \"{lobbyAnimationPath}\"!\nMake sure there is only 1 .psa lobby animation!");
                return (false, psaName, jsonName);
            }
            if (lobbyAnimationFiles.Length != 0)
            {
                psaName = Path.GetFileNameWithoutExtension(lobbyAnimationFiles[0]);
                Log.Success($"The lobby animation is {psaName}.psa");
            }
            else return (true, psaName, jsonName);

            string[] lobbyAnimationJsonFiles = Directory.GetFiles(lobbyAnimationPath, "*.json");
            if (lobbyAnimationJsonFiles.Length > 1)
            {
                Log.Error($"Multiple .json files in \"{lobbyAnimationPath}\"!\nMake sure there is only 1 .json lobby animation!");
                return (false, psaName, jsonName);
            }
            if (lobbyAnimationJsonFiles.Length != 0)
            {
                jsonName = Path.GetFileNameWithoutExtension(lobbyAnimationJsonFiles[0]);
                Log.Success($"The lobby animation is {jsonName}.json");
            }

            return (true, psaName, jsonName);
        }
    }
}
