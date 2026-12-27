using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UFMT.Core;
using UFMT.FnAssetsLogic;
using UFMT.UI;

namespace UFMT.Blender
{
    internal static class BlenderPreviewRenderer
    {
        private static string MaleLobbyAnimPath = Path.Combine
        (AppDomain.CurrentDomain.BaseDirectory, "Assets", "LobbyAnimations", "Male_Commando_Idle_01.psa");
        
        private static string FemaleLobbyAnimPath = Path.Combine
        (AppDomain.CurrentDomain.BaseDirectory, "Assets", "LobbyAnimations", "Female_Commando_Idle_01.psa");

        internal static Task<bool> StartAsync()
        {
            return BlenderPreviewWorker.StartAsync(App.Settings.BlenderPath);
        }

        internal static void Stop()
        {
            BlenderPreviewWorker.Stop();
        }

        internal static async Task<bool> RenderSkinPreviewImage(List<CharacterPart> characterParts, string gender, string lobbyAnimationFolderPath, string lobbyAnimationPsa, 
        ObservableCollection<Material> materials, string skinPath, string codename, string texturesPath, string fnVersion)
        {
            try
            {
                var stopwatch = System.Diagnostics.Stopwatch.StartNew();
                string[] pskPaths = characterParts.Select(cp => cp.PskPath).ToArray();

                List<string> texturePaths = new();
                List<bool> swizzleMaterials = new();
                List<string> materialNames = new();
                string lobbyAnimPath = gender == "Male" ? MaleLobbyAnimPath : FemaleLobbyAnimPath;
                lobbyAnimPath = lobbyAnimationPsa == string.Empty ? lobbyAnimPath :
                Path.Combine(lobbyAnimationFolderPath, $"{lobbyAnimationPsa}.psa");
                foreach (Material mat in materials)
                {
                    materialNames.Add(mat.Name);
                    texturePaths.Add(Path.Combine(texturesPath, $"{mat.SelectedDiffuse}.png"));
                    texturePaths.Add(Path.Combine(texturesPath, $"{mat.SelectedMask}.png"));
                    texturePaths.Add(Path.Combine(texturesPath, $"{mat.SelectedNormal}.png"));
                    texturePaths.Add(Path.Combine(texturesPath, $"{mat.SelectedSpecular}.png"));
                    swizzleMaterials.Add(mat.Swizzle);
                }

                var exportData = new BlenderExportData
                {
                    Psks = pskPaths,
                    Materials = materialNames,
                    Textures = texturePaths,
                    Swizzle = swizzleMaterials,
                    RenderPath = Path.Combine(skinPath, "Source", $"{codename}.png"),
                    LobbyAnimPath = lobbyAnimPath,
                    HeadPsk = characterParts.FirstOrDefault(cp => cp.Type == "Head")?.PskPath
                };

                string jsonString = System.Text.Json.JsonSerializer.Serialize(exportData, AppJsonContext.Default.BlenderExportData);

                // Base64 to prevent spaces or quotes 
                var plainTextBytes = Encoding.UTF8.GetBytes(jsonString);
                string base64Json = Convert.ToBase64String(plainTextBytes);

                string chapter = fnVersion == "8.51" || fnVersion == "9.10" || fnVersion == "9.41"
                    ? "Ch1" : "Ch2";

                if (string.IsNullOrWhiteSpace(App.Settings.BlenderPath))
                {
                    Log.Error("Failed to render skin preview: Blender path is not configured.");
                    return false;
                }

                if (!File.Exists(App.Settings.BlenderPath))
                {
                    Log.Error("Cannot render skin preview: Invalid Blender executable path.");
                    return false;
                }

                Console.WriteLine("Rendering the preview...");
                if (!await BlenderPreviewWorker.RenderAsync(
                    App.Settings.BlenderPath, chapter, base64Json, exportData.RenderPath))
                    return false;

                Log.Success($"Took {stopwatch.Elapsed.TotalSeconds:F2}s to render a preview!");
                return true;
            }
            catch (Exception ex)
            {
                Log.Error($"An error occured while trying to render a preview: {ex.Message}");
                return false;
            }
        }
    }
}
