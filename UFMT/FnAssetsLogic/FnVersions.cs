#pragma warning disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Tasks;
using UFMT;
using UFMT.FnAssets;

namespace UFMT.FnAssets
{
    public record class FnVersion
    {
        public bool ManuallySwizzleMaterials = false;
        public int DiffusePathIndex = 4;
        public int DiffuseNameIndex = 9;
        public int HidNameIndex = 2;
        public int HidPathIndex = 4;
        public int IntroSoundWaveAssetPtrIndex = 4;
        public int LoopingSoundWaveAssetPtrIndex = 3;
        public int GabImpactComboMontageInfoIndexName = 0;
        public int GabImpactComboMontageInfoIndexPath = 20;
        public int WidSeriesIndex = 33;
        public int WidRarityIndex = 23;
        public int BMeleeImpactScImpactPathIndex = 17;
        public int BMeleeImpactScImpactNameIndex = 36;
        public int BMeleeImpactAnimSetIndex = 8;
        public bool ChangeScInWid = false;
        public string Name;
        public bool UseCustomScytheAnims = true;
        public int GabImpactComboExportIndex = 2;
        // Walking Emote flag of the emote item definition (EID). Class and field names come from the Fortnite 9.10
        // UE project (FNGameProj ++Fortnite+Release-9.10, AthenaDanceItemDefinition.h: UAthenaDanceItemDefinition::bMovingEmote).
        // A Fortnite version without the walking flag can set WalkingEmotePropertyName to null to skip it with a log warning.
        public string WalkingEmoteClassName = "AthenaDanceItemDefinition";
        public string WalkingEmotePropertyName = "bMovingEmote";
    };

    public class FnVersionsData
    {
        public static FnVersion v14_30 = new FnVersion()
        {
            DiffusePathIndex = 5,
            DiffuseNameIndex = 18,
            IntroSoundWaveAssetPtrIndex = 3,
            LoopingSoundWaveAssetPtrIndex = 4,
            UseCustomScytheAnims = false,
            GabImpactComboExportIndex = 1,
            GabImpactComboMontageInfoIndexPath = 22,
            WidSeriesIndex = 39,
            WidRarityIndex = 29,
            ChangeScInWid = true,
            Name = "14.30",
        };
        public static FnVersion v13_40 = new FnVersion()
        {
            ManuallySwizzleMaterials = true,
            DiffusePathIndex = 37,
            DiffuseNameIndex = 160,
            IntroSoundWaveAssetPtrIndex = 3,
            LoopingSoundWaveAssetPtrIndex = 4,
            GabImpactComboExportIndex = 1,
            GabImpactComboMontageInfoIndexPath = 22,
            BMeleeImpactScImpactPathIndex = 18,
            BMeleeImpactScImpactNameIndex = 32,
            WidSeriesIndex = 39,
            WidRarityIndex = 29,
            ChangeScInWid = true,
            BMeleeImpactAnimSetIndex = 9,
            Name = "13.40"
        };
        public static FnVersion v8_51 = new()
        {
            ManuallySwizzleMaterials = true,
            Name = "8.51"
        };

        public static FnVersion v9_10 = new()
        {
            ManuallySwizzleMaterials = true,
            Name = "9.10"
        };

        public static FnVersion v9_41 = new()
        {
            ManuallySwizzleMaterials = false,
            IntroSoundWaveAssetPtrIndex = 3,
            LoopingSoundWaveAssetPtrIndex = 4,
            Name = "9.41",
            GabImpactComboMontageInfoIndexPath = 26
        };
        public static FnVersion v12_41 = new()
        {
            ManuallySwizzleMaterials = true,
            Name = "12.41",
            WidSeriesIndex = 41,
            WidRarityIndex = 31,
            GabImpactComboMontageInfoIndexPath = 22,
            BMeleeImpactScImpactPathIndex = 20,
            BMeleeImpactScImpactNameIndex = 40,
            GabImpactComboExportIndex = 1,
            BMeleeImpactAnimSetIndex = 3,
            ChangeScInWid = true
        };

        public static Dictionary<string, FnVersion> FnVersions = new() { {"14.30", v14_30 }, { "13.40", v13_40 }, { "8.51", v8_51 }, { "9.10", v9_10 },
        { "9.41", v9_41 }, { "12.41", v12_41 } };
    }
}
