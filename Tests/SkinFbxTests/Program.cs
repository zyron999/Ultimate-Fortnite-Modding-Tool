using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using UFMT.FnAssets;
using UFMT.UI;

class Program
{
    static int total = 0, failed = 0;

    static void Check(string name, bool cond)
    {
        total++;
        if (!cond) { failed++; Console.WriteLine("FAIL: " + name); }
    }

    static readonly string[] SkinPartTypes = { "Faceacc", "Head", "Body", "Hat", "Charm" };
    const string Codename = "CID_A_216_Athena_Commando_M_SunrisePalace_BBQY0";

    static string NewDir(string root, string name)
    {
        string dir = Path.Combine(root, name);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        return dir;
    }

    static void Touch(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4 });
    }

    static List<VariantBaseMaterial> Mats() => new()
    {
        new VariantBaseMaterial { Name = "MI_Base", Diffuse = "T_D", Mask = "T_M", Normal = "T_N", Specular = "T_S" }
    };

    static CosmeticVariant MeshStyle(string name, string meshKey) => new() { Name = name, StyleType = CosmeticVariant.StyleTypeMesh, Mesh = meshKey };

    static CosmeticVariant MaterialStyle(string name) => new()
    {
        Name = name,
        StyleType = CosmeticVariant.StyleTypeMaterial,
        Materials = new ObservableCollection<VariantMaterial> { new() { Name = "MI_Base", SelectedDiffuse = "T_D1" } }
    };

    static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "ufmt_skin_fbx_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            ExactFileWins(root);
            SingleSplitFile(root);
            MultipleSplitFiles(root);
            SplitFilesSortNumerically(root);
            OnlyMatchingSplitFilesAreUsed(root);
            AllCharacterPartTypes(root);
            EmptyAndMissingFolders(root);
            VariantSlotsWithoutSplits(root);
            VariantSlotsWithSplits(root);
            VariantSlotsWithExactFile(root);
            VariantSlotsStayUniquePerPartType(root);
            VariantSlotsPickaxeUnchanged(root);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
        Console.WriteLine($"TOTAL={total} FAILED={failed}");
        return failed == 0 ? 0 : 1;
    }

    // ---- base character part FBX resolution ----

    static void ExactFileWins(string root)
    {
        string dir = NewDir(root, "exact/Fbx/Faceacc");
        Touch(Path.Combine(dir, $"{Codename}_Faceacc.fbx"));
        Touch(Path.Combine(dir, $"{Codename}_Faceacc_V1.fbx"));
        Touch(Path.Combine(dir, $"{Codename}_Faceacc_V2.fbx"));

        var entries = SkinFbxResolver.ResolveBasePartFbx(dir, Codename, "Faceacc");
        Check("exact: one entry", entries.Count == 1);
        Check("exact: mesh name is {codename}_{partType}", entries.Count == 1 && entries[0].MeshName == $"{Codename}_Faceacc" && entries[0].PartType == "Faceacc" && entries[0].IsPrimary);
        Check("exact: fbx path is the exact file", entries.Count == 1 && entries[0].FbxPath == Path.Combine(dir, $"{Codename}_Faceacc") && entries[0].SplitNumber == 0);

        var files = SkinFbxResolver.FindBasePartFbxFiles(dir, Codename, "Faceacc");
        Check("exact: FindBasePartFbxFiles returns only the exact file", files.Count == 1 && files[0] == Path.Combine(dir, $"{Codename}_Faceacc.fbx"));
        Check("exact: split numbers are not reserved when the exact file exists", SkinFbxResolver.GetReservedSplitNumbers(dir, Codename, "Faceacc").Count == 0);
    }

    static void SingleSplitFile(string root)
    {
        string dir = NewDir(root, "single/Fbx/Faceacc");
        Touch(Path.Combine(dir, $"{Codename}_Faceacc_V1.fbx"));

        var entries = SkinFbxResolver.ResolveBasePartFbx(dir, Codename, "Faceacc");
        Check("single split: one entry", entries.Count == 1);
        Check("single split: primary keeps the base mesh name", entries.Count == 1 && entries[0].MeshName == $"{Codename}_Faceacc" && entries[0].IsPrimary);
        Check("single split: fbx path is the _V1 file", entries.Count == 1 && entries[0].FbxPath == Path.Combine(dir, $"{Codename}_Faceacc_V1") && entries[0].SplitNumber == 1);
        Check("single split: FindBasePartFbxFiles returns the _V1 file", SkinFbxResolver.FindBasePartFbxFiles(dir, Codename, "Faceacc").SequenceEqual(new[] { Path.Combine(dir, $"{Codename}_Faceacc_V1.fbx") }));
        Check("single split: number 1 is reserved", SkinFbxResolver.GetReservedSplitNumbers(dir, Codename, "Faceacc").SetEquals(new[] { 1 }));
    }

    static void MultipleSplitFiles(string root)
    {
        string dir = NewDir(root, "multi/Fbx/Faceacc");
        Touch(Path.Combine(dir, $"{Codename}_Faceacc_V2.fbx"));
        Touch(Path.Combine(dir, $"{Codename}_Faceacc_V1.fbx"));

        var entries = SkinFbxResolver.ResolveBasePartFbx(dir, Codename, "Faceacc");
        Check("multiple splits: both files become meshes", entries.Count == 2);
        if (entries.Count != 2) return;
        Check("multiple splits: V1 is the primary base mesh", entries[0].MeshName == $"{Codename}_Faceacc" && entries[0].FbxPath == Path.Combine(dir, $"{Codename}_Faceacc_V1") && entries[0].IsPrimary && entries[0].SplitNumber == 1);
        Check("multiple splits: V2 becomes its own mesh named like the file", entries[1].MeshName == $"{Codename}_Faceacc_V2" && entries[1].FbxPath == Path.Combine(dir, $"{Codename}_Faceacc_V2") && !entries[1].IsPrimary && entries[1].SplitNumber == 2);
        Check("multiple splits: both entries keep the part type", entries.All(e => e.PartType == "Faceacc"));
        Check("multiple splits: numbers 1 and 2 are reserved", SkinFbxResolver.GetReservedSplitNumbers(dir, Codename, "Faceacc").SetEquals(new[] { 1, 2 }));
    }

    static void SplitFilesSortNumerically(string root)
    {
        string dir = NewDir(root, "sort/Fbx/Body");
        Touch(Path.Combine(dir, $"{Codename}_Body_V10.fbx"));
        Touch(Path.Combine(dir, $"{Codename}_Body_V2.fbx"));
        Touch(Path.Combine(dir, $"{Codename}_Body_V1.fbx"));

        var entries = SkinFbxResolver.ResolveBasePartFbx(dir, Codename, "Body");
        Check("numeric sort: three entries", entries.Count == 3);
        if (entries.Count != 3) return;
        Check("numeric sort: order is V1, V2, V10", entries[0].SplitNumber == 1 && entries[1].SplitNumber == 2 && entries[2].SplitNumber == 10);
        Check("numeric sort: mesh names are base, V2, V10", entries[0].MeshName == $"{Codename}_Body" && entries[1].MeshName == $"{Codename}_Body_V2" && entries[2].MeshName == $"{Codename}_Body_V10");
        Check("numeric sort: only the first entry is primary", entries[0].IsPrimary && !entries[1].IsPrimary && !entries[2].IsPrimary);
    }

    static void OnlyMatchingSplitFilesAreUsed(string root)
    {
        string dir = NewDir(root, "ignore/Fbx/Faceacc");
        Touch(Path.Combine(dir, $"{Codename}_Faceacc_V1.fbx"));
        Touch(Path.Combine(dir, $"{Codename}_Faceacc_V1_backup.fbx"));
        Touch(Path.Combine(dir, $"{Codename}_Faceacc_Extra_V1.fbx"));
        Touch(Path.Combine(dir, $"{Codename}_Faceacc_Vx.fbx"));
        Touch(Path.Combine(dir, $"{Codename}_Faceacc_V0.fbx"));
        Touch(Path.Combine(dir, $"Other_Commando_Faceacc_V1.fbx"));
        Touch(Path.Combine(dir, $"{Codename}_Head_V1.fbx"));

        var entries = SkinFbxResolver.ResolveBasePartFbx(dir, Codename, "Faceacc");
        Check("matching only: only the exact split pattern counts", entries.Count == 1 && entries[0].SplitNumber == 1);
        var body = SkinFbxResolver.ResolveBasePartFbx(dir, Codename, "Body");
        Check("matching only: other part folders/files do not leak in", body.Count == 0);
    }

    static void AllCharacterPartTypes(string root)
    {
        foreach (string partType in SkinPartTypes)
        {
            string splitDir = NewDir(root, $"all-split/{partType}/Fbx/{partType}");
            Touch(Path.Combine(splitDir, $"{Codename}_{partType}_V1.fbx"));
            Touch(Path.Combine(splitDir, $"{Codename}_{partType}_V2.fbx"));
            var entries = SkinFbxResolver.ResolveBasePartFbx(splitDir, Codename, partType);
            Check($"all types/{partType}: split files resolve to two meshes",
                entries.Count == 2 && entries[0].MeshName == $"{Codename}_{partType}" && entries[0].IsPrimary && entries[0].FbxPath == Path.Combine(splitDir, $"{Codename}_{partType}_V1")
                && entries[1].MeshName == $"{Codename}_{partType}_V2" && entries[1].FbxPath == Path.Combine(splitDir, $"{Codename}_{partType}_V2") && entries.All(e => e.PartType == partType));

            string exactDir = NewDir(root, $"all-exact/{partType}/Fbx/{partType}");
            Touch(Path.Combine(exactDir, $"{Codename}_{partType}.fbx"));
            var exact = SkinFbxResolver.ResolveBasePartFbx(exactDir, Codename, partType);
            Check($"all types/{partType}: exact file still resolves to one mesh", exact.Count == 1 && exact[0].MeshName == $"{Codename}_{partType}" && exact[0].FbxPath == Path.Combine(exactDir, $"{Codename}_{partType}"));
        }
    }

    static void EmptyAndMissingFolders(string root)
    {
        string empty = NewDir(root, "empty/Fbx/Faceacc");
        Check("empty folder: no entries", SkinFbxResolver.ResolveBasePartFbx(empty, Codename, "Faceacc").Count == 0);
        Check("missing folder: no entries", SkinFbxResolver.ResolveBasePartFbx(Path.Combine(root, "does-not-exist"), Codename, "Faceacc").Count == 0);
        Check("missing folder: no reserved numbers", SkinFbxResolver.GetReservedSplitNumbers(Path.Combine(root, "does-not-exist"), Codename, "Faceacc").Count == 0);
    }

    // ---- variant mesh FBX slot allocation (TryResolveVariants) ----

    static string MakeSkinSource(string root, string name, string partType, params int[] splitNumbers)
    {
        string source = Path.Combine(root, name, "Source");
        if (Directory.Exists(Path.Combine(root, name))) Directory.Delete(Path.Combine(root, name), true);
        Directory.CreateDirectory(Path.Combine(source, "VariantMeshes", "Faceacc"));
        Directory.CreateDirectory(Path.Combine(source, "VariantMeshes", "Body"));
        Touch(Path.Combine(source, "VariantMeshes", "Faceacc", "MyFaceVariant.psk"));
        Touch(Path.Combine(source, "VariantMeshes", "Body", "MyBodyVariant.psk"));
        string fbxFolder = Path.Combine(source, "Fbx", partType);
        Directory.CreateDirectory(fbxFolder);
        foreach (int n in splitNumbers) Touch(Path.Combine(fbxFolder, $"{Codename}_{partType}_V{n}.fbx"));
        return source;
    }

    static void VariantSlotsWithoutSplits(string root)
    {
        string source = MakeSkinSource(root, "legacy", "Faceacc");
        List<CosmeticVariant> variants = new() { MeshStyle("Face Style", "Faceacc/MyFaceVariant") };
        bool ok = VariantAssetCreator.TryResolveVariants(variants, Mats(), new List<string>(), out List<ResolvedVariant> resolved, out string err, source, SkinPartTypes, Codename);
        Check($"legacy layout: resolves (ok={ok} err={err})", ok && resolved.Count == 1 && resolved[0].Mesh != null);
        if (!ok || resolved.Count != 1 || resolved[0].Mesh == null) return;
        Check("legacy layout: variant 1 keeps {codename}_{partType}_V1", resolved[0].Mesh.MeshName == $"{Codename}_Faceacc_V1" && resolved[0].Mesh.CharacterPartName == $"CP_Faceacc_{Codename}_V1");
        Check("legacy layout: fbx path stays Source/Fbx/Faceacc/{codename}_Faceacc_V1", resolved[0].Mesh.FbxPath == Path.Combine(source, "Fbx", "Faceacc", $"{Codename}_Faceacc_V1"));
        Check("legacy layout: slot is still 1", SkinFbxResolver.AllocateVariantSlot(Path.Combine(source, "Fbx", "Faceacc"), Codename, "Faceacc", 1, null) == 1);
    }

    static void VariantSlotsWithSplits(string root)
    {
        // One exporter split file (_V1): variant style 1 must move to _V2 so the exporter file is not touched.
        string source1 = MakeSkinSource(root, "split-one", "Faceacc", 1);
        bool ok1 = VariantAssetCreator.TryResolveVariants(new List<CosmeticVariant> { MeshStyle("Face Style", "Faceacc/MyFaceVariant") }, Mats(), new List<string>(),
            out List<ResolvedVariant> resolved1, out string err1, source1, SkinPartTypes, Codename);
        Check($"split _V1: resolves (ok={ok1} err={err1})", ok1 && resolved1.Count == 1 && resolved1[0].Mesh != null);
        if (ok1 && resolved1.Count == 1 && resolved1[0].Mesh != null)
        {
            Check("split _V1: variant 1 uses _V2", resolved1[0].Mesh.MeshName == $"{Codename}_Faceacc_V2" && resolved1[0].Mesh.CharacterPartName == $"CP_Faceacc_{Codename}_V2");
            Check("split _V1: fbx path is Source/Fbx/Faceacc/{codename}_Faceacc_V2", resolved1[0].Mesh.FbxPath == Path.Combine(source1, "Fbx", "Faceacc", $"{Codename}_Faceacc_V2"));
            var baseEntries = SkinFbxResolver.ResolveBasePartFbx(Path.Combine(source1, "Fbx", "Faceacc"), Codename, "Faceacc");
            Check("split _V1: base mesh names do not collide with the variant",
                baseEntries.Count == 1 && baseEntries[0].MeshName == $"{Codename}_Faceacc"
                && baseEntries.All(e => e.MeshName != resolved1[0].Mesh.MeshName && e.MeshName != resolved1[0].Mesh.CharacterPartName));
        }

        // Two exporter split files (_V1, _V2): both stay base meshes; variant style 1 moves to _V3.
        string source2 = MakeSkinSource(root, "split-two", "Faceacc", 1, 2);
        bool ok2 = VariantAssetCreator.TryResolveVariants(new List<CosmeticVariant> { MeshStyle("Face Style", "Faceacc/MyFaceVariant") }, Mats(), new List<string>(),
            out List<ResolvedVariant> resolved2, out string err2, source2, SkinPartTypes, Codename);
        Check($"split _V1+_V2: resolves (ok={ok2} err={err2})", ok2 && resolved2.Count == 1 && resolved2[0].Mesh != null);
        if (ok2 && resolved2.Count == 1 && resolved2[0].Mesh != null)
        {
            Check("split _V1+_V2: variant 1 uses _V3", resolved2[0].Mesh.MeshName == $"{Codename}_Faceacc_V3" && resolved2[0].Mesh.CharacterPartName == $"CP_Faceacc_{Codename}_V3"
                && resolved2[0].Mesh.FbxPath == Path.Combine(source2, "Fbx", "Faceacc", $"{Codename}_Faceacc_V3"));
            var baseEntries = SkinFbxResolver.ResolveBasePartFbx(Path.Combine(source2, "Fbx", "Faceacc"), Codename, "Faceacc");
            Check("split _V1+_V2: both faceacc split files stay base meshes", baseEntries.Count == 2 && baseEntries[0].MeshName == $"{Codename}_Faceacc" && baseEntries[1].MeshName == $"{Codename}_Faceacc_V2");
            Check("split _V1+_V2: no base mesh name collides with the variant mesh or CP name",
                baseEntries.All(e => e.MeshName != resolved2[0].Mesh.MeshName && e.MeshName != resolved2[0].Mesh.CharacterPartName));
        }

        // Two Faceacc mesh styles and one split file: styles get _V2 and _V3.
        string source3 = MakeSkinSource(root, "split-two-styles", "Faceacc", 1);
        bool ok3 = VariantAssetCreator.TryResolveVariants(new List<CosmeticVariant> { MeshStyle("Face A", "Faceacc/MyFaceVariant"), MeshStyle("Face B", "Faceacc/MyFaceVariant") }, Mats(), new List<string>(),
            out List<ResolvedVariant> resolved3, out string err3, source3, SkinPartTypes, Codename);
        Check($"split + two styles: resolves (ok={ok3} err={err3})", ok3 && resolved3.Count == 2 && resolved3[0].Mesh != null && resolved3[1].Mesh != null);
        if (ok3 && resolved3.Count == 2 && resolved3[0].Mesh != null && resolved3[1].Mesh != null)
        {
            Check("split + two styles: names are _V2 and _V3", resolved3[0].Mesh.MeshName == $"{Codename}_Faceacc_V2" && resolved3[1].Mesh.MeshName == $"{Codename}_Faceacc_V3"
                && resolved3[0].Mesh.CharacterPartName == $"CP_Faceacc_{Codename}_V2" && resolved3[1].Mesh.CharacterPartName == $"CP_Faceacc_{Codename}_V3");
        }

        // Material style at index 0, Faceacc mesh style at index 1 with split _V1: requested 2, free -> _V2.
        string source4 = MakeSkinSource(root, "split-mixed", "Faceacc", 1);
        bool ok4 = VariantAssetCreator.TryResolveVariants(new List<CosmeticVariant> { MaterialStyle("Color"), MeshStyle("Face", "Faceacc/MyFaceVariant") }, Mats(), new List<string> { "T_D1" },
            out List<ResolvedVariant> resolved4, out string err4, source4, SkinPartTypes, Codename);
        Check($"split + material style first: resolves (ok={ok4} err={err4})", ok4 && resolved4.Count == 2 && resolved4[1].Mesh != null);
        if (ok4 && resolved4.Count == 2 && resolved4[1].Mesh != null)
        {
            Check("split + material style first: mesh style keeps _V2", resolved4[1].Mesh.MeshName == $"{Codename}_Faceacc_V2");
        }
    }

    static void VariantSlotsWithExactFile(string root)
    {
        // Old layout: exact base FBX + previously converted variant FBX _V1. Variant 1 keeps _V1.
        string source = MakeSkinSource(root, "legacy-with-v1", "Faceacc");
        Touch(Path.Combine(source, "Fbx", "Faceacc", $"{Codename}_Faceacc.fbx"));
        Touch(Path.Combine(source, "Fbx", "Faceacc", $"{Codename}_Faceacc_V1.fbx"));
        bool ok = VariantAssetCreator.TryResolveVariants(new List<CosmeticVariant> { MeshStyle("Face Style", "Faceacc/MyFaceVariant") }, Mats(), new List<string>(),
            out List<ResolvedVariant> resolved, out string err, source, SkinPartTypes, Codename);
        Check($"exact base + old _V1: resolves (ok={ok} err={err})", ok && resolved.Count == 1 && resolved[0].Mesh != null);
        if (ok && resolved.Count == 1 && resolved[0].Mesh != null)
        {
            Check("exact base + old _V1: variant 1 stays _V1", resolved[0].Mesh.MeshName == $"{Codename}_Faceacc_V1");
        }
        var baseEntries = SkinFbxResolver.ResolveBasePartFbx(Path.Combine(source, "Fbx", "Faceacc"), Codename, "Faceacc");
        Check("exact base + old _V1: base part uses the exact FBX", baseEntries.Count == 1 && baseEntries[0].MeshName == $"{Codename}_Faceacc" && baseEntries[0].SplitNumber == 0);
    }

    static void VariantSlotsStayUniquePerPartType(string root)
    {
        // Faceacc has split _V1; Body has no split file: the Faceacc split only affects Faceacc variant numbers.
        // Variant numbers still come from the style index + 1 (Body style at index 0 -> _V1, Body style at index 2 -> _V3).
        string source = MakeSkinSource(root, "per-type", "Faceacc", 1);
        List<CosmeticVariant> variants = new()
        {
            MeshStyle("Body Style", "Body/MyBodyVariant"),
            MeshStyle("Face Style", "Faceacc/MyFaceVariant"),
            MeshStyle("Body Style 2", "Body/MyBodyVariant")
        };
        bool ok = VariantAssetCreator.TryResolveVariants(variants, Mats(), new List<string>(), out List<ResolvedVariant> resolved, out string err, source, SkinPartTypes, Codename);
        Check($"per part type: resolves (ok={ok} err={err})", ok && resolved.Count == 3 && resolved[0].Mesh != null && resolved[1].Mesh != null && resolved[2].Mesh != null);
        if (ok && resolved.Count == 3 && resolved[0].Mesh != null && resolved[1].Mesh != null && resolved[2].Mesh != null)
        {
            Check("per part type: Body _V1, Faceacc _V2, Body _V3",
                resolved[0].Mesh.MeshName == $"{Codename}_Body_V1" && resolved[1].Mesh.MeshName == $"{Codename}_Faceacc_V2" && resolved[2].Mesh.MeshName == $"{Codename}_Body_V3");
        }
    }

    static void VariantSlotsPickaxeUnchanged(string root)
    {
        string source = Path.Combine(root, "pickaxe", "Source");
        Directory.CreateDirectory(Path.Combine(source, "VariantMeshes"));
        Touch(Path.Combine(source, "VariantMeshes", "MyPickaxeVariant.psk"));
        Directory.CreateDirectory(Path.Combine(source, "Fbx", "VariantMeshes"));
        Touch(Path.Combine(source, "Fbx", "VariantMeshes", $"SK_{Codename}_V1.fbx"));
        List<CosmeticVariant> variants = new() { MeshStyle("Pick A", "MyPickaxeVariant"), MeshStyle("Pick B", "MyPickaxeVariant") };
        bool ok = VariantAssetCreator.TryResolveVariants(variants, Mats(), new List<string>(), out List<ResolvedVariant> resolved, out string err, source, null, Codename);
        Check($"pickaxe variants unchanged: resolves (ok={ok} err={err})", ok && resolved.Count == 2 && resolved[0].Mesh != null && resolved[1].Mesh != null);
        if (ok && resolved.Count == 2 && resolved[0].Mesh != null && resolved[1].Mesh != null)
        {
            Check("pickaxe variants unchanged: SK_{codename}_V1 and _V2",
                resolved[0].Mesh.MeshName == $"SK_{Codename}_V1" && resolved[1].Mesh.MeshName == $"SK_{Codename}_V2"
                && resolved[0].Mesh.FbxPath == Path.Combine(source, "Fbx", "VariantMeshes", $"SK_{Codename}_V1"));
        }
    }
}
