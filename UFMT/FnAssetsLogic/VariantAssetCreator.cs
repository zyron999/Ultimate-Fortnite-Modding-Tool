using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;
using UFMT.Core;
using UFMT.UI;

namespace UFMT.FnAssets
{
    internal sealed class VariantBaseMaterial
    {
        public string Name { get; set; } = string.Empty;
        public string Diffuse { get; set; } = string.Empty;
        public string Mask { get; set; } = string.Empty;
        public string Normal { get; set; } = string.Empty;
        public string Specular { get; set; } = string.Empty;
        public bool Swizzle { get; set; }
        public bool UseSkinBoostColor { get; set; }
        public float SbcRed { get; set; }
        public float SbcGreen { get; set; }
        public float SbcBlue { get; set; }
        public float SbcAlpha { get; set; }
    }

    internal sealed class ResolvedVariantMaterial
    {
        public string BaseMaterialName { get; set; } = string.Empty;
        public string VariantMaterialName { get; set; } = string.Empty;
        public string Diffuse { get; set; } = string.Empty;
        public string Mask { get; set; } = string.Empty;
        public string Normal { get; set; } = string.Empty;
        public string Specular { get; set; } = string.Empty;
        public bool Swizzle { get; set; }
        public bool UseSkinBoostColor { get; set; }
        public float SbcRed { get; set; }
        public float SbcGreen { get; set; }
        public float SbcBlue { get; set; }
        public float SbcAlpha { get; set; }
    }

    internal sealed class ResolvedVariantMesh
    {
        public string PartType { get; set; } = string.Empty;
        public string MeshName { get; set; } = string.Empty;
        public string CharacterPartName { get; set; } = string.Empty;
        public string FbxPath { get; set; } = string.Empty;
        public string PskPath { get; set; } = string.Empty;
    }

    internal sealed class ResolvedVariant
    {
        public string Name { get; set; } = string.Empty;
        public string SmallIcon { get; set; } = string.Empty;
        public string LargeIcon { get; set; } = string.Empty;
        public string StyleType { get; set; } = CosmeticVariant.StyleTypeMaterial;
        public List<ResolvedVariantMaterial> Materials { get; set; } = new();
        public ResolvedVariantMesh Mesh { get; set; }
    }

    internal static class VariantAssetCreator
    {
        internal const string VariantChannelTag = "Cosmetics.Variant.Channel.Material";
        internal const string VariantPartChannelTag = "Cosmetics.Variant.Channel.Parts";
        internal const string VariantMeshChannelTag = "Cosmetics.Variant.Channel.Mesh";
        internal const string VariantChannelName = "STYLE";
        internal const string HasVariantsTag = "Cosmetics.UserFacingFlags.HasVariants";
        internal const string VariantOptionTagPrefix = "Cosmetics.Variant.Property.Stage";

        private static readonly Regex ValidAssetNameRegex = new("^[A-Za-z0-9_]+$", RegexOptions.Compiled);

        internal static string GetVariantMaterialName(string baseMaterialName, int variantIndex) => $"{baseMaterialName}_V{variantIndex + 1}";

        private static bool IsValidAssetName(string name) => !string.IsNullOrEmpty(name) && name.Length <= 200 && ValidAssetNameRegex.IsMatch(name);

        // styleType: Material-Style swaps textures, Mesh-Style swaps the mesh (new character part for skins, swapped skeletal mesh for pickaxes).
        // sourcePath is the cosmetic's Source folder; skinPartTypes is passed for skins (variant meshes live in Source\\VariantMeshes\\<PartType>\\) and is null for pickaxes (Source\\VariantMeshes\\*.psk).
        internal static bool TryResolveVariants(IReadOnlyList<CosmeticVariant> variants, IReadOnlyList<VariantBaseMaterial> baseMaterials,
            IReadOnlyList<string> availableTextures, out List<ResolvedVariant> resolvedVariants, out string error,
            string sourcePath = null, IReadOnlyList<string> skinPartTypes = null, string codename = null)
        {
            resolvedVariants = new List<ResolvedVariant>();
            error = null;
            if (variants == null || variants.Count == 0) return true;

            bool hasMaterialStyleVariant = variants.Any(v => v != null && CosmeticVariant.NormalizeStyleType(v.StyleType) != CosmeticVariant.StyleTypeMesh);
            if (hasMaterialStyleVariant && (baseMaterials == null || baseMaterials.Count == 0))
            {
                error = "Cannot export variants: the cosmetic has no materials.";
                return false;
            }

            HashSet<string> textureSet = new(availableTextures ?? Array.Empty<string>(), StringComparer.Ordinal);
            HashSet<string> usedAssetNames = new(StringComparer.OrdinalIgnoreCase);
            foreach (VariantBaseMaterial baseMaterial in baseMaterials ?? Array.Empty<VariantBaseMaterial>())
            {
                if (string.IsNullOrWhiteSpace(baseMaterial.Name))
                {
                    error = "Cannot export variants: a base material has no name.";
                    return false;
                }
                if (!IsValidAssetName(baseMaterial.Name))
                {
                    error = $"Cannot export variants: material name \"{baseMaterial.Name}\" is not a valid asset name.";
                    return false;
                }
                if (!usedAssetNames.Add(baseMaterial.Name))
                {
                    error = $"Cannot export variants: material name \"{baseMaterial.Name}\" exists more than once.";
                    return false;
                }
                if (string.IsNullOrEmpty(baseMaterial.Diffuse) || string.IsNullOrEmpty(baseMaterial.Mask) ||
                    string.IsNullOrEmpty(baseMaterial.Normal) || string.IsNullOrEmpty(baseMaterial.Specular))
                {
                    error = $"Cannot export variants: material \"{baseMaterial.Name}\" does not have all textures (Diffuse, Mask, Normal, Specular) assigned.";
                    return false;
                }
            }

            HashSet<string> variantNames = new(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, HashSet<int>> usedVariantSlots = new(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < variants.Count; i++)
            {
                CosmeticVariant variant = variants[i];
                if (variant == null)
                {
                    error = $"Variant {i + 1} is empty.";
                    return false;
                }

                string name = (variant.Name ?? string.Empty).Trim();
                if (name.Length == 0)
                {
                    error = $"Variant {i + 1}: the style name cannot be empty.";
                    return false;
                }
                if (!variantNames.Add(name))
                {
                    error = $"Variant \"{name}\": the style name is used more than once. Every variant needs a unique name.";
                    return false;
                }

                string smallIcon = (variant.SmallIcon ?? string.Empty).Trim();
                if (smallIcon.Length > 0 && !textureSet.Contains(smallIcon))
                {
                    error = $"Variant \"{name}\": small icon texture \"{smallIcon}\" does not exist in the Textures folder.";
                    return false;
                }
                string largeIcon = (variant.LargeIcon ?? string.Empty).Trim();
                if (largeIcon.Length > 0 && !textureSet.Contains(largeIcon))
                {
                    error = $"Variant \"{name}\": large icon texture \"{largeIcon}\" does not exist in the Textures folder.";
                    return false;
                }

                string styleType = CosmeticVariant.NormalizeStyleType(variant.StyleType);
                ResolvedVariant resolved = new() { Name = name, SmallIcon = smallIcon, LargeIcon = largeIcon, StyleType = styleType };

                if (styleType == CosmeticVariant.StyleTypeMesh)
                {
                    string meshKey = (variant.Mesh ?? string.Empty).Trim().Replace('\\', '/');
                    if (meshKey.Length == 0)
                    {
                        error = skinPartTypes != null
                            ? $"Variant \"{name}\": Mesh-Style needs a variant mesh. Put a .psk file into Source\\VariantMeshes\\<PartType>\\ and select it for this variant."
                            : $"Variant \"{name}\": Mesh-Style needs a variant mesh. Put a .psk file into Source\\VariantMeshes\\ and select it for this variant.";
                        return false;
                    }
                    if (string.IsNullOrEmpty(sourcePath) || string.IsNullOrEmpty(codename))
                    {
                        error = $"Variant \"{name}\": cannot resolve the variant mesh without the cosmetic's Source folder.";
                        return false;
                    }

                    string partType = string.Empty;
                    string meshFile;
                    string meshName;
                    string characterPartName = string.Empty;
                    string pskPath;
                    string fbxPath;
                    int variantNumber = i + 1;

                    if (skinPartTypes != null)
                    {
                        string[] meshParts = meshKey.Split('/');
                        if (meshParts.Length != 2 || meshParts[0].Length == 0 || meshParts[1].Length == 0)
                        {
                            error = $"Variant \"{name}\": variant mesh \"{meshKey}\" must be stored as Source\\VariantMeshes\\<PartType>\\<name>.psk (PartType: {string.Join(", ", skinPartTypes)}).";
                            return false;
                        }
                        partType = skinPartTypes.FirstOrDefault(t => string.Equals(t, meshParts[0], StringComparison.OrdinalIgnoreCase));
                        if (partType == null)
                        {
                            error = $"Variant \"{name}\": \"{meshParts[0]}\" is not a supported character part type. Supported: {string.Join(", ", skinPartTypes)}.";
                            return false;
                        }
                        meshFile = meshParts[1];
                        if (!IsValidAssetName(meshFile))
                        {
                            error = $"Variant \"{name}\": variant mesh name \"{meshFile}\" is not valid. Use only letters, numbers and underscores.";
                            return false;
                        }
                        pskPath = Path.Combine(sourcePath, "VariantMeshes", partType, $"{meshFile}.psk");
                        if (!File.Exists(pskPath))
                        {
                            error = $"Variant \"{name}\": variant mesh file \"{pskPath}\" does not exist. Put the .psk file into Source\\VariantMeshes\\{partType} for this part type.";
                            return false;
                        }
                        // Same {codename}_{partType}_V{n}.fbx naming as before, but skip numbers that exporter split base
                        // files already use in Source\Fbx\<PartType> (e.g. _V1, _V2), so variant FBXs never collide with them.
                        string fbxFolder = Path.Combine(sourcePath, "Fbx", partType);
                        if (!usedVariantSlots.TryGetValue(partType, out HashSet<int> partSlots))
                        {
                            partSlots = new HashSet<int>();
                            usedVariantSlots[partType] = partSlots;
                        }
                        int variantSlot = SkinFbxResolver.AllocateVariantSlot(fbxFolder, codename, partType, variantNumber, partSlots);
                        partSlots.Add(variantSlot);
                        meshName = $"{codename}_{partType}_V{variantSlot}";
                        characterPartName = $"CP_{partType}_{codename}_V{variantSlot}";
                        fbxPath = Path.Combine(fbxFolder, meshName);
                    }
                    else
                    {
                        if (meshKey.Contains('/'))
                        {
                            error = $"Variant \"{name}\": variant mesh \"{meshKey}\" must be a .psk file directly inside Source\\VariantMeshes.";
                            return false;
                        }
                        meshFile = meshKey;
                        if (!IsValidAssetName(meshFile))
                        {
                            error = $"Variant \"{name}\": variant mesh name \"{meshFile}\" is not valid. Use only letters, numbers and underscores.";
                            return false;
                        }
                        pskPath = Path.Combine(sourcePath, "VariantMeshes", $"{meshFile}.psk");
                        if (!File.Exists(pskPath))
                        {
                            error = $"Variant \"{name}\": variant mesh file \"{pskPath}\" does not exist. Put the .psk file directly into Source\\VariantMeshes.";
                            return false;
                        }
                        meshName = $"SK_{codename}_V{variantNumber}";
                        fbxPath = Path.Combine(sourcePath, "Fbx", "VariantMeshes", meshName);
                    }

                    if (!IsValidAssetName(meshName) || (characterPartName.Length > 0 && !IsValidAssetName(characterPartName)))
                    {
                        error = $"Variant \"{name}\": the generated variant mesh name \"{meshName}\" is not valid.";
                        return false;
                    }
                    if (!usedAssetNames.Add(meshName))
                    {
                        error = $"Variant \"{name}\": the generated variant mesh name \"{meshName}\" conflicts with another asset name.";
                        return false;
                    }
                    if (characterPartName.Length > 0 && !usedAssetNames.Add(characterPartName))
                    {
                        error = $"Variant \"{name}\": the generated character part name \"{characterPartName}\" conflicts with another asset name.";
                        return false;
                    }

                    resolved.Mesh = new ResolvedVariantMesh
                    {
                        PartType = partType,
                        MeshName = meshName,
                        CharacterPartName = characterPartName,
                        FbxPath = fbxPath,
                        PskPath = pskPath
                    };
                    resolvedVariants.Add(resolved);
                    continue;
                }

                if (variant.Materials != null)
                {
                    foreach (VariantMaterial variantMaterial in variant.Materials)
                    {
                        if (variantMaterial == null || string.IsNullOrWhiteSpace(variantMaterial.Name)) continue;
                        if (!baseMaterials.Any(m => m.Name == variantMaterial.Name))
                        {
                            error = $"Variant \"{name}\": material \"{variantMaterial.Name}\" does not exist on this cosmetic.";
                            return false;
                        }
                    }
                }

                foreach (VariantBaseMaterial baseMaterial in baseMaterials)
                {
                    VariantMaterial variantMaterial = variant.Materials?.FirstOrDefault(m => m != null && m.Name == baseMaterial.Name);
                    string diffuse = baseMaterial.Diffuse;
                    string mask = baseMaterial.Mask;
                    string normal = baseMaterial.Normal;
                    string specular = baseMaterial.Specular;

                    if (variantMaterial != null)
                    {
                        if (!TryResolveTexture(name, baseMaterial.Name, "Diffuse", variantMaterial.SelectedDiffuse, baseMaterial.Diffuse, textureSet, out diffuse, out error)) return false;
                        if (!TryResolveTexture(name, baseMaterial.Name, "Mask", variantMaterial.SelectedMask, baseMaterial.Mask, textureSet, out mask, out error)) return false;
                        if (!TryResolveTexture(name, baseMaterial.Name, "Normal", variantMaterial.SelectedNormal, baseMaterial.Normal, textureSet, out normal, out error)) return false;
                        if (!TryResolveTexture(name, baseMaterial.Name, "Specular", variantMaterial.SelectedSpecular, baseMaterial.Specular, textureSet, out specular, out error)) return false;
                    }

                    bool overridesMaterial = diffuse != baseMaterial.Diffuse || mask != baseMaterial.Mask ||
                                             normal != baseMaterial.Normal || specular != baseMaterial.Specular;
                    if (!overridesMaterial) continue;

                    string variantMaterialName = GetVariantMaterialName(baseMaterial.Name, i);
                    if (!IsValidAssetName(variantMaterialName))
                    {
                        error = $"Variant \"{name}\", material \"{baseMaterial.Name}\": the generated material asset name \"{variantMaterialName}\" is not valid.";
                        return false;
                    }
                    if (!usedAssetNames.Add(variantMaterialName))
                    {
                        error = $"Variant \"{name}\", material \"{baseMaterial.Name}\": the generated material asset name \"{variantMaterialName}\" conflicts with another material. Rename the material or the variant.";
                        return false;
                    }

                    resolved.Materials.Add(new ResolvedVariantMaterial
                    {
                        BaseMaterialName = baseMaterial.Name,
                        VariantMaterialName = variantMaterialName,
                        Diffuse = diffuse,
                        Mask = mask,
                        Normal = normal,
                        Specular = specular,
                        Swizzle = baseMaterial.Swizzle,
                        UseSkinBoostColor = baseMaterial.UseSkinBoostColor,
                        SbcRed = baseMaterial.SbcRed,
                        SbcGreen = baseMaterial.SbcGreen,
                        SbcBlue = baseMaterial.SbcBlue,
                        SbcAlpha = baseMaterial.SbcAlpha
                    });
                }

                if (resolved.Materials.Count == 0)
                {
                    error = $"Variant \"{name}\" does not change any texture of the base materials. Change at least one texture for a material or remove the variant.";
                    return false;
                }

                resolvedVariants.Add(resolved);
            }

            return true;
        }

        private static bool TryResolveTexture(string variantName, string materialName, string textureType, string selected, string baseTexture,
            HashSet<string> textureSet, out string resolved, out string error)
        {
            resolved = baseTexture;
            error = null;
            if (string.IsNullOrWhiteSpace(selected)) return true;
            selected = selected.Trim();
            if (!textureSet.Contains(selected))
            {
                error = $"Variant \"{variantName}\", material \"{materialName}\": {textureType} texture \"{selected}\" does not exist in the Textures folder.";
                return false;
            }
            resolved = selected;
            return true;
        }

        internal static bool CreateVariantMaterials(string contentFolderPath, string codename, IReadOnlyList<ResolvedVariant> variants,
            FnVersion fnVersion, EngineVersion uassetApiEngineVersion, string uePackagePath)
        {
            if (variants == null || variants.Count == 0) return true;
            try
            {
                string materialsPath = Path.Combine(contentFolderPath, "Materials");
                Directory.CreateDirectory(materialsPath);
                string fnTexturesPath = $"{uePackagePath}/{codename}/Textures/";

                foreach (ResolvedVariant variant in variants)
                {
                    foreach (ResolvedVariantMaterial material in variant.Materials)
                    {
                        string variantMaterialName = material.VariantMaterialName;
                        string uassetMaterialPath = Path.Combine(materialsPath, $"{variantMaterialName}.uasset");
                        string uexpMaterialPath = Path.Combine(materialsPath, $"{variantMaterialName}.uexp");

                        byte[] materialUassetBase64 = TemplateLoader.GetEmbeddedFile(fnVersion.Name, "CookedUeAssets", "MiNoSwizzle.uasset");
                        byte[] materialUexpBase64 = TemplateLoader.GetEmbeddedFile(fnVersion.Name, "CookedUeAssets", "MiNoSwizzle.uexp");
                        if (!fnVersion.ManuallySwizzleMaterials && material.Swizzle)
                        {
                            materialUassetBase64 = TemplateLoader.GetEmbeddedFile(fnVersion.Name, "CookedUeAssets", "MiSwizzle.uasset");
                            materialUexpBase64 = TemplateLoader.GetEmbeddedFile(fnVersion.Name, "CookedUeAssets", "MiSwizzle.uexp");
                        }
                        if (materialUassetBase64 == null || materialUexpBase64 == null)
                        {
                            Log.Error($"Could not load the material instance template for Fortnite version {fnVersion.Name}.");
                            return false;
                        }

                        File.WriteAllBytes(uassetMaterialPath, materialUassetBase64);
                        File.WriteAllBytes(uexpMaterialPath, materialUexpBase64);
                        Console.WriteLine($"Editing variant material {variantMaterialName} (style \"{variant.Name}\")");

                        var currentMi = new UAsset(uassetMaterialPath, uassetApiEngineVersion);
                        var miImportData = currentMi.Imports;
                        var miExportData = currentMi.Exports;
                        var miExport0 = (NormalExport)currentMi.Exports[0];

                        miImportData[fnVersion.DiffusePathIndex].ObjectName.Value.Value = Path.Combine(fnTexturesPath, material.Diffuse);
                        miImportData[fnVersion.DiffusePathIndex + 1].ObjectName.Value.Value = Path.Combine(fnTexturesPath, material.Mask);
                        miImportData[fnVersion.DiffusePathIndex + 2].ObjectName.Value.Value = Path.Combine(fnTexturesPath, material.Normal);
                        miImportData[fnVersion.DiffusePathIndex + 3].ObjectName.Value.Value = Path.Combine(fnTexturesPath, material.Specular);
                        miImportData[fnVersion.DiffuseNameIndex].ObjectName.Value.Value = material.Diffuse;
                        miImportData[fnVersion.DiffuseNameIndex + 1].ObjectName.Value.Value = material.Mask;
                        miImportData[fnVersion.DiffuseNameIndex + 2].ObjectName.Value.Value = material.Normal;
                        miImportData[fnVersion.DiffuseNameIndex + 3].ObjectName.Value.Value = material.Specular;
                        miExportData[0].ObjectName.Value.Value = variantMaterialName;

                        if (material.UseSkinBoostColor)
                        {
                            var vectorParamaterValues = (ArrayPropertyData)miExport0["VectorParameterValues"];
                            var vectorParamaterValues2 = (StructPropertyData)vectorParamaterValues.Value[0];
                            var parameterValue = (StructPropertyData)vectorParamaterValues2.Value[1];
                            var colors = (LinearColorPropertyData)parameterValue.Value[0];
                            colors.Value = new FLinearColor(material.SbcRed, material.SbcGreen, material.SbcBlue, material.SbcAlpha);
                        }

                        currentMi.Write(uassetMaterialPath);
                        Log.Success($"Successfully edited {variantMaterialName}.uasset and {variantMaterialName}.uexp");
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Error($"An error occurred while creating the variant materials: {ex.Message}");
                return false;
            }
        }

        // Variant classes, options properties and option structs are the same in all supported Fortnite versions (UE 4.22 - 4.26):
        // checked in the FNGameProj headers for 8.51, 9.10 and 14.30 and in real cooked 13.40/14.30 assets. Everything that differs per
        // asset or per version is read from the asset or from the version tables below:
        //  - module package, item class, existing imports, event driven loader mode and an existing ItemVariants property come from the asset,
        //  - variant class/template imports are reused when they exist and are only added for event driven loader packages,
        //  - channel tags come from the version table (a kind without an entry uses the catalog tag; the Mesh channel has no tag entry in
        //    the version tag tables).
        internal enum VariantKind { Material, CharacterPart, Mesh }

        internal sealed class VariantKindInfo
        {
            public VariantKind Kind { get; init; }
            public string ClassName { get; init; } = string.Empty;
            public string OptionsPropertyName { get; init; } = string.Empty;
            public string OptionStructName { get; init; } = string.Empty;
            public string OptionArrayPropertyName { get; init; } = string.Empty;
            public string OptionArrayElementStructName { get; init; } = string.Empty;
            public string ChannelTag { get; init; } = string.Empty;
            public string ChannelName { get; init; } = VariantChannelName;
            public string OptionTagPrefix { get; init; } = string.Empty;
            public int OptionTagStartIndex { get; init; } = 1;
            public (string Name, string ElementStruct)[] EmptyOptionArrays { get; init; } = Array.Empty<(string, string)>();
            public string OptionTag(int optionIndex) => $"{OptionTagPrefix}{OptionTagStartIndex + optionIndex}";
        }

        // Option struct fields after the swapping array. Real assets always write them (empty, with the struct name of their elements)
        // in this order before the unlock flags: checked in the real 9.10 assets (CID_028 Material, CID_080 Parts, Pickaxe_ID_127 Mesh)
        // and in the 9.10 SDK structs FMaterialVariantDef, FPartVariantDef and FMeshVariantDef.
        private static readonly (string Name, string ElementStruct)[] MaterialEmptyOptionArrays =
        {
            ("VariantMaterialParams", "MaterialParamterDef")
        };
        private static readonly (string Name, string ElementStruct)[] CharacterPartEmptyOptionArrays =
        {
            ("VariantMaterials", "MaterialVariants"),
            ("VariantMaterialParams", "MaterialParamterDef"),
            ("InitalParticelSystemData", "VariantParticleSystemInitializerData"),
            ("VariantParticles", "ParticleVariant"),
            ("VariantParticleParams", "ParticleParamterVariant"),
            ("SocketTransforms", "SocketTransformVariant")
        };
        private static readonly (string Name, string ElementStruct)[] MeshEmptyOptionArrays =
        {
            ("VariantMaterials", "MaterialVariants"),
            ("VariantMaterialParams", "MaterialParamterDef"),
            ("InitialParticleSystemData", "VariantParticleSystemInitializerData"),
            ("VariantParticles", "ParticleVariant"),
            ("VariantParticleParams", "ParticleParamterVariant"),
            ("SocketTransforms", "SocketTransformVariant"),
            ("VariantSounds", "SoundVariant")
        };

        private static readonly Dictionary<VariantKind, VariantKindInfo> VariantKinds = new()
        {
            [VariantKind.Material] = new VariantKindInfo
            {
                Kind = VariantKind.Material, ClassName = "FortCosmeticMaterialVariant", OptionsPropertyName = "MaterialOptions", OptionStructName = "MaterialVariantDef",
                OptionArrayPropertyName = "VariantMaterials", OptionArrayElementStructName = "MaterialVariants", ChannelTag = VariantChannelTag,
                OptionTagPrefix = "Cosmetics.Variant.Property.Mat", OptionTagStartIndex = 1, EmptyOptionArrays = MaterialEmptyOptionArrays
            },
            [VariantKind.CharacterPart] = new VariantKindInfo
            {
                Kind = VariantKind.CharacterPart, ClassName = "FortCosmeticCharacterPartVariant", OptionsPropertyName = "PartOptions", OptionStructName = "PartVariantDef",
                OptionArrayPropertyName = "VariantParts", OptionArrayElementStructName = string.Empty, ChannelTag = VariantPartChannelTag,
                OptionTagPrefix = VariantOptionTagPrefix, OptionTagStartIndex = 1, EmptyOptionArrays = CharacterPartEmptyOptionArrays
            },
            [VariantKind.Mesh] = new VariantKindInfo
            {
                Kind = VariantKind.Mesh, ClassName = "FortCosmeticMeshVariant", OptionsPropertyName = "MeshOptions", OptionStructName = "MeshVariantDef",
                OptionArrayPropertyName = "VariantMeshes", OptionArrayElementStructName = "MeshVariant", ChannelTag = VariantMeshChannelTag,
                OptionTagPrefix = VariantOptionTagPrefix, OptionTagStartIndex = 0, EmptyOptionArrays = MeshEmptyOptionArrays
            },
        };

        // Channel tags that are defined in the tag tables of the supported versions (8.51, 9.10 and 14.30 ship them in
        // Config/DefaultGameplayTags.ini; real 13.40 assets use them directly). Kinds that are not listed fall back to the catalog tag.
        private static readonly Dictionary<string, Dictionary<VariantKind, string>> ChannelTagsByVersion = new()
        {
            ["8.51"] = new() { [VariantKind.Material] = VariantChannelTag, [VariantKind.CharacterPart] = VariantPartChannelTag },
            ["9.10"] = new() { [VariantKind.Material] = VariantChannelTag, [VariantKind.CharacterPart] = VariantPartChannelTag },
            ["9.41"] = new() { [VariantKind.Material] = VariantChannelTag, [VariantKind.CharacterPart] = VariantPartChannelTag },
            ["12.41"] = new() { [VariantKind.Material] = VariantChannelTag, [VariantKind.CharacterPart] = VariantPartChannelTag },
            ["13.40"] = new() { [VariantKind.Material] = VariantChannelTag, [VariantKind.CharacterPart] = VariantPartChannelTag },
            ["14.30"] = new() { [VariantKind.Material] = VariantChannelTag, [VariantKind.CharacterPart] = VariantPartChannelTag },
        };

        private static VariantKindInfo GetKindInfo(VariantKind kind, FnVersion fnVersion)
        {
            VariantKindInfo info = VariantKinds[kind];
            if (fnVersion != null && ChannelTagsByVersion.TryGetValue(fnVersion.Name, out Dictionary<VariantKind, string> tags) &&
                tags.TryGetValue(kind, out string tag) && !string.IsNullOrEmpty(tag) && tag != info.ChannelTag)
            {
                return new VariantKindInfo
                {
                    Kind = info.Kind, ClassName = info.ClassName, OptionsPropertyName = info.OptionsPropertyName, OptionStructName = info.OptionStructName,
                    OptionArrayPropertyName = info.OptionArrayPropertyName, OptionArrayElementStructName = info.OptionArrayElementStructName,
                    ChannelTag = tag, ChannelName = info.ChannelName, OptionTagPrefix = info.OptionTagPrefix, OptionTagStartIndex = info.OptionTagStartIndex,
                    EmptyOptionArrays = info.EmptyOptionArrays
                };
            }
            return info;
        }

        private static VariantKindInfo FindKindInfo(string className) => VariantKinds.Values.FirstOrDefault(i => i.ClassName == className);

        private static PropertyData FindProperty(IEnumerable<PropertyData> properties, string name) =>
            properties?.FirstOrDefault(p => p?.Name?.Value?.Value == name);

        private static string GetGameplayTagName(StructPropertyData tag)
        {
            if (tag == null || tag.StructType?.Value?.Value != "GameplayTag") return null;
            return FindProperty(tag.Value, "TagName") is NamePropertyData name ? name.Value?.Value?.Value : null;
        }

        private sealed class ItemAssetContext
        {
            public int ItemExportIndex;
            public int ModulePackageImportIndex;
            public string ModulePackage = string.Empty;
            public string CorePackage = "/Script/CoreUObject";
            public bool UsesEventDrivenLoader;
            public List<ObjectPropertyData> ExistingItemVariantEntries;
        }

        // Reads the module package, the loader mode and an existing ItemVariants list from the asset itself instead of assuming a version.
        private static bool TryReadItemAssetContext(UAsset asset, NormalExport itemExport, string fileName, out ItemAssetContext context, out string error)
        {
            context = null;
            error = null;
            int exportIndex = asset.Exports.IndexOf(itemExport);
            int classIndex = itemExport.ClassIndex?.Index ?? 0;
            if (classIndex >= 0 || -classIndex > asset.Imports.Count)
            {
                error = $"Item definition \"{fileName}\": the main export has no native class import.";
                return false;
            }
            Import classImport = asset.Imports[-classIndex - 1];
            int moduleReference = classImport.OuterIndex?.Index ?? 0;
            if (moduleReference >= 0 || -moduleReference > asset.Imports.Count)
            {
                error = $"Item definition \"{fileName}\": the class import \"{classImport.ObjectName?.Value?.Value}\" has no module package.";
                return false;
            }
            int moduleIndex = -moduleReference - 1;
            string modulePackage = asset.Imports[moduleIndex].ObjectName?.Value?.Value;
            if (string.IsNullOrEmpty(modulePackage) || !modulePackage.StartsWith("/Script/", StringComparison.Ordinal))
            {
                error = $"Item definition \"{fileName}\": the class import \"{classImport.ObjectName?.Value?.Value}\" is not in a /Script module.";
                return false;
            }

            // Real 9.10 assets have no package import for /Script/CoreUObject: the variant class import only names it as its class package.
            const string corePackage = "/Script/CoreUObject";

            List<ObjectPropertyData> existingEntries = null;
            PropertyData existingVariants = FindProperty(itemExport.Data, "ItemVariants");
            if (existingVariants != null)
            {
                if (existingVariants is not ArrayPropertyData existingArray || existingArray.ArrayType?.Value?.Value != "ObjectProperty")
                {
                    error = $"Item definition \"{fileName}\": the existing ItemVariants property is not an ObjectProperty array.";
                    return false;
                }
                existingEntries = new List<ObjectPropertyData>();
                foreach (PropertyData value in existingArray.Value ?? Array.Empty<PropertyData>())
                {
                    if (value is not ObjectPropertyData entry || entry.Value == null || entry.Value.Index <= 0 || entry.Value.Index > asset.Exports.Count)
                    {
                        error = $"Item definition \"{fileName}\": the existing ItemVariants property contains an invalid entry.";
                        return false;
                    }
                    existingEntries.Add(entry);
                }
            }

            context = new ItemAssetContext
            {
                ItemExportIndex = exportIndex, ModulePackageImportIndex = moduleIndex, ModulePackage = modulePackage, CorePackage = corePackage,
                UsesEventDrivenLoader = asset.UsesEventDrivenLoader, ExistingItemVariantEntries = existingEntries
            };
            return true;
        }

        // Returns the index of the variant class import or class default object (template) import, reusing an existing import when present.
        private static int FindOrAddVariantImport(UAsset asset, ItemAssetContext context, string className, bool template)
        {
            string classPackage = template ? context.ModulePackage : context.CorePackage;
            string importClass = template ? className : "Class";
            string objectName = template ? $"Default__{className}" : className;
            int moduleIndex = -(context.ModulePackageImportIndex + 1);
            int existing = asset.Imports.FindIndex(i =>
                i.ClassPackage?.Value?.Value == classPackage && i.ClassName?.Value?.Value == importClass &&
                i.ObjectName?.Value?.Value == objectName && i.OuterIndex?.Index == moduleIndex);
            if (existing >= 0) return existing;
            int index = asset.Imports.Count;
            asset.Imports.Add(new Import(FName.FromString(asset, classPackage), FName.FromString(asset, importClass), FPackageIndex.FromImport(context.ModulePackageImportIndex),
                FName.FromString(asset, objectName), false));
            return index;
        }

        // Returns the import index of the GameplayTag script struct (/Script/GameplayTags.GameplayTag), adding the package and
        // struct imports when missing. Real 9.10 variant exports wait for it before they are serialized (CreateBeforeSerializationDependencies).
        private static int FindOrAddGameplayTagStructImport(UAsset asset)
        {
            int packageIndex = asset.Imports.FindIndex(i => i.ClassName?.Value?.Value == "Package" && i.ObjectName?.Value?.Value == "/Script/GameplayTags");
            if (packageIndex < 0)
            {
                packageIndex = asset.Imports.Count;
                asset.Imports.Add(new Import(FName.FromString(asset, "/Script/CoreUObject"), FName.FromString(asset, "Package"), new FPackageIndex(0), FName.FromString(asset, "/Script/GameplayTags"), false));
            }
            int packageReference = -(packageIndex + 1);
            int structIndex = asset.Imports.FindIndex(i => i.ClassPackage?.Value?.Value == "/Script/CoreUObject" && i.ClassName?.Value?.Value == "ScriptStruct" &&
                i.ObjectName?.Value?.Value == "GameplayTag" && i.OuterIndex?.Index == packageReference);
            if (structIndex >= 0) return structIndex;
            structIndex = asset.Imports.Count;
            asset.Imports.Add(new Import(FName.FromString(asset, "/Script/CoreUObject"), FName.FromString(asset, "ScriptStruct"), FPackageIndex.FromImport(packageIndex),
                FName.FromString(asset, "GameplayTag"), false));
            return structIndex;
        }

        // Returns the (negative) package index of the GameplayTag script struct import, or 0 when it is missing.
        private static int FindGameplayTagStructImportReference(UAsset asset)
        {
            int packageIndex = asset.Imports.FindIndex(i => i.ClassName?.Value?.Value == "Package" && i.ObjectName?.Value?.Value == "/Script/GameplayTags");
            if (packageIndex < 0) return 0;
            int structIndex = asset.Imports.FindIndex(i => i.ClassPackage?.Value?.Value == "/Script/CoreUObject" && i.ClassName?.Value?.Value == "ScriptStruct" &&
                i.ObjectName?.Value?.Value == "GameplayTag" && i.OuterIndex?.Index == -(packageIndex + 1));
            return structIndex < 0 ? 0 : -(structIndex + 1);
        }

        // True when the item definition carries the tag in its GameplayTags container (GameplayTagContainer struct, one FName list).
        private static bool HasGameplayTag(NormalExport itemExport, string tagName)
        {
            if (FindProperty(itemExport.Data, "GameplayTags") is not StructPropertyData tags || tags.StructType?.Value?.Value != "GameplayTagContainer" ||
                tags.Value == null || tags.Value.Count != 1 || tags.Value[0] is not GameplayTagContainerPropertyData container || container.Value == null)
            {
                return false;
            }
            return container.Value.Any(t => t?.Value?.Value == tagName);
        }

        // useCharacterPartVariants: true for skins (FortCosmeticCharacterPartVariant with a new character part per mesh style),
        // false for pickaxes (FortCosmeticMeshVariant swapping the skeletal mesh).
        // Template imports and dependency lists are only written for event driven loader packages; pre-dependency packages are loaded by
        // the old loader and keep TemplateIndex 0 like real 13.40/14.30 assets. Existing ItemVariants entries are kept and extended.
        internal static bool ApplyVariantsToItemDefinition(string itemDefinitionUassetPath, IReadOnlyList<ResolvedVariant> variants,
            string uePackagePath, string codename, string itemDisplayName, string largeIcon, string smallIcon,
            EngineVersion uassetApiEngineVersion, bool useCharacterPartVariants = false, FnVersion fnVersion = null)
        {
            if (variants == null || variants.Count == 0) return true;
            string fileName = Path.GetFileName(itemDefinitionUassetPath);
            try
            {
                if (!File.Exists(itemDefinitionUassetPath))
                {
                    Log.Error($"Item definition \"{itemDefinitionUassetPath}\" was not found.");
                    return false;
                }

                var itemAsset = new UAsset(itemDefinitionUassetPath, uassetApiEngineVersion);
                if (itemAsset.Exports.Count == 0 || itemAsset.Exports[0] is not NormalExport itemExport)
                {
                    Log.Error($"Item definition \"{fileName}\" has no valid main export.");
                    return false;
                }

                List<ResolvedVariant> materialVariants = variants.Where(v => v != null && v.Mesh == null).ToList();
                List<ResolvedVariant> styleVariants = variants.Where(v => v != null && v.Mesh != null).ToList();
                if (materialVariants.Count == 0 && styleVariants.Count == 0) return true;

                if (!TryReadItemAssetContext(itemAsset, itemExport, fileName, out ItemAssetContext context, out string contextError))
                {
                    Log.Error(contextError);
                    return false;
                }

                VariantKindInfo materialInfo = GetKindInfo(VariantKind.Material, fnVersion);
                VariantKindInfo styleInfo = GetKindInfo(useCharacterPartVariants ? VariantKind.CharacterPart : VariantKind.Mesh, fnVersion);
                bool edl = context.UsesEventDrivenLoader;

                // UAssetAPI can only append to the name map before serialization starts; reserve every name used by the new properties.
                List<string> reservedNames = new()
                {
                    "ArrayProperty", "StructProperty", "BoolProperty", "NameProperty", "IntProperty", "ObjectProperty", "SoftObjectProperty",
                    "TextProperty", "None", "Class", "GameplayTag", "TagName", "VariantMaterials", "MaterialToSwap", "ComponentToOverride",
                    "CascadeMaterialName", "MaterialOverrideIndex", "OverrideMaterial", "bStartUnlocked", "bIsDefault", "bHideIfNotOwned",
                    "CustomizationVariantTag", "VariantName", "PreviewImage", "UnlockRequirements", "VariantChannelTag", "VariantChannelName",
                    "ItemVariants", "GameplayTags", "GameplayTagContainer", HasVariantsTag, "Package", "ScriptStruct", "/Script/GameplayTags",
                    context.CorePackage, context.ModulePackage
                };
                foreach ((string emptyName, string emptyStruct) in MaterialEmptyOptionArrays.Concat(CharacterPartEmptyOptionArrays).Concat(MeshEmptyOptionArrays))
                {
                    reservedNames.Add(emptyName);
                    reservedNames.Add(emptyStruct);
                }
                foreach (VariantKindInfo info in new[] { materialInfo, styleInfo })
                {
                    reservedNames.AddRange(new[]
                    {
                        info.ClassName, $"Default__{info.ClassName}", info.OptionsPropertyName, info.OptionStructName, info.OptionArrayPropertyName,
                        info.ChannelTag, info.ChannelName
                    });
                }
                if (styleVariants.Count > 0)
                {
                    reservedNames.AddRange(new[] { "PartOptions", "PartVariantDef", "VariantParts", "MeshOptions", "MeshVariantDef", "VariantMeshes", "MeshVariant", "MeshToSwap", "OverrideMesh" });
                }
                for (int i = 0; i < Math.Max(materialVariants.Count, styleVariants.Count) + 2; i++)
                {
                    reservedNames.Add(i.ToString());
                    reservedNames.Add(materialInfo.OptionTag(i));
                    reservedNames.Add(styleInfo.OptionTag(i));
                }
                foreach (string reservedName in reservedNames)
                {
                    itemAsset.AddNameReference(FString.FromString(reservedName));
                }

                string mainPreviewIcon = !string.IsNullOrEmpty(largeIcon) ? largeIcon : (!string.IsNullOrEmpty(smallIcon) ? smallIcon : string.Empty);
                string mainPreviewPath = string.IsNullOrEmpty(mainPreviewIcon) ? null : $"{uePackagePath}/{codename}/Textures/{mainPreviewIcon}.{mainPreviewIcon}";
                List<int> variantExportIndexes = new();

                void AddVariantExport(VariantKindInfo info, List<ResolvedVariant> groupVariants, bool material, bool characterPartVariants)
                {
                    int classImportIndex = FindOrAddVariantImport(itemAsset, context, info.ClassName, false);
                    int templateImportIndex = edl ? FindOrAddVariantImport(itemAsset, context, info.ClassName, true) : -1;
                    int gameplayTagImportIndex = edl ? FindOrAddGameplayTagStructImport(itemAsset) : -1;

                    List<PropertyData> options = new()
                    {
                        material
                            ? BuildMaterialOption(itemAsset, itemDisplayName, true, info.OptionTag(0), mainPreviewPath, null, uePackagePath, codename)
                            : BuildStyleOption(itemAsset, itemDisplayName, true, info.OptionTag(0), mainPreviewPath, null, uePackagePath, codename, characterPartVariants)
                    };
                    for (int i = 0; i < groupVariants.Count; i++)
                    {
                        ResolvedVariant variant = groupVariants[i];
                        string previewIcon = !string.IsNullOrEmpty(variant.LargeIcon) ? variant.LargeIcon :
                            (!string.IsNullOrEmpty(variant.SmallIcon) ? variant.SmallIcon : mainPreviewIcon);
                        string previewPath = string.IsNullOrEmpty(previewIcon) ? null : $"{uePackagePath}/{codename}/Textures/{previewIcon}.{previewIcon}";
                        options.Add(material
                            ? BuildMaterialOption(itemAsset, variant.Name, false, info.OptionTag(i + 1), previewPath, variant.Materials, uePackagePath, codename)
                            : BuildStyleOption(itemAsset, variant.Name, false, info.OptionTag(i + 1), previewPath, variant.Mesh, uePackagePath, codename, characterPartVariants));
                    }

                    int variantExportIndex = itemAsset.Exports.Count;
                    // Real variant subobjects are named exactly like their class, also when an item has more than one variant export of the same class.
                    string exportName = info.ClassName;

                    var variantExport = new NormalExport(new List<PropertyData>
                    {
                        new ArrayPropertyData(FName.FromString(itemAsset, info.OptionsPropertyName))
                        {
                            ArrayType = FName.FromString(itemAsset, "StructProperty"),
                            DummyStruct = new StructPropertyData(FName.FromString(itemAsset, info.OptionsPropertyName), FName.FromString(itemAsset, info.OptionStructName)),
                            Value = options.ToArray()
                        },
                        MakeGameplayTag(itemAsset, "VariantChannelTag", info.ChannelTag),
                        MakeText(itemAsset, "VariantChannelName", info.ChannelName)
                    }, itemAsset, Array.Empty<byte>())
                    {
                        ObjectName = FName.FromString(itemAsset, exportName),
                        OuterIndex = FPackageIndex.FromExport(context.ItemExportIndex),
                        ClassIndex = FPackageIndex.FromImport(classImportIndex),
                        SuperIndex = new FPackageIndex(0),
                        TemplateIndex = edl ? FPackageIndex.FromImport(templateImportIndex) : new FPackageIndex(0),
                        ObjectFlags = EObjectFlags.RF_Public | EObjectFlags.RF_Transactional
                    };
                    if (edl)
                    {
                        // Same dependency layout as real Fortnite subobjects: class and template imports must be serialized before the object is created,
                        // the outer item definition must exist before its subobject is created, and the subobject must exist before the item definition is serialized.
                        variantExport.SerializationBeforeCreateDependencies = new List<FPackageIndex>
                        {
                            FPackageIndex.FromImport(classImportIndex),
                            FPackageIndex.FromImport(templateImportIndex)
                        };
                        variantExport.CreateBeforeSerializationDependencies = new List<FPackageIndex>
                        {
                            FPackageIndex.FromImport(gameplayTagImportIndex)
                        };
                        variantExport.CreateBeforeCreateDependencies = new List<FPackageIndex>
                        {
                            FPackageIndex.FromExport(context.ItemExportIndex)
                        };
                    }
                    itemAsset.Exports.Add(variantExport);
                    if (edl) itemExport.CreateBeforeSerializationDependencies.Add(FPackageIndex.FromExport(variantExportIndex));
                    variantExportIndexes.Add(variantExportIndex);
                }

                if (materialVariants.Count > 0) AddVariantExport(materialInfo, materialVariants, true, false);
                if (styleVariants.Count > 0) AddVariantExport(styleInfo, styleVariants, false, useCharacterPartVariants);

                List<PropertyData> itemVariantValues = new();
                if (context.ExistingItemVariantEntries != null)
                {
                    foreach (ObjectPropertyData existingEntry in context.ExistingItemVariantEntries) itemVariantValues.Add(existingEntry);
                }
                for (int i = 0; i < variantExportIndexes.Count; i++)
                {
                    itemVariantValues.Add(new ObjectPropertyData(FName.FromString(itemAsset, itemVariantValues.Count.ToString()))
                    {
                        Value = FPackageIndex.FromExport(variantExportIndexes[i])
                    });
                }
                var itemVariants = new ArrayPropertyData(FName.FromString(itemAsset, "ItemVariants"))
                {
                    ArrayType = FName.FromString(itemAsset, "ObjectProperty"),
                    Value = itemVariantValues.ToArray()
                };
                int existingIndex = itemExport.Data.FindIndex(p => p.Name?.Value?.Value == "ItemVariants");
                if (existingIndex >= 0) itemExport.Data[existingIndex] = itemVariants;
                else itemExport.Data.Insert(Math.Min(1, itemExport.Data.Count), itemVariants);
                AddHasVariantsTag(itemAsset, itemExport);

                itemAsset.Write(itemDefinitionUassetPath);

                // Proof that the written asset really links the variants: re-read the file and verify ItemVariants, channel tags and option flags.
                if (!VerifyVariantLinks(itemDefinitionUassetPath, uassetApiEngineVersion, fnVersion, out string verificationError))
                {
                    Log.Error($"The variant data written to \"{fileName}\" is not valid: {verificationError}");
                    return false;
                }
                Log.Success($"Added {variants.Count} variant(s) to {fileName}");
                return true;
            }
            catch (Exception ex)
            {
                Log.Error($"An error occurred while adding the variants to \"{fileName}\": {ex.Message}");
                return false;
            }
        }

        // Re-reads a written item definition and proves that every variant can be found by the game:
        // ItemVariants is an ObjectProperty array pointing at the variant subobjects, each subobject is owned by the item definition,
        // uses the channel tag of its variant kind, carries at least one style option and exactly one unlocked default per channel.
        internal static bool VerifyVariantLinks(string itemDefinitionUassetPath, EngineVersion uassetApiEngineVersion, FnVersion fnVersion, out string error)
        {
            error = null;
            try
            {
                if (!File.Exists(itemDefinitionUassetPath))
                {
                    error = "the item definition file does not exist";
                    return false;
                }
                var asset = new UAsset(itemDefinitionUassetPath, uassetApiEngineVersion);
                if (asset.Exports.Count == 0 || asset.Exports[0] is not NormalExport itemExport)
                {
                    error = "the item definition has no main export";
                    return false;
                }
                int moduleIndex = -1;
                string modulePackage = null;
                int itemClassIndex = itemExport.ClassIndex?.Index ?? 0;
                if (itemClassIndex < 0 && -itemClassIndex <= asset.Imports.Count)
                {
                    int moduleReference = asset.Imports[-itemClassIndex - 1].OuterIndex?.Index ?? 0;
                    if (moduleReference < 0 && -moduleReference <= asset.Imports.Count)
                    {
                        moduleIndex = -moduleReference - 1;
                        modulePackage = asset.Imports[moduleIndex].ObjectName?.Value?.Value;
                    }
                }
                if (string.IsNullOrEmpty(modulePackage))
                {
                    error = "the item definition class is not in a /Script module";
                    return false;
                }
                return VerifyVariantLinks(asset, itemExport, moduleIndex, modulePackage, fnVersion, out error);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool VerifyVariantLinks(UAsset asset, NormalExport itemExport, int moduleIndex, string modulePackage, FnVersion fnVersion, out string error)
        {
            error = null;
            int itemExportIndex = asset.Exports.IndexOf(itemExport);
            bool edl = asset.UsesEventDrivenLoader;

            // Real 9.10 assets have no package import for /Script/CoreUObject: imports are limited to the variant classes, their
            // templates and the GameplayTags package/struct.
            if (asset.Imports.Any(i => i.ClassName?.Value?.Value == "Package" && i.ObjectName?.Value?.Value == "/Script/CoreUObject"))
            {
                error = "the item definition has an unnecessary /Script/CoreUObject package import";
                return false;
            }
            int gameplayTagImportReference = edl ? FindGameplayTagStructImportReference(asset) : 0;
            if (edl && gameplayTagImportReference == 0)
            {
                error = "the GameplayTag script struct import is missing";
                return false;
            }
            if (!HasGameplayTag(itemExport, HasVariantsTag))
            {
                error = $"the item definition is missing the GameplayTags entry {HasVariantsTag}";
                return false;
            }

            if (FindProperty(itemExport.Data, "ItemVariants") is not ArrayPropertyData variantsArray)
            {
                error = "ItemVariants is missing or not an ArrayProperty";
                return false;
            }
            if (variantsArray.ArrayType?.Value?.Value != "ObjectProperty")
            {
                error = $"ItemVariants has inner type \"{variantsArray.ArrayType?.Value?.Value}\" instead of ObjectProperty";
                return false;
            }
            if (variantsArray.Value == null || variantsArray.Value.Length == 0)
            {
                error = "ItemVariants is empty";
                return false;
            }

            HashSet<int> linkedExports = new();
            foreach (PropertyData entryValue in variantsArray.Value)
            {
                if (entryValue is not ObjectPropertyData entry)
                {
                    error = "ItemVariants contains an entry that is not an ObjectProperty";
                    return false;
                }
                int exportNumber = entry.Value?.Index ?? 0;
                if (exportNumber <= 0 || exportNumber > asset.Exports.Count)
                {
                    error = $"ItemVariants entry {exportNumber} does not point at an export";
                    return false;
                }
                int exportIndex = exportNumber - 1;
                if (!linkedExports.Add(exportIndex))
                {
                    error = $"ItemVariants references export {exportNumber} more than once";
                    return false;
                }
                if (asset.Exports[exportIndex] is not NormalExport variantExport)
                {
                    error = $"ItemVariants entry {exportNumber} is not a normal export";
                    return false;
                }
                if (variantExport.OuterIndex?.Index != itemExportIndex + 1)
                {
                    error = $"variant export {exportNumber} is not owned by the item definition";
                    return false;
                }
                if ((variantExport.ObjectFlags & (EObjectFlags.RF_Public | EObjectFlags.RF_Transactional)) != (EObjectFlags.RF_Public | EObjectFlags.RF_Transactional))
                {
                    error = $"variant export {exportNumber} is missing the public/transactional flags";
                    return false;
                }
                int classIndex = variantExport.ClassIndex?.Index ?? 0;
                if (classIndex >= 0 || -classIndex > asset.Imports.Count)
                {
                    error = $"variant export {exportNumber} has no class import";
                    return false;
                }
                Import classImport = asset.Imports[-classIndex - 1];
                string className = classImport.ObjectName?.Value?.Value;
                VariantKindInfo catalogInfo = FindKindInfo(className);
                if (catalogInfo == null || classImport.ClassName?.Value?.Value != "Class" || classImport.ClassPackage?.Value?.Value != "/Script/CoreUObject" ||
                    classImport.OuterIndex?.Index != -(moduleIndex + 1))
                {
                    error = $"variant export {exportNumber} has the unexpected class import \"{className}\"";
                    return false;
                }
                VariantKindInfo info = GetKindInfo(catalogInfo.Kind, fnVersion);
                // ObjectName.ToString() keeps the FName instance number: "..._0" would be stored as number 1 with the class name as Value.
                if (variantExport.ObjectName?.ToString() != info.ClassName)
                {
                    error = $"variant export {exportNumber} is named \"{variantExport.ObjectName}\" instead of \"{info.ClassName}\"";
                    return false;
                }

                if (edl)
                {
                    int templateIndex = variantExport.TemplateIndex?.Index ?? 0;
                    if (templateIndex >= 0 || -templateIndex > asset.Imports.Count)
                    {
                        error = $"variant export {exportNumber} has no template import";
                        return false;
                    }
                    Import templateImport = asset.Imports[-templateIndex - 1];
                    if (templateImport.ObjectName?.Value?.Value != $"Default__{className}" || templateImport.ClassName?.Value?.Value != className ||
                        templateImport.ClassPackage?.Value?.Value != modulePackage || templateImport.OuterIndex?.Index != -(moduleIndex + 1))
                    {
                        error = $"variant export {exportNumber} template import is not {modulePackage}.Default__{className}";
                        return false;
                    }
                    if ((variantExport.SerializationBeforeCreateDependencies?.Count ?? 0) != 2 ||
                        variantExport.SerializationBeforeCreateDependencies[0].Index != classIndex ||
                        variantExport.SerializationBeforeCreateDependencies[1].Index != templateIndex)
                    {
                        error = $"variant export {exportNumber} must serialize class and template before it is created";
                        return false;
                    }
                    if ((variantExport.CreateBeforeSerializationDependencies?.Count ?? 0) != 1 ||
                        variantExport.CreateBeforeSerializationDependencies[0].Index != gameplayTagImportReference)
                    {
                        error = $"variant export {exportNumber} must wait for the GameplayTag struct before it is serialized";
                        return false;
                    }
                    if ((variantExport.CreateBeforeCreateDependencies?.Count ?? 0) != 1 || variantExport.CreateBeforeCreateDependencies[0].Index != itemExportIndex + 1)
                    {
                        error = $"variant export {exportNumber} must be created after the item definition";
                        return false;
                    }
                    if (!itemExport.CreateBeforeSerializationDependencies.Any(d => d.Index == exportNumber))
                    {
                        error = $"the item definition does not wait for variant export {exportNumber}";
                        return false;
                    }
                }
                else if (variantExport.TemplateIndex != null && variantExport.TemplateIndex.Index != 0)
                {
                    error = $"variant export {exportNumber} has a template in a package without event driven loader";
                    return false;
                }

                string channelTag = GetGameplayTagName(FindProperty(variantExport.Data, "VariantChannelTag") as StructPropertyData);
                if (channelTag != info.ChannelTag)
                {
                    error = $"variant export {exportNumber} channel tag is \"{channelTag}\" instead of \"{info.ChannelTag}\"";
                    return false;
                }
                if (string.IsNullOrEmpty((FindProperty(variantExport.Data, "VariantChannelName") as TextPropertyData)?.CultureInvariantString?.Value))
                {
                    error = $"variant export {exportNumber} has no channel name";
                    return false;
                }

                if (FindProperty(variantExport.Data, info.OptionsPropertyName) is not ArrayPropertyData options ||
                    options.ArrayType?.Value?.Value != "StructProperty" || options.DummyStruct?.StructType?.Value?.Value != info.OptionStructName)
                {
                    error = $"variant export {exportNumber} has no {info.OptionsPropertyName} array of {info.OptionStructName}";
                    return false;
                }
                if (options.Value == null || options.Value.Length < 2)
                {
                    error = $"variant export {exportNumber} needs a default option and at least one style option";
                    return false;
                }

                int defaultCount = 0;
                HashSet<string> optionNames = new();
                for (int k = 0; k < options.Value.Length; k++)
                {
                    if (options.Value[k] is not StructPropertyData option || option.StructType?.Value?.Value != info.OptionStructName)
                    {
                        error = $"option {k} of variant export {exportNumber} is not a {info.OptionStructName}";
                        return false;
                    }
                    BoolPropertyData startUnlocked = FindProperty(option.Value, "bStartUnlocked") as BoolPropertyData;
                    BoolPropertyData isDefault = FindProperty(option.Value, "bIsDefault") as BoolPropertyData;
                    if (startUnlocked == null || isDefault == null || FindProperty(option.Value, "bHideIfNotOwned") is not BoolPropertyData)
                    {
                        error = $"option {k} of variant export {exportNumber} is missing the unlock flags";
                        return false;
                    }
                    if (!startUnlocked.Value)
                    {
                        error = $"option {k} of variant export {exportNumber} is locked (bStartUnlocked=false)";
                        return false;
                    }
                    if (isDefault.Value) defaultCount++;
                    if ((k == 0) != isDefault.Value)
                    {
                        error = $"variant export {exportNumber}: only the first option may be the default (option {k} has bIsDefault={isDefault.Value})";
                        return false;
                    }
                    string optionTag = GetGameplayTagName(FindProperty(option.Value, "CustomizationVariantTag") as StructPropertyData);
                    if (optionTag != info.OptionTag(k))
                    {
                        error = $"option {k} of variant export {exportNumber} uses tag \"{optionTag}\" instead of \"{info.OptionTag(k)}\"";
                        return false;
                    }
                    string optionName = (FindProperty(option.Value, "VariantName") as TextPropertyData)?.CultureInvariantString?.Value;
                    if (string.IsNullOrEmpty(optionName))
                    {
                        error = $"option {k} of variant export {exportNumber} has no name";
                        return false;
                    }
                    if (k > 0 && !optionNames.Add(optionName))
                    {
                        error = $"variant export {exportNumber} uses the style name \"{optionName}\" more than once";
                        return false;
                    }

                    if (FindProperty(option.Value, info.OptionArrayPropertyName) is not ArrayPropertyData content || content.Value == null)
                    {
                        error = $"option {k} of variant export {exportNumber} has no {info.OptionArrayPropertyName}";
                        return false;
                    }
                    if (k == 0 && content.Value.Length != 0)
                    {
                        error = $"the default option of variant export {exportNumber} must not override anything";
                        return false;
                    }
                    if (k > 0 && content.Value.Length == 0)
                    {
                        error = $"option {k} of variant export {exportNumber} does not change anything";
                        return false;
                    }
                    for (int c = 0; c < content.Value.Length; c++)
                    {
                        string contentError = VerifyVariantOptionContent(info, k, content, c);
                        if (contentError != null)
                        {
                            error = $"variant export {exportNumber}: {contentError}";
                            return false;
                        }
                    }
                    string layoutError = VerifyVariantOptionLayout(info, k, option);
                    if (layoutError != null)
                    {
                        error = $"variant export {exportNumber}: {layoutError}";
                        return false;
                    }
                }
                if (defaultCount != 1)
                {
                    error = $"variant export {exportNumber} has {defaultCount} default options instead of 1";
                    return false;
                }
            }

            // Every variant export in the package must be reachable through ItemVariants; no variant object may be left unlinked.
            for (int exportIndex = 0; exportIndex < asset.Exports.Count; exportIndex++)
            {
                if (exportIndex == itemExportIndex || asset.Exports[exportIndex] is not NormalExport export) continue;
                int classIndex = export.ClassIndex?.Index ?? 0;
                if (classIndex >= 0 || -classIndex > asset.Imports.Count) continue;
                string exportedClass = asset.Imports[-classIndex - 1].ObjectName?.Value?.Value;
                if (FindKindInfo(exportedClass) != null && !linkedExports.Contains(exportIndex))
                {
                    error = $"variant export {exportIndex + 1} ({exportedClass}) is not referenced by ItemVariants";
                    return false;
                }
            }
            return true;
        }

        // Real 9.10 option structs carry fixed fields: the swapping array, the remaining (empty) arrays with their element struct names
        // and the unlock fields with their texts. Checks the exact field order and the 5-byte empty UnlockRequirements text
        // (flags 0, history None), as in CID_028, CID_080 and Pickaxe_ID_127.
        private static string VerifyVariantOptionLayout(VariantKindInfo info, int optionIndex, StructPropertyData option)
        {
            List<string> expected = new() { info.OptionArrayPropertyName };
            expected.AddRange(info.EmptyOptionArrays.Select(a => a.Name));
            expected.AddRange(new[] { "bStartUnlocked", "bIsDefault", "bHideIfNotOwned", "CustomizationVariantTag", "VariantName", "PreviewImage", "UnlockRequirements" });
            string[] actual = option.Value.Select(p => p.Name?.Value?.Value).ToArray();
            if (!expected.SequenceEqual(actual))
            {
                return $"option {optionIndex} has the fields [{string.Join(", ", actual)}] instead of [{string.Join(", ", expected)}]";
            }
            foreach ((string name, string elementStruct) in info.EmptyOptionArrays)
            {
                if (option.Value.First(p => p.Name?.Value?.Value == name) is not ArrayPropertyData empty || empty.Value == null || empty.Value.Length != 0 ||
                    empty.ArrayType?.Value?.Value != "StructProperty" || empty.DummyStruct?.StructType?.Value?.Value != elementStruct)
                {
                    return $"option {optionIndex} field {name} is not an empty array of {elementStruct}";
                }
            }
            if (FindProperty(option.Value, "UnlockRequirements") is not TextPropertyData unlock || unlock.HistoryType != TextHistoryType.None || unlock.Flags != 0)
            {
                return $"option {optionIndex} UnlockRequirements is not an empty FText (flags 0, history None)";
            }
            if (FindProperty(option.Value, "VariantName") is not TextPropertyData variantName || variantName.Flags != ETextFlag.Immutable)
            {
                return $"option {optionIndex} VariantName is not an immutable text";
            }
            return null;
        }

        private static string VerifyVariantOptionContent(VariantKindInfo info, int optionIndex, ArrayPropertyData content, int contentIndex)
        {
            PropertyData element = content.Value[contentIndex];
            switch (info.Kind)
            {
                case VariantKind.Material:
                    if (content.ArrayType?.Value?.Value != "StructProperty" || content.DummyStruct?.StructType?.Value?.Value != info.OptionArrayElementStructName ||
                        element is not StructPropertyData materialSwap || materialSwap.StructType?.Value?.Value != info.OptionArrayElementStructName)
                        return $"option {optionIndex} has an invalid {info.OptionArrayPropertyName} entry";
                    if (FindProperty(materialSwap.Value, "MaterialToSwap") is not SoftObjectPropertyData ||
                        FindProperty(materialSwap.Value, "ComponentToOverride") is not NamePropertyData ||
                        FindProperty(materialSwap.Value, "CascadeMaterialName") is not NamePropertyData ||
                        FindProperty(materialSwap.Value, "MaterialOverrideIndex") is not IntPropertyData ||
                        FindProperty(materialSwap.Value, "OverrideMaterial") is not SoftObjectPropertyData overrideMaterial ||
                        string.IsNullOrEmpty(overrideMaterial.Value.AssetPath.AssetName.Value.Value))
                        return $"option {optionIndex} has an incomplete material override";
                    return null;
                case VariantKind.CharacterPart:
                    if (content.ArrayType?.Value?.Value != "SoftObjectProperty" || element is not SoftObjectPropertyData part ||
                        string.IsNullOrEmpty(part.Value.AssetPath.AssetName.Value.Value))
                        return $"option {optionIndex} has an invalid character part";
                    return null;
                default:
                    if (content.ArrayType?.Value?.Value != "StructProperty" || content.DummyStruct?.StructType?.Value?.Value != info.OptionArrayElementStructName ||
                        element is not StructPropertyData meshSwap || meshSwap.StructType?.Value?.Value != info.OptionArrayElementStructName)
                        return $"option {optionIndex} has an invalid {info.OptionArrayPropertyName} entry";
                    if (FindProperty(meshSwap.Value, "MeshToSwap") is not SoftObjectPropertyData meshToSwap ||
                        string.IsNullOrEmpty(meshToSwap.Value.AssetPath.AssetName.Value.Value) ||
                        FindProperty(meshSwap.Value, "ComponentToOverride") is not NamePropertyData ||
                        FindProperty(meshSwap.Value, "OverrideMesh") is not SoftObjectPropertyData overrideMesh ||
                        string.IsNullOrEmpty(overrideMesh.Value.AssetPath.AssetName.Value.Value))
                        return $"option {optionIndex} has an incomplete mesh swap";
                    return null;
            }
        }

        private static StructPropertyData BuildMaterialOption(UAsset asset, string variantName, bool isDefault, string optionTag, string previewImagePath,
            List<ResolvedVariantMaterial> materials, string uePackagePath, string codename)
        {
            List<PropertyData> variantMaterials = new();
            if (materials != null)
            {
                foreach (ResolvedVariantMaterial material in materials)
                {
                    variantMaterials.Add(new StructPropertyData(FName.FromString(asset, "VariantMaterials"), FName.FromString(asset, "MaterialVariants"))
                    {
                        Value = new List<PropertyData>
                        {
                            MakeSoftObject(asset, "MaterialToSwap", $"{uePackagePath}/{codename}/Materials/{material.BaseMaterialName}.{material.BaseMaterialName}"),
                            new NamePropertyData(FName.FromString(asset, "ComponentToOverride")) { Value = FName.FromString(asset, "None") },
                            new NamePropertyData(FName.FromString(asset, "CascadeMaterialName")) { Value = FName.FromString(asset, "None") },
                            new IntPropertyData(FName.FromString(asset, "MaterialOverrideIndex")) { Value = 0 },
                            MakeSoftObject(asset, "OverrideMaterial", $"{uePackagePath}/{codename}/Materials/{material.VariantMaterialName}.{material.VariantMaterialName}")
                        }
                    });
                }
            }

            return new StructPropertyData(FName.FromString(asset, "MaterialOptions"), FName.FromString(asset, "MaterialVariantDef"))
            {
                Value = new List<PropertyData>
                {
                    new ArrayPropertyData(FName.FromString(asset, "VariantMaterials"))
                    {
                        ArrayType = FName.FromString(asset, "StructProperty"),
                        DummyStruct = new StructPropertyData(FName.FromString(asset, "VariantMaterials"), FName.FromString(asset, "MaterialVariants")),
                        Value = variantMaterials.ToArray()
                    },
                    MakeEmptyStructArray(asset, "VariantMaterialParams", "MaterialParamterDef"),
                    new BoolPropertyData(FName.FromString(asset, "bStartUnlocked")) { Value = true },
                    new BoolPropertyData(FName.FromString(asset, "bIsDefault")) { Value = isDefault },
                    new BoolPropertyData(FName.FromString(asset, "bHideIfNotOwned")) { Value = false },
                    MakeGameplayTag(asset, "CustomizationVariantTag", optionTag),
                    MakeText(asset, "VariantName", variantName),
                    MakeSoftObject(asset, "PreviewImage", previewImagePath),
                    MakeText(asset, "UnlockRequirements", string.Empty, true)
                }
            };
        }

        // Builds one option of a mesh style channel: FPartVariantDef (skins, VariantParts = new character part) or FMeshVariantDef (pickaxes, VariantMeshes = mesh swap).
        private static StructPropertyData BuildStyleOption(UAsset asset, string variantName, bool isDefault, string optionTag, string previewImagePath,
            ResolvedVariantMesh mesh, string uePackagePath, string codename, bool characterPartVariant)
        {
            List<PropertyData> properties = new();
            if (characterPartVariant)
            {
                List<PropertyData> variantParts = new();
                if (mesh != null)
                {
                    variantParts.Add(MakeSoftObject(asset, "0", $"{uePackagePath}/{codename}/CharacterParts/{mesh.CharacterPartName}.{mesh.CharacterPartName}"));
                }
                properties.Add(new ArrayPropertyData(FName.FromString(asset, "VariantParts"))
                {
                    ArrayType = FName.FromString(asset, "SoftObjectProperty"),
                    Value = variantParts.ToArray()
                });
            }
            else
            {
                List<PropertyData> variantMeshes = new();
                if (mesh != null)
                {
                    variantMeshes.Add(new StructPropertyData(FName.FromString(asset, "VariantMeshes"), FName.FromString(asset, "MeshVariant"))
                    {
                        Value = new List<PropertyData>
                        {
                            MakeSoftObject(asset, "MeshToSwap", $"{uePackagePath}/{codename}/Meshes/SK_{codename}.SK_{codename}"),
                            new NamePropertyData(FName.FromString(asset, "ComponentToOverride")) { Value = FName.FromString(asset, "None") },
                            MakeSoftObject(asset, "OverrideMesh", $"{uePackagePath}/{codename}/Meshes/{mesh.MeshName}.{mesh.MeshName}")
                        }
                    });
                }
                properties.Add(new ArrayPropertyData(FName.FromString(asset, "VariantMeshes"))
                {
                    ArrayType = FName.FromString(asset, "StructProperty"),
                    DummyStruct = new StructPropertyData(FName.FromString(asset, "VariantMeshes"), FName.FromString(asset, "MeshVariant")),
                    Value = variantMeshes.ToArray()
                });
            }

            foreach ((string emptyName, string emptyStruct) in characterPartVariant ? CharacterPartEmptyOptionArrays : MeshEmptyOptionArrays)
            {
                properties.Add(MakeEmptyStructArray(asset, emptyName, emptyStruct));
            }

            properties.Add(new BoolPropertyData(FName.FromString(asset, "bStartUnlocked")) { Value = true });
            properties.Add(new BoolPropertyData(FName.FromString(asset, "bIsDefault")) { Value = isDefault });
            properties.Add(new BoolPropertyData(FName.FromString(asset, "bHideIfNotOwned")) { Value = false });
            properties.Add(MakeGameplayTag(asset, "CustomizationVariantTag", optionTag));
            properties.Add(MakeText(asset, "VariantName", variantName));
            properties.Add(MakeSoftObject(asset, "PreviewImage", previewImagePath));
            properties.Add(MakeText(asset, "UnlockRequirements", string.Empty, true));

            string optionStructName = characterPartVariant ? "PartVariantDef" : "MeshVariantDef";
            return new StructPropertyData(FName.FromString(asset, characterPartVariant ? "PartOptions" : "MeshOptions"), FName.FromString(asset, optionStructName))
            {
                Value = properties
            };
        }

        // Creates one CustomCharacterPart asset per skin mesh style (same templates as SkinAssetCreator.CreateCharacterParts), pointing at the variant mesh.
        internal static bool CreateVariantCharacterParts(string contentFolderPath, string gender, string codename, IReadOnlyList<ResolvedVariant> variants,
            FnVersion fnVersion, EngineVersion uassetApiEngineVersion, string ueSkinsPackagePath)
        {
            if (variants == null || variants.Count == 0) return true;
            try
            {
                foreach (ResolvedVariant variant in variants)
                {
                    ResolvedVariantMesh mesh = variant?.Mesh;
                    if (mesh == null) continue;

                    string templateName = mesh.PartType switch
                    {
                        "Body" => $"CpBody{gender}",
                        "Head" => $"CpHead{gender}",
                        "Faceacc" => $"CpFaceAcc{gender}",
                        "Hat" => "CpHat",
                        "Charm" => "CpCharm",
                        _ => null
                    };
                    if (templateName == null)
                    {
                        Log.Error($"Variant \"{variant.Name}\": \"{mesh.PartType}\" is not a supported character part type for a variant mesh.");
                        return false;
                    }

                    byte[] uassetBytes = TemplateLoader.GetEmbeddedFile(fnVersion.Name, "CookedUeAssets", $"{templateName}.uasset");
                    byte[] uexpBytes = TemplateLoader.GetEmbeddedFile(fnVersion.Name, "CookedUeAssets", $"{templateName}.uexp");
                    if (uassetBytes == null || uexpBytes == null)
                    {
                        Log.Error($"Could not load the character part template \"{templateName}\" for Fortnite version {fnVersion.Name}.");
                        return false;
                    }

                    string characterPartsPath = Path.Combine(contentFolderPath, "CharacterParts");
                    Directory.CreateDirectory(characterPartsPath);
                    string uassetPath = Path.Combine(characterPartsPath, $"{mesh.CharacterPartName}.uasset");
                    string uexpPath = Path.Combine(characterPartsPath, $"{mesh.CharacterPartName}.uexp");
                    File.WriteAllBytes(uassetPath, uassetBytes);
                    File.WriteAllBytes(uexpPath, uexpBytes);
                    Console.WriteLine($"Editing variant character part {mesh.CharacterPartName} (style \"{variant.Name}\")");

                    var currentCp = new UAsset(uassetPath, uassetApiEngineVersion);
                    var cpExport0 = (NormalExport)currentCp.Exports[0];
                    var cpExport1 = (NormalExport)currentCp.Exports[1];
                    cpExport1.ObjectName.Value.Value = mesh.CharacterPartName;
                    if (mesh.PartType != "Hat")
                    {
                        string animBpPath;
                        if (mesh.PartType == "Head")
                        {
                            if (fnVersion.Name == "9.41") animBpPath = "/Game/Modding/Base_Head/Base_Head_Modding_AnimBP.Base_Head_Modding_AnimBP_C";
                            else animBpPath = "/Game/Base/Head/Skeleton/Base_Head_AnimBP.Base_Head_AnimBP_C";
                        }
                        else if (mesh.PartType == "Charm") animBpPath = "/Game/Accessories/FORT_Tails/Common/Fortnite_Base_Tail_AnimBP.Fortnite_Base_Tail_AnimBP_C";
                        else animBpPath = $"{ueSkinsPackagePath}/{codename}/Meshes/{mesh.MeshName}_AnimBP.{mesh.MeshName}_AnimBP_C";

                        var animBpData = (SoftObjectPropertyData)cpExport0["AnimClass"];
                        animBpData.Value.AssetPath.AssetName.Value.Value = animBpPath;
                        Console.WriteLine($"Changed the Animation Blueprint in {mesh.CharacterPartName} to {animBpPath}");
                    }
                    var skeletalMesh = (SoftObjectPropertyData)cpExport1["SkeletalMesh"];
                    skeletalMesh.Value.AssetPath.AssetName.Value.Value = $"{ueSkinsPackagePath}/{codename}/Meshes/{mesh.MeshName}.{mesh.MeshName}";
                    Console.WriteLine($"Changed the Mesh in {mesh.CharacterPartName} to {ueSkinsPackagePath}/{codename}/Meshes/{mesh.MeshName}.{mesh.MeshName}");

                    currentCp.Write(uassetPath);
                    Log.Success($"Successfully created variant character part {mesh.CharacterPartName}.uasset and {mesh.CharacterPartName}.uexp");
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Error($"An error occurred while creating the variant character parts: {ex.Message}");
                return false;
            }
        }

        // Empty array of structs like the real assets write it: count 0 with the inner tag (property name, StructProperty,
        // length 0, element struct name, empty struct GUID, no property GUID).
        private static ArrayPropertyData MakeEmptyStructArray(UAsset asset, string propertyName, string elementStructName)
        {
            return new ArrayPropertyData(FName.FromString(asset, propertyName))
            {
                ArrayType = FName.FromString(asset, "StructProperty"),
                DummyStruct = new StructPropertyData(FName.FromString(asset, propertyName), FName.FromString(asset, elementStructName)),
                Value = Array.Empty<PropertyData>()
            };
        }

        // Real 9.10 items with variants carry the tag Cosmetics.UserFacingFlags.HasVariants in their GameplayTags container
        // (68 of the 111 items; the other 43 progressive items carry HasUpgradeQuests instead). Adds it to the item definition.
        private static void AddHasVariantsTag(UAsset asset, NormalExport itemExport)
        {
            FName tagName = FName.FromString(asset, HasVariantsTag);
            if (FindProperty(itemExport.Data, "GameplayTags") is StructPropertyData existing &&
                existing.StructType?.Value?.Value == "GameplayTagContainer" &&
                existing.Value != null && existing.Value.Count == 1 && existing.Value[0] is GameplayTagContainerPropertyData container)
            {
                FName[] tags = container.Value ?? Array.Empty<FName>();
                if (!tags.Any(t => t?.Value?.Value == HasVariantsTag))
                {
                    container.Value = tags.Concat(new[] { tagName }).ToArray();
                }
                return;
            }
            itemExport.Data.RemoveAll(p => p.Name?.Value?.Value == "GameplayTags");
            itemExport.Data.Add(new StructPropertyData(FName.FromString(asset, "GameplayTags"), FName.FromString(asset, "GameplayTagContainer"))
            {
                Value = new List<PropertyData>
                {
                    new GameplayTagContainerPropertyData(FName.FromString(asset, "GameplayTags"))
                    {
                        Value = new[] { tagName }
                    }
                }
            });
        }

        private static StructPropertyData MakeGameplayTag(UAsset asset, string propertyName, string tagName)
        {
            return new StructPropertyData(FName.FromString(asset, propertyName), FName.FromString(asset, "GameplayTag"))
            {
                Value = new List<PropertyData>
                {
                    new NamePropertyData(FName.FromString(asset, "TagName")) { Value = FName.FromString(asset, tagName) }
                }
            };
        }

        private static TextPropertyData MakeText(UAsset asset, string propertyName, string text, bool empty = false)
        {
            TextPropertyData property = new(FName.FromString(asset, propertyName));
            if (empty)
            {
                property.HistoryType = TextHistoryType.None;
                return property;
            }
            property.HistoryType = TextHistoryType.Base;
            property.Flags = ETextFlag.Immutable; // real 9.10 VariantName/VariantChannelName texts are Immutable (flags 0x8)
            property.Namespace = FString.FromString(string.Empty);
            property.Value = FString.FromString(Guid.NewGuid().ToString("N").ToUpper());
            property.CultureInvariantString = FString.FromString(text);
            return property;
        }

        private static SoftObjectPropertyData MakeSoftObject(UAsset asset, string propertyName, string assetPath)
        {
            FName fullPath = assetPath == null ? null : FName.FromString(asset, assetPath);
            FTopLevelAssetPath topLevelAssetPath = new(FName.FromString(asset, null), fullPath);
            return new SoftObjectPropertyData(FName.FromString(asset, propertyName))
            {
                Value = new FSoftObjectPath(topLevelAssetPath, new FString(null))
            };
        }
    }
}
