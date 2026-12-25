using Microsoft.VisualBasic;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;
using UFMT.AssetRegistry;
using UFMT.Core;
using UFMT.FnAssetsLogic;
using UFMT.UI;
using UFMT.UnrealEngine;
using Windows.Foundation.Collections;

namespace UFMT.FnAssetsLogic
{
    internal class PickaxeAssetCreator
    {
        private readonly string _codename;
        private readonly string _rarity;
        private readonly string _series;
        private readonly string _name;
        private readonly string _description;
        private readonly string _smallIcon;
        private readonly string _largeIcon;
        private readonly string _pid;
        private readonly ObservableCollection<PickaxeMaterial> _materials;
        private readonly string _outputContentPath;
        private readonly string _uePickaxesOsPath;
        private readonly string _uePickaxesPackagePath;
        private readonly string _outputPickaxeContentPath;
        private readonly string _cookedPickaxeDirectory;
        private readonly string _animationType;
        private readonly FnVersion _fnVer;
        private readonly UeVersion _ueVer;
        private readonly string[] _impactSoundWaves;
        private readonly string[] _readySoundWaves;
        private readonly string[] _swingSoundWaves;
        private static Dictionary<string, string> SeriesCodenames = new(){ {"Dark Series", "CUBESeries"}, { "Star Wars Series", "ColumbusSeries" },
        {"Icon Series", "CreatorCollabSeries"}, {"DC Series", "DCUSeries"}, {"Frozen Series", "FrozenSeries" }, {"Lava Series", "LavaSeries"},
        {"Marvel Series", "MarvelSeries"}, {"Shadow Series", "ShadowSeries"},  {"Slurp Series", "SlurpSeries"},
        {"Test Series", "FakeToken_FDS_Series"}, {"Anual Pass Series", "2020AnnualPassSeries"}};

        private static string[] OnehandedSwingNames = ["Scythe1H_Combo_M", "Scythe1H_RTI1_CMM", "Scythe1H_RTI2_CMM", "Scythe1H_RTI3_CMM", "Scythe1H_RTI4_CMM",
        "Scythe1H_Swing1_CMM", "Scythe1H_Swing2_CMM", "Scythe1H_Swing3_CMM", "Scythe1H_Swing4_CMM", "Sword_Bounce1"];
        private static string[] OnehandedEquipNames = ["Tapas1H_equip", "Tapas1H_equip_M"];

        internal PickaxeAssetCreator(
            string codename,
            string rarity,
            string series,
            string name,
            string description,
            string smallIcon,
            string largeIcon,
            string pid,
            ObservableCollection<PickaxeMaterial> materials,
            string outputContentPath,
            string cookedPickaxeDirectory,
            string uePickaxesPackagePath,
            string uePickaxesOsPath,
            string animationType,
            FnVersion fnVer,
            UeVersion ueVer,
            string[] impactSoundWaves,
            string[] readySoundWaves,
            string[] swingSoundWaves)
        {
            _codename = codename;
            _rarity = rarity;
            _series = series;
            _name = name;
            _description = description;
            _smallIcon = smallIcon;
            _largeIcon = largeIcon;
            _pid = pid;
            _materials = materials;
            _outputContentPath = outputContentPath;
            _uePickaxesPackagePath = uePickaxesPackagePath;
            _uePickaxesOsPath = uePickaxesOsPath;
            _outputPickaxeContentPath = Path.Combine(outputContentPath, uePickaxesOsPath, codename);
            _cookedPickaxeDirectory = cookedPickaxeDirectory;
            _animationType = animationType;
            _fnVer = fnVer;
            _ueVer = ueVer;
            _impactSoundWaves = impactSoundWaves;
            _readySoundWaves = readySoundWaves;
            _swingSoundWaves = swingSoundWaves;
        }

        internal void CopyFilesFromUe()
        {
            if (!Path.Exists(_outputPickaxeContentPath)) Directory.CreateDirectory(_outputPickaxeContentPath);
            foreach (DirectoryInfo subFolder in new DirectoryInfo(_cookedPickaxeDirectory).GetDirectories("*", SearchOption.AllDirectories))
            {
                string targetSubDir = Path.Combine(_outputPickaxeContentPath, Path.GetRelativePath(_cookedPickaxeDirectory, subFolder.FullName));
                Directory.CreateDirectory(targetSubDir);

                foreach (FileInfo file in subFolder.GetFiles())
                {
                    file.CopyTo(Path.Combine(targetSubDir, file.Name), true);
                }
            }

            if (_animationType == "Onehanded" && _fnVer.UseCustomScytheAnims)
            {
                foreach (string equipName in OnehandedEquipNames)
                {
                    AssetCreatorHelper.CreateTemplateFile($"CookedUeAssets.PickaxeAnimations.Onehanded.Equip", $"{equipName}.uasset",
                    Path.Combine(_outputContentPath, "Zyron", "UFMT", "PickaxeAnims", "OneHanded", "Equip", $"{equipName}.uasset"),
                    _fnVer, "animation");
                }
                foreach (string swingName in OnehandedSwingNames)
                {
                    AssetCreatorHelper.CreateTemplateFile($"CookedUeAssets.PickaxeAnimations.Onehanded.Swing", $"{swingName}.uasset",
                    Path.Combine(_outputContentPath, "Zyron", "UFMT", "PickaxeAnims", "OneHanded", "Swing", $"{swingName}.uasset"),
                    _fnVer, "animation");
                }
            }

            Log.Success($"Copied files from {_cookedPickaxeDirectory} to {_outputContentPath}");
        }
        internal void CreateMaterials()
        {
            string materialsPath = Path.Combine(_outputPickaxeContentPath, "Materials");
            foreach (var material in _materials)
            {
                string uassetMaterialPath = Path.Combine(materialsPath, $"{material.Name}.uasset");
                AssetCreatorHelper.CreateTemplateFile($"CookedUeAssets", 
                $"{(!_fnVer.ManuallySwizzleMaterials && material.Swizzle ? "MiSwizzle" : "MiNoSwizzle")}.uasset", uassetMaterialPath, _fnVer, "material instance");

                var currentAsset = new UAsset(uassetMaterialPath, _ueVer.UassetApiEngineVer);
                var importData = currentAsset.Imports;
                var export0 = (NormalExport)currentAsset.Exports[0];
                string fnTexturesPath = $"{_uePickaxesPackagePath}/{_codename}/Textures";

                foreach (var import in importData)
                {
                    Log.Test(import.ObjectName.Value.Value);
                }

                foreach (KeyValuePair<string, string> texType in new Dictionary<string, string> { 
                { "Diffuse", material.SelectedDiffuse },
                { "Mask", material.SelectedMask },
                { "Normal", material.SelectedNormal },
                { "Specular", material.SelectedSpecular }})
                {
                    string replaceTexturePath = $"{fnTexturesPath}/{texType.Value}";
                    AssetCreatorHelper.ReplaceImportObjectName(importData, $"/Game/Textures/Default_{texType.Key}", replaceTexturePath, $"{texType.Key} texture path");
                    AssetCreatorHelper.ReplaceImportObjectName(importData, $"Default_{texType.Key}", texType.Value, $"{texType.Key} texture name");
                }
                export0.ObjectName.Value.Value = material.Name;

                currentAsset.Write(uassetMaterialPath);
                Log.Success($"Successfully edited {material.Name}.uasset and {material.Name}.uexp");
            }
        }

        internal void CreateImpactSoundCue()
        {
            string soundsPath = Path.Combine(_outputPickaxeContentPath, "Sounds");
            string scName = $"SC_Pickaxe_Impact_{_codename}";
            string uassetPath = Path.Combine(soundsPath, $"{scName}.uasset");

            AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", "PickaxeSoundCueImpact.uasset", uassetPath, _fnVer, "impact sound cue");

            var asset = new UAsset(uassetPath, _ueVer.UassetApiEngineVer);
            var exportData = asset.Exports;
            int exportIndex = AssetCreatorHelper.FindExportIndexByObjectName(exportData, "SoundNodeWavePlayer");

            asset.AddNameReference(FString.FromString(scName));
            exportData[AssetCreatorHelper.FindExportIndexByObjectName(exportData, "PickAxe_AshtonSaltLake_Impact_Player_Athena_Cue")].ObjectName = 
            FName.FromString(asset, scName);

            foreach (string impactSoundFileName in _impactSoundWaves)
            {
                if (exportIndex >= exportData.Count)
                {
                    var targetExport = (NormalExport)exportData[2];
                    var clonedExport = (NormalExport)targetExport.Clone();

                    string newExportName = $"SoundNodeWavePlayer_{exportIndex - 2}";
                    asset.AddNameReference(FString.FromString(newExportName));
                    clonedExport.ObjectName = FName.FromString(asset, newExportName);

                    var clonedPtr = (SoftObjectPropertyData)clonedExport.Data[0].Clone();
                    clonedExport.Data = new List<PropertyData> { clonedPtr };

                    exportData.Add(clonedExport);
                }

                var currentSoundWaveExport = (NormalExport)exportData[exportIndex];
                var swAssetPtr = (SoftObjectPropertyData)currentSoundWaveExport[0];
                string impactSoundAssetName = Path.GetFileNameWithoutExtension(impactSoundFileName);
                string fullAssetPath = $"{_uePickaxesPackagePath}/{_codename}/Sounds/{impactSoundAssetName}.{impactSoundAssetName}";
                asset.AddNameReference(FString.FromString(fullAssetPath));

                var path = swAssetPtr.Value;
                path.AssetPath.AssetName = FName.FromString(asset, fullAssetPath);
                swAssetPtr.Value = path;
                exportIndex++;
            }

            var randomNodeExport = (NormalExport)exportData[1];
            var weightsArray = (ArrayPropertyData)randomNodeExport["Weights"];
            var childNodesArray = (ArrayPropertyData)randomNodeExport["ChildNodes"];

            int waveCount = _impactSoundWaves.Length;
            var newWeights = new PropertyData[waveCount];
            var newChildNodes = new PropertyData[waveCount];

            for (int i = 0; i < waveCount; i++)
            {
                asset.AddNameReference(FString.FromString(i.ToString()));
                FName elementName = FName.FromString(asset, i.ToString());

                newWeights[i] = new FloatPropertyData(elementName)
                {
                    Value = 1.0f
                };

                var pkgIdx = FPackageIndex.FromExport(i + 2);
                newChildNodes[i] = new ObjectPropertyData(elementName)
                {
                    Value = pkgIdx
                };

                if (!randomNodeExport.CreateBeforeSerializationDependencies.Any(d => d.Index == pkgIdx.Index))
                    randomNodeExport.CreateBeforeSerializationDependencies.Add(pkgIdx);
                if (!randomNodeExport.SerializationBeforeCreateDependencies.Any(d => d.Index == pkgIdx.Index))
                    randomNodeExport.SerializationBeforeCreateDependencies.Add(pkgIdx);
            }

            weightsArray.Value = newWeights;
            childNodesArray.Value = newChildNodes;

            asset.Write(uassetPath);
            Log.Success($"Successfully edited {scName}.uasset and {scName}.uexp");
        }

        internal void CreateReadyAndSwingSoundCues()
        {
            string currentSoundCueType = "Swing";
            for (int i1 = 0; i1 < 2; i1++)
            {
                string[] currentScTypeSoundWaves = currentSoundCueType == "Swing" ? _swingSoundWaves : _readySoundWaves;
                string soundsPath = Path.Combine(_outputPickaxeContentPath, "Sounds");
                string scName = $"SC_Pickaxe_{currentSoundCueType}_{_codename}";
                string scUassetPath = Path.Combine(soundsPath, $"{scName}.uasset");
                string scUexpPath = Path.Combine(soundsPath, $"{scName}.uexp");

                AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", "PickaxeSoundCueReadyOrSwing.uasset", scUassetPath, _fnVer, $"{currentSoundCueType} sound cue");

                var asset = new UAsset(scUassetPath, _ueVer.UassetApiEngineVer);
                var exportData = asset.Exports;

                asset.AddNameReference(FString.FromString(scName));
                exportData[AssetCreatorHelper.FindExportIndexByObjectName(exportData, "PickAxe_AshtonSaltLake_Ready_Athena_Cue")].ObjectName = 
                FName.FromString(asset, scName);

                int[] existingSwingIndices = { 12, 25, 27, 17, 18, 19 };
                var swingExportIndices = new List<int>();
                int nextPlayerNum = 26;

                for (int i = 0; i < currentScTypeSoundWaves.Length; i++)
                {
                    int targetIdx;
                    if (i < existingSwingIndices.Length)
                    {
                        targetIdx = existingSwingIndices[i];
                    }
                    else
                    {
                        var targetExport = (NormalExport)exportData[12];
                        var clonedExport = (NormalExport)targetExport.Clone();

                        string newExportName = $"SoundNodeWavePlayer_{nextPlayerNum++}";
                        asset.AddNameReference(FString.FromString(newExportName));
                        clonedExport.ObjectName = FName.FromString(asset, newExportName);

                        var clonedPtr = (SoftObjectPropertyData)clonedExport.Data[0].Clone();
                        clonedExport.Data = new List<PropertyData> { clonedPtr };

                        exportData.Add(clonedExport);
                        targetIdx = exportData.Count - 1;
                    }

                    var currentSoundWaveExport = (NormalExport)exportData[targetIdx];
                    var swAssetPtr = (SoftObjectPropertyData)currentSoundWaveExport[0];
                    string assetName = Path.GetFileNameWithoutExtension(currentScTypeSoundWaves[i]);
                    string fullAssetPath = $"{_uePickaxesPackagePath}/{_codename}/Sounds/{assetName}.{assetName}";
                    asset.AddNameReference(FString.FromString(fullAssetPath));

                    var path = swAssetPtr.Value;
                    path.AssetPath.AssetName = FName.FromString(asset, fullAssetPath);
                    swAssetPtr.Value = path;

                    swingExportIndices.Add(targetIdx);
                }

                UpdateRandomNode(asset, (NormalExport)exportData[10], swingExportIndices);
                UpdateRandomNode(asset, (NormalExport)exportData[11], swingExportIndices);

                asset.Write(scUassetPath);
                Log.Success($"Successfully edited {scName}.uasset and {scName}.uexp");

                currentSoundCueType = "Ready";
                if (_readySoundWaves.Length == 0)
                {
                    scName = $"SC_Pickaxe_{currentSoundCueType}_{_codename}";
                    Log.Success($"Created sound cue {scName}");
                    Console.WriteLine($"Editing {scName}");
                    string readyScUassetPath = Path.Combine(soundsPath, $"{scName}.uasset");
                    File.Copy(scUassetPath, readyScUassetPath, true);
                    File.Copy(scUexpPath, Path.ChangeExtension(readyScUassetPath, ".uexp"), true);
                    asset = new UAsset(readyScUassetPath, _ueVer.UassetApiEngineVer);
                    exportData = asset.Exports;
                    asset.AddNameReference(FString.FromString(scName));
                    exportData[0].ObjectName = FName.FromString(asset, scName);
                    asset.Write(readyScUassetPath);
                    Log.Success($"Successfully edited {scName}.uasset and {scName}.uexp");
                    return;
                }
            }

            void UpdateRandomNode(UAsset asset, NormalExport randomNodeExport, List<int> exportIndices)
            {
                var weightsArray = (ArrayPropertyData)randomNodeExport["Weights"];
                var childNodesArray = (ArrayPropertyData)randomNodeExport["ChildNodes"];

                var newWeights = new PropertyData[exportIndices.Count];
                var newChildNodes = new PropertyData[exportIndices.Count];

                for (int i = 0; i < exportIndices.Count; i++)
                {
                    asset.AddNameReference(FString.FromString(i.ToString()));
                    FName elementName = FName.FromString(asset, i.ToString());

                    newWeights[i] = new FloatPropertyData(elementName)
                    {
                        Value = 1.0f
                    };

                    var pkgIdx = FPackageIndex.FromExport(exportIndices[i]);
                    newChildNodes[i] = new ObjectPropertyData(elementName)
                    {
                        Value = pkgIdx
                    };

                    if (!randomNodeExport.CreateBeforeSerializationDependencies.Any(d => d.Index == pkgIdx.Index))
                        randomNodeExport.CreateBeforeSerializationDependencies.Add(pkgIdx);
                    if (!randomNodeExport.SerializationBeforeCreateDependencies.Any(d => d.Index == pkgIdx.Index))
                        randomNodeExport.SerializationBeforeCreateDependencies.Add(pkgIdx);
                }

                weightsArray.Value = newWeights;
                childNodesArray.Value = newChildNodes;
            }
        }

        internal void CreateBMeleeImpact()
        {
            try
            {
                string meleeImpactPath = Path.Combine(_outputContentPath, "Weapons", "FORT_Melee", "Blueprints", "Impact");
                string meleeImpactName = $"B_Melee_Impact_Pickaxe_Athena_{_codename}";
                string uassetPath = Path.Combine(meleeImpactPath, $"{meleeImpactName}.uasset");

                AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", "BMeleeImpact.uasset", uassetPath, _fnVer, "weapon actor class");

                var asset = new UAsset(uassetPath, _ueVer.UassetApiEngineVer);
                var exportData = asset.Exports;
                exportData[AssetCreatorHelper.FindExportIndexByObjectName(exportData, "B_Athena_Pickaxe_Sythe1H_C")].ObjectName.Value.Value = 
                $"B_Melee_Impact_Pickaxe_Athena_{_codename}_C";
                exportData[AssetCreatorHelper.FindExportIndexByObjectName(exportData, "Default__B_Athena_Pickaxe_Sythe1H_C")].ObjectName.Value.Value = 
                $"Default__B_Melee_Impact_Pickaxe_Athena_{_codename}_C";

                var importData = asset.Imports;


                foreach(var scType in new string[] {"Impact", "Ready", "Swing" })
                {
                    AssetCreatorHelper.ReplaceImportObjectName(importData, $"/Game/Zyron/Pickaxes/Sounds/SC_{scType}", 
                    $"{_uePickaxesPackagePath}/{_codename}/Sounds/SC_Pickaxe_{scType}_{_codename}", $"{scType} sound cue path");
                    AssetCreatorHelper.ReplaceImportObjectName(importData, $"SC_{scType}",
                    $"SC_Pickaxe_{scType}_{_codename}", $"{scType} sound cue name");
                }

                if (_animationType == "Twohanded (Default)")
                {
                    AssetCreatorHelper.RemovePropertyInExportByPropertyName(exportData, "EquipAnimation");
                    AssetCreatorHelper.RemovePropertyInExportByPropertyName(exportData, "WeaponPawnAnimSet");
                }

                asset.Write(uassetPath);
                Log.Success($"Successfully edited {meleeImpactName}.uasset and {meleeImpactName}.uexp");
            }
            catch (Exception ex)
            {
                Log.Error($"An error occured while editing weapon actor class: {ex}");
            }
        }

        internal void CreateGabImpactCombo()
        {
            string gabPath = Path.Combine(_outputContentPath, "Athena", "Items", "Weapons", "Abilities");
            Directory.CreateDirectory(gabPath);
            string gabName = $"GAB_Melee_ImpactCombo_Athena_{_codename}";
            string uassetPath = Path.Combine(gabPath, $"{gabName}.uasset");

            AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", "GabImpactCombo.uasset", uassetPath, _fnVer, "primary fire ability");

            var asset = new UAsset(uassetPath, _ueVer.UassetApiEngineVer);
            var exportData = asset.Exports;
            exportData[AssetCreatorHelper.FindExportIndexByObjectName(exportData, "GAB_Melee_ImpactCombo_Athena_C")].ObjectName.Value.Value = 
            $"GAB_Melee_ImpactCombo_Athena_{_codename}_C";
            exportData[AssetCreatorHelper.FindExportIndexByObjectName(exportData, "Default__GAB_Melee_ImpactCombo_Athena_C")].ObjectName.Value.Value =
            $"Default__GAB_Melee_ImpactCombo_Athena_{_codename}_C";

            var importData = asset.Imports;

            if (_animationType == "Onehanded")
            {
            AssetCreatorHelper.ReplaceImportObjectName(importData, "PlayerMeleeCombo", _fnVer.UseCustomScytheAnims ?
            "Scythe1H_Combo_M" : "Sythe_Pickaxe_Harvesting_Combo_CMM_M", "equip animation name");
            AssetCreatorHelper.ReplaceImportObjectName(importData, "/Game/Animation/Game/MainPlayer/Montages/Melee/PlayerMeleeCombo", 
            _fnVer.UseCustomScytheAnims ? "/Game/Zyron/UFMT/PickaxeAnims/OneHanded/Swing/Scythe1H_Combo_M" : 
            "/Game/Animation/Game/MainPlayer/Combat/Melee/OneHanded/sythe/Sythe_Pickaxe_Harvesting_Combo_CMM_M", "equip animation path");
            }

            asset.Write(uassetPath);
            Log.Success($"Successfully edited {gabName}.uasset and {gabName}.uexp");
        }

        internal void CreateWid()
        {
            try
            {
                string weaponsPath = Path.Combine(_outputContentPath, "Athena", "Items", "Weapons");
                Directory.CreateDirectory(weaponsPath);
                string assetName = $"WID_Pickaxe_{_codename}";
                string uassetPath = Path.Combine(weaponsPath, $"{assetName}.uasset");

                AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", "Wid.uasset", uassetPath, _fnVer, "WID");

                var asset = new UAsset(uassetPath, _ueVer.UassetApiEngineVer);
                var exportData = asset.Exports;
                var importData = asset.Imports;
                exportData[AssetCreatorHelper.FindExportIndexByObjectName(exportData, "WID_Harvest_Pickaxe_AshtonBoardwalk")].ObjectName.Value.Value = assetName;

                string wacValue = $"/Game/Weapons/FORT_Melee/Blueprints/Impact/B_Melee_Impact_Pickaxe_Athena_{_codename}.B_Melee_Impact_Pickaxe_Athena_{_codename}_C";
                if (!_fnVer.UseCustomScytheAnims) wacValue = _animationType == "Onehanded" ?
                $"/Game/Weapons/FORT_Melee/Blueprints/Impact/B_Athena_Pickaxe_Sythe1H.B_Athena_Pickaxe_Sythe1H_C" :
                $"/Game/Weapons/FORT_Melee/Blueprints/B_Athena_Pickaxe_Generic.B_Athena_Pickaxe_Generic_C";

                AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "WeaponActorClass", wacValue);

                AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "PrimaryFireAbility",
                $"/Game/Athena/Items/Weapons/Abilities/GAB_Melee_ImpactCombo_Athena_{_codename}.GAB_Melee_ImpactCombo_Athena_{_codename}_C");

                AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "WeaponMeshOverride",
                $"{_uePickaxesPackagePath}/{_codename}/Meshes/SK_{_codename}.SK_{_codename}");

                AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "SmallPreviewImage",
                $"{_uePickaxesPackagePath}/{_codename}/Textures/{_smallIcon}.{_smallIcon}");

                AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "LargePreviewImage",
                $"{_uePickaxesPackagePath}/{_codename}/Textures/{_largeIcon}.{_largeIcon}");

                if (_fnVer.ChangeScInWid)
                {
                    foreach (KeyValuePair<string, string> scType in new Dictionary<string, string>
                    {
                        {"ImpactPhysicalSurfaceSoundsMap", "Impact"},
                        {"ReloadSoundsMap", "Ready"},
                        {"PrimaryFireSoundMap", "Swing"},
                    })
                    {
                        AssetCreatorHelper.ReplaceAllMapEntryValuesByName(exportData, scType.Key, 
                        $"{_uePickaxesPackagePath}/{_codename}/Sounds/SC_Pickaxe_{scType.Value}_{_codename}.SC_Pickaxe_{scType.Value}_{_codename}");
                    }
                }

                if (_series == "None") AssetCreatorHelper.RemovePropertyInExportByPropertyName(exportData, "Series");
                else
                {
                    string seriesCodename = AssetCreatorHelper.SeriesCodenames.GetValueOrDefault(_series) ?? _series;
                    AssetCreatorHelper.ReplaceImportObjectName(importData, "MarvelSeries", seriesCodename, "series codename name");

                    AssetCreatorHelper.ReplaceImportObjectName(importData, "/Game/Athena/Items/Cosmetics/Series/MarvelSeries",
                    $"/Game/Athena/Items/Cosmetics/Series/{seriesCodename}", "series codename path");
                }

                //Removes the rarity property since no rarity is equal to uncommon in Fn
                if (_rarity == "Uncommon") AssetCreatorHelper.RemovePropertyInExportByPropertyName(exportData, "Rarity"); 

                else if (_rarity == "Unattainable (Impossible T7)") AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "Rarity", 
                "EFortRarity::Unattainable");

                else AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "Rarity", $"EFortRarity::{_rarity}");

                if ((_fnVer.Name == "8.51" || _fnVer.Name == "9.10" || _fnVer.Name == "9.41") && _rarity != "Uncommon")
                {
                    AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "Rarity", 
                    $"EFortRarity::{AssetCreatorHelper.RarityCodenames.GetValueOrDefault(_rarity)}");
                }

                asset.Write(uassetPath);
                Log.Success($"Successfully edited {assetName}.uasset and {assetName}.uexp");
            }
            catch (Exception ex)
            {
                Log.Error($"An error occured while editing WID_Pickaxe_{_codename}.uasset {ex}");
            }
        }

        internal void CreatePid()
        {
            try
            {
                string pidPath = Path.Combine(_outputContentPath, "Athena", "Items", "Cosmetics", "Pickaxes");
                string uassetPath = Path.Combine(pidPath, $"{_pid}.uasset");
                AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", "Pid.uasset", uassetPath, _fnVer, "Pid");

                var asset = new UAsset(uassetPath, _ueVer.UassetApiEngineVer);
                var importData = asset.Imports;
                var exportData = asset.Exports;

                AssetCreatorHelper.ReplaceImportObjectName(importData, "WID_Harvest_Pickaxe_AshtonBoardwalk", $"WID_Pickaxe_{_codename}", "Wid name");
                AssetCreatorHelper.ReplaceImportObjectName(importData, "/Game/Athena/Items/Weapons/WID_Harvest_Pickaxe_AshtonBoardwalk",
                $"/Game/Athena/Items/Weapons/WID_Pickaxe_{_codename}", "Wid path");

                exportData[AssetCreatorHelper.FindExportIndexByObjectName(exportData, "Pickaxe_ID_202_AshtonBoardwalk")].ObjectName.Value.Value = _pid;

                if (_series == "None") AssetCreatorHelper.RemovePropertyInExportByPropertyName(exportData, "Series");
                else
                {
                    string seriesCodename = AssetCreatorHelper.SeriesCodenames.GetValueOrDefault(_series) ?? _series;
                    AssetCreatorHelper.ReplaceImportObjectName(importData, "MarvelSeries", seriesCodename, "series codename name");

                    AssetCreatorHelper.ReplaceImportObjectName(importData, "/Game/Athena/Items/Cosmetics/Series/MarvelSeries",
                    $"/Game/Athena/Items/Cosmetics/Series/{seriesCodename}", "series codename path");
                }

                //Removes the rarity property since no rarity is equal to uncommon in Fn
                if (_rarity == "Uncommon") AssetCreatorHelper.RemovePropertyInExportByPropertyName(exportData, "Rarity");

                else if (_rarity == "Unattainable (Impossible T7)") AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "Rarity",
                "EFortRarity::Unattainable");

                else AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "Rarity", $"EFortRarity::{_rarity}");

                if ((_fnVer.Name == "8.51" || _fnVer.Name == "9.10" || _fnVer.Name == "9.41") && _rarity != "Uncommon")
                {
                    AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "Rarity",
                    $"EFortRarity::{AssetCreatorHelper.RarityCodenames.GetValueOrDefault(_rarity)}");
                }

                AssetCreatorHelper.RemovePropertyInExportByPropertyName(exportData, "GameplayTags");

                AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "DisplayName", _name);
                AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "Description", _description);

                asset.Write(uassetPath);
                Log.Success($"Successfully edited {_pid}.uasset");
            }
            catch (Exception ex)
            {
                Log.Error($"An error occured while editing {_pid}.uasset {ex}");
            }
        }

        internal void CreateRequiredAssets()
        {
            CopyFilesFromUe();
            CreateMaterials();
            CreateImpactSoundCue();
            CreateReadyAndSwingSoundCues();
            if (_fnVer.UseCustomScytheAnims) CreateBMeleeImpact();
            CreateGabImpactCombo();
            CreateWid();
            CreatePid();
        }
    }
}
