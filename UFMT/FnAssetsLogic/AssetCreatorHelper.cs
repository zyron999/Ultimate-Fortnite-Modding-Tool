using ABI.Windows.ApplicationModel.Activation;
using System;
using System.Collections.Generic;
using System.IO;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UFMT.Core;

namespace UFMT.FnAssetsLogic
{
    internal static class AssetCreatorHelper
    {
        internal static readonly Dictionary<string, string> SeriesCodenames = new(){ {"Dark Series", "CUBESeries"}, { "Star Wars Series", "ColumbusSeries" },
        {"Icon Series", "CreatorCollabSeries"}, {"DC Series", "DCUSeries"}, {"Frozen Series", "FrozenSeries" }, {"Lava Series", "LavaSeries"},
        {"Marvel Series", "MarvelSeries"}, {"Shadow Series", "ShadowSeries"},  {"Slurp Series", "SlurpSeries"},
        {"Test Series", "FakeToken_FDS_Series"}, {"Anual Pass Series", "2020AnnualPassSeries"}};

        internal static readonly Dictionary<string, string> RarityCodenames = new()
        {
            { "Common", "Handmade" },
            { "Rare", "Sturdy" },
            { "Epic", "Quality" },
            { "Legendary", "Fine" },
            { "Mythic", "Elegant" },
            { "Transcendent", "Masterwork" },
            { "Unattainable (Impossible T7)", "Epic" }
        };

        internal static void CreateTemplateFile(string resourceTemplateFolderPath, string uassetTemplateName, string uassetTargetPath, FnVersion fnVer, 
        string templateAssetType, bool createUexp=true)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(uassetTargetPath));

            byte[] uassetTemplateData = TemplateLoader.GetEmbeddedFile(fnVer.Name, resourceTemplateFolderPath, uassetTemplateName);
            if (uassetTemplateData == null) throw new FileNotFoundException($"{uassetTemplateName}.uasset was not found");
            File.WriteAllBytes(uassetTargetPath, uassetTemplateData);

            if (createUexp)
            {
                string uexpTargetPath = Path.ChangeExtension(uassetTargetPath, ".uexp");
                string uexpTemplateName = Path.ChangeExtension(uassetTemplateName, ".uexp");
                byte[] uexpTemplateData = TemplateLoader.GetEmbeddedFile(fnVer.Name, resourceTemplateFolderPath, uexpTemplateName);
                if (uexpTemplateData == null) throw new FileNotFoundException($"{uassetTemplateName}.uexp was not found");
                File.WriteAllBytes(uexpTargetPath, uexpTemplateData);
            }
            Log.Success($"Created {templateAssetType} {Path.GetFileNameWithoutExtension(uassetTargetPath)}");
            Console.WriteLine($"Editing {Path.GetFileNameWithoutExtension(uassetTargetPath)}");
        }

        internal static void ReplaceImportObjectName(List<Import> importData, string targetName, string replaceName, string propertyChangedType)
        {
            foreach (Import import in importData)
            {
                if (import.ObjectName.Value.Value == targetName)
                {
                    import.ObjectName.Value.Value = replaceName;
                    Console.WriteLine($"Changed {propertyChangedType} to {replaceName}");
                    return;
                }
            }

            Log.Error($"Could not find '{targetName}' in import data!");
        }

        internal static int FindExportIndexByObjectName(List<Export> exportData, string targetName)
        {
            for (int i = 0; i < exportData.Count; i++)
            {
                var export = exportData[i];
                if (export.ObjectName.Value.Value == targetName) 
                {
                    Log.Success($"Found {targetName} at index {i}");
                    return i;
                }
            }

            Log.Error($"Could not find an export with object name {targetName}");
            throw new KeyNotFoundException(
                $"Could not find an export with object name {targetName}");
        }

        internal static void RemovePropertyInExportByPropertyName(List<Export> exportData, string targetName)
        {
            foreach (Export export in exportData)
            {
                if (export is not NormalExport) continue;
                var exportProperties = ((NormalExport)export).Data;

                for (int i = 0; i < exportProperties.Count; i++)
                {
                    var property = exportProperties[i];
                    if (property.Name.Value.Value == targetName) 
                    {
                        exportProperties.RemoveAt(i);
                        Console.WriteLine($"Removed property {targetName} from {export.ObjectName.Value.Value}");
                        return;
                    } 
                }
            }

            Log.Error($"Could not find property {targetName} in export data!");
        }

        /// <summary>
        /// Finds the first property by its name across all normal exports
        /// and replaces its value. Supports SoftObject, Enum and Text properties.
        /// </summary>
        internal static void ReplaceExportPropertyValueByName(List<Export> exportData, string propertyName, string replaceValue)
        {
            PropertyData property = FindExportPropertyByName(exportData, propertyName);
            if (property == null) return;

            if (property is SoftObjectPropertyData sProperty) sProperty.Value.AssetPath.AssetName.Value.Value = replaceValue;
            else if (property is EnumPropertyData eProperty) eProperty.Value.Value.Value = replaceValue;
            else if (property is TextPropertyData tProperty) 
            {
                tProperty.CultureInvariantString.Value = replaceValue;

                //Generates a new key for the display name since multiple display names can't use the same key
                string guid = Guid.NewGuid().ToString("N").ToUpper(); 
                tProperty.Value.Value = guid;
            } 
            else
            {
                Log.Error($"{property} is not a SoftObject, Enum or Text property data!");
                return;
            }
            Console.WriteLine($"Replaced property {propertyName} with {replaceValue}");
        }

        /// <summary>
        /// Finds the first map entry property by its name across all normal exports
        /// and replaces all map entry's values. Map entry values' property data must be SoftObject.
        /// </summary>
        internal static void ReplaceAllMapEntryValuesByName(List<Export> exportData, string propertyName, string replaceValue)
        {
            PropertyData property = FindExportPropertyByName(exportData, propertyName);
            if (property == null) return;
            if (property is not MapPropertyData mapProperty)
            {
                Log.Error($"{propertyName} is not a Map Property!");
                return;
            }

            foreach (var entry in mapProperty.Value)
            {
                ((SoftObjectPropertyData)entry.Value).Value.AssetPath.AssetName.Value.Value = replaceValue;
            }
            Console.WriteLine($"Replaced all map entry values in {propertyName} with {replaceValue}");
        }

        private static PropertyData FindExportPropertyByName(List<Export> exportData, string propertyName)
        {
            foreach (Export export in exportData)
            {
                if (export is not NormalExport normalExport) continue;

                foreach (var property in normalExport.Data)
                {
                    if (property.Name.Value.Value == propertyName)
                    {
                        return property;
                    }
                }
            }

            Log.Error($"Could not find property {propertyName} in export data!");
            return null;
        }
    }
}
