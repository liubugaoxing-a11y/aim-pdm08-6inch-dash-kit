# Integra Dash Kit for AiM PDM08 · 6-inch display

**Project lead and design · 刘不高兴**　 /　Honda Integra　 /　[AiM PDM Dash 6″](https://www.aim-sportline.com/download/technical-sheets/aim_pdm_dash_6_inches_100.pdf#page=2)　 /　800 × 480

[中文](README.md) · [Offline demo](demo/index.html) · [Artwork and page bindings](docs/artwork.md)

## About me

I’m a Honda enthusiast from China.

## The dashboard

I redesigned four dashboard pages for the AiM PDM08 in my Honda Integra. I wanted the same gear in the same place whenever I changed views. The Daily, Sport and Status pages share one character table. The Tyres page stays independent.

I developed the page layout, the way state icons are stored and linked, and the shared gear display workflow. I used AI assistance for implementation and documentation. This is an independent project.

![Daily, Sport, Status and Tyres with simulated readings](docs/screens.svg)

## Try it without hardware

Download the project and open [demo/index.html](demo/index.html) locally. Choose English. Select −1, 0 or a forward gear and switch pages. The dash for a missing sample is illustrative. The mapping tool changes labels for existing codes only. It does not detect a gear from speed or create a neutral signal.

| View | Design |
|---|---|
| Daily | Pressure and temperature readings around a central gear label |
| Sport | Relative pressure and oil pressure above lateral and longitudinal acceleration |
| Status | Sixteen readings in four columns with the gear in the middle |
| Tyres | Four wheel positions and central door, hood and tailgate indicators |

## Build on Windows

Run these from the project root in PowerShell with a .NET Framework C# compiler available. Both desktop applications have Chinese interfaces. No hardware is required for the tests.

```powershell
.\tools\gear\Build.ps1
.\tools\display\Build-DisplayEditor.ps1
.\tests\Run.ps1
```

**[Gear mapper](tools/gear/README.md)** checks for one shared encoded gear channel. It maps −1 to R, 0 to N and each forward code to its digit. The five-speed option preserves any existing sixth label. Inconsistent tables or unsupported layouts block saving. The test uses a synthetic archive and checks that unrelated entries and the original file stay unchanged.

**[Display editor](tools/display/README.md)** previews supported layouts, moves gauges and icons, reuses existing items and adjusts compatible bars. Work on trusted exports and save to a new file. Reopen that file in Race Studio and check the layout, units, warnings and page triggers before considering device use. The tools operate on local files only.

The four layouts were checked offline against one PDM08 project for the 6-inch, 800 × 480 display. Other screen sizes have not been verified. Compatibility with other firmware versions and hardware has not been established. No vendor asset bundles, vehicle logs or flashable configurations are included.

[Scope and credits](NOTICE.md) · [AiM configuration documentation](https://www.aim-sportline.com/docs/racestudio3/manual/html/configuration.html)

See [NOTICE](NOTICE.md) for licensing status.
