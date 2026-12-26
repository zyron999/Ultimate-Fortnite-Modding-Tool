using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;
using UFMT.Core;
using UFMT.UI;
using UFMT.UnrealEngine;

namespace UFMT.FnAssetsLogic
{
    internal class SkinAssetCreator
    {
        private readonly string _codename;
        private readonly string _rarity;
        private readonly string _series;
        private readonly string _name;
        private readonly string _description;
        private readonly string _smallIcon;
        private readonly string _largeIcon;
        private readonly string _cid;
        private readonly string _gender;
        private readonly ObservableCollection<Material> _materials;
        private readonly List<CharacterPart> _characterParts;
        private readonly string _outputFnGamePath;
        private readonly string _outputContentPath;
        private readonly string _outputSkinContentPath;
        private readonly string _cookedAssetsPath;
        private readonly string _cookedCharacterDirectory;
        private readonly string _ueSkinsPackagePath;
        private readonly FnVersion _fnVer;
        private readonly UeVersion _ueVer;
        private readonly string _lobbyAnimationPsa;
        private readonly string _lobbyAnimationJson;
        private readonly float _lobbyAnimationLength;

        internal SkinAssetCreator(
            string codename,
            string rarity,
            string series,
            string name,
            string description,
            string smallIcon,
            string largeIcon,
            string cid,
            string gender,
            ObservableCollection<Material> materials,
            List<CharacterPart> characterParts,
            string outputFnGamePath,
            string cookedAssetsPath,
            string ueSkinsPackagePath,
            string ueSkinsOsPath,
            FnVersion fnVer,
            UeVersion ueVer,
            string lobbyAnimationPsa,
            string lobbyAnimationJson,
            float lobbyAnimationLength)
        {
            _codename = codename;
            _rarity = rarity;
            _series = series;
            _name = name;
            _description = description;
            _smallIcon = smallIcon;
            _largeIcon = largeIcon;
            _cid = cid;
            _gender = gender;
            _materials = materials;
            _characterParts = characterParts;
            _outputFnGamePath = outputFnGamePath;
            _outputContentPath = Path.Combine(outputFnGamePath, "Content");
            _outputSkinContentPath = Path.Combine(_outputContentPath, ueSkinsOsPath, codename);
            _cookedAssetsPath = cookedAssetsPath;
            _cookedCharacterDirectory = Path.Combine(cookedAssetsPath, ueSkinsOsPath, codename);
            _ueSkinsPackagePath = ueSkinsPackagePath;
            _fnVer = fnVer;
            _ueVer = ueVer;
            _lobbyAnimationPsa = lobbyAnimationPsa;
            _lobbyAnimationJson = lobbyAnimationJson;
            _lobbyAnimationLength = lobbyAnimationLength;
        }

        private void CopyFilesFromUe()
        {
            Directory.CreateDirectory(_outputSkinContentPath);
            foreach (DirectoryInfo subFolder in new DirectoryInfo(_cookedCharacterDirectory).GetDirectories("*", SearchOption.AllDirectories))
            {
                string targetSubDir = Path.Combine(_outputSkinContentPath,
                    Path.GetRelativePath(_cookedCharacterDirectory, subFolder.FullName));
                Directory.CreateDirectory(targetSubDir);

                foreach (FileInfo file in subFolder.GetFiles())
                {
                    file.CopyTo(Path.Combine(targetSubDir, file.Name), true);
                }
            }

            string cookedBaseHeadPath = Path.Combine(_cookedAssetsPath, "Base", "Head", "Skeleton");
            if (_fnVer.Name == "9.41")
                cookedBaseHeadPath = Path.Combine(_cookedAssetsPath, "Modding", "Base_Head");

            string outputBaseHeadPath = Path.Combine(_outputFnGamePath, _ueVer.BaseHeadPath);
            Directory.CreateDirectory(outputBaseHeadPath);

            // Base head templates are selected by UE version, not FN version.
            if (_ueVer.ReplaceCookedBaseHead)
            {
                foreach (string fileName in _ueVer.BaseHeadFileNames)
                {
                    File.WriteAllBytes(Path.Combine(cookedBaseHeadPath, fileName),
                        TemplateLoader.GetEmbeddedFile(_ueVer.Name, "CookedUeAssets.BaseHead", fileName));
                    string uexpName = Path.ChangeExtension(fileName, ".uexp");
                    File.WriteAllBytes(Path.Combine(cookedBaseHeadPath, uexpName),
                        TemplateLoader.GetEmbeddedFile(_ueVer.Name, "CookedUeAssets.BaseHead", uexpName));
                }
            }

            foreach (string file in Directory.GetFiles(cookedBaseHeadPath))
            {
                File.Copy(file, Path.Combine(outputBaseHeadPath, Path.GetFileName(file)), true);
            }

            Log.Success($"Copied files from {_cookedCharacterDirectory} to {_outputSkinContentPath}");
        }

        private void CreateMaterials()
        {
            string materialsPath = Path.Combine(_outputSkinContentPath, "Materials");
            foreach (Material material in _materials)
            {
                string uassetPath = Path.Combine(materialsPath, $"{material.Name}.uasset");
                string templateName = !_fnVer.ManuallySwizzleMaterials && material.Swizzle
                    ? "MiSwizzle.uasset" : "MiNoSwizzle.uasset";

                AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", templateName, uassetPath, _fnVer, "material instance");

                var asset = new UAsset(uassetPath, _ueVer.UassetApiEngineVer);
                var importData = asset.Imports;
                var export0 = (NormalExport)asset.Exports[0];
                string fnTexturesPath = $"{_ueSkinsPackagePath}/{_codename}/Textures";

                foreach (KeyValuePair<string, string> texType in new Dictionary<string, string>
                {
                    { "Diffuse", material.SelectedDiffuse },
                    { "Mask", material.SelectedMask },
                    { "Normal", material.SelectedNormal },
                    { "Specular", material.SelectedSpecular }
                })
                {
                    AssetCreatorHelper.ReplaceImportObjectName(importData, $"/Game/Textures/Default_{texType.Key}",
                        $"{fnTexturesPath}/{texType.Value}", $"{texType.Key} texture path");
                    AssetCreatorHelper.ReplaceImportObjectName(importData, $"Default_{texType.Key}",
                        texType.Value, $"{texType.Key} texture name");
                }

                export0.ObjectName.Value.Value = material.Name;

                if (material.UseSkinBoostColor)
                {
                    var vectorParameterValues = (ArrayPropertyData)export0["VectorParameterValues"];
                    var vectorParameterValues2 = (StructPropertyData)vectorParameterValues.Value[0];
                    var parameterValue = (StructPropertyData)vectorParameterValues2.Value[1];
                    var colors = (LinearColorPropertyData)parameterValue.Value[0];

                    colors.Value = new FLinearColor(material.SbcRed, material.SbcGreen, material.SbcBlue, material.SbcAlpha);
                    Console.WriteLine($"Changed the skin boost color and exponent to {colors.Value} in {material.Name}");
                }

                asset.Write(uassetPath);
                Log.Success($"Successfully edited {material.Name}.uasset and {material.Name}.uexp");
            }
        }

        private bool CreateCharacterParts()
        {
            try
            {
                string characterPartsPath = Path.Combine(_outputSkinContentPath, "CharacterParts");
                Directory.CreateDirectory(characterPartsPath);

                if (!_characterParts.Any(cp => cp.Type == "Body") || !_characterParts.Any(cp => cp.Type == "Head"))
                {
                    Log.Error("The skin must have a Body and a Head character part!");
                    return false;
                }

                // Preserve the template bytes stored in each CharacterPart.
                foreach (CharacterPart cp in _characterParts)
                {
                    string templateName = cp.Type switch
                    {
                        "Body" => $"CpBody{_gender}",
                        "Head" => $"CpHead{_gender}",
                        "Faceacc" => $"CpFaceAcc{_gender}",
                        "Hat" => "CpHat",
                        "Charm" => "CpCharm",
                        _ => throw new ArgumentException($"Unsupported character part type: {cp.Type}")
                    };

                    cp.UassetFile = TemplateLoader.GetEmbeddedFile(_fnVer.Name, "CookedUeAssets", $"{templateName}.uasset");
                    cp.UexpFile = TemplateLoader.GetEmbeddedFile(_fnVer.Name, "CookedUeAssets", $"{templateName}.uexp");
                }

                foreach (CharacterPart cp in _characterParts)
                {
                    string assetName = $"CP_{cp.Type}_{_codename}";
                    string uassetPath = Path.Combine(characterPartsPath, $"{assetName}.uasset");
                    File.WriteAllBytes(uassetPath, cp.UassetFile);
                    File.WriteAllBytes(Path.ChangeExtension(uassetPath, ".uexp"), cp.UexpFile);
                    Console.WriteLine($"Currently editing the {cp.Type} of the skin");

                    var asset = new UAsset(uassetPath, _ueVer.UassetApiEngineVer);
                    var export0 = (NormalExport)asset.Exports[0];
                    var export1 = (NormalExport)asset.Exports[1];
                    export1.ObjectName.Value.Value = assetName;

                    if (cp.Type != "Hat")
                    {
                        string animBpPath;
                        if (cp.Type == "Head")
                        {
                            animBpPath = _fnVer.Name == "9.41"
                                ? "/Game/Modding/Base_Head/Base_Head_Modding_AnimBP.Base_Head_Modding_AnimBP_C"
                                : "/Game/Base/Head/Skeleton/Base_Head_AnimBP.Base_Head_AnimBP_C";
                        }
                        else if (cp.Type == "Charm")
                            animBpPath = "/Game/Accessories/FORT_Tails/Common/Fortnite_Base_Tail_AnimBP.Fortnite_Base_Tail_AnimBP_C";
                        else
                            animBpPath = $"{_ueSkinsPackagePath}/{_codename}/Meshes/{_codename}_{cp.Type}_AnimBP.{_codename}_{cp.Type}_AnimBP_C";

                        // The fixed export indices identify the specific exports to edit.
                        var animBpData = (SoftObjectPropertyData)export0["AnimClass"];
                        animBpData.Value.AssetPath.AssetName.Value.Value = animBpPath;
                        Console.WriteLine($"Changed the Animation Blueprint in {assetName} to {animBpPath}");
                    }

                    string meshPath = $"{_ueSkinsPackagePath}/{_codename}/Meshes/{_codename}_{cp.Type}.{_codename}_{cp.Type}";
                    var mesh = (SoftObjectPropertyData)export1["SkeletalMesh"];
                    mesh.Value.AssetPath.AssetName.Value.Value = meshPath;
                    Console.WriteLine($"Changed the Mesh in {assetName} to {meshPath}");

                    asset.Write(uassetPath);
                    Log.Success($"Successfully edited {assetName}.uasset and {assetName}.uexp");
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex.Message);
                return false;
            }
        }

        private bool CreateHeroSpecialization()
        {
            if (_characterParts.Count < 2)
            {
                Log.Error("The skin has less than 2 character parts!");
                return false;
            }

            string uassetPath = Path.Combine(_outputSkinContentPath, $"HS_{_codename}.uasset");
            AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", "HsBodyHead.uasset", uassetPath, _fnVer, "hero specialization");

            var currentHs = new UAsset(uassetPath, _ueVer.UassetApiEngineVer);
            var hsExport0 = (NormalExport)currentHs.Exports[0];
            var characterPartsArray = (ArrayPropertyData)hsExport0["CharacterParts"];
            var headCp = (SoftObjectPropertyData)characterPartsArray.Value[0];
            var bodyCp = (SoftObjectPropertyData)characterPartsArray.Value[1];
            headCp.Value.AssetPath.AssetName.Value.Value =
            $"{_ueSkinsPackagePath}/{_codename}/CharacterParts/CP_Head_{_codename}.CP_Head_{_codename}";
            Console.WriteLine($"Changed the Head Character Part path in HS_{_codename} to " +
            $"{_ueSkinsPackagePath}/{_codename}/CharacterParts/CP_Head_{_codename}.CP_Head_{_codename}");

            bodyCp.Value.AssetPath.AssetName.Value.Value =
            $"{_ueSkinsPackagePath}/{_codename}/CharacterParts/CP_Body_{_codename}.CP_Body_{_codename}";
            Console.WriteLine($"Changed the Body Character Part path in HS_{_codename} to " +
            $"{_ueSkinsPackagePath}/{_codename}/CharacterParts/CP_Body_{_codename}.CP_Body_{_codename}");


            int newCpIndex = 2;
            foreach (var cp in _characterParts.Where(cp => cp.Type != "Body" && cp.Type != "Head"))
            {
                var assetPath = new FTopLevelAssetPath(
                FName.FromString(currentHs, null),
                FName.FromString(currentHs, $"{_ueSkinsPackagePath}/{_codename}/CharacterParts/CP_{cp.Type}_{_codename}.CP_{cp.Type}_{_codename}")
                );

                var newPath = new FSoftObjectPath(assetPath, new FString(null));
                var newProp = new SoftObjectPropertyData(FName.FromString(currentHs, $"{newCpIndex}"))
                {
                    Value = newPath
                };

                newCpIndex++;
                characterPartsArray.Value = characterPartsArray.Value.Append(newProp).ToArray();
            }

            hsExport0.ObjectName.Value.Value = $"HS_{_codename}";

            currentHs.Write(uassetPath);
            Log.Success($"Successfully edited HS_{_codename}.uasset and HS_{_codename}.uexp");
            return true;
        }

        private void CreateLobbyAnimationMontage()
        {
            if (string.IsNullOrEmpty(_lobbyAnimationPsa)) return;
            string idleAnimationUassetPath = Path.Combine(_outputSkinContentPath, "Animations", $"{_codename}_Idle_Montage.uasset");
            AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", "IdleMontage.uasset",
                idleAnimationUassetPath, _fnVer, "lobby animation montage");

            var currentIdleAnimation = new UAsset(idleAnimationUassetPath, _ueVer.UassetApiEngineVer);
            Console.WriteLine($"Editing {_codename}_Idle_Montage.uasset");

            var idleAnimationImport = currentIdleAnimation.Imports;
            var idleAnimationExport0 = (NormalExport)currentIdleAnimation.Exports[0];

            idleAnimationExport0.ObjectName.Value.Value = $"{_codename}_Idle_Montage";
            idleAnimationImport[1].ObjectName.Value.Value = $"{_codename}_Lobby_Animation";
            idleAnimationImport[1].ObjectName.Number = 0;
            Console.WriteLine($"Changed the animation name in {_codename}_Idle_Montage to {_codename}_Lobby_Animation");
            idleAnimationImport[3].ObjectName.Value.Value = $"{_ueSkinsPackagePath}/{_codename}/Animations/{_codename}_Lobby_Animation";
            idleAnimationImport[3].ObjectName.Number = 0;
            Console.WriteLine($"Changed the animation path in {_codename}_Idle_Montage to {_ueSkinsPackagePath}/{_codename}/Animations/{_codename}_Lobby_Animation");

            var slotAnimTracks = (ArrayPropertyData)idleAnimationExport0["SlotAnimTracks"];
            var slotAnimTracks2 = (StructPropertyData)slotAnimTracks.Value[0];
            var animTrack = (StructPropertyData)slotAnimTracks2.Value[1];
            var animSegments = (ArrayPropertyData)animTrack.Value[0];
            var animSegments2 = (StructPropertyData)animSegments.Value[0];
            var animEndTime = (FloatPropertyData)animSegments2.Value[3];
            animEndTime.Value = (float)Math.Round(_lobbyAnimationLength, 5);
            Console.WriteLine($"Changed the animation length in {_codename}_Idle_Montage to {Math.Round(_lobbyAnimationLength, 5)}");

            if (string.IsNullOrEmpty(_lobbyAnimationJson)) 
            {
                // Remove DisableFaceOverride if no .json is provided since there is no way to get the animation's facial animations
                var rawCurveData = (StructPropertyData)idleAnimationExport0["RawCurveData"];
                var floatCurves = (ArrayPropertyData)rawCurveData["FloatCurves"];
                var curveList = floatCurves.Value.ToList();
                curveList.RemoveAt(2);
                floatCurves.Value = curveList.ToArray();
            }
            currentIdleAnimation.Write(idleAnimationUassetPath);
            Log.Success($"Successfully edited {_codename}_Idle_Montage.uasset");
        }

        private void CreateHero()
        {
            string assetName = $"HID_{_codename}";
            string uassetPath = Path.Combine(_outputSkinContentPath, $"{assetName}.uasset");
            AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", _gender == "Male" ? "HidMale.uasset" : "HidFemale.uasset",
                uassetPath, _fnVer, "hero");

            var asset = new UAsset(uassetPath, _ueVer.UassetApiEngineVer);
            var exportData = asset.Exports;
            var export0 = (NormalExport)exportData[0];
            export0.ObjectName.Value.Value = assetName;

            AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "SmallPreviewImage",
                $"{_ueSkinsPackagePath}/{_codename}/Textures/{_smallIcon}.{_smallIcon}");
            AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "LargePreviewImage",
                $"{_ueSkinsPackagePath}/{_codename}/Textures/{_largeIcon}.{_largeIcon}");

            var specializationsArray = (ArrayPropertyData)export0["Specializations"];
            var specialization = (SoftObjectPropertyData)specializationsArray.Value[0];
            specialization.Value.AssetPath.AssetName.Value.Value = $"{_ueSkinsPackagePath}/{_codename}/HS_{_codename}.HS_{_codename}";
            Console.WriteLine($"Changed the Hero Specialization path in {assetName} to {specialization.Value.AssetPath.AssetName.Value.Value}");

            AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "FrontendAnimMontageIdleOverride",
                $"{_ueSkinsPackagePath}/{_codename}/Animations/{_codename}_Idle_Montage.{_codename}_Idle_Montage");

            asset.Write(uassetPath);
            Log.Success($"Successfully edited {assetName}.uasset and {assetName}.uexp");
        }

        private void CreateCharacter()
        {
            string cidPath = Path.Combine(_outputContentPath, "Athena", "Items", "Cosmetics", "Characters");
            string uassetPath = Path.Combine(cidPath, $"{_cid}.uasset");
            AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", "Cid.uasset", uassetPath, _fnVer, "CID");

            var asset = new UAsset(uassetPath, _ueVer.UassetApiEngineVer);
            var exportData = asset.Exports;
            var importData = asset.Imports;
            exportData[0].ObjectName.Value.Value = _cid;

            // CID templates use one of these two hero imports depending on the FN version
            string[] heroTemplateNames =
            [
                "HID_400_Athena_Commando_M_AshtonSaltLake",
                "HID_631_Athena_Commando_M_GalileoKayak"
            ];

            string heroTemplateName = heroTemplateNames.FirstOrDefault(heroName =>
                importData.Any(import => import.ObjectName.Value.Value == heroName) &&
                importData.Any(import => import.ObjectName.Value.Value == $"/Game/Athena/Heroes/{heroName}"));

            if (heroTemplateName == null)
                throw new InvalidDataException("Could not find either supported hero import pair in the CID template.");

            AssetCreatorHelper.ReplaceImportObjectName(importData, heroTemplateName, $"HID_{_codename}", "HID name");
            AssetCreatorHelper.ReplaceImportObjectName(importData, $"/Game/Athena/Heroes/{heroTemplateName}",
                $"{_ueSkinsPackagePath}/{_codename}/HID_{_codename}", "HID path");

            if (_rarity == "Uncommon")
                AssetCreatorHelper.RemovePropertyInExportByPropertyName(exportData, "Rarity");
            else
            {
                string rarityCodename = _rarity == "Unattainable (Impossible T7)" ? "Unattainable" : _rarity;
                if (_fnVer.Name == "8.51" || _fnVer.Name == "9.10" || _fnVer.Name == "9.41")
                    rarityCodename = AssetCreatorHelper.RarityCodenames.GetValueOrDefault(_rarity);

                AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "Rarity", $"EFortRarity::{rarityCodename}");
            }

            AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "DisplayName", _name);
            AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "Description", _description);
            AssetCreatorHelper.RemovePropertyInExportByPropertyName(exportData, "GameplayTags");

            if (_series == "None")
                AssetCreatorHelper.RemovePropertyInExportByPropertyName(exportData, "Series");
            else
            {
                string seriesCodename = AssetCreatorHelper.SeriesCodenames.GetValueOrDefault(_series) ?? _series;
                importData[3].ObjectName.Value.Value = seriesCodename;
                importData[5].ObjectName.Value.Value = $"/Game/Athena/Items/Cosmetics/Series/{seriesCodename}";
                Console.WriteLine($"Changed the Series in {_cid} to {_series}");
            }

            asset.Write(uassetPath);
            Log.Success($"Successfully edited {_cid}.uasset");
        }

        internal bool CreateRequiredAssets()
        {
            CopyFilesFromUe();
            if (!CreateCharacterParts()) return false;
            CreateMaterials();
            if (!CreateHeroSpecialization()) return false;
            CreateLobbyAnimationMontage();
            CreateHero();
            CreateCharacter();
            return true;
        }
    }
}
