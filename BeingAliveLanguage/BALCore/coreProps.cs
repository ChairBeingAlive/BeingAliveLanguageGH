using Eto.Forms;
using Grasshopper.Kernel;
using Rhino.Geometry;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;

namespace BeingAliveLanguage
{
  // for passing the soil base grid state
  public enum BaseGridState
  {
    NonScaledVertical, // default
    NonScaledHorizontal,
    ScaledVertical,
    ScaledHorizontal
  }

  // root nodeType, for sectional root growth
  public enum RootNodeType
  {
    Stem,
    Side,
  }

  struct RootProp
  {
    public Point3d anchor;
    public string rootType;
    public int branchN;
    public int totalSteps;

    public RootProp(Point3d anchorP, string rootT, in int steps = 1, in int branchNum = 2)
    {
      anchor = anchorP;
      rootType = rootT;
      totalSteps = steps;
      branchN = branchNum;
    }
  }

  class EnvProp
  {
    public bool envToggle;
    public double envRange;
    public List<Curve> envAttractor;
    public List<Curve> envRepeller;

    public EnvProp()
    {
      envToggle = false;
      envRange = 0;
      envAttractor = new List<Curve>();
      envRepeller = new List<Curve>();
    }

    public EnvProp(bool toggle, double range, in List<Curve> attr = null, in List<Curve> repel = null)
    {
      envToggle = toggle;
      envRange = range;
      envAttractor = attr;
      envRepeller = repel;
    }
  }


  /// <summary>
  /// The base information of initialized soil, used for soil/root computing.
  /// </summary>
  public struct SoilBase
  {
    public List<Polyline> soilT;
    public double unitL;
    public Plane pln;
    public Rectangle3d bnd;
    public BaseGridState gridState;
    public Transform trans;

    public SoilBase(Rectangle3d bound, Plane plane, List<Polyline> poly, double uL, BaseGridState isScaled = BaseGridState.NonScaledVertical, Transform trans = new Transform())
    {
      this.bnd = bound;
      this.pln = plane;
      this.soilT = poly;
      this.unitL = uL;
      this.gridState = isScaled;
      this.trans = trans;
    }
  }

  /// <summary>
  /// a basic soil info container.
  /// </summary>
  public struct SoilProperty
  {
    public double rSand;
    public double rSilt;
    public double rClay;

    public string soilType;
    public double fieldCapacity;
    public double wiltingPoint;
    public double saturation;


    public void setInfo(string st, double fc, double wp, double sa)
    {
      soilType = st;
      fieldCapacity = fc;
      wiltingPoint = wp;
      saturation = sa;
    }

    public void SetRatio(double sand, double silt, double clay)
    {
      rSand = sand;
      rSilt = silt;
      rClay = clay;
    }
  }

  /// <summary>
  /// a basic struct holding organic matter properties to draw top OM
  /// </summary>
  public struct OrganicMatterProperty
  {
    public SoilBase sBase;
    public Rectangle3d sBnd;
    //public double distDen; // control the gradiently changed density. Only for inner OM.
    public double dOM;

    //public OrganicMatterProperty(in SoilBase sBase, double distDen, double dOM)
    public OrganicMatterProperty(in SoilBase sBase, double dOM)
    {
      this.sBase = sBase;
      this.sBnd = sBase.bnd;
      //this.distDen = distDen;
      this.dOM = dOM;
    }
  }

  /// <summary>
  /// the base struct holding tree property info, supposed to be used by different components (tree root, etc.)
  /// </summary>
  public struct TreeProperty
  {
    public Plane pln;
    public double height;
    public double radius;
    public double unitLen;
    public int phase;
    public int seed;

    public TreeProperty(in Plane plane, int phase, double height, double radius, double unitLen, int seed = 0)
    {
      this.pln = plane;
      this.phase = phase;
      this.height = height;
      this.radius = radius;
      this.unitLen = unitLen;
      this.seed = seed;
    }
  }

  struct StoneCluster
  {
    public Point3d cen;
    public List<Polyline> T;
    //public Polyline bndCrv;
    public List<Polyline> bndCrvCol;
    public int typeId;

    public HashSet<string> strIdInside;
    public HashSet<string> strIdNeigh;
    public Dictionary<string, double> distMap; // store the distances of other pts to the current stone centre

    public Dictionary<string, (Point3d, Polyline)> ptMap;
    public Dictionary<string, HashSet<string>> nbMap;
    private Dictionary<Point3d, Point3d> worldVertexByCanonical;


    public StoneCluster(
        int id, in Point3d cenIn,
        ref Dictionary<string, (Point3d, Polyline)> ptMap,
        ref Dictionary<string, HashSet<string>> nbMap,
        Dictionary<Point3d, Point3d> worldVertexByCanonical)
    {
      typeId = id;
      cen = cenIn;
      T = new List<Polyline>();
      //bndCrv = new Polyline();
      bndCrvCol = new List<Polyline>();

      strIdInside = new HashSet<string>();
      strIdNeigh = new HashSet<string>();
      distMap = new Dictionary<string, double>();

      this.ptMap = ptMap;
      this.nbMap = nbMap;
      this.worldVertexByCanonical = worldVertexByCanonical;

      var key = Utils.PtString(cenIn);

      strIdInside.Add(key);
      distMap.Add(key, cen.DistanceTo(cenIn));

      if (nbMap != null)
      {
        foreach (var it in nbMap[key])
        {
          strIdNeigh.Add(it);
          AddToDistMap(it, cen.DistanceTo(ptMap[it].Item1));
        }
      }
    }

    public void AddToDistMap(string id, double dist)
    {
      if (!distMap.ContainsKey(id))
        distMap.Add(id, dist);
      else
      {
        Debug.Assert(Math.Abs(distMap[id] - dist) < 1e-2);
        distMap[id] = dist;
      }
    }

    private struct BoundaryEdge
    {
      public Point3d From;
      public Point3d To;

      public BoundaryEdge(Point3d from, Point3d to)
      {
        From = from;
        To = to;
      }
    }

    private struct UndirectedEdge : IEquatable<UndirectedEdge>
    {
      public Point3d First;
      public Point3d Second;

      public UndirectedEdge(Point3d first, Point3d second)
      {
        if (ComparePoints(first, second) <= 0)
        {
          First = first;
          Second = second;
        }
        else
        {
          First = second;
          Second = first;
        }
      }

      public bool Equals(UndirectedEdge other)
      {
        return First.Equals(other.First) && Second.Equals(other.Second);
      }

      public override bool Equals(object value)
      {
        return value is UndirectedEdge edge && Equals(edge);
      }

      public override int GetHashCode()
      {
        return HashCode.Combine(First, Second);
      }
    }

    private static int ComparePoints(Point3d first, Point3d second)
    {
      int compare = first.X.CompareTo(second.X);
      if (compare != 0)
        return compare;
      compare = first.Y.CompareTo(second.Y);
      return compare != 0 ? compare : first.Z.CompareTo(second.Z);
    }

    private static double SignedArea(Polyline triangle)
    {
      return (triangle[1].X - triangle[0].X) * (triangle[2].Y - triangle[0].Y) -
             (triangle[1].Y - triangle[0].Y) * (triangle[2].X - triangle[0].X);
    }

    private static double ClockwiseAngle(Point3d previous, Point3d current, Point3d next)
    {
      var back = previous - current;
      var forward = next - current;
      double signed = Math.Atan2(back.X * forward.Y - back.Y * forward.X,
                                 back.X * forward.X + back.Y * forward.Y);
      double clockwise = -signed;
      return clockwise < 0.0 ? clockwise + 2.0 * Math.PI : clockwise;
    }

    private static List<Point3d> RemoveCollinearVertices(List<Point3d> closedLoop)
    {
      var points = closedLoop.Take(closedLoop.Count - 1).ToList();
      bool removed = true;
      while (removed && points.Count > 3)
      {
        removed = false;
        for (int i = 0; i < points.Count; i++)
        {
          Point3d previous = points[(i + points.Count - 1) % points.Count];
          Point3d current = points[i];
          Point3d next = points[(i + 1) % points.Count];
          var first = current - previous;
          var second = next - current;
          double scale = first.Length * second.Length;
          double cross = first.X * second.Y - first.Y * second.X;
          if (scale > 0.0 && Math.Abs(cross) <= 1e-12 * scale && first * second >= 0.0)
          {
            points.RemoveAt(i);
            removed = true;
            break;
          }
        }
      }
      if (points.Count > 0)
        points.Add(points[0]);
      return points;
    }

    private static int ChooseNextEdge(Point3d previous, Point3d current,
                                      List<BoundaryEdge> edges, List<int> candidates)
    {
      int best = candidates[0];
      double bestAngle = ClockwiseAngle(previous, current, edges[best].To);
      for (int i = 1; i < candidates.Count; i++)
      {
        int candidate = candidates[i];
        double angle = ClockwiseAngle(previous, current, edges[candidate].To);
        if (angle < bestAngle ||
            (angle == bestAngle && ComparePoints(edges[candidate].To, edges[best].To) < 0))
        {
          best = candidate;
          bestAngle = angle;
        }
      }
      return best;
    }

    private static double LoopArea(List<Point3d> closedLoop)
    {
      double area = 0.0;
      for (int i = 0; i + 1 < closedLoop.Count; i++)
        area += closedLoop[i].X * closedLoop[i + 1].Y -
                closedLoop[i + 1].X * closedLoop[i].Y;
      return Math.Abs(area) * 0.5;
    }

    public void MakeBoundaryLoops()
    {
      bndCrvCol.Clear();
      var firstEdgeByKey = new Dictionary<UndirectedEdge, BoundaryEdge>();
      var edgeCounts = new Dictionary<UndirectedEdge, int>();
      foreach (var triangle in T)
      {
        double area = SignedArea(triangle);
        for (int i = 0; i < 3; i++)
        {
          Point3d from = triangle[i];
          Point3d to = triangle[(i + 1) % 3];
          if (area < 0.0)
            (from, to) = (to, from);
          var key = new UndirectedEdge(from, to);
          if (edgeCounts.ContainsKey(key))
            edgeCounts[key]++;
          else
          {
            edgeCounts.Add(key, 1);
            firstEdgeByKey.Add(key, new BoundaryEdge(from, to));
          }
        }
      }

      var edges = edgeCounts.Where(entry => entry.Value == 1)
                            .Select(entry => firstEdgeByKey[entry.Key])
                            .OrderBy(edge => edge.From.X)
                            .ThenBy(edge => edge.From.Y)
                            .ThenBy(edge => edge.From.Z)
                            .ThenBy(edge => edge.To.X)
                            .ThenBy(edge => edge.To.Y)
                            .ThenBy(edge => edge.To.Z)
                            .ToList();
      var outgoing = new Dictionary<Point3d, List<int>>();
      for (int i = 0; i < edges.Count; i++)
      {
        if (!outgoing.TryGetValue(edges[i].From, out List<int> edgeIndices))
        {
          edgeIndices = new List<int>();
          outgoing.Add(edges[i].From, edgeIndices);
        }
        edgeIndices.Add(i);
      }

      var remaining = new HashSet<int>(Enumerable.Range(0, edges.Count));
      var loops = new List<(double Area, Polyline Curve)>();
      while (remaining.Count > 0)
      {
        int firstIndex = remaining.OrderBy(index => index).First();
        var firstEdge = edges[firstIndex];
        var loop = new List<Point3d> { firstEdge.From, firstEdge.To };
        remaining.Remove(firstIndex);
        Point3d start = firstEdge.From;
        Point3d previous = firstEdge.From;
        Point3d current = firstEdge.To;
        int steps = 0;
        while (!current.Equals(start) && steps <= edges.Count)
        {
          if (!outgoing.TryGetValue(current, out List<int> edgeIndices))
            break;
          var candidates = edgeIndices.Where(remaining.Contains).ToList();
          if (candidates.Count == 0)
            break;
          int nextIndex = ChooseNextEdge(previous, current, edges, candidates);
          remaining.Remove(nextIndex);
          previous = current;
          current = edges[nextIndex].To;
          loop.Add(current);
          steps++;
        }

        if (!current.Equals(start))
          continue;
        var simpleLoop = RemoveCollinearVertices(loop);
        if (simpleLoop.Count < 4)
          continue;
        var worldLoop = new Polyline();
        bool hasWorldPoints = true;
        foreach (var canonicalPoint in simpleLoop)
        {
          if (!worldVertexByCanonical.TryGetValue(canonicalPoint, out Point3d worldPoint))
          {
            hasWorldPoints = false;
            break;
          }
          worldLoop.Add(worldPoint);
        }
        if (hasWorldPoints && worldLoop.IsClosed)
          loops.Add((LoopArea(simpleLoop), worldLoop));
      }

      foreach (var loop in loops.OrderByDescending(item => item.Area))
        bndCrvCol.Add(loop.Curve);
    }

    public double GetAveRadius()
    {
      double sum = 0;
      foreach (var it in strIdNeigh.OrderBy(id => id, StringComparer.Ordinal))
      {
        sum += cen.DistanceTo(ptMap[it].Item1);
      }

      return sum / strIdNeigh.Count;
    }
  }


  /// <summary>
  /// Menu enhancement
  /// </summary>
  static class Menu
  {
    public static void SelectMode(GH_Component _this, object sender, EventArgs e, ref string _mode, string _setTo)
    {
      _mode = _setTo;
      _this.Message = _mode.ToUpper();
      _this.ExpireSolution(true);
    }
  }
}
