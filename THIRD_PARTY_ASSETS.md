# Third-Party Assets & Provenance —《阈界 LIMEN》Unity 源码仓

> **Repository**: `Oliver-Luo/limen-vr-unity`（《阈界 LIMEN》v6.0.0 Unity 6 完整工程源码）  
> **Companion VibeLab Publish Repo**: [Oliver-Luo/limen-vr](https://github.com/Oliver-Luo/limen-vr)  
> **License**: MIT License — Copyright (c) 2026 Oliver-Luo  
> **Audit Date**: 2026-12-18

本文件透明列出本仓库所有原创代码/着色器/几何/贴图、AI 辅助生成资产以及官方 SDK 依赖的来源与许可协议。本仓库**不包含任何付费 Unity Asset Store 资源包、CC-BY-NC 冲突素材、第三方版权音频/字体，或签名密钥/凭据**。

---

## 1. 原创代码、着色器与程序化资产（MIT）

| 类别 / Category | 仓库路径 / Path | 数量 / Count | 来源说明 / Provenance | 许可证 / License |
| --- | --- | --- | --- | --- |
| 运行时与编辑器 C# 源码 | `Assets/Limen/Scripts/*.cs`、`Assets/Limen/Editor/LimenV2Verifier.cs`、`Assets/Editor/LimenSceneBuilder.cs` | 16 个 `.cs` | 作者 100% 原创（立体 Stencil 传送门、6 剧场信物矩阵、三尺度巨手镜像、终章编排、零 GC 回响协议、程序化几何与音频合成、自动化 CI 验证套件） | MIT |
| 单通道立体 HLSL 着色器 | `Assets/Limen/Shaders/LIMEN_*.shader` + `Assets/Limen/Shaders/LimenCommon.hlsl` | 18 个 `.shader` + 1 个 `.hlsl` | 作者原创 URP `SinglePassMultiview` 着色器；`LimenCommon.hlsl` 中 Interleaved Gradient Noise 使用公开图形学数学公式（Jorge Jimenez, 2014） | MIT |
| 程序化 3D 网格与材质 | `Assets/Limen/Generated/Meshes/*.asset`、`Assets/Limen/Generated/Materials/*.mat` | 119 个网格（含下文 7 件 Hero 网格）、106 份材质 | 112 个环境/建筑/灯塔/徽章墙网格由 `ProceduralGeometry.cs` 与 `LimenSceneBuilder.cs` 100% 程序化倒角生成（零裸方块，烘焙顶点 AO）；材质全部引用原创 `Limen/*` 立体着色器 | MIT |
| 程序化位图纹理 | `Assets/Limen/Generated/Textures/Tex_*.png` | 7 张 PNG | 100% 由 `ProceduralGeometry.cs` 逐像素程序化绘制（含作者原创位图字形光栅器），**0 个 `.ttf`/`.otf` 字体文件** | MIT |
| 程序化空间音频 | `Assets/Limen/Scripts/ProceduralAudioSynth.cs` | 0 个外部音频文件 | 100% 运行时通过 `AudioClip.Create` 合成（互质周期环境音轨、五声音阶风铃、灯塔/巨塔共鸣、`Dmaj9` 终章和弦），**0 个 `.wav`/`.ogg`/`.mp3`** | MIT |
| GLB → `.lmesh` 提取工具 | `Tools/extract_hero_glbs.py` | 1 个 `.py` | 作者原创 Python 确定性转换脚本（右手→左手系镜像、绕序翻转、UV V-flip、512×512 Albedo+Smoothness 与单位法线提取） | MIT |

---

## 2. AI 辅助生成的原创资产声明（MIT）

| 资产 / Asset | 仓库路径 / Path | 制作与处理流程 / Provenance | 许可证 / License |
| --- | --- | --- | --- |
| 7 件 3D 英雄雕刻模型（共 87,158 tris：三件信物 + 阁楼黄铜油灯 + 天空之手 + v6.0.0 新增巨物黄铜台灯与八角砂岩灯塔） | `Assets/Limen/Editor/HeroMeshes/Hero_{Relic1_TowerLantern,Relic2_StarAstrolabe,Relic3_BronzeCube,Attic_OilLantern,ColossusSkyHand,GiantBrassLamp,Vig3Lighthouse}.lmesh`<br>`Assets/Limen/Generated/Meshes/Mesh_{Relic_1,Relic_2,Relic_3,AtticOilLantern,ColossusSkyHand,GiantBrassLamp,Vig3LighthouseTower}.asset`<br>`Assets/Limen/Textures/Limen_{Relic1_TowerLantern,Relic2_StarAstrolabe,Relic3_BronzeCube,AtticOilLantern,GiantBrassLamp,Vig3Lighthouse}_{Albedo,Normal}.png`（12 张 512×512 PBR 贴图） | 作者通过 **PICO AI Generation Service** 定向生成的原创 3D PBR 模型（含 v6.0.0 新增 14,574 面复古黄铜弯颈台灯与 17,582 面星夜八角砂岩青铜灯塔，总计 87,158 tris），经确定性归一化管线完成左手坐标系镜像、三角形绕序校验、UV 翻转与 512×512 通道打包，绑定原创 `Limen/TriTone` 与 `Limen/SkyHand` 单通道立体着色器 | MIT（原创资产；PICO AI Generation Service 辅助生成声明） |
| 7 套阁楼与三世界立体 PBR 环境贴图 | `Assets/Limen/Textures/Limen_{AtticFloor,AtticPlaster,PortalDoor,AtticRug,CitySandstone,SeaBasalt,Vig3Granite}_{Albedo,Normal}.png`（14 张：3 张 1024×1024 + 11 张 512×512） | 作者通过 AI 图像生成工具定向创作的 7 套建筑/自然表面正交材质，经 Python/NumPy 去边无缝化与多尺度 Sobel 切线空间法线、通道打包平滑度处理；无任何第三方扫描图库版权 | MIT（原创美术；AI 辅助生成声明） |
| 应用图标 | `Assets/Limen/Generated/AppIcon_1024.png` | 作者通过 AI 图像生成工具定向创作的 1024×1024 原创木质门框光塔图标，无任何第三方商标或受保护形象 | MIT（原创美术；AI 辅助生成声明） |

---

## 3. 官方引擎、SDK 包与自动生成配置资产

### 3.1 Unity Package Manager 依赖（`Packages/manifest.json`）

以下包通过 Unity 官方 Registry 或 GitHub `Pico-Developer` 公开仓库按需拉取，**未将第三方 SDK 源码拷贝入 `Assets/`**：

| Package | 来源 / Source | 许可证 / License |
| --- | --- | --- |
| Unity 6 (`6000.3.25f1`) + URP `17.3.0` + OpenXR `1.16.1` + XR Hands `1.7.3` + Composition Layers `2.6.0` + Input System `1.20.1` + Built-in Modules | Unity Registry (`packages.unity.com`) | Unity EULA / Unity Companion License |
| `com.bytedance.pico.xr`、`com.bytedance.pico.spatialadapter` | `https://github.com/Pico-Developer/PICO-Unity-SDK.git` | PICO SDK EULA |
| `com.bytedance.ide.trae`、`com.bytedance.pico.mcp-extensions`（仅编辑器可选） | `https://github.com/Pico-Developer/*` | PICO / ByteDance Editor EULA |
| `com.unity.formats.usd`（PICO fork，仅编辑器） | `https://github.com/Pico-Developer/usd-unity-sdk.git` | Apache-2.0 |
| `com.plattar.unitygltf`（PICO fork，仅编辑器） | `https://github.com/Pico-Developer/gltf-exporter.git` | MIT |

### 3.2 工程内随 SDK/模板自动生成的标准配置文件

| 路径 / Path | 说明 / Description | 许可证 / License |
| --- | --- | --- |
| `Assets/Resources/PXR_PlatformSetting.asset`、`PXR_ProjectSetting.asset`、`PXR_DebuggerPanel.prefab` | PICO Unity XR SDK 初始化生成的默认配置与调试面板（`appID` 为空，无凭据） | PICO SDK EULA |
| `Assets/XR/**`、`Assets/CompositionLayers/**`、`Assets/Settings/**`、`Assets/InputSystem_Actions.inputactions` | Unity XR Management / URP / Input System 标准工程配置资产 | Unity Companion License |
| `Assets/TutorialInfo/**`、`Assets/Readme.asset` | Unity 6 URP 空白模板附带的默认说明脚本（`Assets/TutorialInfo/Scripts/{Readme,Editor/ReadmeEditor}.cs`，仅编辑器展示，不随 APK 打包；已清理模板 `Layout.wlt` 中的本地路径残留） | Unity Companion License |

---

## 4. 安全与隐私自检声明

- **0 密钥 / 0 签名文件**：仓库不含任何 `.keystore`、`.jks`、密码或 API Token；`ProjectSettings.asset` 中 `androidUseCustomKeystore: 0` 且 `AndroidKeystoreName` / `AndroidKeyaliasName` 均为空。
- **0 个人路径 / 0 内网域名**：全仓扫描无 `/Users/` 本机路径、无个人邮箱、无内网服务地址。
- **单文件体积安全**：最大单文件 `Assets/Limen/Textures/Limen_AtticFloor_Albedo.png` 为 `1.80 MB`（远低于 GitHub 50 MB 阈值），无需 Git LFS。
