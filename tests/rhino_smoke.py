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
TESTS = os.path.join(ROOT, "tests")
# The Rhino test runner starts this file by its path, so its folder is not in sys.path.
for folder in (TESTS, TOOLS):
    if folder not in sys.path:
        sys.path.insert(0, folder)
# Rhino keeps the modules of an earlier run. Load the present files.
sys.modules.pop("rhino_harness", None)
sys.modules.pop("rhino_similarity", None)

import Rhino
import rhino_harness as gsp
import rhino_similarity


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

    def soil_base_for_scale(scale, resolution=6):
        solved = solve_checked(
            "BALsoilBase", [rectangle(4.0 * scale, 4.0 * scale), resolution, False]
        )
        gsp.expect(len(solved.values(1)) > 0, "the scaled soil base has no triangles")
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
        return tuple(float(value) for value in (point.X, point.Y, point.Z))

    def curve_key(curve):
        if curve is None:
            return ("none",)
        if isinstance(curve, geometry.Line):
            return ("line", point_key(curve.From), point_key(curve.To))
        start = point_key(curve.PointAtStart)
        end = point_key(curve.PointAtEnd)
        bounds = curve.GetBoundingBox(True)
        low = point_key(bounds.Min)
        high = point_key(bounds.Max)
        polyline_points = None
        for method in curve.GetType().GetMethods(gsp.ALL_MEMBERS):
            parameters = method.GetParameters()
            if method.Name != "TryGetPolyline" or len(parameters) != 1:
                continue
            if not parameters[0].ParameterType.IsByRef:
                continue
            arguments = gsp.System.Array[gsp.System.Object]([None])
            if bool(method.Invoke(curve, arguments)):
                polyline = arguments[0]
                polyline_points = tuple(point_key(polyline[i]) for i in range(polyline.Count))
                break
        if polyline_points is None:
            nurbs = curve.ToNurbsCurve()
            if nurbs is not None:
                control_points = tuple(
                    (
                        point_key(nurbs.Points[index].Location),
                        float(nurbs.Points[index].Weight),
                    )
                    for index in range(nurbs.Points.Count)
                )
                knots = tuple(float(nurbs.Knots[index]) for index in range(nurbs.Knots.Count))
                polyline_points = (
                    int(nurbs.Degree), bool(nurbs.IsRational), bool(nurbs.IsPeriodic),
                    bool(nurbs.IsClosed),
                    (float(nurbs.Domain.T0), float(nurbs.Domain.T1)), control_points, knots
                )
            else:
                domain = curve.Domain
                polyline_points = tuple(
                    point_key(curve.PointAt(domain.ParameterAt(index / 32.0)))
                    for index in range(33)
                )
        return ("curve", float(curve.GetLength()), start, end, low, high, polyline_points)

    def curve_corner_points(curve):
        key = curve_key(curve)
        if key[0] == "line":
            return [key[1], key[2]]
        points = key[-1]
        if points and isinstance(points[0], tuple) and len(points[0]) == 3:
            return list(points)
        raise AssertionError("the output curve does not have polyline corner points")

    def expect_scaled_curve_points(actual, reference, output_index, scale, what):
        gsp.expect_equal(
            actual.paths(output_index), reference.paths(output_index), what + ": the paths"
        )
        actual_curves = actual.values(output_index)
        reference_curves = reference.values(output_index)
        gsp.expect_equal(
            len(actual_curves), len(reference_curves), what + ": the item count"
        )
        for item_index, (curve, reference_curve) in enumerate(
            zip(actual_curves, reference_curves)
        ):
            points = curve_corner_points(curve)
            reference_points = curve_corner_points(reference_curve)
            gsp.expect_equal(
                len(points), len(reference_points),
                f"{what}: item {item_index} corner count",
            )
            for point_index, (point, reference_point) in enumerate(
                zip(points, reference_points)
            ):
                for axis, (value, reference_value) in enumerate(
                    zip(point, reference_point)
                ):
                    gsp.expect(
                        abs(value / scale - reference_value) <= 1e-6,
                        f"{what}: item {item_index} corner {point_index} axis {axis} "
                        f"differs by more than 1e-6",
                    )

    def triangle_angles(curve):
        points = curve_corner_points(curve)[:3]

        def distance(a, b):
            return math.sqrt(sum((left - right) ** 2 for left, right in zip(a, b)))

        side_a = distance(points[1], points[2])
        side_b = distance(points[2], points[0])
        side_c = distance(points[0], points[1])

        def angle(opposite, adjacent_a, adjacent_b):
            cosine = (adjacent_a ** 2 + adjacent_b ** 2 - opposite ** 2) / (
                2 * adjacent_a * adjacent_b
            )
            return math.acos(max(-1.0, min(1.0, cosine)))

        return sorted(
            [
                angle(side_a, side_b, side_c),
                angle(side_b, side_a, side_c),
                angle(side_c, side_a, side_b),
            ]
        )

    def curve_signatures(solution, output_index):
        return [curve_key(curve) for curve in solution.values(output_index)]

    def ordered_curve_output(solution, output_index):
        return (solution.paths(output_index), curve_signatures(solution, output_index))

    def ordered_curve_outputs(solution, output_count):
        return [ordered_curve_output(solution, index) for index in range(output_count)]

    def mesh_key(mesh):
        vertices = tuple(
            tuple(float(value) for value in (vertex.X, vertex.Y, vertex.Z))
            for vertex in mesh.Vertices
        )
        faces = tuple(
            (int(face.A), int(face.B), int(face.C), int(face.D), bool(face.IsQuad))
            for face in mesh.Faces
        )
        return vertices, faces

    def ordered_mesh_output(solution, output_index):
        return solution.paths(output_index), [mesh_key(mesh) for mesh in solution.values(output_index)]

    def tree_property_key(info):
        plane = info.pln
        return (
            point_key(plane.Origin),
            point_key(plane.XAxis),
            point_key(plane.YAxis),
            point_key(plane.ZAxis),
            int(info.phase),
            float(info.height),
            float(info.radius),
            float(info.unitLen),
            int(info.seed),
        )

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
        with open(os.path.join(ROOT, "core", "VERSION"), encoding="utf-8") as stream:
            core_version = stream.read().strip()
        gsp.expect(
            f"Core version: {core_version}" in text,
            f"the core version {core_version} is missing",
        )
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

    def check_general_soil_scale():
        info = soil_info()
        reference = general_soil(soil_base_for_scale(1.0).value(0), info, 31)
        reference_counts = [len(reference.values(index)) for index in range(4)]

        def centroid_keys(solution, output_index, scale):
            keys = []
            for curve in solution.values(output_index):
                points = curve_corner_points(curve)[:3]
                keys.append(
                    tuple(
                        round(sum(point[axis] for point in points) / 3.0 / scale, 6)
                        for axis in range(3)
                    )
                )
            return keys

        reference_centroids = [
            centroid_keys(reference, index, 1.0) for index in range(4)
        ]
        for scale in (0.001, 0.01, 1.0, 100.0):
            solved = general_soil(soil_base_for_scale(scale).value(0), info, 31)
            counts = [len(solved.values(index)) for index in range(4)]
            gsp.expect_equal(counts, reference_counts, f"general soil counts at scale {scale}")
            for index in range(4):
                gsp.expect_equal(
                    centroid_keys(solved, index, scale),
                    reference_centroids[index],
                    f"general soil output {index} centroids at scale {scale}",
                )

    def check_organic_helpers_skip_bad_polygons():
        base = soil_base_for_scale(1.0).value(0)

        def polyline(coordinates):
            result = geometry.Polyline()
            for x, y, z in coordinates:
                result.Add(geometry.Point3d(x, y, z))
            return result

        original = polyline(
            [(0.0, 0.0, 0.0), (1.0, 0.0, 0.0), (0.0, 1.0, 0.0), (0.0, 0.0, 0.0)]
        )
        offset = polyline(
            [(0.1, 0.1, 0.0), (0.8, 0.1, 0.0), (0.1, 0.8, 0.0), (0.1, 0.1, 0.0)]
        )
        short = polyline(
            [(2.0, 2.0, 0.0), (2.1, 2.0, 0.0), (2.0, 2.0, 0.0)]
        )

        def polyline_list(*items):
            result = gsp.System.Collections.Generic.List[geometry.Polyline]()
            for item in items:
                result.Add(item)
            return result

        def line_keys(lines):
            return [curve_key(line) for line in lines]

        urban_valid = plugin.call_static(
            "Utils", "GenOrganicMatterUrban", base, polyline_list(original),
            polyline_list(offset), 0.1
        )
        urban_short = plugin.call_static(
            "Utils", "GenOrganicMatterUrban", base,
            polyline_list(original, short), polyline_list(offset, short), 0.1
        )
        urban_missing_offset = plugin.call_static(
            "Utils", "GenOrganicMatterUrban", base,
            polyline_list(original, short), polyline_list(offset), 0.1
        )
        urban_extra_offset = plugin.call_static(
            "Utils", "GenOrganicMatterUrban", base,
            polyline_list(original), polyline_list(offset, short), 0.1
        )
        gsp.expect(len(urban_valid) > 0, "the valid urban organic matter polygon made no lines")
        expected_urban = line_keys(urban_valid)
        gsp.expect_equal(line_keys(urban_short), expected_urban, "urban organic matter short polygon")
        gsp.expect_equal(
            line_keys(urban_missing_offset), expected_urban, "urban organic matter missing offset"
        )
        gsp.expect_equal(
            line_keys(urban_extra_offset), expected_urban, "urban organic matter extra offset"
        )

        biochar_valid = plugin.call_static(
            "Utils", "GenOrganicMatterBiochar", base, polyline_list(offset)
        )
        biochar_short = plugin.call_static(
            "Utils", "GenOrganicMatterBiochar", base, polyline_list(offset, short)
        )
        gsp.expect_equal(
            line_keys(biochar_short), line_keys(biochar_valid), "biochar organic matter short polygon"
        )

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
        third = solve_checked("BALsoilDiagramUrban", inputs[:-2] + [18, 0.5])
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
        gsp.expect_equal(
            [curve_signatures(first, index) for index in range(6)],
            [curve_signatures(second, index) for index in range(6)],
            "the exact ordered urban soil outputs for seed 17",
        )
        gsp.expect(
            any(curve_signatures(first, index) != curve_signatures(third, index)
                for index in range(6)),
            "a second urban soil seed did not change any output",
        )

    def check_soil_urban_scale():
        def urban_soil(scale):
            base = soil_base_for_scale(scale).value(0)
            return solve_checked(
                "BALsoilDiagramUrban",
                [base, 0.3, 0.4, 0.2, [0.0], [2.0], 0.1, 17, 0.5],
            )

        reference = urban_soil(1.0)
        reference_counts = [len(reference.values(index)) for index in range(6)]
        for scale in (0.01, 0.1, 1.0, 10.0, 1000.0):
            solved = urban_soil(scale)
            counts = [len(solved.values(index)) for index in range(6)]
            gsp.expect_equal(counts, reference_counts, f"urban soil counts at scale {scale}")
            for index in range(6):
                expect_scaled_curve_points(
                    solved, reference, index, scale, f"urban soil output {index} at scale {scale}"
                )
            gsp.expect(
                len(solved.values(4)) > 0,
                f"urban soil organic matter has no lines at scale {scale}",
            )

    def check_soil_urban_offset_angles():
        base = soil_base_for_scale(1.0).value(0)
        solved = solve_checked(
            "BALsoilDiagramUrban", [base, 0.3, 0.4, 0.2, [0.0], [2.0], 0.1, 17, 0.5]
        )
        expected_angles = (
            sorted([math.pi / 3.0, math.pi / 3.0, math.pi / 3.0]),
            sorted([math.pi / 6.0, math.pi / 3.0, math.pi / 2.0]),
        )
        for output_index in (0, 1, 2):
            for item_index, curve in enumerate(solved.values(output_index)):
                actual_angles = triangle_angles(curve)
                angle_error = min(
                    max(abs(actual - expected) for actual, expected in zip(actual_angles, wanted))
                    for wanted in expected_angles
                )
                gsp.expect(
                    angle_error <= 1e-6,
                    f"urban soil output {output_index} triangle {item_index} has an unexpected shape",
                )

    def check_soil_urban_stones_scale():
        for scale in (0.1, 1.0, 10.0):
            base = soil_base_for_scale(scale).value(0)
            solved = plugin.solve(
                "BALsoilDiagramUrban",
                [base, 0.0, 0.25, 0.25, [0.5], [5.0], 0.0, 17, 0.5],
            )
            gsp.expect_equal(solved.errors, [], f"urban soil stone errors at scale {scale}")
            for output_index in (0, 1, 2, 3, 5):
                for item_index, curve in enumerate(solved.values(output_index)):
                    points = curve_corner_points(curve)
                    gsp.expect(
                        len(points) >= 3,
                        f"urban soil output {output_index} curve {item_index} has fewer than "
                        f"three corners at scale {scale}",
                    )

    def check_sample_dimension():
        points = gsp.System.Collections.Generic.List[geometry.Point3d]()
        for y in range(6):
            for x in range(7):
                points.Add(
                    geometry.Point3d(
                        x + 0.11 * math.sin((x + 1) * (y + 2)),
                        y + 0.09 * math.cos((x + 2) * (y + 1)),
                        0.0,
                    )
                )

        native_2 = plugin.call_static("NativeApi", "SampleElimination", points, 4.0, 2, 5)
        native_3 = plugin.call_static("NativeApi", "SampleElimination", points, 4.0, 3, 5)
        points_2 = [point_key(point) for point in gsp.Plugin.get(native_2, "P")]
        points_3 = [point_key(point) for point in gsp.Plugin.get(native_3, "P")]
        gsp.expect(points_2 != points_3, "the dimension probe did not change the selection")

        def selected_indices(selected, dimension):
            used = set()
            result = []
            for selected_point in selected:
                key = point_key(selected_point)
                match = next(
                    (
                        index for index, input_point in enumerate(points)
                        if index not in used and point_key(input_point) == key
                    ),
                    None,
                )
                gsp.expect(
                    match is not None,
                    f"dimension {dimension} selected point {key} has no unused input index",
                )
                used.add(match)
                result.append(match)
            return result

        indices_2 = selected_indices(gsp.Plugin.get(native_2, "P"), 2)
        indices_3 = selected_indices(gsp.Plugin.get(native_3, "P"), 3)
        gsp.expect_equal(
            indices_2, [10, 18, 21, 33, 41],
            f"dimension 2 selected input indices: {indices_2}",
        )
        gsp.expect_equal(
            indices_3, [16, 18, 20, 35, 41],
            f"dimension 3 selected input indices: {indices_3}",
        )

        method = next(
            method
            for method in plugin.find_type("cppUtils").GetMethods(gsp.ALL_MEMBERS)
            if method.Name == "SampleElim" and method.GetParameters().Length == 5
        )
        arguments = gsp.System.Array[gsp.System.Object]([points, 4.0, 2, 5, None])
        method.Invoke(None, arguments)
        wrapper_points = [point_key(point) for point in arguments[4]]
        gsp.expect_equal(wrapper_points, points_2, "the point overload with dimension 2")

    def check_soil_urban_stones():
        # Stones need a sand ratio of 0. This is the only test that runs the stone clusters.
        solved_base = solve_checked("BALsoilBase", [rectangle(), 6, False])
        base = solved_base.value(0)

        def inputs(seed):
            return [base, 0.0, 0.25, 0.25, [0.5], [5.0], 0.0, seed, 0.5]

        first = solve_checked("BALsoilDiagramUrban", inputs(17))
        second = solve_checked("BALsoilDiagramUrban", inputs(17))
        other = solve_checked("BALsoilDiagramUrban", inputs(5))
        gsp.expect_equal(len(first.values(0)), 0, "sand output at a sand ratio of 0")
        gsp.expect(len(first.values(1)) > 0, "the clay output with stones is empty")
        gsp.expect(len(first.values(2)) > 0, "the biochar output with stones is empty")
        for index in (1, 2, 3, 5):
            check_finite_curves(first.values(index), f"urban soil with stones, output {index}")
        gsp.expect_equal(
            ordered_curve_outputs(first, 6),
            ordered_curve_outputs(second, 6),
            "the exact ordered Urban Soil outputs with stones for one seed",
        )
        gsp.expect(
            ordered_curve_outputs(first, 6) != ordered_curve_outputs(other, 6),
            "a second seed gave the same Urban Soil outputs with stones",
        )

    def check_soil_urban_ratio_sum():
        # 0.3 + 0.4 + 0.2 + 0.1 is 0.9999999999999999 in floating point. The component compared
        # the sum with 1 exactly and gave an error for these ratios.
        base = soil_base().value(0)
        solved = solve_checked(
            "BALsoilDiagramUrban", [base, 0.3, 0.4, 0.2, [0.0], [2.0], 0.1, 17, 0.5]
        )
        gsp.expect(len(solved.values(5)) > 0, "Urban Soil with ratios 0.3, 0.4, 0.2, 0.1 is empty")
        wrong = plugin.solve(
            "BALsoilDiagramUrban", [base, 0.3, 0.4, 0.2, [0.0], [2.0], 0.2, 17, 0.5]
        )
        gsp.expect_equal(len(wrong.errors), 1, "the error count for ratios with the sum 1.1")

    def check_tree_2d_phase_range():
        for phase in (0, 13):
            solved = plugin.solve("BALtree2d", [[geometry.Plane.WorldXY], [10.0], [phase], [35.0], [95.0]])
            gsp.expect_equal(
                solved.errors, ["Phase out of range ([1, 12] for tree)."],
                f"the error of Tree_2D for phase {phase}",
            )
        for phase in (1, 12):
            make_tree_2d(10.0, phase)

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
        query = geometry.Point3d(2.0, 2.0, 0.0)
        def observe(inputs):
            soil_map = solve_checked("BALSoilMap2d", [geometry.Plane.WorldXY, inputs]).value(0)
            map_type = soil_map.GetType()
            unit_length = float(
                map_type.GetField("worldUnitLen", gsp.ALL_MEMBERS).GetValue(soil_map)
            )
            nearest_method = map_type.GetMethod("GetNearestPoint", gsp.ALL_MEMBERS)
            gsp.expect(nearest_method is not None, "the 2D soil map has no nearest point method")
            frame = map_type.GetField("frame", gsp.ALL_MEMBERS).GetValue(soil_map)
            frame_type = frame.GetType()
            to_canonical = next(
                method
                for method in frame_type.GetMethods(gsp.ALL_MEMBERS)
                if method.Name == "ToCanonical"
                and method.GetParameters().Length == 1
                and str(method.GetParameters()[0].ParameterType.FullName)
                == "Rhino.Geometry.Point3d"
            )
            to_world = next(
                method
                for method in frame_type.GetMethods(gsp.ALL_MEMBERS)
                if method.Name == "ToWorld"
                and method.GetParameters().Length == 1
                and str(method.GetParameters()[0].ParameterType.FullName)
                == "Rhino.Geometry.Point3d"
            )
            canonical_query = to_canonical.Invoke(
                frame, gsp.System.Array[gsp.System.Object]([query])
            )
            nearest = nearest_method.Invoke(
                soil_map, gsp.System.Array[gsp.System.Object]([canonical_query])
            )
            world_nearest = to_world.Invoke(
                frame, gsp.System.Array[gsp.System.Object]([nearest])
            )
            return point_key(world_nearest), unit_length, world_nearest

        rectangle_observations = [observe([rectangle()]) for _ in range(30)]
        rectangle_signature = rectangle_observations[0][:2]
        bounds = rectangle().BoundingBox
        for index, (nearest_key, unit_length, nearest) in enumerate(rectangle_observations):
            gsp.expect(nearest.IsValid, f"rectangle map {index} has an invalid nearest point")
            gsp.expect(math.isfinite(unit_length) and unit_length > 0.0,
                       f"rectangle map {index} unit length is not positive")
            gsp.expect(
                bounds.Min.X - 1e-9 <= nearest.X <= bounds.Max.X + 1e-9
                and bounds.Min.Y - 1e-9 <= nearest.Y <= bounds.Max.Y + 1e-9
                and abs(nearest.Z) <= 1e-9,
                f"rectangle map {index} nearest point is outside the rectangle",
            )
            gsp.expect(
                nearest.DistanceTo(query) <= unit_length * 1.5,
                f"rectangle map {index} nearest point is too far from the query",
            )
            gsp.expect_equal((nearest_key, unit_length), rectangle_signature,
                             f"rectangle map {index} result")

        points = [
            geometry.Point3d(0.0, 0.0, 0.0),
            geometry.Point3d(0.0, 4.0, 0.0),
            geometry.Point3d(4.0, 0.0, 0.0),
            geometry.Point3d(4.0, 4.0, 0.0),
        ]
        point_orders = [points, list(reversed(points)), [points[i] for i in (2, 0, 3, 1)]]
        point_observations = [observe(order) for order in point_orders]
        point_signature = point_observations[0][:2]
        gsp.expect_equal(point_signature, rectangle_signature,
                         "the rectangle and corner-point map results")
        for index, (nearest_key, unit_length, _) in enumerate(point_observations):
            gsp.expect_equal((nearest_key, unit_length), point_signature,
                             f"point map order {index} result")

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
        repeated = solve_checked("BALSoilMap3d", [geometry.Plane.WorldXY, mesh, 2])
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
        gsp.expect_equal(
            [point_key(point) for point in points],
            [point_key(point) for point in repeated.values(1)],
            "the exact ordered 3D soil map points",
        )
        map_type = maps[0].GetType()
        unit_length = float(
            map_type.GetField("worldUnitLen", gsp.ALL_MEMBERS).GetValue(maps[0])
        )
        repeated_map = repeated.values(0)[0]
        repeated_unit_length = float(
            repeated_map.GetType()
            .GetField("worldUnitLen", gsp.ALL_MEMBERS)
            .GetValue(repeated_map)
        )
        gsp.expect_equal(unit_length, repeated_unit_length, "the 3D soil map unit length")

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
            [ordered_curve_output(first, 0), ordered_curve_output(first, 1)],
            [ordered_curve_output(second, 0), ordered_curve_output(second, 1)],
            "the fixed-seed sectional roots",
        )

    def check_root_planar():
        soil_map = soil_map_2d()
        inputs = [soil_map, geometry.Point3d(2, 2, 0), 1.0, 3, 2, None, None, 5.0, False]
        solved = solve_checked(
            "BALRootPlanar",
            inputs,
        )
        repeated = solve_checked("BALRootPlanar", inputs)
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
        gsp.expect_equal(
            ordered_curve_outputs(solved, 7),
            ordered_curve_outputs(repeated, 7),
            "the exact ordered planar root outputs",
        )

    def check_root_organic_matter():
        soil_map = soil_map_2d()
        root_line = geometry.Line(geometry.Point3d(1, 2, 0), geometry.Point3d(1, 0, 0))
        second_line = geometry.Line(geometry.Point3d(3, 2, 0), geometry.Point3d(3, 0, 0))
        root_lines = [root_line, second_line, root_line]
        inputs = [soil_map, root_lines, False, None, None]
        solved = solve_checked("BALRootOM", inputs)
        repeated = solve_checked("BALRootOM", inputs)
        lines = solved.values(0)
        gsp.expect(len(lines) > 0, "root organic matter output is empty")
        check_finite_curves(lines, "root organic matter line")
        gsp.expect_equal(
            ordered_curve_output(solved, 0), ordered_curve_output(repeated, 0),
            "the exact ordered segmented root organic matter output",
        )

        base = soil_base().value(0)
        info = soil_info()
        triangles = general_soil(base, info, 31).values(3)
        dispersed_inputs = [soil_map, root_lines, True, info, triangles]
        dispersed = solve_checked("BALRootOM", dispersed_inputs)
        dispersed_repeated = solve_checked("BALRootOM", dispersed_inputs)
        gsp.expect(len(dispersed.values(0)) > 0, "dispersed root organic matter is empty")
        gsp.expect_equal(
            ordered_curve_output(dispersed, 0),
            ordered_curve_output(dispersed_repeated, 0),
            "the exact ordered dispersed root organic matter output",
        )

    def make_tree_2d(height=3.0, phase=3, plane=None):
        if plane is None:
            plane = geometry.Plane.WorldXY
        return solve_checked(
            "BALtree2d",
            [[plane], [height], [phase], [35.0], [95.0]],
        )

    def check_tree_2d():
        solved = make_tree_2d()
        repeated = make_tree_2d()
        gsp.expect(len(solved.values(0)) == 1, "2D tree trunk count is not one")
        gsp.expect(len(solved.values(1)) > 0, "2D tree canopy is empty")
        gsp.expect_equal(len(solved.values(2)), 10, "phase 3 side branch count")
        gsp.expect_equal(len(solved.values(3)), 0, "phase 3 top branch count")
        gsp.expect(len(solved.values(4)) == 1, "2D tree info count is not one")
        info = solved.values(4)[0]
        gsp.expect_close(info.height, 3.0, "2D tree height")
        check_finite_curves(solved.values(0) + solved.values(1), "2D tree curve")
        gsp.expect_equal(
            ordered_curve_outputs(solved, 4) +
                [tree_property_key(solved.values(4)[0])],
            ordered_curve_outputs(repeated, 4) +
                [tree_property_key(repeated.values(4)[0])],
            "the exact ordered 2D tree outputs",
        )

    def check_tree_2d_phase_history():
        fresh_phase_12 = make_tree_2d(phase=12)
        make_tree_2d(phase=11)
        after_phase_11 = make_tree_2d(phase=12)
        gsp.expect_equal(
            ordered_curve_outputs(fresh_phase_12, 4) +
                [tree_property_key(fresh_phase_12.values(4)[0])],
            ordered_curve_outputs(after_phase_11, 4) +
                [tree_property_key(after_phase_11.values(4)[0])],
            "phase 12 after phase 11 versus a fresh phase 12 tree",
        )

    def top_branch_rows(solution, height):
        rows = []
        for curve in solution.values(3):
            start, end = curve.PointAtStart, curve.PointAtEnd
            rows.append(tuple(
                value / height for value in (start.X, start.Y, start.Z, end.X, end.Y, end.Z)
            ))
        return rows

    def expect_same_rows(actual, expected, what, tolerance=1e-9):
        gsp.expect_equal(len(actual), len(expected), what + ": the row count")
        left = list(actual)
        for row in expected:
            match = next(
                (
                    index for index, other in enumerate(left)
                    if all(abs(a - b) <= tolerance for a, b in zip(row, other))
                ),
                None,
            )
            gsp.expect(match is not None, f"{what}: no row is equal to {row}")
            left.pop(match)

    def check_tree_2d_scale():
        # The top branches of phases 9 and 10 have no random part, so a tree is the same at each
        # model scale. The test for "this branch starts at the end of that branch" used a fixed
        # distance of 0.1. With it, a tree of height 1 had 30 top branches in phase 9, not 62,
        # and Rhino stopped in phase 10.
        for phase, count in ((9, 62), (10, 126)):
            reference = top_branch_rows(make_tree_2d(30.0, phase), 30.0)
            gsp.expect_equal(len(reference), count, f"phase {phase} top branch count")
            for height in (0.05, 1.0, 3.0, 300.0):
                expect_same_rows(
                    top_branch_rows(make_tree_2d(height, phase), height),
                    reference,
                    f"top branches of phase {phase} at height {height}, divided by the height",
                )

    def check_tree_2d_branch_removal():
        # Phases 10 to 12 compute the level of each top branch, and phases 11 and 12 remove
        # branches with all their descendants. Each top branch that stays must start at the top
        # of the trunk or at the end of a top branch that stays.
        for height in (0.05, 1.0, 10.0):
            for phase in (10, 11, 12):
                solved = make_tree_2d(height, phase)
                top = solved.values(3)
                what = f"height {height}, phase {phase}"
                gsp.expect(len(top) > 0, what + ": the tree has no top branch")
                ends = [curve.PointAtEnd for curve in top]
                ends.append(solved.values(0)[0].PointAtEnd)
                for index, curve in enumerate(top):
                    start = curve.PointAtStart
                    gsp.expect(
                        any(start.DistanceTo(end) <= 1e-9 * height for end in ends),
                        f"{what}: top branch {index} does not start at the trunk or at a branch",
                    )

    def check_tree_root_2d():
        soil_map = soil_map_2d()
        # Tree Root 2D draws the basic roots if the soil grid unit is 0.05 to 0.15 of the tree
        # height, and it warns if the unit is larger. A height of 10 units is in that range.
        tree_info = make_tree_2d(10.0 * soil_map.worldUnitLen).values(4)[0]
        solved = solve_checked("BALtreeRoot2d", [tree_info, soil_map])
        repeated = solve_checked("BALtreeRoot2d", [tree_info, soil_map])
        gsp.expect_equal(tree_info.phase, 3, "2D tree root input phase")
        # v1 leaves the All Roots output unset. The other three outputs have named assignments.
        gsp.expect_equal(
            [len(solved.values(index)) for index in range(4)],
            [0, 3, 2, 0],
            "phase 3 all, main, new and dead root counts",
        )
        check_finite_curves(solved.values(1) + solved.values(2), "2D tree root")
        gsp.expect_equal(
            ordered_curve_outputs(solved, 4),
            ordered_curve_outputs(repeated, 4),
            "the exact ordered 2D tree root outputs",
        )

    tree_wrapper_type = plugin.find_type("Tree3DWrapper")

    def compose_tree(plane=None, seed=29, global_scale=1.0, phase=6):
        if plane is None:
            plane = geometry.Plane.WorldXY
        solved = solve_checked(
            "BALtree3dComposer",
            [plane, global_scale, 1.0, 50.0, 35.0, phase, seed, False, 0, "bal-smoke"],
        )
        return gsp.System.Activator.CreateInstance(
            tree_wrapper_type,
            gsp.System.Array[gsp.System.Object]([solved.value(0)]),
        )

    def render_tree(wrapper):
        return solve_checked("BALtree3dRenderer", [[wrapper], "bal-smoke"])

    def render_trees(trees):
        # An output of a component gives Tree3D objects. The renderer takes wrappers.
        wrappers = [
            tree if tree.GetType().Name == "Tree3DWrapper" else gsp.System.Activator.CreateInstance(
                tree_wrapper_type, gsp.System.Array[gsp.System.Object]([tree])
            )
            for tree in trees
        ]
        return solve_checked("BALtree3dRenderer", [wrappers, "bal-smoke"])

    def check_tree_3d_composer():
        first = compose_tree(seed=29)
        second = compose_tree(seed=29)
        first_render = render_tree(first)
        second_render = render_tree(second)
        gsp.expect(len(first_render.values(0)) > 0, "3D tree trunk is empty")
        gsp.expect(len(first_render.values(1)) + len(first_render.values(2)) > 0,
                   "3D tree branches are empty")
        gsp.expect_equal(
            ordered_curve_outputs(first_render, 3),
            ordered_curve_outputs(second_render, 3),
            "the fixed-seed 3D tree curves",
        )

    def check_tree_3d_composer_phase_range():
        for phase in (0, -1):
            solved = plugin.solve(
                "BALtree3dComposer",
                [geometry.Plane.WorldXY, 1.0, 1.0, 50.0, 35.0, phase, 29, False, 0, ""],
            )
            gsp.expect_equal(
                solved.errors,
                ["Phase should be at least 1."],
                f"Tree 3D Composer error for phase {phase}",
            )
            gsp.expect_equal(solved.warnings, [], f"Tree 3D Composer warnings for phase {phase}")
            gsp.expect(
                all(value is None for value in solved.values(0)),
                f"Tree 3D Composer gave a tree for phase {phase}",
            )

        phase_one = compose_tree(seed=29, phase=1)
        gsp.expect(phase_one.IsValid, "Tree 3D Composer returned no phase 1 tree")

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
        inputs = [[tree_a, tree_b]]
        solved = solve_checked("BALtreeInteraction", inputs)
        repeated = solve_checked("BALtreeInteraction", inputs)
        gsp.expect_equal(len(solved.values(0)), 2, "interacting tree count")
        first_render = render_trees(solved.values(0))
        second_render = render_trees(repeated.values(0))
        gsp.expect_equal(
            ordered_curve_outputs(first_render, 3),
            ordered_curve_outputs(second_render, 3),
            "the exact ordered forest interaction tree outputs",
        )

    def check_tree_energy_canopy():
        def make_canopy(scale, phase):
            rendered = render_tree(
                compose_tree(seed=29, global_scale=scale, phase=phase)
            )
            trunks = rendered.values(0)
            branches = rendered.values(1) + rendered.values(2)
            gsp.expect(len(branches) > 0, "3D tree has no branch input for the energy canopy")
            solved = solve_checked("BALtreeEnergyCanopy", [trunks, [scale], branches])
            meshes = solved.values(0)
            gsp.expect_equal(len(meshes), 1, f"energy canopy mesh count at scale {scale}")
            gsp.expect(meshes[0].Faces.Count > 0, f"energy canopy has no faces at scale {scale}")
            gsp.expect(meshes[0].IsValid, f"energy canopy is invalid at scale {scale}")
            return rendered, branches, solved, meshes[0]

        def scaled_box(box, scale):
            values = (box.Min.X, box.Min.Y, box.Min.Z, box.Max.X, box.Max.Y, box.Max.Z)
            return tuple(value / scale for value in values)

        phase6_first = make_canopy(1.0, 6)
        phase6_repeated = make_canopy(1.0, 6)
        gsp.expect_equal(
            ordered_mesh_output(phase6_first[2], 0),
            ordered_mesh_output(phase6_repeated[2], 0),
            "the exact repeated phase 6 energy canopy mesh at scale 1",
        )
        # Without a trunk, the canopy is the convex hull of the branch end points: its bounding
        # box is the box of these points. The tree follows the global scale, so the box divided
        # by the scale is the same for each scale. The scale 1 tree of each phase comes first.
        rendered_by_case = {}
        hull_reference = {}
        for scale, phase in (
            (1.0, 2), (1.0, 6), (0.01, 2), (0.01, 6), (0.001, 6), (100.0, 2)
        ):
            rendered, branches, solved, _ = make_canopy(scale, phase)
            rendered_by_case[(scale, phase)] = (rendered, branches, solved)
            hulls = solve_checked("BALtreeEnergyCanopy", [None, None, branches]).values(0)
            gsp.expect_equal(len(hulls), 1, f"branch hull count at scale {scale}, phase {phase}")
            gsp.expect(hulls[0].IsValid, f"branch hull is invalid at scale {scale}, phase {phase}")
            point_box = geometry.BoundingBox.Empty
            for curve in branches:
                point_box.Union(curve.PointAtStart)
                point_box.Union(curve.PointAtEnd)
            hull_bounds = scaled_box(hulls[0].GetBoundingBox(True), scale)
            point_bounds = scaled_box(point_box, scale)
            reference = hull_reference.setdefault(phase, hull_bounds)
            for index in range(6):
                gsp.expect(
                    abs(hull_bounds[index] - point_bounds[index]) <= 1e-9,
                    f"phase {phase} at scale {scale}: hull box coordinate {index} is "
                    f"{hull_bounds[index]}, and the branch points give {point_bounds[index]}",
                )
                gsp.expect(
                    abs(hull_bounds[index] - reference[index]) <= 1e-6,
                    f"phase {phase} at scale {scale}: hull box coordinate {index} is "
                    f"{hull_bounds[index]}, and scale 1 gives {reference[index]}",
                )

        rendered, branches, _ = rendered_by_case[(1.0, 2)]
        no_trunk = solve_checked("BALtreeEnergyCanopy", [None, None, branches])
        invalid_radius = plugin.solve(
            "BALtreeEnergyCanopy", [rendered.values(0), [0.0], branches]
        )
        gsp.expect_equal(invalid_radius.errors, [], "canopy error for a zero trunk radius")
        gsp.expect_equal(
            len(invalid_radius.warnings), 1, "canopy warning count for a zero trunk radius"
        )
        gsp.expect(
            "branch hull only" in invalid_radius.warnings[0],
            "zero trunk radius did not report the branch hull fallback",
        )
        gsp.expect_equal(
            [mesh_key(mesh) for mesh in invalid_radius.values(0)],
            [mesh_key(mesh) for mesh in no_trunk.values(0)],
            "zero trunk radius did not use the branch hull",
        )

        flat_branches = [
            geometry.LineCurve(
                geometry.Point3d(0.0, 0.0, 0.0), geometry.Point3d(1.0, 0.0, 0.0)
            ),
            geometry.LineCurve(
                geometry.Point3d(0.0, 0.0, 0.0), geometry.Point3d(0.0, 1.0, 0.0)
            ),
            geometry.LineCurve(
                geometry.Point3d(1.0, 0.0, 0.0), geometry.Point3d(0.0, 1.0, 0.0)
            ),
        ]
        flat = plugin.solve("BALtreeEnergyCanopy", [None, None, flat_branches])
        gsp.expect_equal(flat.errors, [], "canopy errors for flat branches")
        gsp.expect_equal(len(flat.warnings), 1, "canopy warning count for flat branches")
        gsp.expect(
            "no canopy mesh" in flat.warnings[0],
            "flat branches did not report the missing canopy mesh",
        )
        gsp.expect(
            all(value is None for value in flat.values(0)),
            "flat branches gave a canopy mesh",
        )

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
            ordered_curve_outputs(first, 4),
            ordered_curve_outputs(second, 4),
            "the fixed-seed 3D roots",
        )
        check_finite_curves(
            first.values(0) + first.values(1), "3D tap and master roots"
        )

        map_result = solve_checked(
            "BALSoilMap3d", [geometry.Plane.WorldXY, cube_mesh(), 80]
        )
        soil_map = map_result.value(0)
        tree_plane = geometry.Plane(
            geometry.Point3d(0.6, 0.7, 0.8),
            geometry.Vector3d.XAxis,
            geometry.Vector3d.YAxis,
        )
        map_tree_info = render_tree(compose_tree(tree_plane, 29)).values(3)[0]
        root_component = gsp.System.Activator.CreateInstance(
            plugin.find_type("BALtreeRoot3d")
        )
        map_first = solve_checked(
            root_component, [[map_tree_info], soil_map, False, 1.0]
        )
        map_second = solve_checked(
            root_component, [[map_tree_info], soil_map, False, 1.0]
        )
        gsp.expect_equal(
            ordered_curve_outputs(map_first, 4),
            ordered_curve_outputs(map_second, 4),
            "the repeated map-backed 3D root cache output",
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

    def check_organ_small_base_number():
        plane = geometry.Plane.WorldXY
        # A Tuft with one organ has that organ and no new organ.
        tuft = plugin.solve("BALorganTuft", [plane, 1, 1, 1.0])
        gsp.expect_equal(tuft.errors, [], "Tuft errors for a base number of 1")
        gsp.expect_equal(tuft.warnings, [], "Tuft warnings for a base number of 1")
        gsp.expect_equal(tuft.value(0), "active", "Tuft state for a base number of 1")
        gsp.expect_equal(
            [len(tuft.values(index)) for index in range(1, 6)], [1, 0, 2, 0, 3],
            "Tuft output counts for a base number of 1",
        )
        # A Cushion draws its organs in pairs: with a base number of 1 it has no organ in the
        # phases 1 and 2, and one pair in phase 3.
        no_organ = (
            "The cushion has no organ in this phase. Use a base number of 3 or more, "
            "or a later phase."
        )
        for phase in (1, 2):
            cushion = plugin.solve("BALorganCushion", [plane, 1, phase, 1.0])
            gsp.expect_equal(cushion.errors, [], f"Cushion errors in phase {phase}")
            gsp.expect_equal(cushion.warnings, [no_organ], f"Cushion warning in phase {phase}")
            gsp.expect_equal(
                [len(cushion.values(index)) for index in range(1, 6)], [0, 0, 0, 0, 0],
                f"Cushion output counts for a base number of 1 in phase {phase}",
            )
        cushion = solve_checked("BALorganCushion", [plane, 1, 3, 1.0])
        gsp.expect_equal(len(cushion.values(1)), 2, "Cushion organs for a base number of 1 in phase 3")
        gsp.expect_equal(len(cushion.values(5)), 3, "Cushion root lines in phase 3")
        # Ground Runner, Rhizome and Creeping Shoot have the same rule for a symmetric organ.
        for name in ("BALorganGroundRunner", "BALorganRhizome", "BALorganCreepingShoot"):
            solved = plugin.solve(name, [plane, 1, 1, 1.0, True])
            gsp.expect_equal(solved.errors, [], f"{name} errors for a base number of 1")
            gsp.expect_equal(solved.value(0), "active", f"{name} state for a base number of 1")
        # No base number and phase of this range gives an error.
        for name in ("BALorganTuft", "BALorganCushion"):
            for count in (1, 3, 5):
                for phase in range(9):
                    solved = plugin.solve(name, [plane, count, phase, 1.0])
                    gsp.expect_equal(
                        solved.errors, [], f"{name} errors for base number {count}, phase {phase}"
                    )
        for name in ("BALorganGroundRunner", "BALorganRhizome", "BALorganCreepingShoot"):
            for count in (1, 3, 5):
                for phase in range(9):
                    for symmetric in (True, False):
                        solved = plugin.solve(name, [plane, count, phase, 1.0, symmetric])
                        gsp.expect_equal(
                            solved.errors, [],
                            f"{name} errors for base number {count}, phase {phase}, "
                            f"symmetric {symmetric}",
                        )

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
    report.run(
        "General Soil: the triangle classes do not depend on the model scale",
        check_general_soil_scale,
    )
    report.run(
        "Urban Soil organic matter helpers skip short and unmatched polygons",
        check_organic_helpers_skip_bad_polygons,
    )
    report.run("General Soil RndControl: fixed-seed native sampling", check_general_soil_randomness_control)
    report.run("Urban Soil: seed 17 repeats and a new seed changes output", check_soil_urban)
    report.run(
        "Urban Soil: the result does not depend on the model scale",
        check_soil_urban_scale,
    )
    report.run(
        "Urban Soil: each offset triangle has the shape of its soil triangle",
        check_soil_urban_offset_angles,
    )
    report.run("Urban Soil with stones: one seed repeats and a new seed changes output", check_soil_urban_stones)
    report.run(
        "Urban Soil with stones: small and large models give no error",
        check_soil_urban_stones_scale,
    )
    report.run("Urban Soil: ratios with a floating-point sum of 1 are valid", check_soil_urban_ratio_sum)
    report.run("SampleElim: the point overload uses its dimension", check_sample_dimension)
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
    report.run("Tree 2D phase 12: output does not depend on earlier phases", check_tree_2d_phase_history)
    report.run("Tree 2D: phases 1 to 12 are valid", check_tree_2d_phase_range)
    report.run("Tree 2D: the top branches do not depend on the model scale", check_tree_2d_scale)
    report.run("Tree 2D phases 10 to 12: small trees end, and no branch loses its parent", check_tree_2d_branch_removal)
    report.run("Tree Root 2D: tree info and soil map connection", check_tree_root_2d)
    report.run("Tree 3D Composer: fixed-seed tree curves", check_tree_3d_composer)
    report.run(
        "Tree 3D Composer: a phase below 1 gives an error",
        check_tree_3d_composer_phase_range,
    )
    report.run("Tree 3D Renderer: tree curves and info", check_tree_3d_renderer)
    report.run("Forest Interaction: two separated trees", check_tree_interaction)
    report.run(
        "Tree Energy Canopy: small trees and flat branch sets",
        check_tree_energy_canopy,
    )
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
    report.run("Organs with a base number: a base number of 1", check_organ_small_base_number)
    report.run("Debug: empty store outputs", check_debug)
    report.run("a native failure appears as a component error", check_native_failure)

    rhino_similarity.register(report, plugin, gsp)

    report.finish()


main()
