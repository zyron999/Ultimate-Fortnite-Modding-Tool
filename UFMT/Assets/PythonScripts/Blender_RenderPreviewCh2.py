import bpy
import sys
import math
import traceback
import json
import base64
import struct
import shutil
from pathlib import Path
from tempfile import TemporaryDirectory
from time import perf_counter
from contextlib import contextmanager

# Debug timings
profile_timings = {
    "Initial scene setup": 0.0,
    "PSK mesh import": 0.0,
    "PSA frame extraction": 0.0,
    "PSA animation import": 0.0,
    "Character assembly and pose": 0.0,
    "Texture loading": 0.0,
    "Material nodes/setup": 0.0,
    "Camera, lighting, compositor": 0.0,
    "Rendering and PNG save": 0.0,
}


@contextmanager
def profile_stage(name):
    start = perf_counter()
    try:
        yield
    finally:
        profile_timings[name] += perf_counter() - start


# PSA section and sequence layouts used by the stock PSK/PSA addon.
# Keep the original raw bone records and sampled key bytes unchanged.
_PSA_HEADER = struct.Struct("<20siii")
_PSA_SEQUENCE_SIZE = 168


def write_single_frame_psa(source_path, target_path, frame):
    """Write a temporary PSA with one source keyframe per sequence."""
    source_path = Path(source_path)
    target_path = Path(target_path)
    sections = {}
    file_size = source_path.stat().st_size

    with source_path.open("rb") as source:
        while source.tell() < file_size:
            raw_header = source.read(_PSA_HEADER.size)
            if len(raw_header) != _PSA_HEADER.size:
                raise ValueError("Incomplete PSA section header")

            raw_name, flags, size, count = _PSA_HEADER.unpack(raw_header)
            name = raw_name.split(b"\0", 1)[0].decode("ascii")
            offset = source.tell()
            if size < 0 or count < 0 or offset + size * count > file_size:
                raise ValueError(f"Invalid PSA section: {name}")
            if name in sections:
                raise ValueError(f"Duplicate PSA section: {name}")

            sections[name] = (raw_name, flags, size, count, offset)
            source.seek(size * count, 1)

        required = {"ANIMHEAD", "BONENAMES", "ANIMINFO", "ANIMKEYS"}
        if not required.issubset(sections) or set(sections) - required - {"SCALEKEYS"}:
            raise ValueError("Unsupported PSA section layout")

        _, _, head_size, head_count, _ = sections["ANIMHEAD"]
        _, _, bone_size, bone_count, _ = sections["BONENAMES"]
        _, _, sequence_size, sequence_count, sequence_offset = sections["ANIMINFO"]
        _, _, key_size, key_count, key_offset = sections["ANIMKEYS"]
        if (head_size != 0 or head_count != 0 or bone_size != 120 or bone_count < 1
                or sequence_size != _PSA_SEQUENCE_SIZE or sequence_count < 1
                or key_size != 32):
            raise ValueError("Unsupported PSA record sizes")

        scale_section = sections.get("SCALEKEYS")
        if scale_section and scale_section[3] and scale_section[2] != 16:
            raise ValueError("Unsupported PSA scale key size")

        def read_at(offset, size):
            source.seek(offset)
            data = source.read(size)
            if len(data) != size:
                raise ValueError("Incomplete PSA section")
            return data

        def whole_section(name):
            _, _, size, count, offset = sections[name]
            return read_at(offset, size * count)

        sequence_data = whole_section("ANIMINFO")
        sequences = [
            bytearray(sequence_data[i * sequence_size:(i + 1) * sequence_size])
            for i in range(sequence_count)
        ]

        # Match the stock reader's correction for old CUE4Parse exports
        first_start, first_count = struct.unpack_from("<ii", sequences[0], 160)
        repair_frame_offsets = first_start == first_count
        repaired_start = 0

        selected_keys = []
        selected_scales = []
        for index, sequence in enumerate(sequences):
            sequence_bones = struct.unpack_from("<i", sequence, 128)[0]
            start, count = struct.unpack_from("<ii", sequence, 160)
            if repair_frame_offsets:
                start = repaired_start
                repaired_start += count
            if sequence_bones != bone_count or start < 0 or count < 1:
                raise ValueError("Unsupported PSA sequence bone/animation layout")
            if (start + count) * bone_count > key_count:
                raise ValueError("PSA sequence exceeds the key section")

            source_frame = start + min(max(int(frame), 0), count - 1)
            key_index = source_frame * bone_count
            selected_keys.append(read_at(
                key_offset + key_index * key_size, bone_count * key_size
            ))

            if scale_section and scale_section[3]:
                _, _, scale_size, scale_count, scale_offset = scale_section
                if (start + count) * bone_count > scale_count:
                    raise ValueError("PSA sequence exceeds the scale key section")
                selected_scales.append(read_at(
                    scale_offset + key_index * scale_size, bone_count * scale_size
                ))

            # Update sequence metadata for the compact file and preserve its
            # name, original FPS, and every other field not related to length
            struct.pack_into("<i", sequence, 140, bone_count)  # key quota
            struct.pack_into("<f", sequence, 148, 1.0)        # track time
            struct.pack_into("<ii", sequence, 160, index, 1)  # first frame, count

        bones = whole_section("BONENAMES")

    with target_path.open("wb") as target:
        def write_section(name, payload, count):
            raw_name, flags, size, _, _ = sections[name]
            target.write(_PSA_HEADER.pack(raw_name, flags, size, count))
            target.write(payload)

        write_section("ANIMHEAD", b"", 0)
        write_section("BONENAMES", bones, bone_count)
        write_section("ANIMINFO", b"".join(sequences), sequence_count)
        write_section("ANIMKEYS", b"".join(selected_keys), bone_count * sequence_count)
        if scale_section is not None:
            write_section("SCALEKEYS", b"".join(selected_scales),
                          bone_count * sequence_count if selected_scales else 0)


def import_preview_psa(psa_path, frame):
    """Use the installed addon unchanged, falling back for unsupported files."""
    pre_import_actions = set(bpy.data.actions)
    try:
        last = bpy.context.window_manager.operator_properties_last("psa.import_file")
        if last is not None and getattr(last, "fps_source", "SEQUENCE") != "SEQUENCE":
            raise ValueError("PSA importer uses a non-sequence FPS setting")

        with TemporaryDirectory(prefix="UFMT_PSA_", ignore_cleanup_errors=True) as temp_dir:
            source = Path(psa_path)
            cropped_psa = Path(temp_dir) / source.name
            with profile_stage("PSA frame extraction"):
                write_single_frame_psa(source, cropped_psa, frame)
                config = source.with_suffix(".config")
                if config.is_file():
                    shutil.copyfile(config, cropped_psa.with_suffix(".config"))

            with profile_stage("PSA animation import"):
                result = bpy.ops.psa.import_file(
                    filepath=str(cropped_psa), fps_source="SEQUENCE"
                )
            if "FINISHED" not in result or not any(a not in pre_import_actions for a in bpy.data.actions):
                raise RuntimeError("The single-frame PSA did not import an action")
            return
    except Exception as exc:
        # Remove partial actions before retrying the original import
        for action in list(bpy.data.actions):
            if action not in pre_import_actions:
                bpy.data.actions.remove(action)
        profile_timings["PSA fallback (full import)"] = 0.0
        print(f"Single-frame PSA unavailable; importing original: {exc}")

        with profile_stage("PSA fallback (full import)"):
            bpy.ops.psa.import_file(filepath=psa_path)


initial_start = perf_counter()

bpy.ops.object.select_all(action="SELECT")
bpy.ops.object.delete()

encoded_data = sys.argv[-1]

decoded_bytes = base64.b64decode(encoded_data)
data = json.loads(decoded_bytes)

psk_files = data.get("Psks")
material_names = data.get("Materials")
texture_files = data.get("Textures")
swizzle_data = data.get("Swizzle")
gender = data.get("Gender")
render_path = data.get("RenderPath")
psa_path = data.get("LobbyAnimPath")
head_psk = data.get("HeadPsk")


bpy.context.scene.frame_set(25)
bpy.context.scene.eevee.taa_render_samples = 16
character_collection = bpy.data.collections.new("CharacterCollection")
bpy.context.scene.collection.children.link(character_collection)
default_collection = bpy.data.collections.get("Collection")
profile_timings["Initial scene setup"] = perf_counter() - initial_start

parts_start = perf_counter()
armatures = []

# Import all character parts first, without importing their animations
for psk_path in psk_files:
    try:
        # scale=0.01 replaces bScaleDown=True in newer operators
        with profile_stage("PSK mesh import"):
            bpy.ops.psk.import_file(
                filepath=psk_path,
                scale=0.01,
                should_import_shape_keys=False,
                should_import_vertex_colors=False,
                should_import_extra_uvs=False
            )

        obj = bpy.context.active_object
        if obj and obj.type == 'ARMATURE':
            armatures.append((psk_path, obj))
    except Exception as e:
        print(f"FAILED TO PROCESS: {psk_path}\nError: {e}")

if not armatures:
    raise RuntimeError("No character armatures were imported.")

# Import PSA anim once using the first non head armature as a reference
# should be Body, since UFMT grabs body first
reference_obj = next(
    (obj for psk_path, obj in armatures if psk_path != head_psk),
    armatures[0][1]
)
bpy.ops.object.select_all(action="DESELECT")
reference_obj.select_set(True)
bpy.context.view_layer.objects.active = reference_obj

pre_import_actions = set(bpy.data.actions)
import_preview_psa(psa_path, frame=25)

new_actions = [action for action in bpy.data.actions if action not in pre_import_actions]
if not new_actions:
    raise RuntimeError(f"No action was imported from {psa_path}")

shared_action = new_actions[0]

# Link the same action to every compatible armature instead of re-importing it (saved a lot of time here)
for psk_path, obj in armatures:
    try:
        action = shared_action.copy() if psk_path == head_psk else shared_action

        if not obj.animation_data:
            obj.animation_data_create()
        obj.animation_data.action = action

        # Since blender 4.5 uses action slots, select this action's slot
        # rather than relying on an automatic match to the object's name
        if action.slots:
            obj.animation_data.action_slot = action.slots[0]

        if psk_path == head_psk:
            head_bone_name = "head"

            if obj.animation_data and obj.animation_data.action:
                action = obj.animation_data.action
                head_bone = obj.pose.bones.get(head_bone_name)

                if head_bone:
                    head_family = [b.name for b in head_bone.children_recursive]

                    for layer in action.layers:
                        for strip in layer.strips:
                            if strip.type == 'KEYFRAME':
                                for channelbag in strip.channelbags:
                                    for fc in reversed(channelbag.fcurves):
                                        if 'pose.bones["' in fc.data_path:
                                            bone_name = fc.data_path.split('"')[1]
                                            if bone_name in head_family:
                                                channelbag.fcurves.remove(fc)

                    for name in head_family:
                        if name in obj.pose.bones:
                            obj.pose.bones[name].matrix_basis.identity()

                    print(f"Cleaned head animations for: {obj.name}")
    except Exception as e:
        print(f"FAILED TO APPLY ANIMATION: {psk_path}\nError: {e}")

bpy.context.scene.frame_set(25)
for obj in bpy.context.scene.collection.objects:
    bpy.context.scene.collection.objects.unlink(obj)
    character_collection.objects.link(obj)

profile_timings["Character assembly and pose"] = max(
    0.0, perf_counter() - parts_start
    - profile_timings["PSK mesh import"] - profile_timings["PSA frame extraction"]
    - profile_timings["PSA animation import"]
    - profile_timings.get("PSA fallback (full import)", 0.0)
)

materials_start = perf_counter()
for material_name in material_names:
    mat = bpy.data.materials.get(material_name)
    try:
        if mat.name in material_names:
            matIndex = material_names.index(mat.name)
            mat.use_nodes = True
            nodes = mat.node_tree.nodes
            links = mat.node_tree.links
            swizzle_material = swizzle_data[matIndex]

            bsdf = next((n for n in nodes if n.type == 'BSDF_PRINCIPLED'), None)

            if bsdf:
                if not any(n.type == 'ShaderNodeMix' for n in nodes):
                    multiplyNode = nodes.new('ShaderNodeMix')
                    multiplyNode.data_type = 'RGBA'
                    multiplyNode.blend_type = 'MULTIPLY'
                    multiplyNode.inputs[0].default_value = 1
                    links.new(multiplyNode.outputs['Result'], bsdf.inputs['Base Color'])

                    diffuseTexture = nodes.new("ShaderNodeTexImage")
                    links.new(diffuseTexture.outputs['Color'], multiplyNode.inputs['A'])

                    normalTexture = nodes.new("ShaderNodeTexImage")
                    normalMap = nodes.new("ShaderNodeNormalMap")
                    links.new(normalTexture.outputs['Color'], normalMap.inputs['Color'])
                    links.new(normalMap.outputs['Normal'], bsdf.inputs['Normal'])

                    specularTexture = nodes.new("ShaderNodeTexImage")
                    separateColor = nodes.new('ShaderNodeSeparateColor')

                    maskTexture = nodes.new("ShaderNodeTexImage")
                    colorRamp = nodes.new("ShaderNodeValToRGB")
                    links.new(maskTexture.outputs['Color'], colorRamp.inputs['Fac'])
                    links.new(colorRamp.outputs['Color'], multiplyNode.inputs['B'])

                    links.new(specularTexture.outputs['Color'], separateColor.inputs['Color'])
                    if swizzle_material:
                        links.new(separateColor.outputs['Green'], bsdf.inputs['Roughness'])
                        links.new(separateColor.outputs['Blue'], bsdf.inputs['Metallic'])
                    else:
                        links.new(separateColor.outputs['Blue'], bsdf.inputs['Roughness'])
                        links.new(separateColor.outputs['Green'], bsdf.inputs['Metallic'])
                    links.new(separateColor.outputs['Red'], bsdf.inputs['Specular IOR Level'])  # IOR Level

                    base_idx = matIndex * 4
                    with profile_stage("Texture loading"):
                        diffuseTexture.image = bpy.data.images.load(texture_files[base_idx])
                        maskTexture.image = bpy.data.images.load(texture_files[base_idx + 1])
                        normalTexture.image = bpy.data.images.load(texture_files[base_idx + 2])
                        specularTexture.image = bpy.data.images.load(texture_files[base_idx + 3])

                    normalTexture.image.colorspace_settings.name = 'Non-Color'
                    specularTexture.image.colorspace_settings.name = 'Non-Color'
                    maskTexture.image.colorspace_settings.name = 'Non-Color'

    except Exception as e:
        error_info = traceback.format_exc()

profile_timings["Material nodes/setup"] = max(
    0.0, perf_counter() - materials_start - profile_timings["Texture loading"]
)

scene_start = perf_counter()
cam_data = bpy.data.cameras.new("cameraData")
cam_obj = bpy.data.objects.new("camera", cam_data)
bpy.context.collection.objects.link(cam_obj)
cam_obj.location = (-0.163458, -5.94001, 1.62492)
cam_obj.rotation_euler[0] = math.radians(82.7301)
cam_obj.rotation_euler[1] = math.radians(0)
cam_obj.rotation_euler[2] = math.radians(3.2)
bpy.context.scene.camera = cam_obj

sun_data = bpy.data.lights.new(name="sun_data", type="SUN")
sun_obj = bpy.data.objects.new("SunLight", sun_data)
bpy.context.collection.objects.link(sun_obj)
sun_data.energy = 4
sun_obj.rotation_euler[0] = math.radians(9.90522)
sun_obj.rotation_euler[1] = math.radians(56.6127)
sun_obj.rotation_euler[2] = math.radians(70.3923)

area1_data = bpy.data.lights.new(name="area1_data", type="AREA")
area1_obj = bpy.data.objects.new("area1", area1_data)
character_collection.objects.link(area1_obj)
area1_obj.location = (-0.790322, 0.388373, 1.90285)
area1_obj.rotation_euler[0] = math.radians(-26.7347)
area1_obj.rotation_euler[1] = math.radians(-69.034)
area1_obj.rotation_euler[2] = math.radians(-3.5952)
area1_data.energy = 30
area1_data.size = 0.67

area2_data = bpy.data.lights.new(name="area2_data", type="AREA")
area2_obj = bpy.data.objects.new("area2", area2_data)
bpy.context.collection.objects.link(area2_obj)
area2_obj.location = (0.763212, 0.402607, 0.626726)
area2_obj.rotation_euler[0] = math.radians(72.6652)
area2_obj.rotation_euler[1] = math.radians(38.7354)
area2_obj.rotation_euler[2] = math.radians(137.142)
area2_data.energy = 10
area2_data.size = 0.68

area3_data = bpy.data.lights.new(name="area3_data", type="AREA")
area3_obj = bpy.data.objects.new("area3", area3_data)
bpy.context.collection.objects.link(area3_obj)
area3_obj.location = (-0.041041, -1.16674, 1.59209)
area3_obj.rotation_euler[0] = math.radians(85.85)
area3_obj.rotation_euler[1] = math.radians(-0.115121)
area3_obj.rotation_euler[2] = math.radians(0.002299)
area3_data.energy = 17.2
area3_data.size = 1

area4_data = bpy.data.lights.new(name="area4_data", type="AREA")
area4_obj = bpy.data.objects.new("area4", area4_data)
bpy.context.collection.objects.link(area4_obj)
area4_obj.location = (0.833295, 0.594419, 1.24294)
area4_obj.rotation_euler[0] = math.radians(96.4921)
area4_obj.rotation_euler[1] = math.radians(100.761)
area4_obj.rotation_euler[2] = math.radians(138.723)
area4_data.energy = 5.7
area4_data.size = 1
area4_data.color = (0, 0.238, 0.815)

area1_obj.light_linking.receiver_collection = bpy.data.collections.new("area1_receivers")
area1_obj.light_linking.receiver_collection = character_collection
area2_obj.light_linking.receiver_collection = bpy.data.collections.get("area1_receivers")
area2_obj.light_linking.receiver_collection = character_collection
area3_obj.light_linking.receiver_collection = bpy.data.collections.get("area1_receivers")
area3_obj.light_linking.receiver_collection = character_collection
area4_obj.light_linking.receiver_collection = bpy.data.collections.get("area1_receivers")
area4_obj.light_linking.receiver_collection = character_collection


bpy.ops.mesh.primitive_plane_add(size=2.0, enter_editmode=False, align='WORLD', location=(0, 0, 0))
shadow_catcher = bpy.context.active_object
shadow_catcher.scale = (5,5,5)
sc_mat = bpy.data.materials.new("ScMaterial")
sc_mat.use_nodes = True
sc_mat_nodes = sc_mat.node_tree.nodes
sc_mat_links = sc_mat.node_tree.links

color_ramp = sc_mat_nodes.new('ShaderNodeValToRGB')
cr_elements = color_ramp.color_ramp.elements
cr_elements[0].color = (1.0, 1.0, 1.0, 1.0)
cr_elements[1].color = (0.0, 0.0, 0.0, 1.0)
cr_elements[1].position = 0.53091

shader_to_rgb = sc_mat_nodes.new('ShaderNodeShaderToRGB')
diffuse_bsdf = sc_mat_nodes.new('ShaderNodeBsdfDiffuse')

principled_bsdf = sc_mat_nodes.get('Principled BSDF')
principled_bsdf.inputs['Roughness'].default_value = 1.0
principled_bsdf.inputs['Specular IOR Level'].default_value = 0.0 #Specular IOR Level
principled_bsdf.inputs['Base Color'].default_value = (0,0,0,0)

sc_mat_links.new(diffuse_bsdf.outputs['BSDF'], shader_to_rgb.inputs['Shader'])
sc_mat_links.new(shader_to_rgb.outputs['Color'], color_ramp.inputs['Fac'])
sc_mat_links.new(shader_to_rgb.outputs['Color'], color_ramp.inputs['Fac'])
sc_mat_links.new(color_ramp.outputs['Color'], principled_bsdf.inputs['Alpha'])


sc_mat.surface_render_method = 'BLENDED'
shadow_catcher.data.materials.append(sc_mat)

world_data = bpy.context.scene.world
world_data.use_nodes = True
bg_node = world_data.node_tree.nodes.get("Background")
bg_node.inputs['Strength'].default_value = 0.5
bg_node.inputs['Color'].default_value = (1, 1, 1, 1)

bpy.context.scene.render.film_transparent = True

bpy.context.scene.view_settings.look = "AgX - High Contrast"

tree = bpy.data.node_groups.new("Compositing Nodetree", "CompositorNodeTree")
bpy.context.scene.compositing_node_group = tree

render_layers = tree.nodes.new(type="CompositorNodeRLayers")
hue_sat = tree.nodes.new(type="CompositorNodeHueSat")
group_output = tree.nodes.new(type="NodeGroupOutput")
tree.interface.new_socket(name="Image", in_out="OUTPUT", socket_type="NodeSocketColor")

hue_sat.inputs["Saturation"].default_value = 1.1

tree.links.new(render_layers.outputs["Image"], hue_sat.inputs["Image"])
tree.links.new(hue_sat.outputs["Image"], group_output.inputs["Image"])

render = bpy.context.scene.render
render.filepath = render_path
render.image_settings.file_format = 'PNG'
render.resolution_x = 2560
render.resolution_y = 1440
render.resolution_percentage = 80
render.image_settings.compression = 0
profile_timings["Camera, lighting, compositor"] = perf_counter() - scene_start
with profile_stage("Rendering and PNG save"):
    bpy.ops.render.render(write_still=True)
