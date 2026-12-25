
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace UFMT.UnrealEngine
{
    internal class UnrealExportPickaxeData
    {
        public string FbxPath { get; set; }
        public List<string> SoundWavPaths { get; set; }
        public string[] DiffuseTexturePaths { get; set; }
        public string[] MaskTexturePaths { get; set; }
        public string[] NormalTexturePaths { get; set; }
        public string[] SpecularTexturePaths { get; set; }
        public string[] IconTexturePaths { get; set; }
        public string[] PhysicsJsonPaths { get; set; }
        public string[] MaterialNames { get; set; }
        public string Codename { get; set; }
        public string PID { get; set; } = string.Empty;
        public string UePickaxesPackagePath { get; set; }
        // Only set when a Mesh-Style variant is exported, so the import data without variant meshes stays unchanged.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string> VariantMeshFbxPaths { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string> VariantMeshNames { get; set; }
    }
}
