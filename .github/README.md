![](https://raw.githubusercontent.com/ChairBeingAlive/BeingAliveLanguageGH/main/.github/title-img.png)

<h1 align="center">BeingAliveLanguage</h1>
<div align="center">
	<a href="https://beingalivelanguage.arch.ethz.ch">Home</a>
  <span> • </span>
	<a href="https://beingalivelanguage.arch.ethz.ch/#install">Install</a>
  <!-- <span> • </span> -->
  <!--      	<a href="https://github.com/xarthurx/IG-Mesh/#Contribution">Contribute</a> -->
  <p></p>
</div> 

<!-- shields.io stuff -->
<div align="center">

<a href="https://www.rhino3d.com/8/" >
<img alt="Rhino 8" src="https://img.shields.io/badge/Rhino-8-9cf?style=flat-square"> </a>

<a href="https://www.grasshopper3d.com" >
<img alt="License" src="https://img.shields.io/badge/Grasshopper-1.0-brightgreen?style=flat-square"> </a>

<a href="https://github.com/xarthurx/IG-Mesh/blob/master/LICENSE" >
<img alt="License" src="https://img.shields.io/github/license/chairbeingalive/BeingAliveLanguageGH?style=flat-square"> </a>

</div> 


## Introduction
The `BeingAliveLanguage` plugin for `Grasshopper` implements a set of tools using the definition for translating and visualizing soil related information created by [Chair of Being Alive](https://www.gali-izard.arch.ethz.ch). 


This software allows the user to quickly create various diagramic visualizations of *soil information*, such as *soil water content*, *soil-root interaction*, *soil horizon*.

The tool serves for both the landscape design field and environment/agriculture related fields, hoping to support various decision-making processes when the end-users are provided with complex information.

For more background info, please visit the description of the translation language system: [Drawing Language](https://gali-izard.arch.ethz.ch/language-description).

## Usage
Please refer to the main website of the software for more information: [BeingAliveLanguage @ ETH Zurich](https://beingalivelanguage.arch.ethz.ch)


## Install 
### Embedded `PackageManager`
For *Rhino 8*, users can use the embedded `PackageManager` to install the plugin:

1. Typing `PackageManager` in the cmd window.
1. Searching `BeingAliveLanguage` and install.

### Food4Rhino
Alternatively, users can also download and install the plugin from the Food4Rhino website:
- [BeingAliveLanguage @ Food4Rhino](https://www.food4rhino.com/en/app/beingalivelanguage)

## Changes from 1.0.6

The plug-in now uses GeoSharPlus core 2.1.0. Earlier builds used the `GeoSharPlusNET`, `GeoSharPlusCPP` and `Google.FlatBuffers` assemblies. The new C# core is part of `BeingAliveLanguage.gha`, and the native library is `BalNative.dll` on Windows or `libBalNative.dylib` on macOS.

- The components keep their identifiers, inputs and outputs. Grasshopper files made with 1.0.6 open without changes.
- The point sampling of the soil and root components gives the same points as 1.0.6 on the same operating system. A comparison of 379 inputs gave identical results on Windows and on macOS. As in 1.0.6, Windows and macOS can select different points from a regular triangle grid, where many distances are equal.
- If a component asks the point sampling for more than 100,000 points, or gives it an area or a volume of zero, the component shows an error. 1.0.6 computed a result for these inputs. A request for 100,000 points takes about 25 seconds.
- **BAL_Info** shows the native library, the core version and the plug-in version.
- The package no longer contains `Ed.Eto.dll`. Rhino supplies it.

## Building from source

Install the .NET 8 SDK, CMake, a C++ compiler and Python 3. Run this command from the repository root:

```sh
python3 core/tools/gsp.py check
```

The command checks the core, builds the native library, runs the C# tests, builds the plug-in and checks the plug-in files.

## Test in Rhino 8

Build the plug-in first. Start Rhino 8, then run the test from the repository root:

```sh
python3 core/tools/gsp_rhino.py
```

The test writes its report to `artifacts/rhino-test/report.txt`.

## Build a Yak package

Build the plug-in for Windows and macOS. Then prepare and check the package from the repository root:

```sh
python3 scripts/prepare_yak_pkg.py
python3 core/tools/gsp.py check-package artifacts/yak-package --require win,mac --native BalNative
cd artifacts/yak-package
yak build --platform any
```

The package folder contains the plug-in, both native libraries, the managed NuGet assemblies, the license notices and `icon_new.png`.


---
## Credit & Citation 
Author: [Dr. Zhao Ma](https://beyond-disciplines.com)

If `BeingAliveLanguage` contributes to an academic publication, please cite it as:

```bib
@software{beingalivelanguage,
  title = {BeingAliveLanguage},
  author = {Zhao Ma},
  url = {https://github.com/ChairBeingAlive/BeingAliveLanguageGH},
  version = {0.4.2}
  year = {2023}
}
```

## Author
The tools is created by [Dr. Zhao MA](https://beyond-disciplines.com) at the research group [Chair of Being Alive](https://www.gali-izard.arch.ethz.ch), ETH Zurich.

The author would like to thank the following colleagues for their generous contribution: Prof. Teresa Gali-Izard, Luke Harris, Bonnie-Kate Walker, Cara Turett, Uxia Varela.


## License 
BeingAliveLanguage is released under an [GPL license](https://www.gnu.org/licenses/gpl-3.0.en.html).

BeingAliveLanguage is created and maintained by academics: Please cite `BeingAliveLanguage` or otherwise give a shout-out if and when it contributes to published works.


