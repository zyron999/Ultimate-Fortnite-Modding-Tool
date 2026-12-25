#pragma warning disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Tasks;
using UFMT;
using UFMT.FnAssetsLogic;

namespace UFMT.FnAssetsLogic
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
        public bool ChangeScInWid = false;
        public string Name;
        public bool UseCustomScytheAnims = true;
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
        };
        public static FnVersion v12_41 = new()
        {
            ManuallySwizzleMaterials = true,
            Name = "12.41",
            ChangeScInWid = true
        };

        public static Dictionary<string, FnVersion> FnVersions = new() { {"14.30", v14_30 }, { "13.40", v13_40 }, { "8.51", v8_51 }, { "9.10", v9_10 },
        { "9.41", v9_41 }, { "12.41", v12_41 } };
    }
}
