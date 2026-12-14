#!/usr/bin/env python3
"""
Deterministic GLB -> Unity Hero Mesh (.lmesh) & 512x512 Stereo PBR Texture extractor
for LIMEN (PICO XR / Unity URP SinglePassMultiview).

Converts glTF 2.0 right-handed meshes into Unity left-handed coordinates:
  - Right-handed -> Left-handed X mirror + yaw bake so each hero front face points -Z
  - Triangle winding flipped (i0, i2, i1) for Unity CW front faces
  - UV0 V-flipped (u, 1 - v) from glTF top-left origin to Unity bottom-left origin
  - Bottom normalized flush to y = 0.0, centered in XZ, scaled to exact physical height
  - Extracts 512x512 RGBA Albedo+Smoothness (Alpha = 1 - Roughness + subtle Metallic response)
    and unit-renormalized 512x512 OpenGL tangent-space Normal map.
"""

import argparse
import io
import json
import os
import struct
import numpy as np
from PIL import Image


ASSETS = [
    {
        "glb": "p2_relic1_tower_lantern.glb",
        "mesh_out": "Hero_Relic1_TowerLantern.lmesh",
        "tex_prefix": "Limen_Relic1_TowerLantern",
        "target_height_m": 0.240,
        "yaw_deg": 270.0,  # Hero arched window + diamond medallion face -> -Z
        "smooth_floor": 0.10,
        "smooth_scale": 0.78,
        "metal_boost": 0.14,
    },
    {
        "glb": "p2_relic2_star_astrolabe.glb",
        "mesh_out": "Hero_Relic2_StarAstrolabe.lmesh",
        "tex_prefix": "Limen_Relic2_StarAstrolabe",
        "target_height_m": 0.230,
        "yaw_deg": 270.0,  # Open crescent moon + golden 8-point star face -> -Z
        "smooth_floor": 0.12,
        "smooth_scale": 0.75,
        "metal_boost": 0.12,
    },
    {
        "glb": "p2_relic3_brass_cube.glb",
        "mesh_out": "Hero_Relic3_BronzeCube.lmesh",
        "tex_prefix": "Limen_Relic3_BronzeCube",
        "target_height_m": 0.165,
        "yaw_deg": 270.0,  # Circular brass porthole + faceted amethyst crystal -> -Z
        "smooth_floor": 0.12,
        "smooth_scale": 0.74,
        "metal_boost": 0.14,
    },
    {
        "glb": "p2_attic_oil_lantern.glb",
        "mesh_out": "Hero_Attic_OilLantern.lmesh",
        "tex_prefix": "Limen_AtticOilLantern",
        "target_height_m": 0.280,
        "yaw_deg": 270.0,  # Broadside brass carrying handle arch + amber glass -> -Z
        "smooth_floor": 0.14,
        "smooth_scale": 0.72,
        "metal_boost": 0.12,
    },
]


def parse_glb(glb_path: str):
    with open(glb_path, "rb") as f:
        data = f.read()
    magic, version, total_len = struct.unpack_from("<4sII", data, 0)
    if magic != b"glTF" or version != 2:
        raise ValueError(f"Unsupported GLB header in {glb_path}: magic={magic} version={version}")

    json_len, json_type = struct.unpack_from("<II", data, 12)
    if json_type != 0x4E4F534A:
        raise ValueError(f"Expected JSON chunk in {glb_path}")
    gltf = json.loads(data[20 : 20 + json_len].decode("utf-8"))

    bin_offset = 20 + json_len
    bin_len, bin_type = struct.unpack_from("<II", data, bin_offset)
    if bin_type != 0x004E4942:
        raise ValueError(f"Expected BIN chunk in {glb_path}")
    bin_buf = data[bin_offset + 8 : bin_offset + 8 + bin_len]
    return gltf, bin_buf


def read_accessor(gltf: dict, bin_buf: bytes, acc_idx: int) -> np.ndarray:
    acc = gltf["accessors"][acc_idx]
    bv = gltf["bufferViews"][acc["bufferView"]]
    byte_off = bv.get("byteOffset", 0) + acc.get("byteOffset", 0)
    byte_stride = bv.get("byteStride", 0)

    comp_dtype = {
        5120: np.int8,
        5121: np.uint8,
        5122: np.int16,
        5123: np.uint16,
        5125: np.uint32,
        5126: np.float32,
    }[acc["componentType"]]
    num_comp = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[acc["type"]]
    count = acc["count"]
    elem_bytes = np.dtype(comp_dtype).itemsize * num_comp

    if byte_stride in (0, elem_bytes):
        arr = np.frombuffer(bin_buf, dtype=comp_dtype, count=count * num_comp, offset=byte_off)
        return arr.reshape((count, num_comp)).copy() if num_comp > 1 else arr.copy()

    out = np.empty((count, num_comp), dtype=comp_dtype)
    for i in range(count):
        row = np.frombuffer(bin_buf, dtype=comp_dtype, count=num_comp, offset=byte_off + i * byte_stride)
        out[i] = row
    return out if num_comp > 1 else out.reshape((count,))


def read_image(gltf: dict, bin_buf: bytes, img_idx: int) -> Image.Image:
    img_desc = gltf["images"][img_idx]
    bv = gltf["bufferViews"][img_desc["bufferView"]]
    off = bv.get("byteOffset", 0)
    length = bv["byteLength"]
    return Image.open(io.BytesIO(bin_buf[off : off + length])).convert("RGB")


def process_asset(spec: dict, input_dir: str, mesh_dir: str, tex_dir: str, tex_size: int):
    glb_path = os.path.join(input_dir, spec["glb"])
    gltf, bin_buf = parse_glb(glb_path)

    prim = gltf["meshes"][0]["primitives"][0]
    attrs = prim["attributes"]
    pos = read_accessor(gltf, bin_buf, attrs["POSITION"]).astype(np.float32)
    nrm = read_accessor(gltf, bin_buf, attrs["NORMAL"]).astype(np.float32)
    uv = read_accessor(gltf, bin_buf, attrs["TEXCOORD_0"]).astype(np.float32)
    idx = read_accessor(gltf, bin_buf, prim["indices"]).astype(np.uint32).reshape((-1, 3))

    # 1. Right-handed glTF -> Left-handed Unity mirror on X
    upos = pos.copy()
    upos[:, 0] = -upos[:, 0]
    unrm = nrm.copy()
    unrm[:, 0] = -unrm[:, 0]

    # 2. Bake yaw rotation around +Y (Unity LH: x' = x*cos + z*sin, z' = -x*sin + z*cos)
    rad = np.radians(spec["yaw_deg"])
    c, s = float(np.cos(rad)), float(np.sin(rad))
    rx = upos[:, 0] * c + upos[:, 2] * s
    rz = -upos[:, 0] * s + upos[:, 2] * c
    upos[:, 0], upos[:, 2] = rx, rz

    rnx = unrm[:, 0] * c + unrm[:, 2] * s
    rnz = -unrm[:, 0] * s + unrm[:, 2] * c
    unrm[:, 0], unrm[:, 2] = rnx, rnz
    nlen = np.linalg.norm(unrm, axis=1, keepdims=True)
    unrm = unrm / np.maximum(nlen, 1e-8)

    # 3. Flip triangle winding for Unity LH CW front faces
    uidx = idx[:, [0, 2, 1]].copy()

    # Validate front-face winding consistency against vertex normals
    v0, v1, v2 = upos[uidx[:, 0]], upos[uidx[:, 1]], upos[uidx[:, 2]]
    fn = np.cross(v1 - v0, v2 - v0)
    fn_unit = fn / np.maximum(np.linalg.norm(fn, axis=1, keepdims=True), 1e-12)
    vn_sum = unrm[uidx[:, 0]] + unrm[uidx[:, 1]] + unrm[uidx[:, 2]]
    winding_ok_pct = float((np.sum(fn_unit * vn_sum, axis=1) > 0).mean() * 100.0)

    # 4. Normalize: bottom flush at y = 0.0, centered in XZ, exact physical height
    min_xyz = upos.min(axis=0)
    max_xyz = upos.max(axis=0)
    height = float(max_xyz[1] - min_xyz[1])
    if height < 1e-6:
        raise ValueError(f"Degenerate mesh height in {glb_path}")
    scale = spec["target_height_m"] / height
    mid_x = 0.5 * float(min_xyz[0] + max_xyz[0])
    mid_z = 0.5 * float(min_xyz[2] + max_xyz[2])
    upos[:, 0] = (upos[:, 0] - mid_x) * scale
    upos[:, 1] = (upos[:, 1] - float(min_xyz[1])) * scale
    upos[:, 2] = (upos[:, 2] - mid_z) * scale

    # 5. Flip UV V from glTF top-left (v=0 top) to Unity bottom-left (v=0 bottom)
    uuv = uv.copy()
    uuv[:, 1] = 1.0 - uuv[:, 1]

    # Write compact binary .lmesh file (Editor-only source asset)
    os.makedirs(mesh_dir, exist_ok=True)
    mesh_path = os.path.join(mesh_dir, spec["mesh_out"])
    vert_count = int(upos.shape[0])
    idx_flat = uidx.reshape((-1,)).astype(np.uint32)
    idx_count = int(idx_flat.shape[0])
    with open(mesh_path, "wb") as f:
        f.write(struct.pack("<4sIII", b"LME1", vert_count, idx_count, 0))
        f.write(upos.astype("<f4").tobytes())
        f.write(unrm.astype("<f4").tobytes())
        f.write(uuv.astype("<f4").tobytes())
        f.write(idx_flat.astype("<u4").tobytes())

    # 6. Extract & resize 512x512 Albedo+Smoothness RGBA and unit-renormalized Normal RGB
    mat = gltf["materials"][prim.get("material", 0)]
    pbr = mat["pbrMetallicRoughness"]
    alb_src = gltf["textures"][pbr["baseColorTexture"]["index"]]["source"]
    mr_src = gltf["textures"][pbr["metallicRoughnessTexture"]["index"]]["source"]
    nrm_src = gltf["textures"][mat["normalTexture"]["index"]]["source"]

    alb_img = read_image(gltf, bin_buf, alb_src).resize((tex_size, tex_size), Image.LANCZOS)
    mr_img = read_image(gltf, bin_buf, mr_src).resize((tex_size, tex_size), Image.LANCZOS)
    nrm_img = read_image(gltf, bin_buf, nrm_src).resize((tex_size, tex_size), Image.LANCZOS)

    alb_arr = np.array(alb_img, dtype=np.uint8)
    mr_arr = np.array(mr_img, dtype=np.float32) / 255.0
    rough = mr_arr[:, :, 1]
    metal = mr_arr[:, :, 2]
    smooth = np.clip(
        spec["smooth_floor"] + spec["smooth_scale"] * (1.0 - rough) + spec["metal_boost"] * metal,
        0.08,
        0.95,
    )
    alpha_u8 = np.clip(np.round(smooth * 255.0), 0, 255).astype(np.uint8)
    rgba = np.dstack([alb_arr, alpha_u8])

    # Unit-renormalize downsampled OpenGL tangent-space normal map
    nrm_arr = (np.array(nrm_img, dtype=np.float32) / 255.0) * 2.0 - 1.0
    nrm_arr[:, :, 2] = np.maximum(nrm_arr[:, :, 2], 0.05)
    nrm_len = np.linalg.norm(nrm_arr, axis=2, keepdims=True)
    nrm_unit = nrm_arr / np.maximum(nrm_len, 1e-6)
    nrm_u8 = np.clip(np.round((nrm_unit * 0.5 + 0.5) * 255.0), 0, 255).astype(np.uint8)

    os.makedirs(tex_dir, exist_ok=True)
    alb_out = os.path.join(tex_dir, f"{spec['tex_prefix']}_Albedo.png")
    nrm_out = os.path.join(tex_dir, f"{spec['tex_prefix']}_Normal.png")
    Image.fromarray(rgba, mode="RGBA").save(alb_out, optimize=True)
    Image.fromarray(nrm_u8, mode="RGB").save(nrm_out, optimize=True)

    bmin = upos.min(axis=0)
    bmax = upos.max(axis=0)
    print(
        f"[OK] {spec['glb']} -> {spec['mesh_out']} ({vert_count} verts, {idx_count // 3} tris, "
        f"winding={winding_ok_pct:.1f}%, bounds=({bmax[0]-bmin[0]:.3f}x{bmax[1]-bmin[1]:.3f}x{bmax[2]-bmin[2]:.3f}m, "
        f"yMin={bmin[1]:.5f})) | {tex_size}px Albedo({os.path.getsize(alb_out)//1024}KB) + Normal({os.path.getsize(nrm_out)//1024}KB)"
    )


def main():
    parser = argparse.ArgumentParser(description="Extract hero GLBs to Unity .lmesh + 512x512 stereo PBR PNGs.")
    parser.add_argument("--input-dir", required=True, help="Directory containing the 4 source .glb files")
    parser.add_argument(
        "--project-root",
        default=os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
        help="Unity project root directory",
    )
    parser.add_argument("--tex-size", type=int, default=512, help="Output texture resolution (default: 512)")
    args = parser.parse_args()

    mesh_dir = os.path.join(args.project_root, "Assets", "Limen", "Editor", "HeroMeshes")
    tex_dir = os.path.join(args.project_root, "Assets", "Limen", "Textures")

    for spec in ASSETS:
        process_asset(spec, args.input_dir, mesh_dir, tex_dir, args.tex_size)


if __name__ == "__main__":
    main()
