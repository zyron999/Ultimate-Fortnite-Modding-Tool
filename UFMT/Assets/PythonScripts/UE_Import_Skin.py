import unreal; unreal.AssetRegistryHelpers.get_asset_registry().scan_paths_synchronous(['/Game'])
import os
import unreal
import json
import sys

json_path = os.environ.get("UFMT_JSON_PATH")

if not json_path or not os.path.exists(json_path):
    unreal.log_error("Critical Error: JSON data path was not found in environment variables.")
    sys.exit(1)

with open(json_path, 'r') as f:
    data = json.load(f)

fbx_paths             = data.get("FbxPaths")
material_names        = data.get("Materials")
diffuse_textures      = data.get("DiffuseTextures")
mask_textures         = data.get("MaskTextures")
normal_textures       = data.get("NormalTextures")
specular_textures     = data.get("SpecularTextures")
code_name             = data.get("Codename")
asset_names           = data.get("MeshNames")
physics_mesh_names   = data.get("PhysicsMeshNames")
physics_asset_paths   = data.get("PhysicsAssetsPaths")
icon_textures         = data.get("IconTextures")
cid                   = data.get("CID")
lobby_animation_fbx_path = data.get("LobbyAnimationFbxPath")
lobby_animation_json_path = data.get("LobbyAnimationJsonPath")
retarget_source = data.get("RetargetSource")
head_mesh_name = data.get("HeadMeshName")
hat_mesh_name = data.get("HatMeshName")
charm_mesh_name = data.get("CharmMeshName")
mesh_part_types         = data.get("MeshPartTypes") or []
variant_mesh_fbx_paths = data.get("VariantMeshFbxPaths") or []
variant_mesh_names     = data.get("VariantMeshNames") or []
variant_mesh_part_types = data.get("VariantMeshPartTypes") or []
fn_version = data.get("CurrentFnVersion")
ue_skins_package_path = data.get("UeSkinsPackagePath")

fbx_destination_path = "{}/{}/Meshes".format(ue_skins_package_path, code_name)
tex_destination_path = "{}/{}/Textures".format(ue_skins_package_path, code_name)
mi_destination_path  = "{}/{}/Materials".format(ue_skins_package_path, code_name)
EXISTING_SKELETON_PATH = None
unreal.EditorAssetLibrary.load_asset("/Game/CID_Template")


def delete_directory_if_exists(path):
    if unreal.EditorAssetLibrary.does_directory_exist(path):
        unreal.EditorAssetLibrary.delete_directory(path)
        unreal.log("Deleted existing directory: {}".format(path))


delete_directory_if_exists(fbx_destination_path)
delete_directory_if_exists(tex_destination_path)
delete_directory_if_exists(mi_destination_path)


def import_fbx(fbx_path, asset_name, use_base_head = False, use_hat_skeleton = False, use_charm_skeleton = False):
    if not fbx_path or not os.path.exists(fbx_path):
        unreal.log_error("FAILED - FBX file not found for mesh '{}': '{}'".format(asset_name, fbx_path))
        return False

    skel_data = unreal.FbxSkeletalMeshImportData()
    skel_data.set_editor_property("import_content_type", unreal.FBXImportContentType.FBXICT_ALL)
    skel_data.set_editor_property("import_translation",  unreal.Vector(0.0, 0.0, 0.0))
    skel_data.set_editor_property("import_rotation",     unreal.Rotator(0.0, 0.0, 0.0))
    skel_data.set_editor_property("import_uniform_scale", 1.0)
    skel_data.set_editor_property("convert_scene",       True)
    skel_data.set_editor_property("force_front_x_axis",  False)
    skel_data.set_editor_property("convert_scene_unit",  False)
    skel_data.set_editor_property("import_morph_targets", use_base_head)

    ui = unreal.FbxImportUI()
    ui.import_as_skeletal   = True
    ui.import_mesh          = True
    ui.import_animations    = False
    ui.import_materials     = False
    ui.import_textures      = True
    ui.create_physics_asset = False
    ui.mesh_type_to_import  = unreal.FBXImportType.FBXIT_SKELETAL_MESH
    ui.skeletal_mesh_import_data = skel_data

    if use_base_head:
        target_skeleton_path = "/Game/Modding/Base_Head/Base_Head_Modding" if fn_version == "9.41" else "/Game/Base/Head/Skeleton/Base_Head_Skeleton"
        sk = unreal.load_asset(target_skeleton_path)
        if sk:
            ui.skeleton = sk
        else:
            unreal.log_error("Failed to load base head skeleton at: {}".format(target_skeleton_path))

    elif use_hat_skeleton:
        target_skeleton_path = "/Game/Accessories/Accessories_Skeleton_Basic"
        sk = unreal.load_asset(target_skeleton_path)
        if sk:
            ui.skeleton = sk
        else:
            unreal.log_error("Failed to load hat skeleton at: {}".format(target_skeleton_path))

    elif use_charm_skeleton:
        target_skeleton_path = "/Game/Accessories/FORT_Tails/Common/Fortnite_Base_Tail_Skeleton"
        sk = unreal.load_asset(target_skeleton_path)
        if sk:
            ui.skeleton = sk
        else:
            unreal.log_error("Failed to load charm skeleton at: {}".format(target_skeleton_path))

    task                  = unreal.AssetImportTask()
    task.filename         = fbx_path
    task.destination_path = fbx_destination_path
    task.destination_name = asset_name
    task.replace_existing = True
    task.automated        = True
    task.save             = True
    task.options          = ui

    unreal.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])

    if task.imported_object_paths:
        for path in task.imported_object_paths:
            unreal.log("SUCCESS => {}".format(path))
        return True

    unreal.log_error("FAILED - no assets imported from FBX '{}' for mesh '{}'".format(fbx_path, asset_name))
    return False


def create_material_instance(mi_name):
    factory = unreal.MaterialInstanceConstantFactoryNew()

    asset_tools = unreal.AssetToolsHelpers.get_asset_tools()
    material_instance = asset_tools.create_asset(
        mi_name,
        mi_destination_path,
        unreal.MaterialInstanceConstant,
        factory
    )

    if material_instance:
        unreal.EditorAssetLibrary.save_loaded_asset(material_instance)
        unreal.log("SUCCESS => {}/{}".format(mi_destination_path, mi_name))
    else:
        unreal.log_error("FAILED — could not create material instance: {}".format(mi_name))

    return material_instance


def apply_materials_to_mesh(asset_name):
    mesh_path = "{}/{}".format(fbx_destination_path, asset_name)
    mesh = unreal.load_asset(mesh_path)

    if not mesh:
        unreal.log_error("FAILED — could not load mesh: {}".format(mesh_path))
        return

    materials = mesh.materials
    for i, skeletal_material in enumerate(materials):
        slot_name = str(skeletal_material.material_slot_name)
        target_name = "M_None" if slot_name.lower() == "none" else slot_name
        mi_path = "{}/{}".format(mi_destination_path, target_name)
        mi        = unreal.load_asset(mi_path)
        if mi:
            materials[i] = unreal.SkeletalMaterial(
                material_interface=mi,
                material_slot_name=skeletal_material.material_slot_name
            )
            unreal.log("Applied {} => {}".format(slot_name, asset_name))
        else:
            unreal.log_error("Material not found: {}".format(mi_path))

    mesh.set_editor_property("materials", materials)
    unreal.EditorAssetLibrary.save_loaded_asset(mesh)


def create_anim_blueprint(anim_bp_name, skeleton_asset_name):
    skeleton_path = "{}/{}".format(fbx_destination_path, skeleton_asset_name)
    skeleton = unreal.load_asset(skeleton_path)

    if not skeleton:
        unreal.log_error("FAILED — could not load skeleton: {}".format(skeleton_path))
        return None

    anim_bp = unreal.PhysicsImporter.create_anim_blueprint(
        fbx_destination_path,
        anim_bp_name,
        skeleton
    )

    if not anim_bp:
        unreal.log_error("FAILED — could not create anim blueprint: {}".format(anim_bp_name))
        return None

    unreal.log("SUCCESS => {}/{}".format(fbx_destination_path, anim_bp_name))
    return anim_bp


def import_texture(texture_path, texture_type):
    task                  = unreal.AssetImportTask()
    task.filename         = texture_path
    task.destination_path = tex_destination_path
    task.destination_name = os.path.splitext(os.path.basename(texture_path))[0]
    task.replace_existing = True
    task.automated        = True
    task.save             = False

    unreal.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])

    if task.imported_object_paths:
        asset_path = task.imported_object_paths[0]
        texture    = unreal.load_asset(asset_path)
        if texture_type == "diffuse":
            texture.lod_group = unreal.TextureGroup.TEXTUREGROUP_CHARACTER
            texture.compression_settings = unreal.TextureCompressionSettings.TC_DEFAULT
        elif texture_type == "specular":
            texture.compression_settings = unreal.TextureCompressionSettings.TC_MASKS
            texture.lod_group            = unreal.TextureGroup.TEXTUREGROUP_CHARACTER_SPECULAR
            texture.srgb                 = False
        elif texture_type == "normal":
            texture.lod_group = unreal.TextureGroup.TEXTUREGROUP_CHARACTER_NORMAL_MAP
        elif texture_type == "icon":
            texture.lod_group = unreal.TextureGroup.TEXTUREGROUP_UI
        unreal.EditorAssetLibrary.save_loaded_asset(texture)
        unreal.log("SUCCESS => {}".format(asset_path))
    else:
        unreal.log_error("FAILED => {}".format(texture_path))


def create_fake_cid():
    template_path = "/Game/CID_Template"
    new_path      = "{}/{}/{}".format(ue_skins_package_path, code_name, cid)

    if unreal.EditorAssetLibrary.does_asset_exist(new_path):
        unreal.EditorAssetLibrary.delete_asset(new_path)

    success = unreal.EditorAssetLibrary.duplicate_asset(template_path, new_path)

    if success:
        da = unreal.load_asset(new_path)
        unreal.EditorAssetLibrary.save_loaded_asset(da)
        unreal.log("SUCCESS => {}".format(new_path))
    else:
        unreal.log_error("FAILED — could not create fake cid: {}".format(cid))


def import_animation(fbx_path):
    skeleton_asset_path = "/Game/Characters/Player/Male/Male_Avg_Base/Fortnite_M_Avg_Player_Skeleton"
    skeleton = unreal.load_asset(skeleton_asset_path)
    if not skeleton:
        unreal.log_error("FAILED — could not load skeleton: {}".format(skeleton_asset_path))
        return

    anim_data = unreal.FbxAnimSequenceImportData()
    anim_data.set_editor_property("import_translation", unreal.Vector(0.0, 0.0, 0.0))
    anim_data.set_editor_property("import_rotation", unreal.Rotator(0.0, 0.0, 0.0))
    anim_data.set_editor_property("import_uniform_scale", 1.0)
    anim_data.set_editor_property("convert_scene", True)
    anim_data.set_editor_property("force_front_x_axis", False)
    anim_data.set_editor_property("convert_scene_unit", False)
    anim_data.set_editor_property("preserve_local_transform", True)

    ui = unreal.FbxImportUI()

    ui = unreal.FbxImportUI()
    skel_data = unreal.FbxSkeletalMeshImportData()
    skel_data.set_editor_property("import_morph_targets", False)
    ui.skeletal_mesh_import_data = skel_data

    ui.mesh_type_to_import = unreal.FBXImportType.FBXIT_ANIMATION

    ui.automated_import_should_detect_type = False

    ui.import_mesh = False  # no mesh
    ui.import_animations = True  # animation track only
    ui.import_as_skeletal = False  # not a skeletal-mesh import path
    ui.import_materials = False
    ui.import_textures = False
    ui.create_physics_asset = False
    ui.skeleton = skeleton  # required, UE won't import without it
    ui.anim_sequence_import_data = anim_data  # animation transform/scale settings

    task = unreal.AssetImportTask()
    task.filename = fbx_path
    task.destination_path = "{}/{}/Animations".format(ue_skins_package_path, code_name)
    task.destination_name = "{}_Lobby_Animation".format(code_name)
    task.replace_existing = True
    task.automated = True
    task.save = True
    task.options = ui

    unreal.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])

    if task.imported_object_paths:
        for path in task.imported_object_paths:
            unreal.log("SUCCESS => {}".format(path))

            anim_sequence = unreal.load_asset(path)
            if anim_sequence and isinstance(anim_sequence, unreal.AnimSequence):
                anim_sequence.set_editor_property("retarget_source", unreal.Name(retarget_source))

                unreal.EditorAssetLibrary.save_loaded_asset(anim_sequence)
                unreal.log("RETARGET SOURCE SET => '{}' on {}".format(retarget_source, path))
            else:
                unreal.log_error("FAILED to cast or load asset as AnimSequence: {}".format(path))
    else:
        unreal.log_error("FAILED — no animation imported from {}".format(fbx_path))


def run_physics_importer(mesh_asset_name, json_path):
    physics_dest_path = "{}/{}/Meshes".format(ue_skins_package_path, code_name)
    physics_asset_name = "{}".format(os.path.splitext(os.path.basename(json_path))[0])
    skeletal_mesh_path = "{}/{}".format(physics_dest_path, mesh_asset_name)

    physics_json_path = json_path

    with open(physics_json_path, 'r') as f:
        json_content_string = f.read()

    physics_asset = None
    try:
        physics_asset = unreal.PhysicsImporter.import_physics_asset(
            json_content_string,
            physics_dest_path,
            physics_asset_name,
            skeletal_mesh_path
        )

        if physics_asset:
            unreal.log("SUCCESS => Created Physics Asset: {}/{}".format(physics_dest_path, physics_asset_name))
            unreal.log("SUCCESS => Linked to Skeletal Mesh: {}".format(skeletal_mesh_path))
        else:
            unreal.log_error("FAILED — Importer returned null. Check if JSON data matches internal structural exports.")


    except Exception as e:
        unreal.log_error("FAILED — Execution error trying to call PhysicsImporter: {}".format(str(e)))

    return physics_asset

def run_animation_importer(anim_sequence_path, json_path):
    with open(json_path, 'r') as f:
        json_content_string = f.read()

    success = False
    try:
        success = unreal.AnimationImporter.import_animation_sequence(
            json_content_string,
            anim_sequence_path
        )

        if success:
            unreal.log("SUCCESS => Imported animation data onto: {}".format(anim_sequence_path))
        else:
            unreal.log_error("FAILED — Importer returned false for: {}".format(anim_sequence_path))

    except Exception as e:
        unreal.log_error("FAILED — Execution error trying to call AnimationImporter: {}".format(str(e)))

    return success


def apply_lod_settings(asset_name):
    mesh_path = "{}/{}".format(fbx_destination_path, asset_name)
    lod_settings_path = "/Game/Characters/Player/Common/LODSettings/Medium_Player_LODSettings"

    mesh = unreal.load_asset(mesh_path)
    lod_settings_asset = unreal.load_asset(lod_settings_path)

    if mesh and lod_settings_asset:
        mesh.set_editor_property("lod_settings", lod_settings_asset)
        unreal.EditorSkeletalMeshLibrary.regenerate_lod(
            skeletal_mesh=mesh,
            new_lod_count=4,
            regenerate_even_if_imported=True,
            generate_base_lod=False
        )
        unreal.log("SUCCESS => Applied LOD Settings & 4 LODs to {}".format(asset_name))
    else:
        unreal.log_error("FAILED => Missing mesh ({}) or LODSettings asset ({})".format(mesh_path, lod_settings_path))

for name in material_names:
    safe_name = "M_None" if name.lower() == "none" else name
    create_material_instance(safe_name)

if lobby_animation_fbx_path != "":
    import_animation(lobby_animation_fbx_path)
    if lobby_animation_json_path != "":
        anim_sequence_path = "{}/{}_Lobby_Animation".format("{}/{}/Animations".format(ue_skins_package_path, code_name), code_name)
        run_animation_importer(anim_sequence_path, lobby_animation_json_path)

# Character part type of each base mesh: the C# side sends MeshPartTypes; older JSON only has the special names.
def get_mesh_part_type(index, mesh_name):
    if index < len(mesh_part_types) and mesh_part_types[index]:
        return mesh_part_types[index]
    if mesh_name == head_mesh_name:
        return "Head"
    if mesh_name == charm_mesh_name:
        return "Charm"
    if mesh_name == hat_mesh_name:
        return "Hat"
    return ""

failed_imports = []

def record_failed_import(mesh_name, fbx_path):
    failed_imports.append("{} <- {}".format(mesh_name, fbx_path))

for i in range(len(fbx_paths)):
    mesh_name = asset_names[i]
    part_type = get_mesh_part_type(i, mesh_name)
    physics_assets = []
    if mesh_name in physics_mesh_names:
        for physics_asset_path in physics_asset_paths[i]:
            physics_asset = run_physics_importer(mesh_name, physics_asset_path)
            physics_assets.append(physics_asset)

    if not import_fbx(fbx_paths[i], mesh_name,
                      use_base_head=(part_type == "Head"),
                      use_hat_skeleton=(part_type == "Hat"),
                      use_charm_skeleton=(part_type == "Charm")):
        record_failed_import(mesh_name, fbx_paths[i])
        continue

    mesh = unreal.EditorAssetLibrary.load_asset("{}/{}".format(fbx_destination_path, mesh_name))
    if not mesh:
        unreal.log_error("FAILED - FBX '{}' was imported, but mesh '{}/{}' cannot be loaded. Skipping AnimBP, materials and LODs."
                         .format(fbx_paths[i], fbx_destination_path, mesh_name))
        record_failed_import(mesh_name, fbx_paths[i])
        continue

    if part_type == "Head":
        anim_bp_path = "/Game/Base/Head/Skeleton/Base_Head_AnimBP.Base_Head_AnimBP_C"
        if (fn_version == "9.41"):
            anim_bp_path = "/Game/Modding/Base_Head/Base_Head_Modding_AnimBP.Base_Head_Modding_AnimBP_C"
        mesh.set_editor_property(
            "post_process_anim_blueprint",
            unreal.load_class(None, anim_bp_path)
        )

    elif part_type == "Charm":
        mesh.set_editor_property(
            "post_process_anim_blueprint",
            unreal.load_class(None, "/Game/Accessories/FORT_Tails/Common/Fortnite_Base_Tail_AnimBP.Fortnite_Base_Tail_AnimBP_C")
        )

    elif part_type == "Hat":
        pass

    else:
        anim_bp = create_anim_blueprint("{}_AnimBP".format(mesh_name), "{}_Skeleton".format(mesh_name))
        if anim_bp:
            unreal.PhysicsImporter.build_anim_graph(anim_bp, physics_assets)
            unreal.EditorAssetLibrary.save_loaded_asset(anim_bp)
            mesh.set_editor_property(
                "post_process_anim_blueprint",
                unreal.load_class(None, "{0}/{1}_AnimBP.{1}_AnimBP_C".format(fbx_destination_path, mesh_name))
            )
        else:
            unreal.log_error("FAILED - AnimBP for mesh '{}' was not created (FBX '{}'). The mesh is imported without a post process AnimBP."
                             .format(mesh_name, fbx_paths[i]))

    apply_materials_to_mesh(mesh_name)
    apply_lod_settings(mesh_name)
    unreal.EditorAssetLibrary.save_loaded_asset(mesh)

# Mesh-Style variants: import each variant mesh like the base mesh of the same character part type.
for i in range(len(variant_mesh_fbx_paths)):
    variant_mesh_name = variant_mesh_names[i]
    variant_part_type = variant_mesh_part_types[i] if i < len(variant_mesh_part_types) else ""
    if not import_fbx(variant_mesh_fbx_paths[i], variant_mesh_name,
                      use_base_head=(variant_part_type == "Head"),
                      use_hat_skeleton=(variant_part_type == "Hat"),
                      use_charm_skeleton=(variant_part_type == "Charm")):
        record_failed_import(variant_mesh_name, variant_mesh_fbx_paths[i])
        continue

    mesh = unreal.EditorAssetLibrary.load_asset("{}/{}".format(fbx_destination_path, variant_mesh_name))
    if not mesh:
        unreal.log_error("FAILED - variant FBX '{}' was imported, but mesh '{}/{}' cannot be loaded. Skipping AnimBP, materials and LODs."
                         .format(variant_mesh_fbx_paths[i], fbx_destination_path, variant_mesh_name))
        record_failed_import(variant_mesh_name, variant_mesh_fbx_paths[i])
        continue

    if variant_part_type == "Head":
        anim_bp_path = "/Game/Base/Head/Skeleton/Base_Head_AnimBP.Base_Head_AnimBP_C"
        if (fn_version == "9.41"):
            anim_bp_path = "/Game/Modding/Base_Head/Base_Head_Modding_AnimBP.Base_Head_Modding_AnimBP_C"
        mesh.set_editor_property(
            "post_process_anim_blueprint",
            unreal.load_class(None, anim_bp_path)
        )

    elif variant_part_type == "Charm":
        mesh.set_editor_property(
            "post_process_anim_blueprint",
            unreal.load_class(None, "/Game/Accessories/FORT_Tails/Common/Fortnite_Base_Tail_AnimBP.Fortnite_Base_Tail_AnimBP_C")
        )

    elif variant_part_type == "Hat":
        pass

    else:
        anim_bp = create_anim_blueprint("{}_AnimBP".format(variant_mesh_name), "{}_Skeleton".format(variant_mesh_name))
        if anim_bp:
            unreal.PhysicsImporter.build_anim_graph(anim_bp, [])
            unreal.EditorAssetLibrary.save_loaded_asset(anim_bp)
            mesh.set_editor_property(
                "post_process_anim_blueprint",
                unreal.load_class(None, "{0}/{1}_AnimBP.{1}_AnimBP_C".format(fbx_destination_path, variant_mesh_name))
            )
        else:
            unreal.log_error("FAILED - AnimBP for variant mesh '{}' was not created (FBX '{}'). The mesh is imported without a post process AnimBP."
                             .format(variant_mesh_name, variant_mesh_fbx_paths[i]))

    apply_materials_to_mesh(variant_mesh_name)
    apply_lod_settings(variant_mesh_name)
    unreal.EditorAssetLibrary.save_loaded_asset(mesh)

if failed_imports:
    unreal.log_error("UFMT import finished with {} failed FBX import(s): {}".format(len(failed_imports), "; ".join(failed_imports)))
else:
    unreal.log("UFMT import: all FBX imports succeeded.")

for i in range(len(diffuse_textures)):
    import_texture(diffuse_textures[i], "diffuse")

for i in range(len(mask_textures)):
    import_texture(mask_textures[i], "specular")

for i in range(len(normal_textures)):
    import_texture(normal_textures[i], "normal")

for i in range(len(specular_textures)):
    import_texture(specular_textures[i], "specular")

for i in range(len(icon_textures)):
    if icon_textures[i] != "":
        import_texture(icon_textures[i], "icon")

create_fake_cid()

unreal.EditorLoadingAndSavingUtils.save_dirty_packages(False, True)