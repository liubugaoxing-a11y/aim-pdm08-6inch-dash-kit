# 型格四页仪表｜AiM PDM08 · 6 英寸屏

**设计与项目发起　刘不高兴**　 · 　Honda Integra　 · 　[兼容的 6 英寸显示屏](https://www.aim-sportline.com/download/technical-sheets/aim_pdm_dash_6_inches_100.pdf#page=2)　 · 　800 × 480

[English](README.en.md)　·　[我的改表笔记](docs/design.zh-CN.md)　·　[图片怎么存进工程](docs/artwork.md)　·　[离线演示](demo/index.html)

## 关于我

我是一名来自中国的本田爱好者。

## 这套仪表

我给自己的本田型格配了 AiM PDM08 和六寸仪表屏，重新设计了四个显示页面。最想分享的细节，是让三个页面读同一张挡位表。倒挡显示 **R**，空挡显示 **N**。改一次，日常、运动和详细数据页一起变，胎压页保持原样。

**设计与方案**　四页布局、图标状态与图片保存流程、跨页挡位显示由刘不高兴 提出和迭代。工具实现和文档整理使用了 AI 辅助。这里分享个人项目的做法，与 AiM 和 Honda 官方无隶属关系。

![四页界面示意，使用模拟读数](docs/screens.svg)

## 先玩一下挡位映射

下载后用浏览器打开 [demo/index.html](demo/index.html)。无需连接仪表。选 **−1**、**0**、**3**，分别切到另外三页，再试一次 **无输入**。演示按布局重新绘制，便于理解字符和页面的关系。原车数据和原厂素材没有放进演示。

| 页面 | 设计重点 |
|---|---|
| DAILY 日常 | 中央挡位，两侧的压力和温度，下方显示经济模式和自动驻车 |
| SPORT 运动 | 相对压力和机油压力移到上方，横纵向加速度放在挡位下方 |
| STATUS 详细 | 四列共 16 项读数，保留中央挡位 |
| TYRES 胎压车身 | 四个轮位按实际方位排列，车身开口居中 |

## 两个 Windows 工具

- [挡位映射](tools/gear/README.md) 读取导出的配置，列出共用挡位字符的页面。支持五挡和六挡，校验后另存副本。
- [仪表编辑器](tools/display/README.md) 从兼容的工程中选择控件、调整位置和横条、复用读数和图标。保留原文件。

在 Windows 上用 PowerShell 进入项目根目录，使用 .NET Framework 的 C# 编译器构建。运行下面三个命令可分别构建两个工具并做模拟测试。

```powershell
.\tools\gear\Build.ps1
.\tools\display\Build-DisplayEditor.ps1
.\tests\Run.ps1
```

测试用临时文件构造三页共用挡位的例子，检查五挡保留第六项、倒挡及空挡映射、冲突拒绝与不覆盖原件。测试不需要车、设备或原生配置。

## 使用范围

四页画布均为 800 × 480。仅针对 AiM PDM08 配 PDM Dash 6″ 的工程做过离线另存与重读，其他屏幕尺寸未验证。没有覆盖所有设备、固件和软件版本。只使用自己信任的导出文件，先备份，再对照页面、单位、报警和翻页条件。配置文件可能同时包含电源和设备设置，不要将陌生工程直接写入车辆。工具只操作本地文件。

[来源与发布范围](NOTICE.md)　·　[官方配置导入与导出说明](https://www.aim-sportline.com/docs/racestudio3/manual/html/configuration.html)

许可范围见 [NOTICE](NOTICE.md)。
