#nullable enable

using System;
using Gsp;
using Xunit;

namespace BeingAliveLanguage.Tests;

public class SampleEliminationTests {
  private const string Function = "bal.sample_elimination";

  [Fact]
  public void SampleEliminationReturnsTheRequestedSubsetAndRemovesOnePointFromACloserPair() {
    double[] points = {
      0, 0, 0,
      0.01, 0, 0,
      10, 0, 0
    };
    Bundle output = GspCase.Call(
        Function, "close_pair", Input(points, area: 0.1, dimension: 2, outputCount: 2));
    double[] selected = output.GetDoubles("P", 3);

    Assert.Equal(2L, output.Rows("P"));
    AssertSelectedPointsAreSubset(points, selected);
    Assert.True(Contains(selected, 10, 0, 0));
    Assert.NotEqual(Contains(selected, 0, 0, 0), Contains(selected, 0.01, 0, 0));
    Assert.Equal(
        ReferenceIndices(points, area: 0.1, dimension: 2, outputCount: 2),
        SelectedIndices(points, selected));
  }

  [Fact]
  public void SampleEliminationMatchesReferenceForBothReportedDefects() {
    double[] heapPoints = {
      10, 0, 0,
      0, 0, 0,
      0.01, 0, 0
    };
    int[] heapIndices = AssertMatchesReference(
        "heap_reference", heapPoints, area: 1, dimension: 2, outputCount: 2);
    Assert.Contains(0, heapIndices);

    double[] cellPoints = {
      -1e15, 0, 0,
      0.06249, 0, 0,
      0.06251, 0, 0,
      1, 0, 0,
      2, 0, 0,
      3, 0, 0,
      4, 0, 0,
      5, 0, 0
    };
    int[] cellIndices = AssertMatchesReference(
        "far_cell_reference", cellPoints, area: 1e-4, dimension: 2, outputCount: 7);
    Assert.Contains(0, cellIndices);
    Assert.True(Array.IndexOf(cellIndices, 1) < 0 || Array.IndexOf(cellIndices, 2) < 0);
  }

  [Fact]
  public void SampleEliminationMatchesReferenceForAllSmallCounts() {
    for (int count = 2; count <= 9; count++) {
      double[] randomPoints = UniformPoints(new Random(100 + count), count, 1, 1, 1);
      var linePoints = new double[count * 3];
      for (int index = 0; index < count; index++) {
        linePoints[index * 3] = index * 0.01;
      }

      for (int outputCount = 1; outputCount < count; outputCount++) {
        AssertMatchesReference(
            $"small_random_n{count}_m{outputCount}", randomPoints,
            area: 1, dimension: 2, outputCount);
        AssertMatchesReference(
            $"small_line_n{count}_m{outputCount}", linePoints,
            area: 1, dimension: 2, outputCount);
      }
    }
  }

  [Fact]
  public void SampleEliminationMatchesReferenceForSeededRandomSets() {
    foreach (int count in new[] { 50, 200, 500 }) {
      foreach (int dimension in new[] { 2, 3 }) {
        for (int seed = 0; seed < 20; seed++) {
          double zRange = dimension == 2 ? 0 : 1;
          double[] points = UniformPoints(
              new Random(10_000 + count * 10 + dimension * 100 + seed),
              count, 1, 1, zRange);
          foreach (int outputCount in new[] { 1, count / 4, count / 2, count - 1 }) {
            AssertMatchesReference(
                $"random_n{count}_d{dimension}_s{seed}_m{outputCount}", points,
                area: 1, dimension, outputCount);
          }
        }
      }
    }
  }

  [Fact]
  public void SampleEliminationMatchesReferenceForRegularTriangleGrid() {
    double[] points = TriangleCentres(4, 4, 12);
    int count = points.Length / 3;
    foreach (int outputCount in new[] { count / 4, count / 2, count - 1 }) {
      AssertMatchesReference(
          $"triangle_grid_n{count}_m{outputCount}", points,
          area: 16, dimension: 2, outputCount);
    }
  }

  [Fact]
  public void SampleEliminationMatchesReferenceForCoincidentPoints() {
    const int count = 2_000;
    var points = new double[count * 3];
    for (int index = 0; index < count; index++) {
      points[index * 3] = 1.25;
      points[index * 3 + 1] = -3.5;
    }

    foreach (int outputCount in new[] { 1, 1_000 }) {
      AssertMatchesReference(
          $"coincident_n{count}_m{outputCount}", points, 1, 2, outputCount,
          compareIndices: false);
    }
  }

  [Fact]
  public void SampleEliminationMatchesReferenceForCoincidentAndRandomPoints() {
    const int duplicateCount = 300;
    const int randomCount = 300;
    var points = new double[(duplicateCount + randomCount) * 3];
    for (int index = 0; index < duplicateCount; index++) {
      points[index * 3] = 0.5;
      points[index * 3 + 1] = 0.5;
    }
    double[] randomPoints = UniformPoints(new Random(32_771), randomCount, 1, 1, 0);
    Array.Copy(randomPoints, 0, points, duplicateCount * 3, randomPoints.Length);

    AssertMatchesReference(
        "coincident_with_random", points, area: 1, dimension: 2, outputCount: 350,
        compareIndices: false);
  }

  [Fact]
  public void SampleEliminationMatchesReferenceWhenOneRandomPointIsFarAway() {
    const int randomCount = 99;
    double[] randomPoints = UniformPoints(new Random(73_021), randomCount, 1, 1, 0);
    var points = new double[(randomCount + 1) * 3];
    points[0] = -1e15;
    Array.Copy(randomPoints, 0, points, 3, randomPoints.Length);

    int[] selected = AssertMatchesReference(
        "random_with_far_point", points, area: 1, dimension: 2, outputCount: 20);
    Assert.Contains(0, selected);
  }

  [Fact]
  public void SampleEliminationMatchesReferenceForRhinoDimensionSmokeCase() {
    var points = new double[42 * 3];
    for (int y = 0; y < 6; y++) {
      for (int x = 0; x < 7; x++) {
        int index = y * 7 + x;
        points[index * 3] = x + 0.11 * Math.Sin((x + 1) * (y + 2));
        points[index * 3 + 1] = y + 0.09 * Math.Cos((x + 2) * (y + 1));
      }
    }

    int[] planar = AssertMatchesReference(
        "rhino_dimension_2_reference", points, area: 4, dimension: 2, outputCount: 5);
    int[] spatial = AssertMatchesReference(
        "rhino_dimension_3_reference", points, area: 4, dimension: 3, outputCount: 5);
    Assert.Equal(new[] { 10, 18, 21, 33, 41 }, planar);
    Assert.Equal(new[] { 16, 18, 20, 35, 41 }, spatial);
  }

  // The components give these points. The case files record the outputs on this platform.
  // Replay checks each recorded output on macOS and on Windows.
  [Theory]
  [InlineData("soil_lattice")]
  [InlineData("rectangle_points")]
  [InlineData("root_volume_points")]
  [InlineData("stable")]
  public void SampleEliminationSelectsTheRequestedCountFromRealisticInputs(string caseName) {
    (double[] points, double area, int dimension, int count) = RealisticInput(caseName);
    Bundle output = caseName == "stable"
        ? GspCase.Call(Function, caseName, Input(points, area, dimension, count), stable: true)
        : GspCase.Call(Function, caseName, Input(points, area, dimension, count));
    double[] selected = output.GetDoubles("P", 3);

    Assert.Equal(count, selected.Length / 3);
    AssertSelectedPointsAreSubset(points, selected);
    Assert.Equal(count, DistinctPointCount(selected));
    Assert.Equal(ReferenceIndices(points, area, dimension, count), SelectedIndices(points, selected));
  }

  internal static (double[] Points, double Area, int Dimension, int Count) RealisticInput(
      string caseName) {
    switch (caseName) {
      case "soil_lattice": {
        // The soil components give triangle centres and the radius dimension 3 (as v1 does).
        double[] centres = TriangleCentres(4, 4, 8);
        return (centres, 16, 3, (int)Math.Round(centres.Length / 3 * 0.1));
      }
      case "rectangle_points":
        // The rectangle overload gives 16 random points for each output point, in a plane.
        return (UniformPoints(new Random(17), 160, 4, 3, 0), 12, 2, 10);
      case "root_volume_points":
        // The 3D soil map gives random points in a box and the box volume.
        return (UniformPoints(new Random(23), 150, 3, 3, 2), 18, 3, 15);
      case "stable":
        // Keep a regular triangle grid as a byte-for-byte cross-platform case.
        return (TriangleCentres(4, 4, 8), 16, 2, 5);
      default:
        throw new ArgumentException(caseName);
    }
  }

  // The centres of an equilateral triangle grid in a width x height rectangle: many equal
  // distances, as in a soil base.
  private static double[] TriangleCentres(double width, double height, int rows) {
    double rowHeight = height / rows;
    double side = rowHeight * 2 / Math.Sqrt(3);
    var centres = new System.Collections.Generic.List<double>();
    for (int row = 0; row < rows; row++) {
      double shift = (row % 2) * side / 2;
      for (int column = -1; column * side + shift <= width; column++) {
        double x0 = column * side + shift;
        double[] xs = { x0 + side / 2, x0 + side };
        double[] ys = { row * rowHeight + rowHeight / 3, row * rowHeight + 2 * rowHeight / 3 };
        for (int t = 0; t < 2; t++) {
          if (xs[t] > 0 && xs[t] < width) {
            centres.AddRange(new[] { xs[t], ys[t], 0.0 });
          }
        }
      }
    }
    return centres.ToArray();
  }

  private static double[] UniformPoints(Random random, int count, double x, double y, double z) {
    var points = new double[3 * count];
    for (int i = 0; i < count; i++) {
      points[3 * i] = random.NextDouble() * x;
      points[3 * i + 1] = random.NextDouble() * y;
      points[3 * i + 2] = random.NextDouble() * z;
    }
    return points;
  }

  private static double[] Canonicalize(double[] points, double scale, double xOffset,
                                       double yOffset) {
    double[] transformed = new double[points.Length];
    double minX = double.PositiveInfinity;
    double minY = double.PositiveInfinity;
    double minZ = double.PositiveInfinity;
    for (int index = 0; index < points.Length; index += 3) {
      transformed[index] = points[index] * scale + xOffset;
      transformed[index + 1] = points[index + 1] * scale + yOffset;
      transformed[index + 2] = points[index + 2] * scale;
      minX = Math.Min(minX, transformed[index]);
      minY = Math.Min(minY, transformed[index + 1]);
      minZ = Math.Min(minZ, transformed[index + 2]);
    }

    for (int index = 0; index < transformed.Length; index += 3) {
      transformed[index] = RoundCanonical((transformed[index] - minX) / scale);
      transformed[index + 1] = RoundCanonical((transformed[index + 1] - minY) / scale);
      transformed[index + 2] = RoundCanonical((transformed[index + 2] - minZ) / scale);
    }
    return transformed;
  }

  private static double RoundCanonical(double value) => Math.Round(value * 65536.0) / 65536.0;

  private static int[] SelectedIndices(double[] input, double[] selected) {
    var indices = new System.Collections.Generic.List<int>();
    var used = new bool[input.Length / 3];
    for (int selectedRow = 0; selectedRow < selected.Length; selectedRow += 3) {
      int found = -1;
      for (int inputRow = 0; inputRow < input.Length; inputRow += 3) {
        int index = inputRow / 3;
        if (!used[index] && selected[selectedRow] == input[inputRow] &&
            selected[selectedRow + 1] == input[inputRow + 1] &&
            selected[selectedRow + 2] == input[inputRow + 2]) {
          found = index;
          used[index] = true;
          break;
        }
      }
      Assert.True(found >= 0,
          $"Selected point {selectedRow / 3} did not match an unused input point. " +
          $"Actual coordinates: ({selected[selectedRow]}, {selected[selectedRow + 1]}, " +
          $"{selected[selectedRow + 2]}).");
      indices.Add(found);
    }
    return indices.ToArray();
  }

  private static int DistinctPointCount(double[] points) {
    var keys = new System.Collections.Generic.HashSet<(double, double, double)>();
    for (int row = 0; row < points.Length; row += 3) {
      keys.Add((points[row], points[row + 1], points[row + 2]));
    }
    return keys.Count;
  }

  [Fact]
  public void SampleEliminationRejectsInvalidPointArrays() {
    Bundle wrongColumns = new Bundle()
        .Add("P", new double[] { 0, 0, 1, 0 }, 2, 2)
        .Add("area", 1.0)
        .Add("dimension", 2)
        .Add("output_count", 1);
    AssertBadInput("points_wrong_columns", wrongColumns, "P");
    AssertBadInput("points_nonfinite_coordinate",
        Input(new double[] { 0, 0, 0, double.NaN, 0, 0, 0, 1, 0 }), "P");
  }

  [Fact]
  public void SampleEliminationRejectsNonPositiveArea() {
    AssertBadInput("area_zero", Input(ThreePoints(), area: 0), "area");
    AssertBadInput("area_negative", Input(ThreePoints(), area: -1), "area");
  }

  [Fact]
  public void SampleEliminationAcceptsAreaAboveTheFloatRange() {
    Bundle output = GspCase.Call(
        Function, "area_above_float_range",
        Input(ThreePoints(), area: double.MaxValue, outputCount: 1));
    double[] selected = output.GetDoubles("P", 3);

    Assert.Equal(1L, output.Rows("P"));
    AssertSelectedPointsAreSubset(ThreePoints(), selected);
    Assert.Equal(
        ReferenceIndices(ThreePoints(), double.MaxValue, 2, 1),
        SelectedIndices(ThreePoints(), selected));
  }

  [Fact]
  public void SampleEliminationRejectsAreaWhenTheDoubleRadiusUnderflows() {
    AssertFunctionError("radius_underflows_double",
        Input(ThreePoints(), area: double.Epsilon, outputCount: 1), "positive finite radius");
  }

  [Fact]
  public void SampleEliminationRejectsDimensionsOutsideTheDeclaredRange() {
    AssertBadInput("dimension_below_range", Input(ThreePoints(), dimension: 1), "dimension");
    AssertBadInput("dimension_above_range", Input(ThreePoints(), dimension: 4), "dimension");
  }

  [Fact]
  public void SampleEliminationRejectsOutputCountsOutsideTheDeclaredRange() {
    AssertBadInput("output_count_zero", Input(ThreePoints(), outputCount: 0), "output_count");
    AssertBadInput("output_count_above_range",
        Input(ThreePoints(), outputCount: 100001), "output_count");
  }

  [Fact]
  public void SampleEliminationRejectsCountsThatAreNotSmallerThanInput() {
    double[] twoPoints = { 0, 0, 0, 1, 0, 0 };
    AssertFunctionError("output_count_equals_input",
        Input(twoPoints, outputCount: 2), "less than the number of input points");
    AssertFunctionError("output_count_exceeds_input",
        Input(twoPoints, outputCount: 3), "less than the number of input points");
    AssertFunctionError("empty_input",
        Input(Array.Empty<double>(), outputCount: 1),
        "less than the number of input points");
  }

  [Fact]
  public void SampleEliminationKeepsCanonicalTriangleGridIndicesAcrossViews() {
    double[] basePoints = TriangleCentres(4, 4, 8);
    const int outputCount = 5;
    double[] canonicalBase = Canonicalize(basePoints, 1, 0, 0);
    int[] reference = SelectedIndices(
        canonicalBase,
        GspCase.Call(Function, "canonical_grid_scale_1",
            Input(canonicalBase, area: 16, dimension: 2, outputCount: outputCount))
            .GetDoubles("P", 3));
    Assert.Equal(ReferenceIndices(canonicalBase, 16, 2, outputCount), reference);

    var views = new (string Name, double Scale, double X, double Y)[] {
      ("canonical_grid_scale_0001", 0.001, 0, 0),
      ("canonical_grid_scale_1000_moved", 1000, 1000, 2000),
    };
    foreach ((string name, double scale, double x, double y) in views) {
      double[] canonicalPoints = Canonicalize(basePoints, scale, x, y);
      int[] selected = SelectedIndices(
          canonicalPoints,
          GspCase.Call(Function, name,
              Input(canonicalPoints, area: 16, dimension: 2, outputCount: outputCount))
              .GetDoubles("P", 3));
      Assert.Equal(reference, selected);
      Assert.Equal(ReferenceIndices(canonicalPoints, 16, 2, outputCount), selected);
    }
  }

  private static Bundle Input(double[] points, double area = 1, int dimension = 2, int outputCount = 1) =>
      new Bundle()
          .Add("P", points, points.Length / 3, 3)
          .Add("area", area)
          .Add("dimension", dimension)
          .Add("output_count", outputCount);

  private static double[] ThreePoints() => new double[] {
    0, 0, 0,
    1, 0, 0,
    0, 1, 0
  };

  private static void AssertBadInput(string caseName, Bundle input, string messagePart) {
    GspException error = GspCase.CallExpectError(
        Function, caseName, input, messagePart, GspStatus.BadInput);
    Assert.Equal(GspStatus.BadInput, error.Status);
  }

  private static void AssertFunctionError(string caseName, Bundle input, string messagePart) {
    GspException error = GspCase.CallExpectError(
        Function, caseName, input, messagePart, GspStatus.FunctionError);
    Assert.Equal(GspStatus.FunctionError, error.Status);
  }

  private static void AssertSelectedPointsAreSubset(double[] input, double[] selected) {
    Assert.Equal(0, input.Length % 3);
    Assert.Equal(0, selected.Length % 3);
    for (int selectedRow = 0; selectedRow < selected.Length; selectedRow += 3) {
      bool found = false;
      for (int inputRow = 0; inputRow < input.Length; inputRow += 3) {
        if (selected[selectedRow] == input[inputRow] &&
            selected[selectedRow + 1] == input[inputRow + 1] &&
            selected[selectedRow + 2] == input[inputRow + 2]) {
          found = true;
          break;
        }
      }
      Assert.True(found, $"Selected point at row {selectedRow / 3} is not an input point.");
    }
  }

  private static bool Contains(double[] points, double x, double y, double z) {
    for (int row = 0; row < points.Length; row += 3) {
      if (points[row] == x && points[row + 1] == y && points[row + 2] == z) {
        return true;
      }
    }
    return false;
  }

  private static int[] AssertMatchesReference(string caseName, double[] points, double area,
                                              int dimension, int outputCount,
                                              bool compareIndices = true) {
    int[] expectedIndices = ReferenceIndices(points, area, dimension, outputCount);
    double[] selected = GspCase.Call(
        null, Function, caseName, Input(points, area, dimension, outputCount))
        .GetDoubles("P", 3);
    Assert.Equal(outputCount, selected.Length / 3);
    if (compareIndices) {
      Assert.Equal(expectedIndices, SelectedIndices(points, selected));
    } else {
      Assert.Equal(PointsAtIndices(points, expectedIndices), selected);
    }
    return expectedIndices;
  }

  private static int[] ReferenceIndices(double[] points, double area, int dimension,
                                        int outputCount) {
    int pointCount = points.Length / 3;
    double sampleArea = area / outputCount;
    double maxRadius = dimension == 2
        ? Math.Sqrt(sampleArea / (2 * Math.Sqrt(3)))
        : Math.Cbrt(sampleArea / (4 * Math.Sqrt(2)));
    double dMax = 2 * maxRadius;
    double ratio = (double)outputCount / pointCount;
    const double qScale = 1_048_576;
    ulong qMin = (ulong)Math.Round(
        (1 - ratio * Math.Sqrt(ratio)) * 0.65 * qScale,
        MidpointRounding.AwayFromZero);
    var weights = new UInt128[pointCount];
    var active = new bool[pointCount];
    var tieKeys = new ulong[pointCount];
    Array.Fill(active, true);
    for (int index = 0; index < pointCount; index++) {
      tieKeys[index] = SplitMix64(index);
    }

    for (int first = 0; first < pointCount; first++) {
      for (int second = first + 1; second < pointCount; second++) {
        ulong pairWeight = ReferencePairWeight(points, first, second, dMax, qMin);
        weights[first] += pairWeight;
        weights[second] += pairWeight;
      }
    }

    int remaining = pointCount;
    while (remaining > outputCount) {
      int removed = -1;
      for (int index = 0; index < pointCount; index++) {
        if (!active[index]) {
          continue;
        }
        if (removed < 0 || weights[index] > weights[removed] ||
            (weights[index] == weights[removed] && tieKeys[index] > tieKeys[removed])) {
          removed = index;
        }
      }

      Assert.True(removed >= 0);
      active[removed] = false;
      remaining--;
      for (int index = 0; index < pointCount; index++) {
        if (active[index]) {
          ulong pairWeight = ReferencePairWeight(points, removed, index, dMax, qMin);
          weights[index] -= pairWeight;
        }
      }
    }

    var selected = new int[outputCount];
    int selectedCount = 0;
    for (int index = 0; index < pointCount; index++) {
      if (active[index]) {
        selected[selectedCount++] = index;
      }
    }
    Assert.Equal(outputCount, selectedCount);
    return selected;
  }

  private static ulong ReferencePairWeight(double[] points, int first, int second,
                                           double dMax, ulong qMin) {
    int firstRow = first * 3;
    int secondRow = second * 3;
    double dx = points[firstRow] - points[secondRow];
    double dy = points[firstRow + 1] - points[secondRow + 1];
    double dz = points[firstRow + 2] - points[secondRow + 2];
    double distance = Math.Sqrt(dx * dx + dy * dy + dz * dz);
    if (distance >= dMax) {
      return 0;
    }

    const double qScale = 1_048_576;
    ulong q = (ulong)Math.Round(distance / dMax * qScale,
                                MidpointRounding.AwayFromZero);
    if (q >= (ulong)qScale) {
      return 0;
    }
    q = Math.Max(q, qMin);
    double x = 1 - (double)q / qScale;
    double xSquared = x * x;
    double xFourth = xSquared * xSquared;
    double xEighth = xFourth * xFourth;
    return (ulong)Math.Round(xEighth * 1_099_511_627_776.0,
                             MidpointRounding.AwayFromZero);
  }

  private static ulong SplitMix64(int index) {
    ulong value = unchecked((ulong)index + 0x9E3779B97F4A7C15UL);
    value = unchecked((value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL);
    value = unchecked((value ^ (value >> 27)) * 0x94D049BB133111EBUL);
    return value ^ (value >> 31);
  }

  private static double[] PointsAtIndices(double[] points, int[] indices) {
    var selected = new double[indices.Length * 3];
    for (int row = 0; row < indices.Length; row++) {
      Array.Copy(points, indices[row] * 3, selected, row * 3, 3);
    }
    return selected;
  }

}
