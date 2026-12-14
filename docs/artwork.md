# 一张状态图怎么跟着工程走
## Artwork and page bindings

[设计笔记](design.zh-CN.md) · [项目首页](../README.md)

**刘不高兴　/　AiM PDM08 · PDM Dash 6″ · 800 × 480**

下表来自本项目的四页素材和导出结构，使用 Race Studio 3.81.61 时观察到。不同版本和设备的结构可能不同。以下路径均为相对位置，方便在自己的工程副本里定位。

| 层次 | 本项目里的文件或字段 | 核对内容 |
|---|---|---|
| 页面模板 | `pMain.P2.xml`、`items/md*/` | 画布上有哪些控件，坐标和大小怎么定 |
| 背景与预览 | `bkg.png`、`prw.png`、`bkg.tgz` | 编辑背景、缩略图和设备背景分别检查 |
| 状态图源文件 | `user/resources/overlay/pdm08/masks/icons/` 下各自的目录 | 同一组图片使用相同的画布、文件名区分状态，保留子目录 |
| 图标管理器 | `triconsmng.to.xml` 中的图标描述和状态路径 | 检查哪个值对应哪张图，默认图与亮起图不能颠倒 |
| 页面绑定 | `overlay.ov3.xml` 里的 `OVERLAY2_ICONA_FEATUREKEY` | 每一页都要核对引用名，尤其是重新导入或重命名以后 |
| 导出资源 | `allic/` 中的图块和 `disp.cff` 的引用 | 离线检查档案是否齐全，再用 Studio 重新打开副本 |

### 从自制图到工程副本

1. **准备透明图。** 在自己有权使用的图稿上做灰态和亮态，统一宽、高和留白。尽量使用独立的文件名，避免同名误指向旧资源。保留一份可编辑的源图。
2. **分开存模板和图标。** 这个项目自建页面模板置于 `user/resources/overlay/pdm08/masks/set/standard/s03/` 下，图标另放在上表的图标目录。保留相对目录，另存新工程，避免覆盖原库。图片、页面缩略图和设备背景各有用途。
3. **给每个控件指定状态。** 以本项目的安全带图标为例，页面通过同一个功能名关联图标管理器，管理器把状态值对应到图源。检查四页上的功能名、默认图和亮起图。换了图片但页面还指向旧名称，显示就不会跟着更新。
4. **检查设备实际使用的图。** 这个项目部分图块是 16 位 TGA，制作时按原图块尺寸调整图源、检查透明边缘和方向。这个格式只描述本例。换扩展名不能完成转换。让配套软件处理导出，再在副本中检查引用。工具包不提供原厂转换器或原始图块。
5. **重新打开。** 在工作副本中检查四页、缩略图、状态图，以及背景目录是否可用。导入另一台电脑后若缺图，先查自制资源的相对路径。不要把整台电脑的配置目录复制进公开仓库。

### 这份四页文件的检查记录

| 页面 | 布局中的图标控件 | 使用共用挡位格 |
|---|---:|---|
| DAILY | 20 | 是 |
| SPORT | 18 | 是 |
| STATUS | 14 | 是 |
| TYRES | 26 | 否 |

合计 78 个图标位置。同一图标可能跨页复用，一个位置也可能有多种状态。这里统计的是位置数。源工程的安全带、车身开口和组合灯光是三个值得分开检查的案例。

### Scope of the supplied tools

The editor can reuse resources already available in a compatible export and preview local artwork. It does not install a new icon library or convert arbitrary PNG files for hardware. Keep the background, thumbnail and device asset distinct. A page references an icon key, which resolves to state-specific artwork. Reopen a copy and check every page. This example contained 78 icon placements across four pages, including repeated symbols. The numbers are specific to the author's project.

The original font files, image tiles, device export and local directory index are excluded. The preview is generated locally from shapes, text and simulated values.
