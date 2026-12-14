# 二次开发指南 · Secondary Development Guide —《阈界 LIMEN》

> **Target Engine**: Unity 6 (`6000.3.25f1`) + URP `17.3.0` + PICO OpenXR (`SinglePassMultiview`)  
> **Companion VibeLab Publish Repo**: [Oliver-Luo/limen-vr](https://github.com/Oliver-Luo/limen-vr)

本指南面向希望直接复用《阈界 LIMEN》单通道立体 Stencil 传送门、18 枚 VR 着色器、程序化倒角几何管线或自动化验证门禁的开发者。

---

## 1. 环境准备与打开工程 / Opening in Unity 6

1. 安装 **Unity 6000.3.25f1**（勾选 Android Build Support + OpenJDK + Android SDK & NDK）。
2. 克隆本仓库并在 Unity Hub 中以项目目录打开（确保本机已安装 Git，Unity Package Manager 会自动从 `https://github.com/Pico-Developer/PICO-Unity-SDK.git` 与 `packages.unity.com` 解析 `Packages/manifest.json` 依赖）。
3. 首次导入完成后，打开主场景 `Assets/Scenes/LimenMain.unity`，或通过顶部菜单直接重建与校验：
   - `LIMEN -> 1. Build Scene Only`（`LimenSceneBuilder.BuildSceneOnly`）
   - `LIMEN -> 2. Validate Project`（`LimenSceneBuilder.ValidateProject`）
   - `LIMEN -> 4. Run v5.0.0 Automated Verifier`（`LimenV2Verifier.RunAll`）
   - `LIMEN -> 5. Build Scene + Validate + Run v5.0.0 Verifier`（`LimenV2Verifier.BuildAndVerifyAll`）

> **提示**：仓库未提交 `Library/` 与 `Builds/`，首次打开 Unity 会自动重建 `Library/` 缓存；若无 PICO 真机，也可在 Editor 中直接运行完整离线验证套件与 FakeRig 探针。

---

## 2. 复用核心模块 / Reusing Core Modules

### 模块 A：18 枚 Single-Pass Multiview 立体着色器与公共库

- **路径**：`Assets/Limen/Shaders/LimenCommon.hlsl` 与 `Assets/Limen/Shaders/LIMEN_*.shader`（共 18 枚）。
- **设计约束**：所有着色器均显式包含完整 VR 单通道立体宏（`UNITY_VERTEX_INPUT_INSTANCE_ID`、`UNITY_VERTEX_OUTPUT_STEREO`、`UNITY_SETUP_INSTANCE_ID`、`UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO`、`UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX`），在关闭 HDR（防移动端带宽抖动）与 MSAA 4x 下使用 `LimenIGN()` 消除 8-bit 色阶断层，并内置 `_StencilRef` / `_StencilComp` 属性直接接入传送门裁剪。
- **直接复用方式**：
  1. 将 `Assets/Limen/Shaders/` 整体复制到目标 URP OpenXR 工程。
  2. 为任意材质选用 `Limen/TriTone`：设置 `_UsePbrTex = 0` 为三色调顶点 AO 建筑着色，`1` 为三平面无缝纹理 PBR，`2` 为切线空间 UV PBR；开启 `_AtticLocalLights = 1` 可获得零新增实时光源 Renderer 的解析冷暖局域光。
  3. 需要体积光柱或水面镜面反射时，直接复用 `LIMEN_LighthouseBeam.shader`（单 Renderer 卷动噪声光锥，无过曝白斑）与 `LIMEN_WaterMirror.shader`。

### 模块 B：非欧立体 Stencil 传送门（无需 RenderTexture）

- **路径**：
  - 控制器：`Assets/Limen/Scripts/LimenPortalController.cs`
  - 模板写入与深度清理：`Assets/Limen/Shaders/LIMEN_PortalMask.shader`、`Assets/Limen/Shaders/LIMEN_PortalDepthClear.shader`
- **原理**：
  - 阁楼处于主世界（`StencilRef = 0`, `StencilComp = Always`）；每扇传送门前景使用 `LIMEN_PortalMask` 写入对应 `StencilRef`（1 = 巨城，2 = 静海，3 = 背面），随后仅在匹配的 Stencil 像素内渲染异世界几何与天空盒。
  - 当 `LimenPortalController` 检测到 `hmdCamera` 跨过 `PortalGate.portalPlane` 阈值平面时，零延迟切换 `ActiveWorld`，并自动将身后门洞翻转为回望阁楼的 Return Portal（`ReturnAtticStencilRef = 4`）。
- **扩展新传送门**：在场景中新增一个 `WorldMaterialGroup` 与 `PortalGate`，为其所有材质统一设置新的 `_StencilRef`（如 `5`），并注册到 `LimenPortalController` 即可，全程 **0 次离屏 RenderTexture 渲染开销**。

### 模块 C：零裸方块程序化几何与 GLB Hero 模型导入管线

- **路径**：
  - 程序化倒角几何与纹理：`Assets/Limen/Scripts/ProceduralGeometry.cs`
  - 场景一键烘焙器：`Assets/Editor/LimenSceneBuilder.cs`
  - GLB → `.lmesh` 离线提取脚本：`Tools/extract_hero_glbs.py`
- **复用方式**：
  - 调用 `ProceduralGeometry` 的倒角盒体、平滑放样（`AddSmoothLoftedLimb`）与水下镜像复制（`AppendMirroredCopy`）构建自带烘焙顶点 AO 的建筑与微缩模型。
  - 若要替换或新增 3D 雕塑模型（如通过 PICO AI Generation Service 生成的 `.glb`），运行 `Tools/extract_hero_glbs.py --input-dir <glb_dir> --tex-size 512` 导出左手系归一化 `.lmesh` 与 512×512 `Albedo+Smoothness` / `Normal` PNG，再由 `LimenSceneBuilder` 烘焙为 Unity `Mesh` 资产。

### 模块 D：原子持久化存档与零 GC 回响协议

- **路径**：
  - 存档状态机：`Assets/Limen/Scripts/LimenPersistence.cs`（Schema v2，临时文件原子落盘 + 损坏 JSON 自动降级容错）
  - 零 GC 音频合成：`Assets/Limen/Scripts/ProceduralAudioSynth.cs`（运行期通过 `AudioClip.Create` 合成音轨与空间音效）
  - 零分配二进制协议：`Assets/Limen/Scripts/LimenEchoProtocol.cs`（与 Go 中继及 Web3D 端共享的 `LIMEN_ECHO_PROTOCOL_V1` 小端序编解码器，不含任何 PII 或文本）

---

## 3. 运行自动化编辑器验证 / Running Automated Verification

在终端通过 Unity Batchmode 无头运行全套 v5.0.0 自动化门禁（macOS 示例路径，请按本机 Unity 安装位置调整）：

```bash
UNITY_BIN="/Applications/Unity/Hub/Editor/6000.3.25f1/Unity.app/Contents/MacOS/Unity"

# 1. 仅运行全量 v5.0.0 自动化验证（18 立体着色器宏、96 Renderer 预算、9/9 存档容错、72Hz 终章漂移、协议往返与权限审计）
"$UNITY_BIN" -batchmode -quit -nographics \
  -projectPath "$(pwd)" \
  -executeMethod LimenV2Verifier.RunAll \
  -logFile -

# 2. 完整重建场景 + 工程校验 + 运行全部 v5.0.0 验证门禁
"$UNITY_BIN" -batchmode -quit -nographics \
  -projectPath "$(pwd)" \
  -executeMethod LimenV2Verifier.BuildAndVerifyAll \
  -logFile -
```

验证通过后日志将输出 `[LIMEN_V5_VERIFIER] ALL GATES PASSED`，并检查：
- 18 枚自定义着色器 100% 具备完整 `SinglePassMultiview` 立体宏；
- 全部状态峰值活跃 Renderer `<= 96`，三尺度巨手严格为 `3` 个 Renderer；
- 9/9 持久化往返与损坏 JSON 降级用例通过；
- 10 次连续 72 Hz 终章时序漂移 `<= 1.0` 帧；
- `AndroidManifest` 仅包含 `android.permission.INTERNET`，零敏感权限弹窗。

---

## Quick English Summary

1. **Open**: Install **Unity `6000.3.25f1`** with Android Build Support, open this repo folder in Unity Hub, and let UPM resolve `Packages/manifest.json` (URP + OpenXR + PICO Unity SDK).
2. **Reuse**: Copy `Assets/Limen/Shaders/` for 18 Single-Pass Multiview stereo shaders (with built-in stencil portal clipping and IGN dithering), `LimenPortalController.cs` for zero-RenderTexture stereo stencil portals, `ProceduralGeometry.cs` for chamfered vertex-AO meshes, and `LimenPersistence.cs` / `LimenEchoProtocol.cs` for atomic saves and zero-alloc binary pose networking.
3. **Verify**: Run `LIMEN -> 4. Run v5.0.0 Automated Verifier` in the Editor or `-executeMethod LimenV2Verifier.RunAll` in batchmode to validate all 18 stereo shaders, renderer budgets (`<= 96`), corrupt-save resilience (`9/9`), and finale timing determinism.
