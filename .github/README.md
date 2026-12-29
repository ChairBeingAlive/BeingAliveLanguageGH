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

## Changes from 1.4.0

Version 1.4.1 does not change the components. Each component gives the result of 1.4.0, and Grasshopper files open without a change.

- The plug-in uses GeoSharPlus core 2.4.0. Version 1.4.0 used core 2.3.0. **BAL_Info** shows the core version.
- For developers: on macOS, the acceptance command also builds the native library with AddressSanitizer, UndefinedBehaviorSanitizer and assertions, and it replays the recorded calls with changed inputs. This check found no defect in the native code of the plug-in.
- For developers: the Rhino test compares 102 results in 10 placements of one model. The repository has an install test, with Grasshopper files of earlier versions in `tests/compat/`.

## Changes from 1.3.0

The soil, stone and root components now give the same result when the model has another scale, another position or another rotation. A check of 102 outputs in 10 placements of one model (seven scales from 0.001 to 1000, a move to (1000, 2000, 0), a turn of 30 degrees about the normal of the soil plane, and a vertical soil plane) gives the same result in each placement, with the two exceptions at the end of this list. In 1.3.0, 67 of 98 outputs changed in one placement or more. The components now make their decisions in the coordinates of the soil plane, with the unit length of the soil grid as the unit. The results of these components are thus different from 1.3.0. The components keep their identifiers, inputs and outputs.

- **Urban Soil** makes correct stone polygons. 1.3.0 joined the triangles of a stone with a tolerance of 0.5 model units. For a soil rectangle of 4 by 4 with resolution 6, the stone polygons had 6% of the area that the stone ratio asks for (4 small polygons), and 96% only for a rectangle of 40 by 40 or larger. A stone polygon is now the exact outline of the triangles of the stone: the same example gives 15 polygons with 96% of the area.
- **General Soil Separates (RndControl)** and **Urban Soil** select the same triangles at each scale, position and rotation, and on Windows and macOS. On a regular triangle grid many distances are equal, and 1.3.0 let the last digits of the coordinates select between them. The sand triangles, the silt triangles and the stones are different from 1.3.0.
- **Root_Sectional**, **Root_Planar**, **Root_OrganicMatter** and **TreeRoot2D** draw the same roots at each scale, position and rotation. 1.3.0 had fixed distances in model units: a root stopped if the unit length of the soil map was about 0.01 or smaller, and a map point within 0.1 of the border of the map counted as a border point. These distances are now relative to the unit length of the soil map. A root can be different from 1.3.0: of 10 root results on two test soils, 6 are the roots of 1.3.0 within 0.00001, and 4 have other branches.
- The end of a root line on a map point is that point without a rounding error. 1.3.0 gave the point in single precision: at a coordinate of 2000, the end was off by 0.0001.
- **SoilMap2d** has the same unit length after a rotation. For one triangle grid, 1.3.0 gave 0.6087 and, after a turn of 30 degrees, 0.5774.
- **SoilMap3d** makes the same map points, and **TreeRoot3D** with a soil map draws the same roots, at each scale, position and rotation of the soil volume and its surface plane. The map points are different from 1.3.0. TreeRoot3D without a soil map does not change.
- **Tree Energy Canopy** with a trunk gives the union of the branch hull and the trunk as one closed mesh, at each scale. In 1.3.0 the faces of the trunk mesh did not have one direction. The result then had less volume than the branch hull (222.57 against 223.05 for a test tree in phase 6 with a trunk radius of 0.2). For the same tree at a global scale of 0.01, the result had a volume of 223.42 and the union has 223.06. These two volumes are divided by the cube of the scale.
- **Organ_Rhizome** with Symmetric off does not draw the first organ two times.
- **General Soil Separates** and **General Soil Separates (RndControl)** round a silt triangle count that is at a half (within 1e-9) to the even number. The count then does not depend on the last digits of the triangle areas.
- **SoilMap2d** gives the error "The soil map needs 2 points or more at different places." for one point. 1.3.0 gave "Sequence contains no elements".
- Exception 1: after a rotation of the tree, and for a trunk that is as wide as the branch hull, the triangles of the **Tree Energy Canopy** mesh can be different. The shape of the mesh is the same.
- Exception 2: **Tree_2D** takes the small changes of its branch angles from its inputs, as in 1.2.0. A tree at another position or with another height thus has other branch angles.

The point selection is the weighted sample elimination of [Cem Yuksel, “Sample Elimination for Generating Poisson Disk Sample Sets,” *Computer Graphics Forum* 34(2), 2015, pp. 25–32](https://doi.org/10.1111/cgf.12538). The plug-in now has its own implementation with integer weights, and the package does not contain cyCodeBase.

## Changes from 1.2.0

- **Organ_Tuft**, **Organ_Rhizome** and **Organ_GroundRunner** with a base number of 1 give their one organ in an active phase. In 1.2.0, a symmetric organ with a base number of 1 gave an exception in phase 1.
- **Organ_Cushion** gives a warning and no geometry if it has no organ yet: with a base number of 1 in the phases 1 and 2. In 1.2.0 it gave an exception.
- **Tree_3D_Composer** gives an error message for a phase below 1. In 1.2.0, phase 0 gave an exception.
- **Tree_3D_Composer** makes a tree whose shape does not depend on the global scale. In 1.2.0, one branch at the top of the trunk had a fixed length of 0.01 model units. A tree with a global scale of 0.01 was thus up to 20 percent too high. A tree with a global scale of 1 does not change.
- **Tree Energy Canopy** gives a mesh for small trees. In 1.2.0, a tree with a global scale of 0.01 could give an exception. Without a trunk input, the canopy is the hull of the branches. Branch points in one plane give a warning and no mesh.
- **General Soil Separates**, **General Soil Separates (RndControl)** and **Urban Soil** make a number of soil triangles that does not depend on the model scale. In 1.2.0, a soil rectangle of 0.04 by 0.04 gave 234 clay triangles where a rectangle of 4 by 4 gave 305. The results for a rectangle of 4 by 4 do not change.
- **Urban Soil** makes exact offset polygons. In 1.2.0, each coordinate of an offset polygon was rounded to 0.01 model units. The offset triangles thus did not have the shape of their soil triangles, and a soil rectangle of 0.8 by 0.8 or smaller gave an exception. The offset polygons are different from 1.2.0 for each model size. A stone outline without area has no offset polygon (1.2.0 made a quad for it), and the component gives a remark with the number of these outlines.

## Changes from 1.1.0

With a Seed of 0 or more, or without a Seed input, each component now gives the same result for the same inputs, in each Rhino session and in each solution. A Seed below 0 gives a new random result in each solution, as before.

- **Urban Soil** uses its Seed for the selection of the sand, the clay, the biochar and the stones. In 1.1.0 the Seed set only the stone centres, and two solutions with the same Seed were different.
- **Urban Soil** accepts ratios whose sum is 1 within 0.0001. 1.1.0 compared the sum with 1 exactly, and gave an error for ratios such as 0.3, 0.4, 0.2 and 0.1.
- **General Soil Separates (RndControl)** and **Urban Soil** compute the sample distance for points in a plane. 1.1.0 used the formula for points in a volume. The point patterns of these two components are thus different from 1.1.0.
- **Tree_2D** takes the small changes of its branch angles from its inputs (plane, height, phase and angles). In 1.1.0 they changed in each solution. In phase 12 the tree does not depend on an earlier solution in phase 11.
- **Tree_2D** does not depend on the model scale. To find the branches that start at the end of a branch, 1.1.0 and the versions before it used a fixed distance of 0.1. A tree of height 1 thus had 30 top branches in phase 9, not 62. With the default angles, a tree of height 10 or less removed the wrong top branches in phases 11 and 12. For some small trees, Rhino closed in phase 10 or later (for example a tree of height 3 in phase 11). The distance now scales with the height of the tree.
- **SoilMap2d** and **SoilMap3d** do not depend on the sequence of their input points. If two map points have the same distance to the anchor of a root, **Root_Sectional**, **Root_Planar** and the other root components select the same point in each solution. In 1.1.0 the selected point could change, and the start of a root moved from one solution or session to the next.
- **SoilMap3d** makes the same sample points for the same soil volume and point count.

## Changes from 1.0.6

The plug-in uses the GeoSharPlus core (2.1.0 in this version, 2.3.0 now). Earlier builds used the `GeoSharPlusNET`, `GeoSharPlusCPP` and `Google.FlatBuffers` assemblies. The new C# core is part of `BeingAliveLanguage.gha`, and the native library is `BalNative.dll` on Windows or `libBalNative.dylib` on macOS.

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

The test also solves one chain of soil, root, tree and canopy components in 10 placements of one model: seven scales from 0.001 to 1000, a move, a turn of 30 degrees and a vertical soil plane. It compares 102 results with the reference placement. `tests/rhino_similarity.py` has the chain and the two exceptions that [Changes from 1.3.0](#changes-from-130) gives.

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


