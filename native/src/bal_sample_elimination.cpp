#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <functional>
#include <limits>
#include <unordered_map>
#include <vector>
#include <type_traits>

#include <gsp/gsp.h>

namespace {

struct CellKey {
  struct Axis {
    int64_t index = 0;
    double exact = 0;
    bool large = false;
    double fraction = 0;

    bool operator==(const Axis& other) const noexcept {
      return large == other.large && (large ? exact == other.exact : index == other.index);
    }
  } x, y, z;

  bool operator==(const CellKey& other) const noexcept {
    return x == other.x && y == other.y && z == other.z;
  }
};

struct CellKeyHash {
  size_t operator()(const CellKey& key) const noexcept {
    const auto axis_hash = [](const CellKey::Axis& axis) {
      return axis.large ? std::hash<double>{}(axis.exact) : std::hash<int64_t>{}(axis.index);
    };
    size_t value = axis_hash(key.x);
    value ^= axis_hash(key.y) + static_cast<size_t>(0x9e3779b9) +
             (value << 6) + (value >> 2);
    value ^= axis_hash(key.z) + static_cast<size_t>(0x9e3779b9) +
             (value << 6) + (value >> 2);
    return value;
  }
};

struct WideWeight {
  uint64_t high = 0;
  uint64_t low = 0;

  void Add(uint64_t value) noexcept {
    const uint64_t old_low = low;
    low += value;
    if (low < old_low) {
      ++high;
    }
  }

  void Subtract(uint64_t value) noexcept {
    if (low < value) {
      --high;
    }
    low -= value;
  }

};

void AddWeight(uint64_t& target, uint64_t value) noexcept { target += value; }
void AddWeight(WideWeight& target, uint64_t value) noexcept { target.Add(value); }
void SubtractWeight(uint64_t& target, uint64_t value) noexcept { target -= value; }
void SubtractWeight(WideWeight& target, uint64_t value) noexcept { target.Subtract(value); }
uint64_t SplitMix64(size_t index) noexcept {
  uint64_t value = static_cast<uint64_t>(index) + UINT64_C(0x9E3779B97F4A7C15);
  value = (value ^ (value >> 30)) * UINT64_C(0xBF58476D1CE4E5B9);
  value = (value ^ (value >> 27)) * UINT64_C(0x94D049BB133111EB);
  return value ^ (value >> 31);
}

template <typename Weight, size_t Arity>
class IndexedHeap {
 public:
  IndexedHeap(const std::vector<Weight>& weights,
              const std::vector<uint64_t>& tie_keys)
      : weights_(weights), tie_keys_(tie_keys), positions_(weights.size()) {
    heap_.resize(weights.size());
    for (size_t index = 0; index < heap_.size(); ++index) {
      heap_[index] = index;
      positions_[index] = index;
    }
    if (heap_.size() > 1) {
      for (size_t index = (heap_.size() - 2) / Arity + 1; index > 0; --index) {
        SiftDown(index - 1);
      }
    }
  }

  size_t Pop() {
    const size_t result = heap_.front();
    positions_[result] = MissingPosition();
    if (heap_.size() == 1) {
      heap_.pop_back();
      return result;
    }
    heap_.front() = heap_.back();
    heap_.pop_back();
    positions_[heap_.front()] = 0;
    SiftDown(0);
    return result;
  }

  void Decrease(size_t index) {
    if (positions_[index] != MissingPosition()) {
      SiftDown(positions_[index]);
    }
  }

 private:
  static size_t MissingPosition() noexcept { return std::numeric_limits<size_t>::max(); }

  bool HigherPriority(size_t first, size_t second) const noexcept {
    if constexpr (std::is_same_v<Weight, uint64_t>) {
      if (weights_[first] != weights_[second]) {
        return weights_[first] > weights_[second];
      }
    } else {
      if (weights_[first].high != weights_[second].high) {
        return weights_[first].high > weights_[second].high;
      }
      if (weights_[first].low != weights_[second].low) {
        return weights_[first].low > weights_[second].low;
      }
    }
    return tie_keys_[first] > tie_keys_[second];
  }

  void Swap(size_t first, size_t second) noexcept {
    std::swap(heap_[first], heap_[second]);
    positions_[heap_[first]] = first;
    positions_[heap_[second]] = second;
  }

  void SiftDown(size_t position) noexcept {
    while (true) {
      const size_t first_child = position * Arity + 1;
      if (first_child >= heap_.size()) {
        return;
      }
      const size_t end_child = std::min(first_child + Arity, heap_.size());
      size_t highest = first_child;
      for (size_t child = first_child + 1; child < end_child; ++child) {
        if (HigherPriority(heap_[child], heap_[highest])) {
          highest = child;
        }
      }
      if (!HigherPriority(heap_[highest], heap_[position])) {
        return;
      }
      Swap(position, highest);
      position = highest;
    }
  }

  const std::vector<Weight>& weights_;
  const std::vector<uint64_t>& tie_keys_;
  std::vector<size_t> heap_;
  std::vector<size_t> positions_;
};

CellKey::Axis MakeCellAxis(double coordinate, double cell_size) {
  const double scaled = coordinate / cell_size;
  constexpr double max_index =
      static_cast<double>(std::numeric_limits<int64_t>::max() - 4096);
  constexpr double min_index =
      static_cast<double>(std::numeric_limits<int64_t>::min() + 4096);
  if (std::isfinite(scaled) && scaled > min_index && scaled < max_index) {
    const double whole = std::floor(scaled);
    return {static_cast<int64_t>(whole), 0.0, false, scaled - whole};
  }

  // At this scale, distinct double coordinates cannot be less than one cell apart.
  return {0, coordinate, true, 0};
}

CellKey MakeCell(const double* point, double cell_size) {
  return {
      MakeCellAxis(point[0], cell_size),
      MakeCellAxis(point[1], cell_size),
      MakeCellAxis(point[2], cell_size),
  };
}

CellKey::Axis NearbyAxis(const CellKey::Axis& axis, int offset, bool varies) {
  if (axis.large || !varies) {
    return axis;
  }
  return {axis.index + offset, 0.0, false, 0};
}

size_t NearbyCells(const CellKey& cell, const std::array<bool, 3>& varies,
                   double cell_size, double max_distance, int cell_span,
                   std::array<CellKey, 125>& nearby) {
  size_t count = 0;
  const double max_squared = max_distance * max_distance;
  const double reach_squared = max_squared * (1.0 + 1e-12);
  const int x_min = varies[0] && !cell.x.large ? -cell_span : 0;
  const int x_max = varies[0] && !cell.x.large ? cell_span : 0;
  const int y_min = varies[1] && !cell.y.large ? -cell_span : 0;
  const int y_max = varies[1] && !cell.y.large ? cell_span : 0;
  const int z_min = varies[2] && !cell.z.large ? -cell_span : 0;
  const int z_max = varies[2] && !cell.z.large ? cell_span : 0;
  for (int dx = x_min; dx <= x_max; ++dx) {
    for (int dy = y_min; dy <= y_max; ++dy) {
      for (int dz = z_min; dz <= z_max; ++dz) {
        const double gap_x = dx < 0 ? (-dx - 1 + cell.x.fraction) * cell_size
                                    : dx > 0 ? (dx - cell.x.fraction) * cell_size : 0;
        const double gap_y = dy < 0 ? (-dy - 1 + cell.y.fraction) * cell_size
                                    : dy > 0 ? (dy - cell.y.fraction) * cell_size : 0;
        const double gap_z = dz < 0 ? (-dz - 1 + cell.z.fraction) * cell_size
                                    : dz > 0 ? (dz - cell.z.fraction) * cell_size : 0;
        const double lower_bound_squared = gap_x * gap_x + gap_y * gap_y + gap_z * gap_z;
        if (std::isfinite(reach_squared) && reach_squared > 0 &&
            lower_bound_squared > reach_squared) {
          continue;
        }
        const CellKey candidate{
            NearbyAxis(cell.x, dx, varies[0]),
            NearbyAxis(cell.y, dy, varies[1]),
            NearbyAxis(cell.z, dz, varies[2]),
        };
        nearby[count++] = candidate;
      }
    }
  }
  return count;
}

uint32_t PairQuantizedWeight(const double* first, const double* second, double d_max,
                             uint64_t q_min) {
  const double dx = first[0] - second[0];
  const double dy = first[1] - second[1];
  const double dz = first[2] - second[2];
  const double distance_squared = dx * dx + dy * dy + dz * dz;
  const double max_squared = d_max * d_max;
  double distance;
  if (std::isfinite(distance_squared) && std::isfinite(max_squared) && max_squared > 0) {
    if (distance_squared >= max_squared) {
      return std::numeric_limits<uint32_t>::max();
    }
    distance = std::sqrt(distance_squared);
  } else {
    distance = std::hypot(std::hypot(dx, dy), dz);
    if (distance >= d_max) {
      return std::numeric_limits<uint32_t>::max();
    }
  }

  constexpr double q_scale = 1048576.0;
  const auto rounded_q = static_cast<uint64_t>(std::llround(distance / d_max * q_scale));
  if (rounded_q >= static_cast<uint64_t>(q_scale)) {
    return std::numeric_limits<uint32_t>::max();
  }
  return static_cast<uint32_t>(std::max(rounded_q, q_min));
}

uint64_t PairWeight(const double* first, const double* second, double d_max,
                    uint64_t q_min, const std::vector<uint64_t>& weight_lookup) {
  const uint32_t q = PairQuantizedWeight(first, second, d_max, q_min);
  return q == std::numeric_limits<uint32_t>::max() ? 0 : weight_lookup[q];
}

template <typename PointArray, typename Visit>
void VisitNearbyPoints(size_t index, const PointArray& input,
                       const std::array<bool, 3>& varies,
                       std::unordered_map<CellKey, std::vector<size_t>, CellKeyHash>& grid,
                       double cell_size, double max_distance, int cell_span, Visit visit) {
  std::array<CellKey, 125> nearby;
  const CellKey cell = MakeCell(&input(index, 0), cell_size);
  const size_t count = NearbyCells(cell, varies, cell_size, max_distance,
                                   cell_span, nearby);
  for (size_t cell_index = 0; cell_index < count; ++cell_index) {
    const auto found = grid.find(nearby[cell_index]);
    if (found == grid.end()) {
      continue;
    }
    for (const size_t other : found->second) {
      visit(other);
    }
  }
}

template <typename Weight, typename PointArray>
std::vector<uint8_t> Eliminate(const PointArray& input,
                               std::vector<size_t>& cell_positions,
                               const std::array<bool, 3>& varies,
                               std::unordered_map<CellKey, std::vector<size_t>, CellKeyHash>& grid,
                               double cell_size, double d_max, int cell_span,
                               uint64_t q_min,
                               const std::vector<uint64_t>& weight_lookup,
                               size_t point_count, size_t output_count) {
  std::vector<Weight> weights(point_count);
  for (size_t index = 0; index < point_count; ++index) {
    VisitNearbyPoints(index, input, varies, grid, cell_size, d_max, cell_span,
                      [&](size_t other) {
      if (other <= index) {
        return;
      }
      const uint64_t pair_weight = PairWeight(&input(index, 0), &input(other, 0), d_max,
                                              q_min, weight_lookup);
      AddWeight(weights[index], pair_weight);
      AddWeight(weights[other], pair_weight);
    });
  }
  std::vector<uint64_t> tie_keys(point_count);
  for (size_t index = 0; index < point_count; ++index) {
    tie_keys[index] = SplitMix64(index);
  }

  IndexedHeap<Weight, 8> heap(weights, tie_keys);
  std::vector<uint8_t> active(point_count, 1);
  size_t remaining = point_count;
  while (remaining > output_count) {
    const size_t removed = heap.Pop();
    active[removed] = 0;
    auto& source_bucket = grid[MakeCell(&input(removed, 0), cell_size)];
    const size_t last = source_bucket.back();
    source_bucket[cell_positions[removed]] = last;
    cell_positions[last] = cell_positions[removed];
    source_bucket.pop_back();
    --remaining;

    VisitNearbyPoints(removed, input, varies, grid, cell_size, d_max, cell_span,
                      [&](size_t other) {
      if (!active[other] || other == removed) {
        return;
      }
      const uint64_t pair_weight = PairWeight(&input(removed, 0), &input(other, 0), d_max,
                                              q_min, weight_lookup);
      if (pair_weight != 0) {
        SubtractWeight(weights[other], pair_weight);
        heap.Decrease(other);
      }
    });
  }
  return active;
}

constexpr uint64_t kIndexMask = (uint64_t{1} << 21) - 1;
constexpr uint64_t kQuantizedScale = uint64_t{1} << 20;
// Cap the cache by pair count and packed record size.
constexpr size_t kMaxCachedPairs = 44'000'000;
constexpr size_t kMaxCachedAdjacencyBytes = 400'000'000;
constexpr unsigned kReverseNeighborBits = 21;

class PackedAdjacency {
 public:
  PackedAdjacency(size_t reserve_records, unsigned quantized_bits)
      : record_bits_(21 + quantized_bits) {
    data_.reserve(BytesForRecords(reserve_records));
  }

  size_t size() const noexcept { return record_count_; }

  void Append(size_t neighbor, uint32_t quantized_delta) {
    const uint64_t value = static_cast<uint64_t>(neighbor) |
        (static_cast<uint64_t>(quantized_delta) << 21);
    const size_t end_bit = (record_count_ + 1) * record_bits_;
    const size_t required = (end_bit + 7) / 8;
    if (required > data_.size()) {
      const size_t new_size = std::max(required, data_.size() + 4096);
      if (new_size > data_.capacity()) {
        data_.reserve(std::max(new_size, data_.capacity() * 2));
      }
      data_.resize(new_size, 0);
    }
    Write(record_count_, value);
    ++record_count_;
  }

  uint64_t Get(size_t record) const noexcept {
    const size_t bit_offset = record * record_bits_;
    const size_t byte_offset = bit_offset / 8;
    const unsigned shift = static_cast<unsigned>(bit_offset % 8);
    const size_t byte_count = (shift + record_bits_ + 7) / 8;
    uint64_t bytes = 0;
    for (size_t index = 0; index < byte_count; ++index) {
      bytes |= static_cast<uint64_t>(data_[byte_offset + index]) << (index * 8);
    }
    const uint64_t mask = (uint64_t{1} << record_bits_) - 1;
    return (bytes >> shift) & mask;
  }

 private:
  size_t BytesForRecords(size_t records) const noexcept {
    return (records * record_bits_ + 7) / 8;
  }

  void Write(size_t record, uint64_t value) noexcept {
    const size_t bit_offset = record * record_bits_;
    const size_t byte_offset = bit_offset / 8;
    const unsigned shift = static_cast<unsigned>(bit_offset % 8);
    const size_t byte_count = (shift + record_bits_ + 7) / 8;
    uint64_t bytes = 0;
    for (size_t index = 0; index < byte_count; ++index) {
      bytes |= static_cast<uint64_t>(data_[byte_offset + index]) << (index * 8);
    }
    const uint64_t value_mask = (uint64_t{1} << record_bits_) - 1;
    const uint64_t field_mask = value_mask << shift;
    bytes = (bytes & ~field_mask) | ((value & value_mask) << shift);
    for (size_t index = 0; index < byte_count; ++index) {
      data_[byte_offset + index] = static_cast<uint8_t>(bytes >> (index * 8));
    }
  }

  unsigned record_bits_;
  size_t record_count_ = 0;
  std::vector<uint8_t> data_;
};

class PackedNeighborIndices {
 public:
  explicit PackedNeighborIndices(size_t record_count) {
    data_.assign(BytesForRecords(record_count), 0);
  }

  uint32_t Get(size_t record) const noexcept {
    const size_t bit_offset = record * kReverseNeighborBits;
    const size_t byte_offset = bit_offset / 8;
    const unsigned shift = static_cast<unsigned>(bit_offset % 8);
    const size_t byte_count = (shift + kReverseNeighborBits + 7) / 8;
    uint64_t bytes = 0;
    for (size_t index = 0; index < byte_count; ++index) {
      bytes |= static_cast<uint64_t>(data_[byte_offset + index]) << (index * 8);
    }
    return static_cast<uint32_t>(
        (bytes >> shift) & ((uint64_t{1} << kReverseNeighborBits) - 1));
  }

  void Set(size_t record, uint32_t value) noexcept {
    const size_t bit_offset = record * kReverseNeighborBits;
    const size_t byte_offset = bit_offset / 8;
    const unsigned shift = static_cast<unsigned>(bit_offset % 8);
    const size_t byte_count = (shift + kReverseNeighborBits + 7) / 8;
    uint64_t bytes = 0;
    for (size_t index = 0; index < byte_count; ++index) {
      bytes |= static_cast<uint64_t>(data_[byte_offset + index]) << (index * 8);
    }
    const uint64_t value_mask = (uint64_t{1} << kReverseNeighborBits) - 1;
    const uint64_t field_mask = value_mask << shift;
    bytes = (bytes & ~field_mask) | ((static_cast<uint64_t>(value) & value_mask) << shift);
    for (size_t index = 0; index < byte_count; ++index) {
      data_[byte_offset + index] = static_cast<uint8_t>(bytes >> (index * 8));
    }
  }

 private:
  static size_t BytesForRecords(size_t records) noexcept {
    return (records * kReverseNeighborBits + 7) / 8;
  }

  std::vector<uint8_t> data_;
};

template <typename Weight, typename PointArray>
bool EliminateCached(const PointArray& input,
                     const std::array<bool, 3>& varies,
                     std::unordered_map<CellKey, std::vector<size_t>, CellKeyHash>& grid,
                     double cell_size, double d_max, int cell_span,
                     uint64_t q_min,
                     const std::vector<uint64_t>& weight_lookup,
                     size_t point_count, size_t output_count,
                     std::vector<uint8_t>& active) {
  std::vector<Weight> weights(point_count);
  const uint32_t max_q_delta = static_cast<uint32_t>(kQuantizedScale - 1 - q_min);
  unsigned quantized_bits = 0;
  for (uint32_t value = max_q_delta; value > 0; value >>= 1) {
    ++quantized_bits;
  }
  const unsigned record_bits = 21 + quantized_bits;
  const size_t pair_limit = std::min(
      kMaxCachedPairs,
      (kMaxCachedAdjacencyBytes * 8) / (record_bits + kReverseNeighborBits));
  PackedAdjacency forward(std::min(point_count * 28, pair_limit), quantized_bits);
  std::vector<uint32_t> forward_offsets(point_count + 1, 0);
  std::vector<uint32_t> reverse_degree(point_count, 0);
  bool exceeds_pair_limit = false;
  for (size_t index = 0; index < point_count; ++index) {
    forward_offsets[index] = static_cast<uint32_t>(forward.size());
    if (exceeds_pair_limit) {
      break;
    }
    VisitNearbyPoints(index, input, varies, grid, cell_size, d_max, cell_span,
                      [&](size_t other) {
      if (exceeds_pair_limit || other <= index) {
        return;
      }
      const uint32_t q = PairQuantizedWeight(&input(index, 0), &input(other, 0), d_max,
                                             q_min);
      if (q == std::numeric_limits<uint32_t>::max()) {
        return;
      }
      const uint64_t pair_weight = weight_lookup[q];
      if (pair_weight == 0) {
        return;
      }
      if (forward.size() == pair_limit) {
        exceeds_pair_limit = true;
        return;
      }
      AddWeight(weights[index], pair_weight);
      AddWeight(weights[other], pair_weight);
      forward.Append(other, q - static_cast<uint32_t>(q_min));
      ++reverse_degree[other];
    });
    forward_offsets[index + 1] = static_cast<uint32_t>(forward.size());
  }
  if (exceeds_pair_limit) {
    return false;
  }

  std::vector<uint32_t> reverse_offsets(point_count + 1, 0);
  for (size_t index = 0; index < point_count; ++index) {
    reverse_offsets[index + 1] = reverse_offsets[index] + reverse_degree[index];
  }
  std::vector<uint32_t> cursor(reverse_offsets.begin(), reverse_offsets.end() - 1);

  grid.clear();
  grid.rehash(0);

  PackedNeighborIndices reverse_neighbors(forward.size());
  for (size_t first = 0; first < point_count; ++first) {
    for (uint32_t edge = forward_offsets[first]; edge < forward_offsets[first + 1]; ++edge) {
      const uint64_t packed = forward.Get(edge);
      const size_t second = static_cast<size_t>(packed & kIndexMask);
      reverse_neighbors.Set(cursor[second]++, static_cast<uint32_t>(first));
    }
  }

  reverse_degree.clear();
  reverse_degree.shrink_to_fit();
  cursor.clear();
  cursor.shrink_to_fit();
  std::vector<uint64_t> tie_keys(point_count);
  for (size_t index = 0; index < point_count; ++index) {
    tie_keys[index] = SplitMix64(index);
  }
  IndexedHeap<Weight, 8> heap(weights, tie_keys);
  active.assign(point_count, 1);
  size_t remaining = point_count;
  while (remaining > output_count) {
    const size_t removed = heap.Pop();
    active[removed] = 0;
    --remaining;
    for (uint32_t edge = forward_offsets[removed]; edge < forward_offsets[removed + 1]; ++edge) {
      const uint64_t packed_neighbor = forward.Get(edge);
      const size_t other = static_cast<size_t>(packed_neighbor & kIndexMask);
      if (!active[other]) {
        continue;
      }
      const uint64_t q = q_min + (packed_neighbor >> 21);
      const uint64_t pair_weight = weight_lookup[q];
      SubtractWeight(weights[other], pair_weight);
      heap.Decrease(other);
    }
    for (uint32_t reverse_edge = reverse_offsets[removed];
         reverse_edge < reverse_offsets[removed + 1]; ++reverse_edge) {
      const size_t other = reverse_neighbors.Get(reverse_edge);
      if (!active[other]) {
        continue;
      }
      // Recompute the reverse pair weight from its lower input index.
      const uint64_t pair_weight = PairWeight(&input(removed, 0), &input(other, 0),
                                              d_max, q_min, weight_lookup);
      if (pair_weight == 0) {
        continue;
      }
      SubtractWeight(weights[other], pair_weight);
      heap.Decrease(other);
    }
  }
  return true;
}

}  // namespace

// This follows Cem Yuksel, "Sample Elimination for Generating Poisson Disk Sample Sets",
// Computer Graphics Forum 34(2), 2015, pages 25-32.
GSP_FUNCTION("bal.sample_elimination", in, out,
             gsp::input_points("P"),
             gsp::input_scalar("area", gsp::f64).greater_than(0.0),
             gsp::input_scalar("dimension", gsp::i32).range(2, 3),
             // Random(41) made 1.6 million points in a unit square.
             // It produced 43,677,743 weighted pairs, 322,257 below the limit.
             // Area was 1, dimension was 2, and output count was 100,000.
             // The cache limit was 44 million pairs and 400 million packed bytes.
             // Baseline time: median 20.412 s; range 19.273 to 21.083 s.
             // Fixed time: median 21.032 s; range 20.203 to 21.631 s.
             // Baseline peak RSS: median 1,657,126,912 B; range 1,497,055,232 to 1,659,535,360 B.
             // Fixed peak RSS: median 566,280,192 B; range 541,589,504 to 606,502,912 B.
             // These runs used macOS arm64.
             gsp::input_scalar("output_count", gsp::i32).range(1, 100000),
             gsp::output_points("P")) {
  const auto input = in.f64("P", 3);
  const double area = in.scalar<double>("area");
  const int dimension = in.scalar<int32_t>("dimension");
  const int32_t requested_count = in.scalar<int32_t>("output_count");
  const size_t point_count = input.rows;
  const size_t output_count = static_cast<size_t>(requested_count);

  if (output_count >= point_count) {
    throw gsp::Error("output_count must be less than the number of input points");
  }

  const double sample_area = area / static_cast<double>(output_count);
  const double max_radius = dimension == 2
      ? std::sqrt(sample_area / (2.0 * std::sqrt(3.0)))
      : std::cbrt(sample_area / (4.0 * std::sqrt(2.0)));
  const double d_max = 2.0 * max_radius;
  if (!std::isfinite(d_max) || d_max <= 0.0) {
    throw gsp::Error("area and output_count must produce a positive finite radius");
  }

  const double ratio = static_cast<double>(output_count) / static_cast<double>(point_count);
  constexpr double q_scale = 1048576.0;
  const auto q_min = static_cast<uint64_t>(
      std::llround((1.0 - ratio * std::sqrt(ratio)) * 0.65 * q_scale));
  std::vector<uint64_t> weight_lookup(static_cast<size_t>(q_scale));
  for (uint64_t q = q_min; q < static_cast<uint64_t>(q_scale); ++q) {
    const double x = 1.0 - static_cast<double>(q) / q_scale;
    const double x_squared = x * x;
    const double x_fourth = x_squared * x_squared;
    const double x_eighth = x_fourth * x_fourth;
    weight_lookup[q] = static_cast<uint64_t>(std::llround(x_eighth * 1099511627776.0));
  }

  const double cell_size = d_max;
  constexpr int cell_span = 2;
  std::array<bool, 3> varies = {false, false, false};
  std::unordered_map<CellKey, std::vector<size_t>, CellKeyHash> grid;
  grid.reserve(std::min(point_count, size_t{1} << 18));
  const CellKey first_cell = MakeCell(&input(0, 0), cell_size);
  auto& first_bucket = grid[first_cell];
  first_bucket.push_back(0);
  for (size_t index = 1; index < point_count; ++index) {
    const CellKey cell = MakeCell(&input(index, 0), cell_size);
    varies[0] = varies[0] || !(cell.x == first_cell.x);
    varies[1] = varies[1] || !(cell.y == first_cell.y);
    varies[2] = varies[2] || !(cell.z == first_cell.z);
    auto& bucket = grid[cell];
    bucket.push_back(index);
  }

  constexpr size_t max_narrow_points = (size_t{1} << 24);
  constexpr size_t max_cached_points = (size_t{1} << 21);
  std::vector<uint8_t> active;
  bool cached = false;
  if (point_count <= max_cached_points) {
    cached = point_count <= max_narrow_points
        ? EliminateCached<uint64_t>(input, varies, grid, cell_size,
                                    d_max, cell_span, q_min, weight_lookup,
                                    point_count, output_count, active)
        : EliminateCached<WideWeight>(input, varies, grid, cell_size,
                                      d_max, cell_span, q_min, weight_lookup,
                                      point_count, output_count, active);
  }
  if (!cached) {
    std::vector<size_t> cell_positions(point_count);
    for (const auto& entry : grid) {
      const auto& bucket = entry.second;
      for (size_t position = 0; position < bucket.size(); ++position) {
        cell_positions[bucket[position]] = position;
      }
    }
    active = point_count <= max_narrow_points
        ? Eliminate<uint64_t>(input, cell_positions, varies, grid, cell_size, d_max,
                              cell_span, q_min, weight_lookup, point_count, output_count)
        : Eliminate<WideWeight>(input, cell_positions, varies, grid, cell_size, d_max,
                                cell_span, q_min, weight_lookup, point_count, output_count);
  }
  double* selected_points = out.alloc_f64("P", output_count, 3);
  size_t output_row = 0;
  for (size_t index = 0; index < point_count; ++index) {
    if (!active[index]) {
      continue;
    }
    selected_points[3 * output_row] = input(index, 0);
    selected_points[3 * output_row + 1] = input(index, 1);
    selected_points[3 * output_row + 2] = input(index, 2);
    ++output_row;
  }
}
