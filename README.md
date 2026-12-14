# 阈界 · LIMEN — Unity 6 完整开源源码仓

> **v5.0.0 · PICO Space Program 2026（沉浸内容 / OpenXR 赛道）** · Unity 6 (`6000.3.25f1`) + URP + PICO OpenXR (`SinglePassMultiview`)  
> **VibeLab Android 发布与评审仓**：[Oliver-Luo/limen-vr](https://github.com/Oliver-Luo/limen-vr) · **二次开发指南**：[SECONDARY_DEVELOPMENT_GUIDE.md](SECONDARY_DEVELOPMENT_GUIDE.md) · **资产来源与许可**：[THIRD_PARTY_ASSETS.md](THIRD_PARTY_ASSETS.md)

本仓库为《阈界 LIMEN》的 **MIT 开源 Unity 6 完整工程源码**（包含 `Assets/`、`Packages/`、`ProjectSettings/` 与 GLB 提取工具 `Tools/`，不含 `Library/`、APK 或任何签名密钥）。如需直接下载预览截图、3 分钟评审指令或一键构建 VibeLab 发布包，请访问发布主仓 [Oliver-Luo/limen-vr](https://github.com/Oliver-Luo/limen-vr)。

---

## 核心可复用开源模块 / Top Reusable Open-Source Modules

| 模块 / Module | 源码路径 / Relative Path | 核心技术亮点 / Highlights |
| --- | --- | --- |
| **1. 非欧立体 Stencil 传送门引擎** | [`Assets/Limen/Scripts/LimenPortalController.cs`](Assets/Limen/Scripts/LimenPortalController.cs)<br>[`Assets/Limen/Shaders/LIMEN_PortalMask.shader`](Assets/Limen/Shaders/LIMEN_PortalMask.shader)<br>[`Assets/Limen/Shaders/LIMEN_PortalDepthClear.shader`](Assets/Limen/Shaders/LIMEN_PortalDepthClear.shader) | 零 RenderTexture 离屏开销的 `SinglePassMultiview` 真立体模板传送门；实时检测 HMD 穿门平面并自动将身后门洞翻转为 `StencilRef = 4` 回望阁楼门 |
| **2. 18 枚单通道立体 URP 着色器套件** | [`Assets/Limen/Shaders/LIMEN_TriTone.shader`](Assets/Limen/Shaders/LIMEN_TriTone.shader)<br>[`Assets/Limen/Shaders/LimenCommon.hlsl`](Assets/Limen/Shaders/LimenCommon.hlsl)<br>(`Assets/Limen/Shaders/LIMEN_*.shader` 共 18 枚) | 全部通过 5 项立体宏校验；在关闭 HDR + MSAA 4x 下用 IGN 抖动消除色阶断层，提供零新增 Renderer 阁楼解析局域光、三平面/UV 切线 PBR、灯塔体积扫海光锥与黑曜石星镜水面反射 |
| **3. 零裸方块程序化倒角几何与纹理管线** | [`Assets/Limen/Scripts/ProceduralGeometry.cs`](Assets/Limen/Scripts/ProceduralGeometry.cs)<br>[`Assets/Editor/LimenSceneBuilder.cs`](Assets/Editor/LimenSceneBuilder.cs)<br>[`Tools/extract_hero_glbs.py`](Tools/extract_hero_glbs.py) | 114 个带烘焙顶点 AO 的倒角建筑/灯塔/镜像水下倒影网格、原创位图字形纹理光栅器，以及将 PICO AI Generation Service `.glb` 确定性转为 Unity 左手系 `.lmesh` + 512×512 PBR PNG 的工具链 |
| **4. 原子持久化存档与程序化空间音频** | [`Assets/Limen/Scripts/LimenPersistence.cs`](Assets/Limen/Scripts/LimenPersistence.cs)<br>[`Assets/Limen/Scripts/ProceduralAudioSynth.cs`](Assets/Limen/Scripts/ProceduralAudioSynth.cs)<br>[`Assets/Limen/Scripts/LimenEchoProtocol.cs`](Assets/Limen/Scripts/LimenEchoProtocol.cs) | Schema v2 原子落盘与损坏 JSON 自动降级、0 外部音频文件的 `AudioClip.Create` 互质周期音轨合成器，以及零分配小端序回响二进制协议 |
| **5. 自动化 Editor / CLI 回归验证套件** | [`Assets/Limen/Editor/LimenV2Verifier.cs`](Assets/Limen/Editor/LimenV2Verifier.cs) | 一键验证 18 枚立体着色器宏、峰值活跃渲染器预算（`<= 96`）、9/9 存档损坏恢复、10 次连续 72 Hz 终章时序漂移（`<= 1.0` 帧）与最小权限清单 |

---

## 工程规模一览 / Repository Snapshot

- **Unity 版本**：Unity 6 (`6000.3.25f1`) + URP `17.3.0` + PICO OpenXR SDK
- **核心脚本**：`16` 个原创 C# 源码文件（含 2 个 Unity URP 模板说明脚本共 `18` 个 `.cs`）
- **自定义着色器**：`18` 个单通道立体 `.shader` + `1` 个公共 `.hlsl`
- **资产洁净度**：0 外部字体、0 外部音频、0 付费资源包、0 密钥与本机路径，全仓约 `40.4 MiB`（无需 Git LFS）

---

## 快速开始 / Quick Start

1. 使用 **Unity 6000.3.25f1**（含 Android Build Support）打开本仓库目录，等待 Unity Package Manager 自动解析 `Packages/manifest.json`。
2. 打开 `Assets/Scenes/LimenMain.unity`，或在 Unity 顶部菜单依次执行：
   - `LIMEN -> 1. Build Scene Only`
   - `LIMEN -> 4. Run v5.0.0 Automated Verifier`
3. 命令行无头回归校验与详细模块复用示例请查看 [SECONDARY_DEVELOPMENT_GUIDE.md](SECONDARY_DEVELOPMENT_GUIDE.md)。

---

## PICO Space Program 2026 四部曲 · Project Portfolio

| 作品 / App | 赛道 / Track | 发布与源码仓库 / Repositories |
| --- | --- | --- |
| 《穿窗》ChuanChuang | PICO Spatial | [Oliver-Luo/chuanchuang](https://github.com/Oliver-Luo/chuanchuang)（含完整 Kotlin 源码与 `EXTENDING.md`） |
| **《阈界 LIMEN》** | 沉浸内容 / OpenXR | 发布仓 [Oliver-Luo/limen-vr](https://github.com/Oliver-Luo/limen-vr) · **Unity 源码仓 *(本仓)*** |
| 《时空果冻》TimeJelly | Unity Spatial | 发布仓 [Oliver-Luo/timejelly](https://github.com/Oliver-Luo/timejelly) · Unity 源码仓 [Oliver-Luo/timejelly-unity](https://github.com/Oliver-Luo/timejelly-unity) |
| 《榫卯》SunMao | PICO Spatial | [Oliver-Luo/sunmao](https://github.com/Oliver-Luo/sunmao) |

## License

Released under the [MIT License](LICENSE). See [THIRD_PARTY_ASSETS.md](THIRD_PARTY_ASSETS.md) for full asset & SDK provenance.
