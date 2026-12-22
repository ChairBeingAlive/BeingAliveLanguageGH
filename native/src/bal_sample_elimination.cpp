#include <cmath>
#include <cstddef>
#include <cstdint>
#include <limits>
#include <vector>

#include <gsp/gsp.h>

#include "cyVector.h"
#include "cySampleElim.h"

GSP_FUNCTION("bal.sample_elimination", in, out,
             gsp::input_points("P"),
             gsp::input_scalar("area", gsp::f64).greater_than(0.0),
             gsp::input_scalar("dimension", gsp::i32).range(2, 3),
             // 100,000 output points from 1.6 million input points (16 for each output point,
             // as the rectangle overload gives) took 24 s and 320 MB on an arm64 Mac in
             // December 2026. A larger count blocks Grasshopper for longer.
             gsp::input_scalar("output_count", gsp::i32).range(1, 100000),
             gsp::output_points("P")) {
  const auto input = in.f64("P", 3);
  const double area = in.scalar<double>("area");
  const int dimension = in.scalar<int32_t>("dimension");
  const int32_t requested_count = in.scalar<int32_t>("output_count");

  // cy::Eliminate requires outputSize < inputSize and 2 <= dimensions <= 3.
  // GetMaxPoissonDiskRadius also divides by sampleCount, so requested_count must be positive.
  // The declarations check the dimension and count ranges. Check the array-dependent rule here.
  if (static_cast<size_t>(requested_count) >= input.rows) {
    throw gsp::Error("output_count must be less than the number of input points");
  }

  // cy uses float for the radius, distance squares, and weights. Reject an area that cannot
  // convert to a positive finite float before calling GetMaxPoissonDiskRadius.
  const double max_float = static_cast<double>(std::numeric_limits<float>::max());
  if (area > max_float) {
    throw gsp::Error("area must fit in a positive finite float for cyCodeBase");
  }
  const float area_as_float = static_cast<float>(area);
  if (!std::isfinite(area_as_float) || area_as_float <= 0.0f) {
    throw gsp::Error("area must fit in a positive finite float for cyCodeBase");
  }

  std::vector<cy::Vec3d> input_points;
  input_points.reserve(input.rows);
  for (size_t row = 0; row < input.rows; ++row) {
    input_points.emplace_back(input(row, 0), input(row, 1), input(row, 2));
  }

  cy::WeightedSampleElimination<cy::Vec3d, float, 3> elimination;
  std::vector<cy::Vec3d> output_points(static_cast<size_t>(requested_count));

  // Keep the v1 radius calculation and its float precision. PointCloud squares this radius,
  // so reject underflow or overflow before Eliminate uses it.
  const float d_max =
      2 * elimination.GetMaxPoissonDiskRadius(dimension, output_points.size(), area_as_float);
  const float d_max_squared = d_max * d_max;
  if (!std::isfinite(d_max) || d_max <= 0.0f ||
      !std::isfinite(d_max_squared) || d_max_squared <= 0.0f) {
    throw gsp::Error(
        "area and output_count must produce a positive finite cyCodeBase radius");
  }

  // Keep the v1 call arguments: progressive=false and Eliminate dimensions=2.
  elimination.Eliminate(input_points.data(), input_points.size(), output_points.data(),
                        output_points.size(), false, d_max, 2);

  double* selected_points = out.alloc_f64("P", output_points.size(), 3);
  for (size_t row = 0; row < output_points.size(); ++row) {
    selected_points[3 * row] = output_points[row].x;
    selected_points[3 * row + 1] = output_points[row].y;
    selected_points[3 * row + 2] = output_points[row].z;
  }
}
