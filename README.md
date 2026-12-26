# Filament Cloth Lab

Filament 是一个用 Unity 6.3 LTS 与 URP 17.3.0 制作的交互式织物实验。浏览器中可以抓住针织面料，观察拉伸、回弹、脱针和撕裂。物理求解使用 C#，织纹和光照使用 HLSL，网页面板负责鼠标与触摸输入。

## 运行

仓库已包含 [Unity Web 成品](Web/)。在仓库根目录执行 `python3 WebTools.py serve`，或在 macOS 上双击 [PreviewWeb.command](PreviewWeb.command)。浏览器需要支持 WebGL 2。按 Control+C 停止本机预览。

拖住布面向外拉，松手后观察回弹。空格固定或放开拉点，右键拖动旋转，滚轮缩放。数字键 **3、5、7** 切换站姿，**F** 切换足部特写，**D** 播放演示，**R** 修复布料并复位视角。

## 部署到腾讯云 EdgeOne Pages

推荐从 GitHub 部署。仓库包含预先构建的网页，云端只需校验和发布静态文件。

1. 打开 [EdgeOne Pages 控制台](https://console.cloud.tencent.com/edgeone/pages)，选择新建项目、导入 Git 仓库。连接 GitHub 并授权访问 `790395245/filament-cloth-lab`。
2. 导入仓库，选择生产分支 `main`，根目录保持仓库根目录。框架选择 Other 或无框架。仓库中的 [edgeone.json](edgeone.json) 会覆盖安装、构建和输出目录设置。若界面要求手填，使用下表。
3. 部署后，在项目概览中点击「预览」。验证三张站姿卡片、拖拽和演示。需要稳定访问地址时，在域名管理中添加自定义域名，按控制台给出的记录配置 DNS。

| 配置项 | 值 |
| --- | --- |
| 根目录 | `./` |
| 生产分支 | `main` |
| 安装命令 | `echo 'Using prebuilt Unity Web files'` |
| 构建命令 | `node tools/check-web.cjs` |
| 输出目录 | `./Web`（大写 W） |
| 环境变量 | 无 |

也可在仓库根目录执行 `python3 WebTools.py pack`，在 Pages 新建项目时选「直接上传」，上传生成的 `Filament-Web.zip`。ZIP 根目录含 index.html，切勿上传整个工程。选择直接上传后，后续更新需再上传新的部署包。

[Pages 单文件限制为 25 MB](https://edgeone.cloud.tencent.com/pages/document/176994654809202688)。本项目启用 Unity 的 Gzip 与 [Decompression Fallback](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/PlayerSettings.WebGL-decompressionFallback.html)，最大的 .unityweb 文件约 10.1 MB。保留生成的文件名和目录结构即可。若首页能打开但无法加载，检查 Build 目录中的资源是否返回 200 并且没有被重写为 HTML。

参考 [Git 仓库接入](https://edgeone.cloud.tencent.com/pages/document/162936669376004096)、[edgeone.json 配置](https://edgeone.cloud.tencent.com/pages/document/162936771610066944) 和 [预览链接与自定义域名](https://edgeone.cloud.tencent.com/pages/document/162936836982489088)。

## 更新网页

1. 从 Unity Hub 打开 [Filament](Filament/)，使用 6000.3.12f1 和 Web Build Support。在 [Studio 场景](Filament/Assets/Filament/Scenes/Studio.unity) 中按 Play。相机和模型在运行时创建。
2. 在 macOS 上关闭打开此工程的编辑器，执行 `python3 WebTools.py build` 或双击 [BuildWeb.command](BuildWeb.command)。脚本将更新 Web 目录并在本地生成 ZIP。也可在编辑器里把 Build Profiles 切到 Web，选择 Filament → Build Web，然后执行 `python3 WebTools.py pack`。
3. 用 `node tools/check-web.cjs` 复现 Pages 的静态文件校验，再用 `python3 WebTools.py serve` 预览。把改动的源码和新生成的 **Web/** 一起提交到 main。仅推送 Unity 源码不会更新预构建的画面。

Unity 的 Library、Temp、Logs、UserSettings 以及本地 ZIP 不进版本库。独立物理测试使用 .NET 8 SDK，运行 `dotnet run --project Filament/Tests/Smoke.csproj -c Release`。

## 站姿

默认打开 3 号。点击缩略图或按原数字键切换，按 **P** 定格或继续。切换站姿时会放开拉点并回到全景，保留颜色、厚度、光泽、织纹和破口。网页还可使用菜单里的「自然动作」开关。

| 快捷键 | 站姿 | 动作 | Blender 起始帧 |
|---|---|---|---|
| 3 | 侧向轻点 | 单腿侧伸，脚尖外转 | 1 |
| 5 | 双脚踮起 | 双前掌着地，两侧脚跟同时抬起 | 151 |
| 7 | 并拢静立 | 双膝靠近，双脚并排平放，重心轻微移动 | 301 |

## 操作

| 操作 | 效果 |
|---|---|
| 左键按住袜面向外拖，松开 | 抓取和回弹。靠近小腿外侧向外拉，最容易看清两层薄纱与放射状褶皱 |
| 拖动时按空格，随后松开鼠标 | 保持拉伸。右键拖动可绕着拉点观察，再按空格放开 |
| 点击「固定拉点」再拖 | 下一次松手时固定。按钮变为「放开拉点」 |
| 拖动空白处或右键拖动 | 环绕观察 |
| 滚轮或触控板滚动，Shift 加拖动 | 以光标位置为中心缩放，或平移画面 |
| F / R | 切换足部特写，或复位镜头、释放并修补布料。保留选定面料、厚度和光泽 |
| H | 隐藏或恢复界面，适合截图 |
| D | 开始实时演示，点击画面或按任意键退出 |
| 手机或触屏浏览器 | 单指拖动，双指缩放。右上角的滑杆图标展开面料设置 |

- **面料** 有墨黑、莓酒、雾蓝和珍珠四色。10–100 D 控制光学厚度，默认 34 D。光泽可从 0% 调至 100%，默认 68%。按 **7**、**F** 切到并拢站姿的足部特写，按 **P** 定格，右键环绕观察袜头的加密织纹和脚背反光。按 **5**、**F** 查看踮脚时的足弓和前掌弯曲。回弹速度单独控制。应变模式下，青色到橙色表示局部面积拉伸增大。
- **连续撕裂** 默认关闭。开启「撕裂」，在完整布面按住并向外拉到至少 11 厘米，保持约一秒，直到布面撕开并自动松脱。松开鼠标或手指，换到另一处完整布面继续拉。在同一条腿上也能重复操作。
- **撕裂点** 左右独立计数，每侧最多 16 处。已经脱针但尚未完全撕开的部位也占一个位置。拉破口边缘会扩大原洞，中心空洞无法直接抓取。要开新洞，沿腿上下错开约 4 厘米，避开旧洞边缘。达到上限时仍可扩大原洞，旧洞会保留。
- **修补** 关闭「撕裂」即可修复两侧全部破口并保留镜头，按 **R** 则同时复位镜头。换站姿、切换特写、改变面料时保留撕裂，退出演示后恢复进入前的状态。刷新页面会重置本次操作。
- 求解器解除跨过裂缝的一部分横向、斜向和弯曲约束，改变破口周围的静止形状。渲染网格仍连续，细小脱针、纱线和孔隙由着色器绘制。单根纱线没有独立物理模拟。

## 工程结构

- [渲染配置](Filament/Assets/Filament/Settings/) 使用 URP 前向渲染、4× MSAA 和 Gamma 色彩空间。[织物与背景着色器](Filament/Assets/Filament/Resources/) 使用 ShaderLab 和 HLSL，分别处理织纹、破口、布料透光以及地面接触阴影。织物着色器根据变形后的表面位置和 UV 计算纱线方向，让各向异性高光随视角和拉伸改变。近景显示针织线圈，远景按像素覆盖范围平滑织纹。
- [FilamentDemo.cs](Filament/Assets/Filament/Scripts/FilamentDemo.cs) 负责双腿、裙摆、相机和材质。[Membrane.cs](Filament/Assets/Filament/Scripts/Membrane.cs) 用 XPBD 计算抓取、拉伸和回弹，每条腿使用 32 × 81 个模拟点，映射到 96 × 241 个表面点。接触碰撞采用近似求解，大幅内拉或横向拖动时可能出现局部交叠。
- [Showcase.cs](Filament/Assets/Filament/Scripts/Showcase.cs) 控制约 21 秒的实时演示。进入演示会放开当前拉点，退出时恢复站姿、面料、破口和镜头。
- [网页模板](Filament/Assets/WebGLTemplates/Filament/) 负责控件、加载和手势，通过 [BrowserInput.cs](Filament/Assets/Filament/Scripts/BrowserInput.cs) 和 [Filament.jslib](Filament/Assets/Plugins/WebGL/Filament.jslib) 与 Unity 双向通信。[构建脚本](Filament/Assets/Filament/Editor/WebBuild.cs) 指定场景、渲染管线、WebGL 2 和模板。

## 在 Blender 里修改源网格

[Filament.blend](Model/Filament.blend) 使用 Blender 5.3.1 保存。腿型在保留成年骨架、腿长和足部尺寸的基础上，收细了小腿、膝周和踝部。Skin 是腿部，每侧有 35,083 个顶点和 70,044 个三角形，细分集中在足弓、踝骨、脚背和趾节。Silk 是袜面，脚背处的袜面跨过肌腱之间的浅沟，保留了织物受张力后的平滑轮廓。Satin 是裙摆。左右两侧共享基础几何，运行时各自求解。Blender 材质用于辨认部件，最终视觉以程序渲染为准。

1. 默认打开的「Filament · 三种站姿」场景有 450 帧，时间轴上的三个标记对应上表。每段约 5 秒，直接切换姿势。它使用预先生成的形态键。需要导出时请切换至「Pattern · 网格编辑」场景。保留顶点数量、顺序和拓扑，在编辑模式微调源网格。局部调整时请同时检查皮肤与袜面的间距。对象变换、未应用的修改器和节点材质不参与导出。
2. 在 Blender 文本编辑器打开并运行 [ExportForm.py](Model/ExportForm.py)。它读取工程的现有网格数据和接触映射，在 `Model/Export/` 生成 Form.bytes 与 Atelier.bytes。原文件保持不变。
3. 检查模型后，将两个文件一同更新到 `Filament/Assets/Filament/Resources/`，再重新构建 Web。

## 素材来源

腿部从 MakeHuman 社区以 CC0 发布的[基础网格](https://github.com/makehumancommunity/makehuman/blob/master/makehuman/data/3dobjs/base.obj)与[成人人体形态数据](https://github.com/makehumancommunity/makehuman/blob/master/makehuman/data/targets/macrodetails/caucasian-female-young.target)截取并重塑。参见[项目授权说明](https://github.com/makehumancommunity/makehuman/blob/master/LICENSE.md)。袜面、裙摆、着色器和交互代码为本项目制作。视觉和手感参考 Sakura Rabbit 的公开演示，未使用其项目文件。
