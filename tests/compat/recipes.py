"""Recipes for sample files of the install test.

`python3 core/tools/gsp_install_test.py save --recipe NAME --file NAME.gh` runs one recipe
with the installed plugin and writes the document to this folder. A recipe gets a builder.
`builder.source(values)` makes a parameter that keeps its values in the file.
`builder.component(class_name, inputs)` makes a component. An input is None, a value, a list
of values, a source parameter, or `builder.output(component, index)`.
"""

import Rhino

G = Rhino.Geometry


def wired(b):
    """BeingAliveLanguage: the soil, root, tree, organ and climate components, with wires."""
    world = G.Plane.WorldXY
    rectangle = G.Rectangle3d(world, 4.0, 4.0)
    base = b.component("BALsoilBase", [rectangle, 3, False])
    info = b.component("BALsoilAnalysis", [0.4, 0.3, 0.3])
    general = b.component(
        "BALsoilDiagramGeneral", [b.output(base, 0), b.output(info, 0), None, 31]
    )
    b.component(
        "BALsoilDiagramGeneral_RndControl",
        [b.output(base, 0), b.output(info, 0), None, 47, 5],
    )
    b.component("BALsoilWaterOffset", [b.output(info, 0), b.output(general, 3), 0.5])
    inner = b.component(
        "BALsoilOrganicMatterInner",
        [b.output(base, 0), b.output(info, 0), b.output(general, 3), 0.4],
    )
    b.component("BALsoilOrganicMatterTop", [b.output(base, 0), 1, 0.4])
    b.component("BALsoilOrganicMatterTopAlter", [b.output(inner, 1), 1])
    b.component("BALsoilInfo", [b.output(info, 0)])
    b.component(
        "BALsoilDiagramUrban",
        [b.output(base, 0), 0.4, 0.4, 0.2, [0.0], [2.0], 0.0, 17, 0.5],
    )
    soil_map = b.component("BALSoilMap2d", [world, [rectangle]])
    anchor = G.Point3d(2, 2, 0)
    b.component(
        "BALRootSectional",
        [b.output(soil_map, 0), anchor, 1, 2, 13, None, None, 5.0, False],
    )
    b.component(
        "BALRootPlanar",
        [b.output(soil_map, 0), anchor, 1.0, 3, 2, None, None, 5.0, False],
    )
    root_line = G.Line(G.Point3d(1, 2, 0), G.Point3d(1, 0, 0))
    b.component("BALRootOM", [b.output(soil_map, 0), [root_line], False, None, None])
    b.component("BALtree2d", [[world], [3.0], [3], [35.0], [95.0]])
    composer = b.component(
        "BALtree3dComposer",
        [world, 1.0, 1.0, 50.0, 35.0, 6, 29, False, 0, "bal-install"],
    )
    b.component("BALtree3dRenderer", [b.output(composer, 0), "bal-install"])
    b.component("BALGaussen", [None, [50.0] * 12, None, [10.0] * 12, None, 1.0])
    b.component("BALETP", [[25.0] * 12, [10.0] * 12, 45.0, b.output(info, 0), 0.5])
    for name in (
        "BALorganBulb",
        "BALorganHiddenReserved",
        "BALorganMultiRoot",
        "BALorganStemTuber",
        "BALorganSucculentPlant",
        "BALorganTapRoot",
    ):
        b.component(name, [world, 1, 1.0])
    for name in ("BALorganCreepingShoot", "BALorganGroundRunner", "BALorganRhizome"):
        b.component(name, [world, 3, 1, 1.0, False])
    for name in ("BALorganCushion", "BALorganTuft"):
        b.component(name, [world, 3, 1, 1.0])
    b.component("BALinfoExporter", [])
