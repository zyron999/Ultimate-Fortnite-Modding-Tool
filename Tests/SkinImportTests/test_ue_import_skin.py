"""Tests for UFMT/Assets/PythonScripts/UE_Import_Skin.py without Unreal Engine.

The script is executed against a small fake `unreal` module. The fake behaves like the editor for
FBX imports: a missing FBX file imports nothing, a successful import creates the mesh and its
skeleton, and AnimBlueprints can only be created when the skeleton exists.
"""
import json
import os
import runpy
import sys
import tempfile
import types
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
SCRIPT = os.path.normpath(os.path.join(HERE, "..", "..", "UFMT", "Assets", "PythonScripts", "UE_Import_Skin.py"))
CODENAME = "CID_A_216_Athena_Commando_M_SunrisePalace_BBQY0"
PACKAGE = "/Game/Zyron/Skins"
DEST = "{}/{}/Meshes".format(PACKAGE, CODENAME)
TEX_DEST = "{}/{}/Textures".format(PACKAGE, CODENAME)
MI_DEST = "{}/{}/Materials".format(PACKAGE, CODENAME)
HEAD_SKELETON = "/Game/Base/Head/Skeleton/Base_Head_Skeleton"
HEAD_SKELETON_941 = "/Game/Modding/Base_Head/Base_Head_Modding"
HAT_SKELETON = "/Game/Accessories/Accessories_Skeleton_Basic"
CHARM_SKELETON = "/Game/Accessories/FORT_Tails/Common/Fortnite_Base_Tail_Skeleton"


class FakeSkeletalMaterial:
    def __init__(self, slot_name):
        self.material_slot_name = slot_name


class FakeMesh:
    def __init__(self, path):
        self.path = path
        self.materials = [FakeSkeletalMaterial("Mat0"), FakeSkeletalMaterial("None")]
        self.props = {}
        self.saved = 0

    def set_editor_property(self, name, value):
        self.props[name] = value


class FakeTexture:
    pass


class FakeImportData:
    def set_editor_property(self, name, value):
        setattr(self, name, value)


class FakeImportUI:
    def __init__(self):
        self.skeleton = None
        self.skeletal_mesh_import_data = None


class FakeImportTask:
    def __init__(self):
        self.filename = ""
        self.destination_path = ""
        self.destination_name = ""
        self.replace_existing = False
        self.automated = False
        self.save = False
        self.options = None
        self.imported_object_paths = []


class FakeUnreal(types.ModuleType):
    def __init__(self):
        super().__init__("unreal")
        self.assets = {}
        self.logs = []
        self.fbx_import_tasks = []
        self.texture_import_tasks = []
        self.anim_bp_calls = []
        self.anim_graph_calls = []
        self.lod_calls = []
        self.null_save_errors = 0
        self.fail_anim_bp = False

        self.log = lambda msg: self.logs.append(("log", msg))
        self.log_error = lambda msg: self.logs.append(("error", msg))

        self.Vector = lambda x, y, z: (x, y, z)
        self.Rotator = lambda p, y, r: (p, y, r)
        self.Name = lambda s: s

        self.FbxSkeletalMeshImportData = FakeImportData
        self.FbxAnimSequenceImportData = FakeImportData
        self.FbxImportUI = FakeImportUI
        self.AssetImportTask = FakeImportTask
        self.AssetToolsHelpers = types.SimpleNamespace(get_asset_tools=lambda: types.SimpleNamespace(
            import_asset_tasks=self._import_asset_tasks, create_asset=self._create_asset))
        self.AssetRegistryHelpers = types.SimpleNamespace(
            get_asset_registry=lambda: types.SimpleNamespace(scan_paths_synchronous=lambda paths: None))
        self.EditorAssetLibrary = types.SimpleNamespace(
            load_asset=self.load_asset, save_loaded_asset=self._save_loaded_asset,
            does_directory_exist=self._does_directory_exist, delete_directory=self._delete_directory,
            does_asset_exist=lambda path: path in self.assets,
            delete_asset=lambda path: self.assets.pop(path, None),
            duplicate_asset=self._duplicate_asset)
        self.EditorSkeletalMeshLibrary = types.SimpleNamespace(regenerate_lod=self._regenerate_lod)
        self.EditorLoadingAndSavingUtils = types.SimpleNamespace(save_dirty_packages=lambda a, b: None)
        self.PhysicsImporter = types.SimpleNamespace(
            create_anim_blueprint=self._create_anim_blueprint, build_anim_graph=self._build_anim_graph,
            import_physics_asset=self._import_physics_asset)
        self.MaterialInstanceConstantFactoryNew = lambda: object()
        self.MaterialInstanceConstant = "MaterialInstanceConstant"
        self.SkeletalMaterial = lambda material_interface, material_slot_name: FakeSkeletalMaterial(material_slot_name)
        self.FBXImportContentType = types.SimpleNamespace(FBXICT_ALL=0)
        self.FBXImportType = types.SimpleNamespace(FBXIT_SKELETAL_MESH=0, FBXIT_ANIMATION=1)
        self.TextureGroup = types.SimpleNamespace(
            TEXTUREGROUP_CHARACTER=0, TEXTUREGROUP_CHARACTER_SPECULAR=1, TEXTUREGROUP_CHARACTER_NORMAL_MAP=2, TEXTUREGROUP_UI=3)
        self.TextureCompressionSettings = types.SimpleNamespace(TC_DEFAULT=0, TC_MASKS=1)
        self.AnimSequence = type("AnimSequence", (), {})
        self.load_class = lambda outer, path: types.SimpleNamespace(path=path)
        self.assets["/Game/CID_Template"] = object()
        self.assets["/Game/Characters/Player/Common/LODSettings/Medium_Player_LODSettings"] = object()
        self.assets[HEAD_SKELETON] = types.SimpleNamespace(path=HEAD_SKELETON)
        self.assets[HEAD_SKELETON_941] = types.SimpleNamespace(path=HEAD_SKELETON_941)
        self.assets[HAT_SKELETON] = types.SimpleNamespace(path=HAT_SKELETON)
        self.assets[CHARM_SKELETON] = types.SimpleNamespace(path=CHARM_SKELETON)

    def load_asset(self, path):
        return self.assets.get(path)

    def _save_loaded_asset(self, asset):
        if asset is None:
            self.null_save_errors += 1
            self.log_error("SaveLoadedAsset: Failed to validate the source. The asset is not valid.")
            return
        if hasattr(asset, "saved"):
            asset.saved += 1

    def _does_directory_exist(self, path):
        return any(asset_path.startswith(path + "/") for asset_path in self.assets)

    def _delete_directory(self, path):
        for asset_path in [p for p in self.assets if p.startswith(path + "/")]:
            del self.assets[asset_path]

    def _duplicate_asset(self, template, new_path):
        self.assets[new_path] = object()
        return True

    def _create_asset(self, name, path, cls, factory):
        asset_path = "{}/{}".format(path, name)
        self.assets[asset_path] = types.SimpleNamespace(name=name, path=asset_path)
        return self.assets[asset_path]

    def _create_anim_blueprint(self, destination_path, anim_bp_name, skeleton):
        self.anim_bp_calls.append(anim_bp_name)
        if skeleton is None or self.fail_anim_bp:
            return None
        anim_bp_path = "{}/{}".format(destination_path, anim_bp_name)
        self.assets[anim_bp_path] = types.SimpleNamespace(name=anim_bp_name, path=anim_bp_path)
        return self.assets[anim_bp_path]

    def _build_anim_graph(self, anim_bp, physics_assets):
        if anim_bp is None:
            raise AssertionError("build_anim_graph must not be called with a null AnimBlueprint")
        self.anim_graph_calls.append(anim_bp)

    def _import_physics_asset(self, json_content, destination_path, asset_name, mesh_path):
        return object()

    def _regenerate_lod(self, **kwargs):
        self.lod_calls.append(kwargs.get("skeletal_mesh"))

    def _import_asset_tasks(self, tasks):
        for task in tasks:
            options = task.options
            if isinstance(options, FakeImportUI):
                record = {
                    "filename": task.filename, "destination_path": task.destination_path, "destination_name": task.destination_name,
                    "skeleton": getattr(options.skeleton, "path", None) if options.skeleton is not None else None,
                    "import_morph_targets": getattr(options.skeletal_mesh_import_data, "import_morph_targets", False),
                }
                self.fbx_import_tasks.append(record)
                if os.path.exists(task.filename):
                    mesh_path = "{}/{}".format(task.destination_path, task.destination_name)
                    self.assets[mesh_path] = FakeMesh(mesh_path)
                    self.assets[mesh_path + "_Skeleton"] = object()
                    task.imported_object_paths = [mesh_path]
            else:
                self.texture_import_tasks.append({"filename": task.filename, "destination_name": task.destination_name})
                if os.path.exists(task.filename):
                    asset_path = "{}/{}".format(task.destination_path, task.destination_name)
                    self.assets[asset_path] = FakeTexture()
                    task.imported_object_paths = [asset_path]


def make_source_tree(workdir, fbx_files):
    """Creates the skin's Source folder and the FBX files that exist on disk. Returns (codename, source)."""
    source = os.path.join(workdir, "Source")
    for rel in fbx_files:
        path = os.path.join(source, "Fbx", rel)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "wb") as f:
            f.write(b"FBX")
    textures = os.path.join(source, "Textures")
    os.makedirs(textures, exist_ok=True)
    for tex in ["T_D", "T_M", "T_N", "T_S"]:
        with open(os.path.join(textures, tex + ".png"), "wb") as f:
            f.write(b"PNG")
    return source


def make_json(source, fbx_rel_paths, mesh_names, variant_rel_paths=None, variant_names=None, variant_part_types=None,
              mesh_part_types=None, head_name=None, hat_name=None, charm_name=None, fn_version="9.10"):
    def full(rel):
        # Same path form the C# side writes (Path.Combine): native separators on every OS.
        return os.path.join(source, "Fbx", *rel.split("/"))

    data = {
        "FbxPaths": [full(rel) for rel in fbx_rel_paths],
        "PhysicsMeshNames": [],
        "PhysicsAssetsPaths": [[] for _ in fbx_rel_paths],
        "DiffuseTextures": [os.path.join(source, "Textures", "T_D.png")],
        "MaskTextures": [os.path.join(source, "Textures", "T_M.png")],
        "NormalTextures": [os.path.join(source, "Textures", "T_N.png")],
        "SpecularTextures": [os.path.join(source, "Textures", "T_S.png")],
        "IconTextures": ["", ""],
        "Materials": ["Mat0", "None"],
        "Codename": CODENAME,
        "MeshNames": mesh_names,
        "CID": "CID_" + CODENAME,
        "LobbyAnimationFbxPath": "",
        "LobbyAnimationJsonPath": "",
        "RetargetSource": "MPR_SK_M_MALE_Base_Skeleton",
        "HeadMeshName": head_name,
        "HatMeshName": hat_name,
        "CharmMeshName": charm_name,
        "CurrentFnVersion": fn_version,
        "UeSkinsPackagePath": PACKAGE,
    }
    if mesh_part_types is not None:
        data["MeshPartTypes"] = mesh_part_types
    if variant_rel_paths:
        data["VariantMeshFbxPaths"] = [full(rel) for rel in variant_rel_paths]
        data["VariantMeshNames"] = variant_names or []
        data["VariantMeshPartTypes"] = variant_part_types or []
    return data


def run_import(test, data):
    unreal = FakeUnreal()
    json_path = os.path.join(test.workdir, "ue_import_data.json")
    with open(json_path, "w", encoding="utf-8") as f:
        json.dump(data, f)
    old_env = os.environ.get("UFMT_JSON_PATH")
    old_unreal = sys.modules.get("unreal")
    os.environ["UFMT_JSON_PATH"] = json_path
    sys.modules["unreal"] = unreal
    try:
        runpy.run_path(SCRIPT, run_name="__main__")
    finally:
        if old_env is None:
            os.environ.pop("UFMT_JSON_PATH", None)
        else:
            os.environ["UFMT_JSON_PATH"] = old_env
        if old_unreal is None:
            sys.modules.pop("unreal", None)
        else:
            sys.modules["unreal"] = old_unreal
    return unreal


def error_logs(unreal):
    return [msg for level, msg in unreal.logs if level == "error"]


class SkinImportTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.workdir = self._tmp.name

    def tearDown(self):
        self._tmp.cleanup()

    def test_missing_faceacc_fbx_logs_path_and_continues(self):
        # zyron999's log: the base Faceacc FBX path points to ..._Faceacc.fbx, but only split files exist.
        # The old script crashed with AttributeError on mesh.set_editor_property for the missing mesh.
        source = make_source_tree(self.workdir, [
            "Body/CID_A_216_Athena_Commando_M_SunrisePalace_BBQY0_Body.fbx",
            "Head/CID_A_216_Athena_Commando_M_SunrisePalace_BBQY0_Head.fbx",
            "Faceacc/CID_A_216_Athena_Commando_M_SunrisePalace_BBQY0_Faceacc_V1.fbx",
            "Faceacc/CID_A_216_Athena_Commando_M_SunrisePalace_BBQY0_Faceacc_V2.fbx",
        ])
        missing_path = os.path.join(source, "Fbx", "Faceacc", CODENAME + "_Faceacc.fbx")
        data = make_json(
            source,
            ["Body/" + CODENAME + "_Body.fbx", "Head/" + CODENAME + "_Head.fbx", "Faceacc/" + CODENAME + "_Faceacc.fbx"],
            [CODENAME + "_Body", CODENAME + "_Head", CODENAME + "_Faceacc"],
            variant_rel_paths=["Faceacc/" + CODENAME + "_Faceacc_V2.fbx"],
            variant_names=[CODENAME + "_Faceacc_V2"], variant_part_types=["Faceacc"],
            head_name=CODENAME + "_Head")
        unreal = run_import(self, data)

        self.assertEqual(unreal.null_save_errors, 0)
        self.assertNotIn(DEST + "/" + CODENAME + "_Faceacc", unreal.assets)
        self.assertIn(DEST + "/" + CODENAME + "_Body", unreal.assets)
        self.assertIn(DEST + "/" + CODENAME + "_Head", unreal.assets)
        self.assertIn(DEST + "/" + CODENAME + "_Faceacc_V2", unreal.assets)

        missing_errors = [m for m in error_logs(unreal) if missing_path in m]
        self.assertTrue(missing_errors, "error log must name the missing FBX path: " + repr(error_logs(unreal)))
        self.assertTrue(any("Faceacc" in m for m in missing_errors))
        summary = [m for m in error_logs(unreal) if "failed FBX import" in m]
        self.assertEqual(len(summary), 1)
        self.assertIn(missing_path, summary[0])

        body = unreal.assets[DEST + "/" + CODENAME + "_Body"]
        self.assertIn("post_process_anim_blueprint", body.props)
        self.assertIn(DEST + "/" + CODENAME + "_Body_AnimBP", unreal.assets)
        variant = unreal.assets[DEST + "/" + CODENAME + "_Faceacc_V2"]
        self.assertIn("post_process_anim_blueprint", variant.props)
        self.assertIn(DEST + "/" + CODENAME + "_Faceacc_V2_AnimBP", unreal.assets)
        self.assertIn("post_process_anim_blueprint", unreal.assets[DEST + "/" + CODENAME + "_Head"].props)
        self.assertNotIn(DEST + "/" + CODENAME + "_Faceacc_AnimBP", unreal.assets)
        self.assertTrue(all(call is not None for call in unreal.anim_graph_calls))
        self.assertTrue(unreal.texture_import_tasks)

    def test_fixed_split_json_imports_every_part_and_variant(self):
        # New C# output: both exporter split Faceacc FBXs plus the variant FBX are in the JSON.
        source = make_source_tree(self.workdir, [
            "Body/" + CODENAME + "_Body.fbx",
            "Head/" + CODENAME + "_Head.fbx",
            "Faceacc/" + CODENAME + "_Faceacc_V1.fbx",
            "Faceacc/" + CODENAME + "_Faceacc_V2.fbx",
            "Faceacc/" + CODENAME + "_Faceacc_V3.fbx",
            "Hat/" + CODENAME + "_Hat.fbx",
            "Charm/" + CODENAME + "_Charm.fbx",
        ])
        data = make_json(
            source,
            ["Body/" + CODENAME + "_Body.fbx", "Head/" + CODENAME + "_Head.fbx",
             "Faceacc/" + CODENAME + "_Faceacc_V1.fbx", "Faceacc/" + CODENAME + "_Faceacc_V2.fbx",
             "Hat/" + CODENAME + "_Hat.fbx", "Charm/" + CODENAME + "_Charm.fbx"],
            [CODENAME + "_Body", CODENAME + "_Head", CODENAME + "_Faceacc", CODENAME + "_Faceacc_V2", CODENAME + "_Hat", CODENAME + "_Charm"],
            variant_rel_paths=["Faceacc/" + CODENAME + "_Faceacc_V3.fbx"],
            variant_names=[CODENAME + "_Faceacc_V3"], variant_part_types=["Faceacc"],
            mesh_part_types=["Body", "Head", "Faceacc", "Faceacc", "Hat", "Charm"],
            head_name=CODENAME + "_Head", hat_name=CODENAME + "_Hat", charm_name=CODENAME + "_Charm")
        unreal = run_import(self, data)

        self.assertEqual(error_logs(unreal), [])
        self.assertEqual(unreal.null_save_errors, 0)
        self.assertTrue(any("all FBX imports succeeded" in msg for level, msg in unreal.logs if level == "log"))

        expected_meshes = [CODENAME + "_Body", CODENAME + "_Head", CODENAME + "_Faceacc", CODENAME + "_Faceacc_V2",
                           CODENAME + "_Hat", CODENAME + "_Charm", CODENAME + "_Faceacc_V3"]
        for name in expected_meshes:
            self.assertIn(DEST + "/" + name, unreal.assets, "missing imported mesh " + name)
            self.assertIn("materials", unreal.assets[DEST + "/" + name].props)
        for name in expected_meshes:
            if name == CODENAME + "_Hat":
                continue
            self.assertRegex(unreal.assets[DEST + "/" + name].props.get("post_process_anim_blueprint").path, r"AnimBP")
        self.assertEqual(unreal.assets[DEST + "/" + CODENAME + "_Head"].props["post_process_anim_blueprint"].path,
                         "/Game/Base/Head/Skeleton/Base_Head_AnimBP.Base_Head_AnimBP_C")
        self.assertEqual(unreal.assets[DEST + "/" + CODENAME + "_Charm"].props["post_process_anim_blueprint"].path,
                         "/Game/Accessories/FORT_Tails/Common/Fortnite_Base_Tail_AnimBP.Fortnite_Base_Tail_AnimBP_C")
        for name in [CODENAME + "_Body", CODENAME + "_Faceacc", CODENAME + "_Faceacc_V2", CODENAME + "_Faceacc_V3"]:
            self.assertIn(DEST + "/" + name + "_AnimBP", unreal.assets, "missing AnimBP for " + name)
        self.assertNotIn(DEST + "/" + CODENAME + "_Head_AnimBP", unreal.assets)
        self.assertNotIn(DEST + "/" + CODENAME + "_Hat_AnimBP", unreal.assets)
        self.assertNotIn(DEST + "/" + CODENAME + "_Charm_AnimBP", unreal.assets)
        self.assertEqual(len(unreal.lod_calls), len(expected_meshes))
        self.assertTrue(all(mesh is not None for mesh in unreal.lod_calls))

        tasks = {t["destination_name"]: t for t in unreal.fbx_import_tasks}
        self.assertEqual(len(tasks), len(expected_meshes))
        self.assertEqual(tasks[CODENAME + "_Head"]["skeleton"], HEAD_SKELETON)
        self.assertTrue(tasks[CODENAME + "_Head"]["import_morph_targets"])
        self.assertEqual(tasks[CODENAME + "_Hat"]["skeleton"], HAT_SKELETON)
        self.assertEqual(tasks[CODENAME + "_Charm"]["skeleton"], CHARM_SKELETON)
        self.assertIsNone(tasks[CODENAME + "_Faceacc_V2"]["skeleton"])
        self.assertFalse(tasks[CODENAME + "_Faceacc_V2"]["import_morph_targets"])

    def test_missing_variant_fbx_logs_path_and_keeps_base_meshes(self):
        source = make_source_tree(self.workdir, [
            "Body/" + CODENAME + "_Body.fbx",
            "Head/" + CODENAME + "_Head.fbx",
            "Faceacc/" + CODENAME + "_Faceacc.fbx",
        ])
        missing_variant = os.path.join(source, "Fbx", "Faceacc", CODENAME + "_Faceacc_V3.fbx")
        data = make_json(
            source,
            ["Body/" + CODENAME + "_Body.fbx", "Head/" + CODENAME + "_Head.fbx", "Faceacc/" + CODENAME + "_Faceacc.fbx"],
            [CODENAME + "_Body", CODENAME + "_Head", CODENAME + "_Faceacc"],
            variant_rel_paths=["Faceacc/" + CODENAME + "_Faceacc_V3.fbx"],
            variant_names=[CODENAME + "_Faceacc_V3"], variant_part_types=["Faceacc"],
            mesh_part_types=["Body", "Head", "Faceacc"], head_name=CODENAME + "_Head")
        unreal = run_import(self, data)

        self.assertEqual(unreal.null_save_errors, 0)
        for name in [CODENAME + "_Body", CODENAME + "_Head", CODENAME + "_Faceacc"]:
            self.assertIn(DEST + "/" + name, unreal.assets)
        self.assertTrue(any(missing_variant in m for m in error_logs(unreal)))
        self.assertTrue(any("failed FBX import" in m and missing_variant in m for m in error_logs(unreal)))

    def test_failed_anim_blueprint_does_not_crash(self):
        source = make_source_tree(self.workdir, ["Body/" + CODENAME + "_Body.fbx"])
        data = make_json(
            source, ["Body/" + CODENAME + "_Body.fbx"], [CODENAME + "_Body"],
            mesh_part_types=["Body"], head_name=None)
        unreal = FakeUnreal()
        unreal.fail_anim_bp = True
        json_path = os.path.join(self.workdir, "ue_import_data.json")
        with open(json_path, "w", encoding="utf-8") as f:
            json.dump(data, f)
        old_env = os.environ.get("UFMT_JSON_PATH")
        old_unreal = sys.modules.get("unreal")
        os.environ["UFMT_JSON_PATH"] = json_path
        sys.modules["unreal"] = unreal
        try:
            runpy.run_path(SCRIPT, run_name="__main__")
        finally:
            if old_env is None:
                os.environ.pop("UFMT_JSON_PATH", None)
            else:
                os.environ["UFMT_JSON_PATH"] = old_env
            if old_unreal is None:
                sys.modules.pop("unreal", None)
            else:
                sys.modules["unreal"] = old_unreal

        self.assertEqual(unreal.null_save_errors, 0)
        self.assertEqual(unreal.anim_graph_calls, [])
        body = unreal.assets[DEST + "/" + CODENAME + "_Body"]
        self.assertIn("materials", body.props)
        self.assertNotIn("post_process_anim_blueprint", body.props)
        self.assertTrue(error_logs(unreal))
        self.assertTrue(all("anim blueprint" in m or "AnimBP for mesh" in m for m in error_logs(unreal)), repr(error_logs(unreal)))
        self.assertTrue(any("AnimBP for mesh" in m for m in error_logs(unreal)))

    def test_missing_head_fbx_with_old_json_without_part_types(self):
        # Older JSON has no MeshPartTypes: the script must still treat the Head by name and not dereference a null mesh.
        source = make_source_tree(self.workdir, [
            "Body/" + CODENAME + "_Body.fbx",
            "Faceacc/" + CODENAME + "_Faceacc.fbx",
        ])
        missing_head = os.path.join(source, "Fbx", "Head", CODENAME + "_Head.fbx")
        data = make_json(
            source,
            ["Body/" + CODENAME + "_Body.fbx", "Head/" + CODENAME + "_Head.fbx", "Faceacc/" + CODENAME + "_Faceacc.fbx"],
            [CODENAME + "_Body", CODENAME + "_Head", CODENAME + "_Faceacc"],
            head_name=CODENAME + "_Head")
        unreal = run_import(self, data)

        self.assertEqual(unreal.null_save_errors, 0)
        self.assertTrue(any(missing_head in m for m in error_logs(unreal)))
        self.assertIn(DEST + "/" + CODENAME + "_Body", unreal.assets)
        self.assertIn(DEST + "/" + CODENAME + "_Faceacc", unreal.assets)
        self.assertNotIn(DEST + "/" + CODENAME + "_Head", unreal.assets)
        self.assertEqual(len([m for m in error_logs(unreal) if "failed FBX import" in m]), 1)


if __name__ == "__main__":
    unittest.main(verbosity=2)
