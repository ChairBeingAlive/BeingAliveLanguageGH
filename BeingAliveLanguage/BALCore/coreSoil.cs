using KdTree;
using Rhino.Geometry;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace BeingAliveLanguage {
  static class SoilFrameUtils {
    public static double UnitLength(in SoilBase soilBase) {
      double length = soilBase.unitL;
      if (double.IsFinite(length) && length > 0.0)
        return length;
      if (soilBase.soilT != null && soilBase.soilT.Count > 0 && soilBase.soilT[0].Count > 1) {
        length = soilBase.soilT[0][0].DistanceTo(soilBase.soilT[0][1]);
        if (double.IsFinite(length) && length > 0.0)
          return length;
      }
      return 1.0;
    }

    public static CanonicalFrame CreateFrame(in SoilBase soilBase) {
      var points = soilBase.soilT == null
          ? new List<Point3d>()
          : soilBase.soilT.SelectMany(triangle => triangle.Take(3)).ToList();
      return CanonicalFrame.FromPoints(soilBase.pln, points, UnitLength(soilBase));
    }

    public static Polyline ToCanonicalTriangle(in Polyline triangle, CanonicalFrame frame) {
      var result = new Polyline();
      for (int i = 0; i < 3; i++)
        result.Add(frame.ToCanonical(triangle[i]));
      result.Add(result[0]);
      return result;
    }

    public static List<Polyline> ToCanonicalTriangles(IEnumerable<Polyline> triangles,
                                                       CanonicalFrame frame) {
      return triangles.Select(triangle => ToCanonicalTriangle(triangle, frame)).ToList();
    }

    public static double CanonicalRectangleArea(Rectangle3d rectangle,
                                                 CanonicalFrame frame) {
      return frame.ToCanonicalLength(rectangle.Width) *
             frame.ToCanonicalLength(rectangle.Height);
    }

    public static Rectangle3d CanonicalRectangle(Rectangle3d rectangle,
                                                  CanonicalFrame frame) {
      var corners = Enumerable.Range(0, 4)
                              .Select(index => frame.ToCanonical(rectangle.Corner(index)))
                              .ToList();
      double minU = corners.Min(point => point.X);
      double maxU = corners.Max(point => point.X);
      double minV = corners.Min(point => point.Y);
      double maxV = corners.Max(point => point.Y);
      return new Rectangle3d(Plane.WorldXY, new Interval(minU, maxU),
                             new Interval(minV, maxV));
    }
  }

  class SoilGeneral {
    public SoilGeneral(in SoilBase sBase, in SoilProperty sInfo, in List<Curve> stone,
                       in int seed) {
      mBase = sBase;
      mInfo = sInfo;
      mStone = stone;
      mSeed = seed;
    }

    public SoilGeneral(in SoilBase sBase, in SoilProperty sInfo, in List<Curve> stone, in int seed,
                       in int stage = 5) {
      mBase = sBase;
      mInfo = sInfo;
      mStone = stone;
      mSeed = seed;
      mStage = stage;
    }

    public void Build() {
      var doRndControl = mStage == -1 ? false : true;
      var triLOrigin = mBase.soilT;
      var frame = SoilFrameUtils.CreateFrame(mBase);
      var triL = SoilFrameUtils.ToCanonicalTriangles(triLOrigin, frame);
      double sampleArea = SoilFrameUtils.CanonicalRectangleArea(mBase.bnd, frame);
      double totalArea = triL.Sum(x => Utils.triArea(x));

      var totalASand = totalArea * mInfo.rSand;
      var totalASilt = totalArea * mInfo.rSilt;
      var totalAClay = totalArea * mInfo.rClay;

      // we randomize the triangle list's sequence to simulate a random-order Poisson Disk sampling
      var rnd = mSeed >= 0 ? new Random(mSeed) : new Random(Guid.NewGuid().GetHashCode());

      var triCen = triL.Select(x => (x[0] + x[1] + x[2]) / 3).ToList();
      Utils.CreateCentreMap(triL, out cenMap);

      var numSand = (int)Math.Round(triL.Count * mInfo.rSand);
      List<int> outSandIndices;
      if (!doRndControl) {
        outSandIndices = Enumerable.Range(0, triCen.Count)
                                   .OrderBy(index => rnd.Next())
                                   .Take(numSand)
                                   .ToList();
      } else  // RndControl
      {
        if (mStage == 0) {
          var nStep = (int)Math.Round(1 / mInfo.rSand);
          outSandIndices = Enumerable.Range(0, triCen.Count)
                                     .Where(index => index % nStep == 0)
                                     .ToList();
        } else {
          int numPoissonSand = Convert.ToInt32(numSand * Utils.remap(mStage, 1.0, 8.0, 1.0, 0.05));
          outSandIndices = cppUtils.SampleElimIndices(triCen, sampleArea, 2, numPoissonSand);
          var selected = new HashSet<int>(outSandIndices);
          outSandIndices.AddRange(Enumerable.Range(0, triCen.Count)
                                            .Where(index => !selected.Contains(index))
                                            .OrderBy(index => rnd.Next())
                                            .Take(numSand - numPoissonSand));
        }
      }
      var sandIndexSet = new HashSet<int>(outSandIndices);
      mSandT = outSandIndices.Select(index => triLOrigin[index]).ToList();

      var preSiltWorldT = Enumerable.Range(0, triLOrigin.Count)
                                    .Where(index => !sandIndexSet.Contains(index))
                                    .Select(index => triLOrigin[index])
                                    .ToList();
      var preSiltTDivWorld = Utils.subDivTriLst(preSiltWorldT);
      var preSiltTDiv = SoilFrameUtils.ToCanonicalTriangles(preSiltTDivWorld, frame);
      var preSiltCen = preSiltTDiv.Select(x => (x[0] + x[1] + x[2]) / 3).ToList();
      Utils.CreateCentreMap(preSiltTDiv, out cenMap);
      double avgPreSiltTArea = preSiltTDiv.Count == 0
          ? 0.0
          : preSiltTDiv.Sum(x => Utils.triArea(x)) / preSiltTDiv.Count;

      int numSilt = avgPreSiltTArea > 0.0
          ? Utils.RoundStable(totalASilt / avgPreSiltTArea)
          : 0;
      List<int> outSiltIndices;
      if (!doRndControl) {
        outSiltIndices = Enumerable.Range(0, preSiltCen.Count)
                                   .OrderBy(index => rnd.Next())
                                   .Take(numSilt)
                                   .ToList();
      } else  // with RndControl
      {
        int numPoissonSilt = Convert.ToInt32(numSilt * Utils.remap(mStage, 1.0, 8.0, 1.0, 0.05));
        outSiltIndices = cppUtils.SampleElimIndices(preSiltCen, sampleArea, 2, numPoissonSilt);
        var selected = new HashSet<int>(outSiltIndices);
        outSiltIndices.AddRange(Enumerable.Range(0, preSiltCen.Count)
                                          .Where(index => !selected.Contains(index))
                                          .OrderBy(index => rnd.Next())
                                          .Take(numSilt - numPoissonSilt));
      }

      var siltIndexSet = new HashSet<int>(outSiltIndices);
      mSiltT = outSiltIndices.Select(index => preSiltTDivWorld[index]).ToList();
      var preClayT = Enumerable.Range(0, preSiltTDivWorld.Count)
                               .Where(index => !siltIndexSet.Contains(index))
                               .Select(index => preSiltTDivWorld[index])
                               .ToList();
      mClayT = Utils.subDivTriLst(preClayT);

      // if rock exists, avoid it
      if (mStone.Any() && mStone[0] != null) {
        var rockLocal = mStone;
        double rockTolerance = 0.01 * SoilFrameUtils.UnitLength(mBase);
        Func<Polyline, bool> hitRock = tri => {
          for (int i = 0; i < 3; i++) {
            foreach (var r in rockLocal) {
              r.TryGetPlane(out Plane pln);
              var res = r.Contains(tri[i], pln, rockTolerance);
              if (res == PointContainment.Inside || res == PointContainment.Coincident)
                return true;
            }
          }

          return false;
        };

        // avoid rock area
        mSandT = mSandT.Where(x => !hitRock(x)).ToList();
        mSiltT = mSiltT.Where(x => !hitRock(x)).ToList();
        mClayT = mClayT.Where(x => !hitRock(x)).ToList();
      }
    }

    public List<Polyline> Collect() {
      return mSandT.Concat(mSiltT).Concat(mClayT).ToList();
    }

    // in param
    SoilBase mBase;
    SoilProperty mInfo;
    List<Curve> mStone;
    int mSeed;
    int mStage = -1;

    // out param
    public List<Polyline> mClayT, mSiltT, mSandT;

    // private
    private Dictionary<string, ValueTuple<Point3d, Polyline>> cenMap;
  }

  class SoilUrban {
    public SoilUrban(in SoilBase sBase, in double rSand, in double rClay, in double rBiochar,
                     in List<double> rStone, in List<double> szStone) {
      this.sBase = sBase;
      this.rSand = rSand;
      this.rClay = rClay;
      this.rBiochar = rBiochar;
      this.rStone = rStone;
      this.szStone = szStone;

      totalArea = sBase.soilT.Sum(x => Utils.triArea(x));

      sandT = new List<Polyline>();
      clayT = new List<Polyline>();
      biocharT = new List<Polyline>();
      stonePoly = new List<List<Polyline>>();
    }

    /// <summary>
    /// main func divide triMap into subdivisions based on the urban ratio
    /// </summary>
    public void Build(int seed = -1) {
      mSeed = seed;
      var rnd = seed >= 0 ? new Random(seed) : new Random(Guid.NewGuid().GetHashCode());

#region Sand
      // List<Polyline> sandT = new List<Polyline>();
      sandT.Clear();
      var postSandT = sBase.soilT;
      var totalASand = totalArea * rSand;

      if (totalASand > 0) {
        var numSand = (int)Math.Round(postSandT.Count * rSand);
        sandT = RandomTake(postSandT, numSand, rnd);

        postSandT = sBase.soilT.Except(sandT).ToList();
      }

      var lv3T = Utils.subDivTriLst(Utils.subDivTriLst(postSandT));
#endregion

#region Stone
      // at this stage, there are a collection of small-level triangles to be grouped into stones.
      var preStoneT = lv3T;
      var postStoneT = preStoneT;

      if (rStone.Sum() > 0) {
        postStoneT = PickAndCluster(preStoneT, rStone, szStone, rnd);
      }
#endregion

#region clay, biochar
      var totalAclay = totalArea * rClay;
      var postClayT = postStoneT;
      if (totalAclay > 0) {
        var numClay = (int)Math.Round(lv3T.Count * rClay);
        clayT = RandomTake(postStoneT, numClay, rnd);
        postClayT = postStoneT.Except(clayT).ToList();
      }

      var totalABiochar = totalArea * rBiochar;
      var postBiocharT = postClayT;
      if (totalABiochar > 0) {
        var numBiochar = (int)Math.Round(lv3T.Count * rBiochar);
        biocharT = RandomTake(postClayT, numBiochar, rnd);
        postBiocharT = postClayT.Except(biocharT).ToList();
      }

#endregion

      // if there're small triangles left, give it to the bigger
      var leftOverT = postBiocharT;
      if (leftOverT.Count > 0) {
        if (clayT == null)
          biocharT = biocharT.Concat(leftOverT).ToList();

        else if (biocharT == null)
          clayT = clayT.Concat(leftOverT).ToList();

        else if (clayT.Count > biocharT.Count)
          clayT = clayT.Concat(leftOverT).ToList();

        else
          biocharT = biocharT.Concat(leftOverT).ToList();
      }
    }

    /// <summary>
    /// Main func: pick and cluster lv3 triangles into stones, according to the input sz and ratio
    /// list
    /// 1. randomly generate evenly distributed stone centres
    /// 2. Expand triangle from these centres until stone area reached the target
    /// 3. Collect the rest triangle for clay, biochar, etc.
    /// </summary>
    public List<Polyline> PickAndCluster(in List<Polyline> polyIn, List<double> ratioLst,
                                         List<double> szLst, Random random) {
      var frame = SoilFrameUtils.CreateFrame(sBase);
      var worldVertexByCanonical = new Dictionary<Point3d, Point3d>();
      foreach (var triangle in polyIn) {
        for (int i = 0; i < 3; i++) {
          Point3d worldPoint = triangle[i];
          Point3d canonicalPoint = frame.ToCanonical(worldPoint);
          frame.Register(worldPoint);
          if (!worldVertexByCanonical.ContainsKey(canonicalPoint))
            worldVertexByCanonical.Add(canonicalPoint, worldPoint);
        }
      }

      var canonicalTriangles = SoilFrameUtils.ToCanonicalTriangles(polyIn, frame);
      var canonicalBaseTriangles = SoilFrameUtils.ToCanonicalTriangles(sBase.soilT, frame);
      double canonicalTotalArea = canonicalBaseTriangles.Sum(Utils.triArea);
      var canonicalBnd = SoilFrameUtils.CanonicalRectangle(sBase.bnd, frame);
      double sampleArea = canonicalBnd.Area;
      double singleTriA = Utils.triArea(canonicalTriangles[0]);

      Utils.CreateNeighbourMap(canonicalTriangles, out nbMap);
      Utils.CreateCentreMap(canonicalTriangles, out cenMap);
      // The edge length for the compactness of a stone is the first edge of the triangle with
      // the first centre key. It does not change while the stones grow: find it one time. A
      // sort of all centre keys for each candidate triangle took most of the time of a large soil.
      compactnessEdgeLength = 1.0;
      if (cenMap.Count > 0) {
        var firstTri = cenMap.OrderBy(entry => entry.Key, StringComparer.Ordinal)
                             .First().Value.Item2;
        compactnessEdgeLength = firstTri[0].DistanceTo(firstTri[1]);
      }
      var originalTriangleByCentre = new Dictionary<string, Polyline>();
      for (int i = 0; i < canonicalTriangles.Count; i++) {
        Point3d centre = (canonicalTriangles[i][0] + canonicalTriangles[i][1] +
                          canonicalTriangles[i][2]) / 3;
        originalTriangleByCentre.Add(Utils.PtString(centre), polyIn[i]);
      }

      List<double> areaLst = ratioLst.Select(ratio => ratio * canonicalTotalArea).ToList();
      HashSet<string> allTriCenStr = new HashSet<string>(cenMap.Keys);
      HashSet<string> pickedTriCenStr = new HashSet<string>();

      var kdMap = new KdTree<double, Point3d>(2, new KdTree.Math.DoubleMath(),
                                              AddDuplicateBehavior.Skip);
      foreach (var triangle in canonicalTriangles) {
        Point3d centre = (triangle[0] + triangle[1] + triangle[2]) / 3;
        kdMap.Add(new[] { centre.X, centre.Y }, centre);
      }

      var stoneSzTriLst = szLst.Select(x => (int)Utils.remap(x, 1, 5, 24, 64)).ToList();
      var stoneCntLst = areaLst.Zip(stoneSzTriLst,
          (area, count) => (int)Math.Round(area / (singleTriA * count))).ToList();

      var genCen = new List<Point3d>();
      var stoneCen = new List<Point3d>();
      cppUtils.SampleElim(canonicalBnd, stoneCntLst.Sum(), out genCen, out stoneCen,
                          mSeed, 0.98);

      var stoneCol = new List<StoneCluster>(stoneCen.Count);
      int idxCnt = 0;
      var tmpStoneCen = stoneCen;
      for (int i = 0; i < ratioLst.Count; i++) {
        var selectedIndices = cppUtils.SampleElimIndices(
            tmpStoneCen, sampleArea, 2, stoneCntLst[i]);
        foreach (int selectedIndex in selectedIndices) {
          Point3d point = tmpStoneCen[selectedIndex];
          var nearest = kdMap.GetNearestNeighbours(new[] { point.X, point.Y }, 1);
          Point3d centre = nearest[0].Value;
          stoneCol.Add(new StoneCluster(idxCnt, centre, ref cenMap, ref nbMap,
                                        worldVertexByCanonical));
          kdMap.RemoveAt(nearest[0].Point);
          pickedTriCenStr.Add(Utils.PtString(centre));
        }

        var selected = new HashSet<int>(selectedIndices);
        tmpStoneCen = Enumerable.Range(0, tmpStoneCen.Count)
                                .Where(index => !selected.Contains(index))
                                .Select(index => tmpStoneCen[index])
                                .ToList();
        idxCnt++;
      }

      bool areaReached = false;
      List<double> stoneTypeArea = Enumerable.Repeat(0.0, ratioLst.Count).ToList();
      foreach (var stone in stoneCol) {
        Point3d centre = stone.cen;
        stoneTypeArea[stone.typeId] += Utils.triArea(cenMap[Utils.PtString(centre)].Item2);
      }

      var stoneIndices = Enumerable.Range(0, stoneCol.Count).ToList();
      Shuffle(stoneIndices, random);
      while (!areaReached) {
        double recordArea = stoneTypeArea.Sum();
        foreach (int index in stoneIndices) {
          int typeId = stoneCol[index].typeId;
          string bestTriangle = SelectBestTriangle(
              stoneCol[index].strIdNeigh, stoneCol[index].strIdInside,
              pickedTriCenStr, stoneCol[index].cen, stoneCol[index].distMap);
          if (string.IsNullOrEmpty(bestTriangle))
            continue;

          if (stoneTypeArea[typeId] < areaLst[typeId]) {
            stoneCol[index].strIdInside.Add(bestTriangle);
            stoneCol[index].strIdNeigh.Remove(bestTriangle);
            pickedTriCenStr.Add(bestTriangle);
            stoneTypeArea[typeId] += Utils.triArea(cenMap[bestTriangle].Item2);
          }

          foreach (string neighbour in nbMap[bestTriangle]) {
            if (!pickedTriCenStr.Contains(neighbour)) {
              stoneCol[index].strIdNeigh.Add(neighbour);
              stoneCol[index].AddToDistMap(
                  neighbour, stoneCol[index].cen.DistanceTo(cenMap[neighbour].Item1));
            }
          }

          if (stoneTypeArea.Sum() >= areaLst.Sum()) {
            areaReached = true;
            break;
          }
        }
        Shuffle(stoneIndices, random);
        if (recordArea == stoneTypeArea.Sum())
          break;
      }

      stonePoly = Enumerable.Range(0, ratioLst.Count).Select(_ => new List<Polyline>()).ToList();
      for (int stoneIndex = 0; stoneIndex < stoneCol.Count; stoneIndex++) {
        var stone = stoneCol[stoneIndex];
        stone.T = stone.strIdInside.OrderBy(id => id, StringComparer.Ordinal)
                         .Select(id => cenMap[id].Item2).ToList();
        stone.MakeBoundaryLoops();
        stonePoly[stone.typeId].AddRange(stone.bndCrvCol);
        stoneCol[stoneIndex] = stone;
      }

      return allTriCenStr.Except(pickedTriCenStr)
                         .OrderBy(id => id, StringComparer.Ordinal)
                         .Select(id => originalTriangleByCentre[id])
                         .ToList();
    }

    private static List<T> RandomTake<T>(IEnumerable<T> source, int count, Random random) {
      var shuffled = source.ToList();
      Shuffle(shuffled, random);
      return shuffled.Take(Math.Max(0, Math.Min(count, shuffled.Count))).ToList();
    }

    private static void Shuffle<T>(IList<T> values, Random random) {
      for (int i = values.Count - 1; i > 0; i--) {
        int j = random.Next(i + 1);
        T current = values[i];
        values[i] = values[j];
        values[j] = current;
      }
    }

    public void CollectAll(out List<Polyline> allT) {
      allT = new List<Polyline>();
      allT.AddRange(stonePoly.SelectMany(d => d));
      allT.AddRange(sandT);
      allT.AddRange(clayT);
      allT.AddRange(biocharT);
    }

    /// <summary>
    /// Calculate the number of shared edges between a candidate triangle and the existing stone
    /// cluster. More shared edges = triangle fills a concave gap = smoother shape.
    /// </summary>
    private int CountSharedEdges(string candidateId, HashSet<string> stoneTriangles) {
      if (!nbMap.ContainsKey(candidateId))
        return 0;

      int sharedCount = 0;
      foreach (var neighbor in nbMap[candidateId]) {
        if (stoneTriangles.Contains(neighbor))
          sharedCount++;
      }
      return sharedCount;
    }

    /// <summary>
    /// Calculate the compactness score of the stone cluster if a candidate triangle is added.
    /// Compactness = 4π × Area / Perimeter². Higher is more circular/compact.
    /// </summary>
    private double CalculateCompactness(HashSet<string> stoneTriangles, string candidateId) {
      // Create a temporary set including the candidate
      var tempSet = new HashSet<string>(stoneTriangles) { candidateId };

      // Calculate total area
      double totalArea = 0;
      foreach (var id in tempSet.OrderBy(key => key, StringComparer.Ordinal)) {
        if (cenMap.ContainsKey(id))
          totalArea += Utils.triArea(cenMap[id].Item2);
      }

      // Estimate perimeter by counting boundary edges
      // A boundary edge is one where the neighboring triangle is NOT in the set
      int boundaryEdgeCount = 0;
      foreach (var id in tempSet.OrderBy(key => key, StringComparer.Ordinal)) {
        if (!nbMap.ContainsKey(id))
          continue;
        foreach (var neighbor in nbMap[id]) {
          if (!tempSet.Contains(neighbor))
            boundaryEdgeCount++;
        }
      }

      // Approximate perimeter (each boundary edge contributes to perimeter)
      double perimeter = boundaryEdgeCount * compactnessEdgeLength;

      if (perimeter < 1e-10)
        return 0;

      // Compactness: 4π × Area / Perimeter²
      return (4 * Math.PI * totalArea) / (perimeter * perimeter);
    }

    /// <summary>
    /// Select the best triangle to add to the stone cluster based on:
    /// 1. Primary: Number of shared edges (more = fills gaps better)
    /// 2. Secondary: Compactness improvement
    /// 3. Tertiary: Distance to center (prefer closer)
    /// </summary>
    private string SelectBestTriangle(HashSet<string> candidates, HashSet<string> stoneTriangles,
                                      HashSet<string> pickedTriangles, Point3d stoneCen,
                                      Dictionary<string, double> distMap) {
      string bestCandidate = null;
      int bestSharedEdges = -1;
      double bestCompactness = -1;
      double bestDistance = double.MaxValue;

      foreach (var candidateId in candidates.OrderBy(id => id, StringComparer.Ordinal)) {
        if (pickedTriangles.Contains(candidateId))
          continue;

        // Calculate shared edges (primary criterion)
        int sharedEdges = CountSharedEdges(candidateId, stoneTriangles);

        // Get distance (tertiary criterion)
        double dist = distMap.ContainsKey(candidateId) ? distMap[candidateId] : double.MaxValue;

        // Selection logic:
        // 1. More shared edges is always better (fills concave gaps)
        // 2. If same shared edges, prefer better compactness
        // 3. If similar compactness, prefer closer to center
        bool isBetter = false;

        if (sharedEdges > bestSharedEdges) {
          isBetter = true;
        } else if (sharedEdges == bestSharedEdges) {
          // Calculate compactness only when needed (expensive operation)
          double compactness = CalculateCompactness(stoneTriangles, candidateId);

          if (compactness >
              bestCompactness + 0.01)  // Small threshold to avoid floating point issues
          {
            isBetter = true;
            bestCompactness = compactness;
          } else if (Math.Abs(compactness - bestCompactness) <= 0.01 && dist < bestDistance) {
            isBetter = true;
            bestCompactness = compactness;
          }
        }

        if (isBetter) {
          bestCandidate = candidateId;
          bestSharedEdges = sharedEdges;
          bestDistance = dist;
          // Only calculate compactness if not already calculated
          if (bestCompactness < 0)
            bestCompactness = CalculateCompactness(stoneTriangles, candidateId);
        }
      }

      return bestCandidate;
    }

    SoilBase sBase;
    readonly double rSand, rClay, rBiochar, totalArea;
    readonly List<double> rStone;
    readonly List<double> szStone;
    public List<Polyline> sandT, clayT, biocharT;
    public List<List<Polyline>> stonePoly;
    int mSeed = -1;

    public List<Polyline> tmpT;

    public List<Point3d> tmpPt;
    public List<Point3d> stoneCen;
    public List<List<Polyline>> stoneCollection;

    public Dictionary<string, ValueTuple<Point3d, Polyline>> cenMap;
    // The edge length that CalculateCompactness uses. PickAndCluster sets it.
    double compactnessEdgeLength = 1.0;
    public Dictionary<string, HashSet<string>> nbMap;
  }
}
