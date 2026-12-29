using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UFMT.Core;
using UFMT.UI;
using UFMT.UnrealEngine;

namespace UFMT.FnAssetsLogic
{
    internal class EmoteAssetCreator
    {
        private readonly string _codename;
        private readonly string _rarity;
        private readonly string _series;
        private readonly string _name;
        private readonly string _description;
        private readonly string _eid;
        private readonly string _outputContentPath;
        private readonly string _outputEmoteContentPath;
        private readonly string _cookedEmoteDirectory;
        private readonly string _ueEmotesPackagePath;
        private readonly FnVersion _fnVer;
        private readonly UeVersion _ueVer;
        private readonly string _maleAnimationName;
        private readonly string _femaleAnimationName;
        private readonly float _maleAnimationLength;
        private readonly float _femaleAnimationLength;
        private readonly string _maleAnimationJson;
        private readonly string _femaleAnimationJson;
        private readonly float _loopSectionStart;
        private readonly bool _useIntro;
        private readonly float _loopSoundStartTime;

        private const string TemplateLoopSoundPath =
            "/Game/Zyron/Emotes/Kelplinen_Calcium/Sound/Emote_KelpLinen_Calcium_Music_Loop.Emote_KelpLinen_Calcium_Music_Loop";
        private const string TemplateIntroSoundPath =
            "/Game/Zyron/Emotes/Kelplinen_Calcium/Sound/Emote_KelpLinen_Calcium_Music_Intro.Emote_KelpLinen_Calcium_Music_Intro";

        internal EmoteAssetCreator(
            string codename,
            string rarity,
            string series,
            string name,
            string description,
            string eid,
            string outputFnGamePath,
            string outputEmoteContentPath,
            string cookedEmoteDirectory,
            string ueEmotesPackagePath,
            FnVersion fnVer,
            UeVersion ueVer,
            string maleAnimationName,
            string femaleAnimationName,
            float maleAnimationLength,
            float femaleAnimationLength,
            string maleAnimationJson,
            string femaleAnimationJson,
            float loopSectionStart,
            bool useIntro,
            float loopSoundStartTime)
        {
            _codename = codename;
            _rarity = rarity;
            _series = series;
            _name = name;
            _description = description;
            _eid = eid;
            _outputContentPath = Path.Combine(outputFnGamePath, "Content");
            _outputEmoteContentPath = outputEmoteContentPath;
            _cookedEmoteDirectory = cookedEmoteDirectory;
            _ueEmotesPackagePath = ueEmotesPackagePath;
            _fnVer = fnVer;
            _ueVer = ueVer;
            _maleAnimationName = maleAnimationName;
            _femaleAnimationName = femaleAnimationName;
            _maleAnimationLength = maleAnimationLength;
            _femaleAnimationLength = femaleAnimationLength;
            _maleAnimationJson = maleAnimationJson;
            _femaleAnimationJson = femaleAnimationJson;
            _loopSectionStart = loopSectionStart;
            _useIntro = useIntro;
            _loopSoundStartTime = loopSoundStartTime;
        }

        private void CopyFilesFromUe()
        {
            Directory.CreateDirectory(_outputEmoteContentPath);
            foreach (DirectoryInfo subFolder in new DirectoryInfo(_cookedEmoteDirectory).GetDirectories("*", SearchOption.AllDirectories))
            {
                string targetSubDir = Path.Combine(_outputEmoteContentPath,
                    Path.GetRelativePath(_cookedEmoteDirectory, subFolder.FullName));
                Directory.CreateDirectory(targetSubDir);

                foreach (FileInfo file in subFolder.GetFiles())
                {
                    file.CopyTo(Path.Combine(targetSubDir, file.Name), true);
                }
            }

            Log.Success($"Copied files from {_cookedEmoteDirectory} to {_outputEmoteContentPath}");
        }

        private void CreateAnimationMontage(string animationName, float animationLength, string animationJson)
        {
            string montageName = $"{animationName}_M";
            string uassetPath = Path.Combine(_outputEmoteContentPath, "Animations", $"{montageName}.uasset");
            AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", "EmoteMontage.uasset", uassetPath, _fnVer, "animation montage");

            var asset = new UAsset(uassetPath, _ueVer.UassetApiEngineVer);
            var export0 = (NormalExport)asset.Exports[0];
            export0.ObjectName.Value.Value = montageName;

            var sequenceLength = (FloatPropertyData)export0["SequenceLength"];
            sequenceLength.Value = animationLength;

            var compositeSections = (ArrayPropertyData)export0["CompositeSections"];
            var defaultCompositeSection = (StructPropertyData)compositeSections.Value[0];
            var loopCompositeSection = (StructPropertyData)compositeSections.Value[1];
            ((FloatPropertyData)defaultCompositeSection["SegmentLength"]).Value = animationLength;
            ((FloatPropertyData)loopCompositeSection["SegmentLength"]).Value = animationLength;
            ((FloatPropertyData)loopCompositeSection["LinkValue"]).Value = _loopSectionStart;

            var slotAnimTracks = (ArrayPropertyData)export0["SlotAnimTracks"];
            var slotAnimTracks2 = (StructPropertyData)slotAnimTracks.Value[0];
            var animTrack = (StructPropertyData)slotAnimTracks2.Value[1];
            var animSegments = (ArrayPropertyData)animTrack.Value[0];
            var animSegments2 = (StructPropertyData)animSegments.Value[0];
            ((FloatPropertyData)animSegments2["AnimEndTime"]).Value = animationLength;

            var notifies = (ArrayPropertyData)export0["Notifies"];
            UpdateNotify((StructPropertyData)notifies.Value[0], animationLength); // Emote sound
            UpdateNotify((StructPropertyData)notifies.Value[1], animationLength); // Holster weapon

            var rawCurveData = (StructPropertyData)export0["RawCurveData"];
            var floatCurves = (ArrayPropertyData)rawCurveData.Value[0];
            if (animationJson == string.Empty)
            {
                // Remove DisableFaceOverride if no facial animation JSON was provided
                var curveList = floatCurves.Value.ToList();
                curveList.RemoveAt(2);
                floatCurves.Value = curveList.ToArray();
            }

            // These import indexes are consistent across all fn builds supported by UFMT
            var importData = asset.Imports;
            importData[2].ObjectName.Value.Value = animationName;
            importData[9].ObjectName.Value.Value = $"{_ueEmotesPackagePath}/{_codename}/Animations/{animationName}";
            importData[10].ObjectName.Value.Value = $"{_ueEmotesPackagePath}/{_codename}/Sound/SC_EmoteMusic3P_{_codename}";
            importData[11].ObjectName.Value.Value = $"{_ueEmotesPackagePath}/{_codename}/Sound/SC_EmoteMusic_{_codename}";
            importData[15].ObjectName.Value.Value = $"SC_EmoteMusic3P_{_codename}";
            importData[16].ObjectName.Value.Value = $"SC_EmoteMusic_{_codename}";

            asset.Write(uassetPath);
            Log.Success($"Successfully edited {montageName}.uasset and {montageName}.uexp");

            static void UpdateNotify(StructPropertyData notify, float animationLength)
            {
                ((FloatPropertyData)notify["Duration"]).Value = animationLength;
                ((FloatPropertyData)notify["SegmentLength"]).Value = animationLength;

                var endLink = (StructPropertyData)notify["EndLink"];
                ((FloatPropertyData)endLink["SegmentLength"]).Value = animationLength;
                ((FloatPropertyData)endLink["LinkValue"]).Value = animationLength;
            }
        }

        private void CreateSoundCues()
        {
            string soundsPath = Path.Combine(_outputEmoteContentPath, "Sound");
            string soundCueUassetPath = Path.Combine(soundsPath, $"SC_EmoteMusic_{_codename}.uasset");
            string soundCue3PUassetPath = Path.Combine(soundsPath, $"SC_EmoteMusic3P_{_codename}.uasset");
            string templateSuffix = _useIntro ? "Intro.uasset" : ".uasset";

            AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", $"EmoteSoundCue{templateSuffix}",
                soundCueUassetPath, _fnVer, "sound cue");
            AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", $"EmoteSoundCue3P{templateSuffix}",
                soundCue3PUassetPath, _fnVer, "third-person sound cue");

            _ = new UAsset(Path.Combine(soundsPath, $"{_codename}_Sound_Loop.uasset"), _ueVer.UassetApiEngineVer);

            EditSoundCue(soundCueUassetPath, false);
            EditSoundCue(soundCue3PUassetPath, true);
        }

        private void EditSoundCue(string uassetPath, bool thirdPerson)
        {
            var asset = new UAsset(uassetPath, _ueVer.UassetApiEngineVer);
            var exportData = asset.Exports;
            var importData = asset.Imports;
            string assetName = Path.GetFileNameWithoutExtension(uassetPath);
            exportData[0].ObjectName.Value.Value = assetName;

            var loopSoundWaveAssetPtr = _useIntro
                ? FindSoundWaveAssetPtr(exportData, TemplateLoopSoundPath)
                : (SoftObjectPropertyData)((NormalExport)exportData[1])["SoundWaveAssetPtr"];

            var introSoundWaveAssetPtr = _useIntro
                ? FindSoundWaveAssetPtr(exportData, TemplateIntroSoundPath)
                : null;

            string loopSoundAssetName = $"{_codename}_Sound_Loop";
            string loopSoundPath = $"{_ueEmotesPackagePath}/{_codename}/Sound/{loopSoundAssetName}";
            loopSoundWaveAssetPtr.Value.AssetPath.AssetName.Value.Value = $"{loopSoundPath}.{loopSoundAssetName}";

            // Fixed import indexes for all fn versions supported by UFMT
            int loopPathIndex = thirdPerson ? (_useIntro ? 8 : 5) : (_useIntro ? 7 : 4);
            int loopNameIndex = thirdPerson ? (_useIntro ? 18 : 12) : (_useIntro ? 16 : 10);
            importData[loopPathIndex].ObjectName.Value.Value = loopSoundPath;
            importData[loopNameIndex].ObjectName.Value.Value = loopSoundAssetName;

            if (_useIntro)
            {
                string introSoundAssetName = $"{_codename}_Sound_Intro";
                string introSoundPath = $"{_ueEmotesPackagePath}/{_codename}/Sound/{introSoundAssetName}";
                introSoundWaveAssetPtr.Value.AssetPath.AssetName.Value.Value = $"{introSoundPath}.{introSoundAssetName}";

                var delayExport = (NormalExport)exportData[1];
                ((FloatPropertyData)delayExport["DelayMin"]).Value = _loopSoundStartTime;
                ((FloatPropertyData)delayExport["DelayMax"]).Value = _loopSoundStartTime;

                int introPathIndex = thirdPerson ? 7 : 6;
                int introNameIndex = thirdPerson ? 17 : 15;
                importData[introPathIndex].ObjectName.Value.Value = introSoundPath;
                importData[introNameIndex].ObjectName.Value.Value = introSoundAssetName;
            }

            asset.Write(uassetPath);
            Log.Success($"Successfully edited {assetName}.uasset and {assetName}.uexp");
        }

        private static SoftObjectPropertyData FindSoundWaveAssetPtr(List<Export> exportData, string originalPath)
        {
            var matchingProperties = exportData.OfType<NormalExport>()
                .SelectMany(export => export.Data)
                .OfType<SoftObjectPropertyData>()
                .Where(property => property.Name.Value.Value == "SoundWaveAssetPtr" &&
                    property.Value.AssetPath.AssetName.Value.Value == originalPath)
                .ToList();

            if (matchingProperties.Count != 1)
            {
                throw new InvalidDataException(
                    $"Expected one SoundWaveAssetPtr with value '{originalPath}', found {matchingProperties.Count}.");
            }

            return matchingProperties[0];
        }

        private void CreateEid()
        {
            string uassetPath = Path.Combine(_outputContentPath, "Athena", "Items", "Cosmetics", "Dances", $"{_eid}.uasset");
            AssetCreatorHelper.CreateTemplateFile("CookedUeAssets", "Eid.uasset", uassetPath, _fnVer, "EID");

            var asset = new UAsset(uassetPath, _ueVer.UassetApiEngineVer);
            var exportData = asset.Exports;
            var importData = asset.Imports;
            exportData[0].ObjectName.Value.Value = _eid;

            AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "Animation",
                $"{_ueEmotesPackagePath}/{_codename}/Animations/Emote_{_codename}_CMM_M.Emote_{_codename}_CMM_M");
            AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "AnimationFemaleOverride",
                $"{_ueEmotesPackagePath}/{_codename}/Animations/Emote_{_codename}_CMF_M.Emote_{_codename}_CMF_M");

            AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "SmallPreviewImage",
                $"{_ueEmotesPackagePath}/{_codename}/UI/T-Icon-Emotes-E-{_codename}.T-Icon-Emotes-E-{_codename}");
            AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "LargePreviewImage",
                $"{_ueEmotesPackagePath}/{_codename}/UI/T-Icon-Emotes-E-{_codename}-L.T-Icon-Emotes-E-{_codename}-L");

            AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "DisplayName", _name);
            AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "Description", _description);

            if (_series == "None")
                AssetCreatorHelper.RemovePropertyInExportByPropertyName(exportData, "Series");
            else
            {
                string seriesCodename = AssetCreatorHelper.SeriesCodenames.GetValueOrDefault(_series) ?? _series;
                importData[2].ObjectName.Value.Value = seriesCodename;
                importData[3].ObjectName.Value.Value = $"/Game/Athena/Items/Cosmetics/Series/{seriesCodename}";
                Console.WriteLine($"Changed the Series in {_eid} to {_series}");
            }

            AssetCreatorHelper.RemovePropertyInExportByPropertyName(exportData, "GameplayTags");

            if (_rarity == "Uncommon")
                AssetCreatorHelper.RemovePropertyInExportByPropertyName(exportData, "Rarity");
            else
            {
                string rarityCodename = _rarity == "Unattainable (Impossible T7)" ? "Unattainable" : _rarity;

                if (_fnVer.Name == "8.51" || _fnVer.Name == "9.10" || _fnVer.Name == "9.41")
                {
                    rarityCodename = AssetCreatorHelper.RarityCodenames.GetValueOrDefault(_rarity)
                        ?? throw new InvalidDataException($"Unsupported rarity '{_rarity}' for FN version {_fnVer.Name}.");
                }

                AssetCreatorHelper.ReplaceExportPropertyValueByName(exportData, "Rarity", $"EFortRarity::{rarityCodename}");
            }

            asset.Write(uassetPath);
            Log.Success($"Successfully edited {_eid}.uasset and {_eid}.uexp");
        }

        internal bool CreateRequiredAssets()
        {
            try
            {
                CopyFilesFromUe();
                CreateAnimationMontage(_maleAnimationName, _maleAnimationLength, _maleAnimationJson);
                CreateAnimationMontage(_femaleAnimationName, _femaleAnimationLength, _femaleAnimationJson);
                CreateSoundCues();
                CreateEid();
                return true;
            }
            catch (Exception ex)
            {
                Log.Error($"An error occurred while creating emote assets: {ex}");
                return false;
            }
        }
    }
}
