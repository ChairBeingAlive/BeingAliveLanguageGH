"""Rhino smoke tests for the BeingAliveLanguage v2 plugin.

Run this script in Rhino 8 with:
    python3 core/tools/gsp_rhino.py
Build the plugin first with:
    python3 core/tools/gsp.py check
"""

import json
import math
import os
import sys
import xml.etree.ElementTree as ET

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TOOLS = os.path.join(ROOT, "core", "tools")
if TOOLS not in sys.path:
    sys.path.insert(0, TOOLS)
sys.modules.pop("rhino_harness", None)

import Rhino
import rhino_harness as gsp


def main():
    report = gsp.Report(ROOT)
    try:
        plugin = gsp.Plugin(ROOT, report)
    except Exception as error:  # noqa: BLE001
        failure = error

        def plugin_load():
            raise failure

        report.run("the plugin loads in Rhino", plugin_load)
        report.finish()
        return

    report.run(
        "the native library loads in Rhino", lambda: plugin.check_native_library(report)
    )
    report.run(
        "Grasshopper can make each component", lambda: plugin.check_components(report)
    )
    report.run(
        "a mesh keeps its data in the Rhino adapter",
        lambda: plugin.check_mesh_adapter(report),
    )
    report.run(
        "each input type of the harness keeps its value",
        lambda: plugin.check_input_types(report),
    )

    def check_v1_component_contract():
        with open(
            os.path.join(ROOT, "tests", "v1_components.json"), encoding="utf-8"
        ) as stream:
            expected_components = json.load(stream)["components"]

        by_guid = {}
        component_types = plugin.component_types()
        for component_type in component_types:
            instance = gsp.System.Activator.CreateInstance(component_type)
            by_guid.setdefault(str(instance.ComponentGuid).lower(), []).append(
                (component_type, instance)
            )

        problems = []
        if len(component_types) != len(expected_components):
            problems.append(
                f"the plugin has {len(component_types)} component classes, "
                f"expected {len(expected_components)}"
            )

        for expected in expected_components:
            guid = expected["guid"].lower()
            matches = by_guid.get(guid, [])
            if len(matches) != 1:
                problems.append(f"{guid} has {len(matches)} component classes")
                continue

            component_type, instance = matches[0]
            if component_type.Name != expected["class"]:
                problems.append(
                    f"{guid} has class {component_type.Name}, expected {expected['class']}"
                )
            if instance.Name != expected["name"]:
                problems.append(f"{guid} has name {instance.Name!r}")
            if instance.NickName != expected["nickname"]:
                problems.append(f"{guid} has nickname {instance.NickName!r}")
            if instance.Category != expected["category"]:
                problems.append(f"{guid} has category {instance.Category!r}")
            if instance.SubCategory != expected["subcategory"]:
                problems.append(f"{guid} has subcategory {instance.SubCategory!r}")
            if str(instance.Exposure).lower() != expected["exposure"].lower():
                problems.append(f"{guid} has exposure {instance.Exposure}")
            if bool(instance.Obsolete) != expected["obsolete"]:
                problems.append(
                    f"{guid} has obsolete={bool(instance.Obsolete)}, "
                    f"expected {expected['obsolete']}"
                )

            for side in ("inputs", "outputs"):
                actual_parameters = list(
                    instance.Params.Input if side == "inputs" else instance.Params.Output
                )
                expected_parameters = expected[side]
                if len(actual_parameters) != len(expected_parameters):
                    problems.append(
                        f"{guid} has {len(actual_parameters)} {side}, "
                        f"expected {len(expected_parameters)}"
                    )
                    continue
                for index, (actual, wanted) in enumerate(
                    zip(actual_parameters, expected_parameters)
                ):
                    label = f"{guid} {side}[{index}]"
                    if actual.Name != wanted["name"]:
                        problems.append(f"{label} has name {actual.Name!r}")
                    if actual.NickName != wanted["nickname"]:
                        problems.append(f"{label} has nickname {actual.NickName!r}")
                    if actual.GetType().Name != wanted["type"]:
                        problems.append(f"{label} has type {actual.GetType().Name}")
                    if str(actual.Access).lower() != wanted["access"].lower():
                        problems.append(f"{label} has access {actual.Access}")
                    if bool(actual.Optional) != wanted["optional"]:
                        problems.append(
                            f"{label} has optional={bool(actual.Optional)}"
                        )
        gsp.expect(not problems, "; ".join(problems))

    def check_component_categories_and_icons():
        problems = []
        for component_type in plugin.component_types():
            instance = gsp.System.Activator.CreateInstance(component_type)
            if instance.Category != "BAL":
                problems.append(f"{component_type.Name} has category {instance.Category!r}")
            icon = instance.Icon_24x24
            if icon is None:
                problems.append(f"{component_type.Name} has no icon")
            elif (int(icon.Width), int(icon.Height)) != (24, 24):
                problems.append(
                    f"{component_type.Name} has a {icon.Width} by {icon.Height} icon"
                )
        gsp.expect(not problems, "; ".join(problems))

    report.run("all 47 v1 component contracts", check_v1_component_contract)
    report.run("BAL categories and 24 by 24 icons", check_component_categories_and_icons)

    geometry = Rhino.Geometry

    def solve_checked(component, inputs):
        solved = plugin.solve(component, inputs)
        solved.expect_no_messages()
        return solved

    def rectangle(width=4.0, height=4.0):
        return geometry.Rectangle3d(geometry.Plane.WorldXY, width, height)

    def soil_base():
        solved = solve_checked("BALsoilBase", [rectangle(), 3, False])
        gsp.expect(len(solved.values(1)) > 0, "the soil base has no triangles")
        return solved

    def soil_info(sand=0.4, silt=0.3, clay=0.3):
        return solve_checked("BALsoilAnalysis", [sand, silt, clay]).value(0)

    def general_soil(base=None, info=None, seed=31):
        if base is None:
            base = soil_base().value(0)
        if info is None:
            info = soil_info()
        return solve_checked("BALsoilDiagramGeneral", [base, info, None, seed])

    def soil_map_2d():
        solved = solve_checked(
            "BALSoilMap2d", [geometry.Plane.WorldXY, [rectangle()]]
        )
        return solved.value(0)

    def point_key(point):
        return tuple(round(float(value), 12) for value in (point.X, point.Y, point.Z))

    def curve_key(curve):
        if isinstance(curve, geometry.Line):
            return ("line", point_key(curve.From), point_key(curve.To))
        start = point_key(curve.PointAtStart)
        end = point_key(curve.PointAtEnd)
        bounds = curve.GetBoundingBox(True)
        low = point_key(bounds.Min)
        high = point_key(bounds.Max)
        return ("curve", round(float(curve.GetLength()), 12), start, end, low, high)

    def curve_signatures(solution, output_index):
        return sorted(curve_key(curve) for curve in solution.values(output_index))

    def check_finite_curves(values, what):
        for index, curve in enumerate(values):
            if isinstance(curve, geometry.Line):
                coordinates = point_key(curve.From) + point_key(curve.To)
                length = float(curve.Length)
            else:
                bounds = curve.GetBoundingBox(True)
                coordinates = point_key(curve.PointAtStart) + point_key(curve.PointAtEnd)
                coordinates += point_key(bounds.Min) + point_key(bounds.Max)
                length = float(curve.GetLength())
            gsp.expect(
                math.isfinite(length) and all(math.isfinite(value) for value in coordinates),
                f"{what} {index} has a non-finite coordinate or length",
            )

    def check_bal_info():
        solved = solve_checked("BALinfoExporter", [])
        text = solved.value(0)
        gsp.expect("Native library loaded successfully from:" in text, "the library path is missing")
        gsp.expect("Core version: 2.1.0" in text, "the core version is missing")
        with open(
            os.path.join(ROOT, "BeingAliveLanguage", "BeingAliveLanguage.csproj"),
            encoding="utf-8-sig",
        ) as stream:
            project = ET.fromstring(stream.read())
        project_version = project.findtext(".//Version")
        gsp.expect(
            project_version is not None and f"Plugin version: {project_version}" in text,
            "the plugin version is missing",
        )

    def check_soil_analysis():
        solved = solve_checked("BALsoilAnalysis", [0.4, 0.3, 0.3])
        info = solved.value(0)
        gsp.expect_close(info.rSand, 0.4, "sand ratio")
        gsp.expect_close(info.rSilt, 0.3, "silt ratio")
        gsp.expect_close(info.rClay, 0.3, "clay ratio")
        gsp.expect(0.0 <= info.wiltingPoint < info.fieldCapacity <= info.saturation <= 1.0,
                   "soil water thresholds are not ordered")

    def check_soil_base():
        solved = solve_checked("BALsoilBase", [rectangle(), 3, False])
        base = solved.value(0)
        triangles = solved.values(1)
        gsp.expect(len(triangles) >= 12, "the soil grid has too few triangles")
        gsp.expect_equal(len(base.soilT), len(triangles), "soil base triangle count")
        gsp.expect(float(base.unitL) > 0.0, "soil base unit length is not positive")
        for index, triangle in enumerate(triangles):
            gsp.expect(triangle.IsValid, f"soil triangle {index} is invalid")

    def check_general_soil():
        base = soil_base().value(0)
        info = soil_info()
        first = solve_checked("BALsoilDiagramGeneral", [base, info, None, 31])
        second = solve_checked("BALsoilDiagramGeneral", [base, info, None, 31])
        counts = [len(first.values(index)) for index in range(4)]
        gsp.expect(all(count > 0 for count in counts), "a soil class has no triangles")
        gsp.expect_equal(
            [curve_signatures(first, index) for index in range(4)],
            [curve_signatures(second, index) for index in range(4)],
            "the fixed-seed general soil output",
        )
        check_finite_curves(first.values(3), "general soil triangle")

    def check_general_soil_randomness_control():
        base = soil_base().value(0)
        info = soil_info()
        first = solve_checked("BALsoilDiagramGeneral_RndControl", [base, info, None, 47, 5])
        second = solve_checked("BALsoilDiagramGeneral_RndControl", [base, info, None, 47, 5])
        gsp.expect(all(len(first.values(index)) > 0 for index in range(4)),
                   "a controlled soil class has no triangles")
        gsp.expect_equal(
            [curve_signatures(first, index) for index in range(4)],
            [curve_signatures(second, index) for index in range(4)],
            "the fixed-seed controlled soil output",
        )

    def check_soil_urban():
        base = soil_base().value(0)
        inputs = [base, 0.4, 0.4, 0.2, [0.0], [2.0], 0.0, 17, 0.5]
        first = solve_checked("BALsoilDiagramUrban", inputs)
        second = solve_checked("BALsoilDiagramUrban", inputs)
        first_counts = [len(first.values(index)) for index in range(6)]
        second_counts = [len(second.values(index)) for index in range(6)]
        expected_sand_count = round(len(base.soilT) * 0.4)
        gsp.expect_equal(
            first_counts[0], expected_sand_count, "urban sand triangle count"
        )
        gsp.expect(first_counts[1] > 0, "the urban clay output is empty")
        gsp.expect(first_counts[2] > 0, "the urban biochar output is empty")
        gsp.expect_equal(first_counts[3], 0, "stone output without stone input")
        gsp.expect_equal(first_counts[4], 0, "organic matter output at zero ratio")
        gsp.expect_equal(
            first_counts[0] + first_counts[1] + first_counts[2],
            first_counts[5],
            "urban material partition count",
        )
        for index in (0, 1, 2, 5):
            check_finite_curves(first.values(index), f"urban soil output {index}")
        # The v1 code picks the sand, clay and biochar triangles in a Guid.NewGuid() order, and
        # the seed sets only the stone sampling. Thus the clay and biochar counts can change from
        # one solution to the next. The counts that do not depend on that order must not.
        gsp.expect_equal(second_counts[0], first_counts[0], "the second urban sand count")
        gsp.expect_equal(
            second_counts[0] + second_counts[1] + second_counts[2],
            second_counts[5],
            "the second urban material partition count",
        )

    def check_soil_water():
        base = soil_base().value(0)
        info = soil_info()
        triangles = general_soil(base, info, 31).values(3)
        solved = solve_checked("BALsoilWaterOffset", [info, triangles, 0.5])
        for index in range(5):
            gsp.expect_equal(len(solved.values(index)), len(triangles), f"water output {index} count")
        gsp.expect_equal(curve_signatures(solved, 3), curve_signatures(general_soil(base, info, 31), 3),
                         "the saturation triangles")

    def check_soil_organic_inner():
        base = soil_base().value(0)
        info = soil_info()
        triangles = general_soil(base, info, 31).values(3)
        solved = solve_checked("BALsoilOrganicMatterInner", [base, info, triangles, 0.4])
        lines = solved.values(0)
        prop = solved.value(1)
        gsp.expect(len(lines) > 0, "inner organic matter has no lines")
        gsp.expect_close(prop.dOM, 0.4, "inner organic matter density")
        check_finite_curves(lines, "inner organic matter line")

    def check_soil_organic_top():
        base = soil_base().value(0)
        solved = solve_checked("BALsoilOrganicMatterTop", [base, 1, 0.4])
        lines = solved.values(0)
        gsp.expect(len(lines) > 0, "surface organic matter has no lines")
        check_finite_curves(lines, "surface organic matter line")

    def check_soil_organic_top_alter():
        base = soil_base().value(0)
        info = soil_info()
        triangles = general_soil(base, info, 31).values(3)
        inner = solve_checked("BALsoilOrganicMatterInner", [base, info, triangles, 0.4])
        solved = solve_checked("BALsoilOrganicMatterTopAlter", [inner.value(1), 1])
        lines = solved.values(0)
        gsp.expect(len(lines) > 0, "dependent surface organic matter has no lines")
        check_finite_curves(lines, "dependent surface organic matter line")

    def check_soil_compaction():
        base = soil_base().value(0)
        info = soil_info()
        triangles = general_soil(base, info, 31).values(3)
        water = solve_checked("BALsoilWaterOffset", [info, triangles, 0.5])
        compact_line = geometry.LineCurve(
            geometry.Point3d(-10, 4, 0), geometry.Point3d(10, 4, 0)
        )
        solved = solve_checked(
            "BALsoilCompaction",
            [base, triangles, water.values(0), 0.5, compact_line, 20.0, 0.5],
        )
        gsp.expect(solved.value(4).IsClosed, "the affected boundary is not closed")
        compacted = solved.values(0)
        compacted_water = solved.values(1)
        non_compacted = solved.values(2)
        non_compacted_water = solved.values(3)
        gsp.expect_equal(
            len(compacted), len(water.values(0)), "compacted core triangle count"
        )
        gsp.expect_equal(
            len(compacted_water), len(compacted), "compacted water triangle count"
        )
        gsp.expect_equal(len(non_compacted), 0, "core outside the deep compact area")
        gsp.expect_equal(
            len(non_compacted_water), 0, "water outside the deep compact area"
        )
        for index, curve in enumerate(compacted_water):
            gsp.expect(curve.IsClosed, f"compacted water triangle {index} is open")
        check_finite_curves(compacted_water, "compacted water triangle")
        gsp.expect_equal(
            len(compacted) + len(non_compacted),
            len(water.values(0)),
            "compacted and non-compacted core count",
        )

    def make_fan():
        plane = geometry.Plane.WorldXY
        inner = geometry.ArcCurve(geometry.Arc(plane, 1.0, math.pi / 2.0))
        outer = geometry.ArcCurve(geometry.Arc(plane, 3.0, math.pi / 2.0))
        outer.Reverse()
        fan = geometry.PolyCurve()
        fan.Append(inner)
        fan.Append(geometry.LineCurve(inner.PointAtEnd, outer.PointAtStart))
        fan.Append(outer)
        fan.Append(geometry.LineCurve(outer.PointAtEnd, inner.PointAtStart))
        return fan

    def check_morph_fan():
        base = soil_base().value(0)
        soil = general_soil(base, soil_info(), 31)
        solved = solve_checked("BALmorphFan", [base, soil.values(3), make_fan()])
        gsp.expect_equal(len(solved.values(0)), len(soil.values(3)), "morphed triangle count")
        gsp.expect(solved.value(1).IsValid, "the transformed plane is invalid")
        check_finite_curves(solved.values(0), "morphed triangle")

    def check_soil_info_text():
        text = solve_checked("BALsoilInfo", [soil_info()]).value(0)
        gsp.expect("::Soil Info::" in text, "the soil information header is missing")
        gsp.expect("field capacity:" in text, "the field capacity text is missing")

    def check_map_2d():
        solved = solve_checked("BALSoilMap2d", [geometry.Plane.WorldXY, [rectangle()]])
        soil_map = solved.value(0)
        map_type = soil_map.GetType()
        unit_length_field = map_type.GetField("unitLen", gsp.ALL_MEMBERS)
        gsp.expect(unit_length_field is not None, "the 2D soil map has no unit length field")
        unit_length = float(unit_length_field.GetValue(soil_map))
        gsp.expect(
            math.isfinite(unit_length) and unit_length > 0.0,
            "the 2D soil map unit length is not finite and positive",
        )

        query = geometry.Point3d(2.0, 2.0, 0.0)
        nearest_method = map_type.GetMethod("GetNearestPoint", gsp.ALL_MEMBERS)
        gsp.expect(nearest_method is not None, "the 2D soil map has no nearest point method")
        nearest = nearest_method.Invoke(
            soil_map, gsp.System.Array[gsp.System.Object]([query])
        )
        bounds = rectangle().BoundingBox
        gsp.expect(nearest.IsValid, "the nearest point is invalid")
        gsp.expect(
            bounds.Min.X - 1e-9 <= nearest.X <= bounds.Max.X + 1e-9
            and bounds.Min.Y - 1e-9 <= nearest.Y <= bounds.Max.Y + 1e-9
            and abs(nearest.Z) <= 1e-9,
            "the nearest point is outside the input soil rectangle",
        )
        gsp.expect(
            nearest.DistanceTo(query) <= unit_length * 1.5,
            "the nearest point is too far from the query",
        )
        check_finite_curves([geometry.Line(query, nearest)], "2D soil map nearest point")

    def cube_mesh():
        vertices = [
            (0.1, 0.2, 0.3), (1.1, 0.2, 0.3), (1.1, 1.2, 0.3), (0.1, 1.2, 0.3),
            (0.1, 0.2, 1.3), (1.1, 0.2, 1.3), (1.1, 1.2, 1.3), (0.1, 1.2, 1.3),
        ]
        faces = [
            (0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4),
            (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7),
        ]
        mesh = gsp.make_mesh(vertices, faces)
        gsp.expect(mesh.IsClosed, "the double-precision quad cube is not closed")
        gsp.expect(mesh.Faces[0].IsQuad, "the test mesh has no quad")
        return mesh

    def check_map_3d():
        mesh = cube_mesh()
        solved = solve_checked("BALSoilMap3d", [geometry.Plane.WorldXY, mesh, 2])
        maps = solved.values(0)
        points = solved.values(1)
        gsp.expect_equal(len(maps), 1, "3D soil map object count")
        gsp.expect_equal(maps[0].GetType().Name, "SoilMap3d", "3D soil map object type")
        gsp.expect_equal(len(points), 2, "3D soil map sample count")
        for index, point in enumerate(points):
            gsp.expect(
                0.1 <= point.X <= 1.1 and 0.2 <= point.Y <= 1.2 and 0.3 <= point.Z <= 1.3,
                f"3D sample {index} is outside the cube",
            )

    def make_zero_area_soil_base():
        soil_base_type = plugin.find_type("SoilBase")
        state_type = plugin.find_type("BaseGridState")
        constructors = [ctor for ctor in soil_base_type.GetConstructors() if ctor.GetParameters().Length == 6]
        gsp.expect_equal(len(constructors), 1, "SoilBase constructor count")

        triangles = gsp.System.Collections.Generic.List[geometry.Polyline]()
        for index in range(8):
            x = float(index * 2)
            points = [
                geometry.Point3d(x, 0.0, 0.0),
                geometry.Point3d(x + 1.0, 0.0, 0.0),
                geometry.Point3d(x, 1.0, 0.0),
            ]
            triangle = geometry.Polyline()
            for point in points + [points[0]]:
                triangle.Add(point)
            triangles.Add(triangle)

        arguments = gsp.System.Array[gsp.System.Object](
            [
                rectangle(0.0, 4.0),
                geometry.Plane.WorldXY,
                triangles,
                1.0,
                gsp.System.Enum.ToObject(state_type, 0),
                geometry.Transform.Identity,
            ]
        )
        return constructors[0].Invoke(arguments)

    def check_native_failure_message():
        invalid_base = make_zero_area_soil_base()
        info = soil_info(1.0, 0.0, 0.0)
        solved = plugin.solve(
            "BALsoilDiagramGeneral_RndControl", [invalid_base, info, None, 17, 5]
        )
        gsp.expect_equal(len(solved.errors), 1, "native component error count")
        gsp.expect("area" in solved.errors[0].lower(), "native area error is missing")

    def check_root_sectional():
        soil_map = soil_map_2d()
        inputs = [soil_map, geometry.Point3d(2, 2, 0), 1, 2, 13, None, None, 5.0, False]
        first = solve_checked("BALRootSectional", inputs)
        second = solve_checked("BALRootSectional", inputs)
        gsp.expect_equal(len(first.values(0)), 2, "sectional primary root count")
        gsp.expect_equal(len(first.values(1)), 0, "sectional secondary roots at one step")
        gsp.expect_equal(
            [curve_signatures(first, 0), curve_signatures(first, 1)],
            [curve_signatures(second, 0), curve_signatures(second, 1)],
            "the fixed-seed sectional roots",
        )

    def check_root_planar():
        soil_map = soil_map_2d()
        solved = solve_checked(
            "BALRootPlanar",
            [soil_map, geometry.Point3d(2, 2, 0), 1.0, 3, 2, None, None, 5.0, False],
        )
        level_counts = [len(solved.values(index)) for index in range(1, 6)]
        gsp.expect_equal(level_counts, [2, 4, 8, 0, 0], "planar root phase levels")
        gsp.expect_equal(
            len(solved.values(0)), sum(level_counts), "all planar root line count"
        )
        absorbent = solved.values(6)
        # CreateAbsorbent divides each root line of nonzero length into five parts and draws two
        # absorbent roots at each of the four inner points. A line of zero length gets none.
        long_lines = [line for line in solved.values(0) if line.Length > 0]
        gsp.expect_equal(
            len(absorbent), 8 * len(long_lines), "planar absorbent line count"
        )
        check_finite_curves(solved.values(0), "planar root")
        check_finite_curves(absorbent, "planar absorbent root")

    def check_root_organic_matter():
        soil_map = soil_map_2d()
        root_line = geometry.Line(geometry.Point3d(1, 2, 0), geometry.Point3d(1, 0, 0))
        solved = solve_checked("BALRootOM", [soil_map, [root_line], False, None, None])
        lines = solved.values(0)
        gsp.expect(len(lines) > 0, "root organic matter output is empty")
        check_finite_curves(lines, "root organic matter line")

    def make_tree_2d(height=3.0):
        return solve_checked(
            "BALtree2d",
            [[geometry.Plane.WorldXY], [height], [3], [35.0], [95.0]],
        )

    def check_tree_2d():
        solved = make_tree_2d()
        gsp.expect(len(solved.values(0)) == 1, "2D tree trunk count is not one")
        gsp.expect(len(solved.values(1)) > 0, "2D tree canopy is empty")
        gsp.expect_equal(len(solved.values(2)), 10, "phase 3 side branch count")
        gsp.expect_equal(len(solved.values(3)), 0, "phase 3 top branch count")
        gsp.expect(len(solved.values(4)) == 1, "2D tree info count is not one")
        info = solved.values(4)[0]
        gsp.expect_close(info.height, 3.0, "2D tree height")
        check_finite_curves(solved.values(0) + solved.values(1), "2D tree curve")

    def check_tree_root_2d():
        soil_map = soil_map_2d()
        # Tree Root 2D draws the basic roots if the soil grid unit is 0.05 to 0.15 of the tree
        # height, and it warns if the unit is larger. A height of 10 units is in that range.
        tree_info = make_tree_2d(10.0 * soil_map.unitLen).values(4)[0]
        solved = solve_checked("BALtreeRoot2d", [tree_info, soil_map])
        gsp.expect_equal(tree_info.phase, 3, "2D tree root input phase")
        # v1 leaves the All Roots output unset. The other three outputs have named assignments.
        gsp.expect_equal(
            [len(solved.values(index)) for index in range(4)],
            [0, 3, 2, 0],
            "phase 3 all, main, new and dead root counts",
        )
        check_finite_curves(solved.values(1) + solved.values(2), "2D tree root")

    tree_wrapper_type = plugin.find_type("Tree3DWrapper")

    def compose_tree(plane=None, seed=29):
        if plane is None:
            plane = geometry.Plane.WorldXY
        solved = solve_checked(
            "BALtree3dComposer",
            [plane, 1.0, 1.0, 50.0, 35.0, 6, seed, False, 0, "bal-smoke"],
        )
        return gsp.System.Activator.CreateInstance(
            tree_wrapper_type,
            gsp.System.Array[gsp.System.Object]([solved.value(0)]),
        )

    def render_tree(wrapper):
        return solve_checked("BALtree3dRenderer", [[wrapper], "bal-smoke"])

    def check_tree_3d_composer():
        first = compose_tree(seed=29)
        second = compose_tree(seed=29)
        first_render = render_tree(first)
        second_render = render_tree(second)
        gsp.expect(len(first_render.values(0)) > 0, "3D tree trunk is empty")
        gsp.expect(len(first_render.values(1)) + len(first_render.values(2)) > 0,
                   "3D tree branches are empty")
        gsp.expect_equal(
            [curve_signatures(first_render, index) for index in range(3)],
            [curve_signatures(second_render, index) for index in range(3)],
            "the fixed-seed 3D tree curves",
        )

    def check_tree_3d_renderer():
        wrapper = compose_tree(seed=29)
        rendered = render_tree(wrapper)
        branch_data = wrapper.Tree.GetBranch()
        split_flags = branch_data.Item2.Values
        expected_side_count = sum(
            1 for flags in split_flags for flag in flags if not bool(flag)
        )
        expected_top_count = sum(
            1 for flags in split_flags for flag in flags if bool(flag)
        )
        gsp.expect_equal(
            len(rendered.values(0)), len(wrapper.Tree.GetTrunk()), "3D renderer trunk count"
        )
        gsp.expect_equal(
            len(rendered.values(1)), expected_side_count, "3D renderer side branch count"
        )
        gsp.expect_equal(
            len(rendered.values(2)), expected_top_count, "3D renderer top branch count"
        )
        gsp.expect_equal(len(rendered.values(3)), 1, "3D tree renderer info count")
        check_finite_curves(
            rendered.values(0) + rendered.values(1) + rendered.values(2),
            "3D tree renderer curve",
        )

    def check_tree_interaction():
        plane_a = geometry.Plane.WorldXY
        plane_b = geometry.Plane(geometry.Point3d(10, 0, 0), geometry.Vector3d(0, 0, 1))
        tree_a = compose_tree(plane_a, 29)
        tree_b = compose_tree(plane_b, 29)
        solved = solve_checked("BALtreeInteraction", [[tree_a, tree_b]])
        gsp.expect_equal(len(solved.values(0)), 2, "interacting tree count")

    def check_tree_energy_canopy():
        rendered = render_tree(compose_tree(seed=29))
        trunks = rendered.values(0)
        branches = rendered.values(1) + rendered.values(2)
        gsp.expect(len(branches) > 0, "3D tree has no branch input for the energy canopy")
        solved = solve_checked("BALtreeEnergyCanopy", [trunks, [1.0], branches])
        meshes = solved.values(0)
        gsp.expect_equal(len(meshes), 1, "energy canopy mesh count")
        gsp.expect(meshes[0].Faces.Count > 0, "energy canopy mesh has no faces")

    def check_tree_root_3d():
        rendered = render_tree(compose_tree(seed=29))
        tree_info = rendered.values(3)[0]
        first = solve_checked("BALtreeRoot3d", [[tree_info], None, False, 1.0])
        second = solve_checked("BALtreeRoot3d", [[tree_info], None, False, 1.0])
        root_counts = [len(first.values(index)) for index in range(4)]
        gsp.expect(root_counts[0] > 0, "3D tap roots are empty")
        gsp.expect(root_counts[1] > 0, "3D master roots are empty")
        gsp.expect_equal(root_counts[2], 0, "3D explorer roots with toggle off")
        gsp.expect_equal(root_counts[3], 0, "3D dead roots at phase 6")
        gsp.expect_equal(
            [curve_signatures(first, index) for index in range(4)],
            [curve_signatures(second, index) for index in range(4)],
            "the fixed-seed 3D roots",
        )
        check_finite_curves(
            first.values(0) + first.values(1), "3D tap and master roots"
        )

    def check_climate_etp():
        info = soil_info()
        precipitation = [25.0] * 12
        temperature = [10.0] * 12
        solved = solve_checked("BALETP", [precipitation, temperature, 45.0, info, 0.5])
        pet = solved.values(0)
        actual = solved.values(1)
        surplus = solved.values(2)
        deficit = solved.values(3)
        reserve = solved.values(4)
        gsp.expect_equal(len(pet), 12, "monthly PET count")
        gsp.expect_equal(len(actual), 12, "monthly actual ET count")
        gsp.expect(all(a <= p + 1e-10 for a, p in zip(actual, pet)), "actual ET exceeds PET")
        gsp.expect(all(value >= 0.0 for value in surplus + deficit + reserve),
                   "water balance has a negative value")
        maximum = solved.value(5)
        gsp.expect(maximum > 0.0, "maximum reserve is not positive")
        gsp.expect(all(value <= maximum + 1e-10 for value in reserve), "reserve exceeds its maximum")

    def check_gaussen():
        precipitation = [50.0] * 12
        temperature = [10.0] * 12
        solved = solve_checked("BALGaussen", [None, precipitation, None, temperature, None, 1.0])
        gsp.expect_equal(len(solved.values(0)), 27, "Gaussen frame line count")
        gsp.expect_equal(len(solved.values(1)), 1, "temperature curve count")
        gsp.expect_equal(len(solved.values(2)), 1, "precipitation curve count")
        # Branches: 12 months, the precipitation unit, the temperature unit, 11 precipitation
        # labels from 0 to 100 mm (the scale for a maximum of 50 mm), and the temperature labels.
        # A temperature label is half of a precipitation label, up to 30 degrees (the scale for
        # a maximum of 10 degrees): 0, 5, ..., 30 is 7 labels.
        expected_label_branch_counts = [12, 1, 1, 11, 7]
        gsp.expect_equal(
            [len(branch) for branch in solved.branches(3)],
            expected_label_branch_counts,
            "Gaussen label location branches",
        )
        gsp.expect_equal(
            [len(branch) for branch in solved.branches(4)],
            expected_label_branch_counts,
            "Gaussen label text branches",
        )
        gsp.expect(
            all(value.IsValid for value in solved.values(3)),
            "a Gaussen label plane is invalid",
        )
        labels = [str(value) for value in solved.values(4)]
        gsp.expect("Jan" in labels, "the month labels are missing")
        gsp.expect("Precipitation (mm)" in labels, "the precipitation unit label is missing")

    def organ_inputs(class_name):
        three = {"BALorganBulb", "BALorganHiddenReserved", "BALorganMultiRoot",
                 "BALorganStemTuber", "BALorganSucculentPlant", "BALorganTapRoot"}
        if class_name in three:
            return [geometry.Plane.WorldXY, 1, 1.0]
        if class_name in {"BALorganCreepingShoot", "BALorganGroundRunner", "BALorganRhizome"}:
            return [geometry.Plane.WorldXY, 3, 1, 1.0, False]
        return [geometry.Plane.WorldXY, 3, 1, 1.0]

    def check_organ(class_name):
        solved = solve_checked(class_name, organ_inputs(class_name))
        gsp.expect_equal(solved.value(0), "active", class_name + " state")
        geometry_values = solved.values(1) + solved.values(2) + solved.values(3) + solved.values(4) + solved.values(5)
        gsp.expect(len(geometry_values) > 0, class_name + " has no output geometry")
        check_finite_curves(geometry_values, class_name + " geometry")

    def check_debug():
        plugin.call_static("DebugStore", "Clear")
        solved = solve_checked("BALdebug", [])
        for index in range(4):
            gsp.expect_equal(len(solved.values(index)), 0, f"debug output {index} after clear")

    def check_native_failure():
        check_native_failure_message()

    report.run("BAL Info: native path and core version", check_bal_info)
    report.run("Soil Analysis: ratio and water thresholds", check_soil_analysis)
    report.run("Soil Base: triangle grid and unit length", check_soil_base)
    report.run("General Soil: fixed-seed triangle classes", check_general_soil)
    report.run("General Soil RndControl: fixed-seed native sampling", check_general_soil_randomness_control)
    report.run("Urban Soil: native sampling and fixed-seed counts", check_soil_urban)
    report.run("Soil Water: triangle count and saturation output", check_soil_water)
    report.run("Soil Interior Organic Matter: lines and density", check_soil_organic_inner)
    report.run("Soil Surface Organic Matter: independent output", check_soil_organic_top)
    report.run("Soil Surface Organic Matter dependent: property input", check_soil_organic_top_alter)
    report.run("Soil Compaction: affected boundary and triangle count", check_soil_compaction)
    report.run("Bound Morph Fan: mapped soil triangles", check_morph_fan)
    report.run("Soil Information: text fields", check_soil_info_text)
    report.run("SoilMap2d: nearest point on the map", check_map_2d)
    report.run("SoilMap3d: double-precision closed quad mesh sampling", check_map_3d)
    report.run("Root Sectional: fixed-seed root curves", check_root_sectional)
    report.run("Root Planar: generated root lines", check_root_planar)
    report.run("Root Organic Matter: segmented lines", check_root_organic_matter)
    report.run("Tree 2D: trunk, canopy and tree info", check_tree_2d)
    report.run("Tree Root 2D: tree info and soil map connection", check_tree_root_2d)
    report.run("Tree 3D Composer: fixed-seed tree curves", check_tree_3d_composer)
    report.run("Tree 3D Renderer: tree curves and info", check_tree_3d_renderer)
    report.run("Forest Interaction: two separated trees", check_tree_interaction)
    report.run("Tree Energy Canopy: mesh from rendered branches", check_tree_energy_canopy)
    report.run("Tree Root 3D: fixed-seed root curves", check_tree_root_3d)
    report.run("Climate Hydraulic Balance: monthly invariants", check_climate_etp)
    report.run("Climate Gaussen: monthly labels and curves", check_gaussen)
    report.run("Organ Bulb: active state and geometry", lambda: check_organ("BALorganBulb"))
    report.run("Organ Creeping Shoot: active state and geometry", lambda: check_organ("BALorganCreepingShoot"))
    report.run("Organ Cushion: active state and geometry", lambda: check_organ("BALorganCushion"))
    report.run("Organ Ground Runner: active state and geometry", lambda: check_organ("BALorganGroundRunner"))
    report.run("Organ Hidden Reserved: active state and geometry", lambda: check_organ("BALorganHiddenReserved"))
    report.run("Organ Multi Root: active state and geometry", lambda: check_organ("BALorganMultiRoot"))
    report.run("Organ Rhizome: active state and geometry", lambda: check_organ("BALorganRhizome"))
    report.run("Organ Stem Tuber: active state and geometry", lambda: check_organ("BALorganStemTuber"))
    report.run("Organ Succulent Plant: active state and geometry", lambda: check_organ("BALorganSucculentPlant"))
    report.run("Organ Tap Root: active state and geometry", lambda: check_organ("BALorganTapRoot"))
    report.run("Organ Tuft: active state and geometry", lambda: check_organ("BALorganTuft"))
    report.run("Debug: empty store outputs", check_debug)
    report.run("a native failure appears as a component error", check_native_failure)

    report.finish()


main()
