using GH_IO.Serialization;
using Grasshopper;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using BeingAliveLanguage.BalCore;

namespace BeingAliveLanguage
{
  /// <summary>
  /// 2D version of the tree component.
  /// </summary>
  public class BALtree2d : GH_Component
  {
    public BALtree2d()
        : base("Tree_2D", "balTree_2D", "Generate the 2D version of BAL tree.", "BAL", "03::plant") { }

    // string modeUnitary = "non-unitary";
    protected override System.Drawing.Bitmap Icon =>
        SysUtils.cvtByteBitmap(Properties.Resources.balTree2D);
    public override Guid ComponentGuid => new Guid("930148B1-014A-43AA-845C-FB0C711D6AA0");

    protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
    {
      pManager.AddPlaneParameter("Plane",
                                 "P",
                                 "Base plane(s) where the tree(s) is drawn.",
                                 GH_ParamAccess.list,
                                 Plane.WorldXY);
      pManager.AddNumberParameter("Height", "H", "Height of the tree.", GH_ParamAccess.list);
      pManager.AddIntegerParameter("Phase", "phase", "Phase of the tree.", GH_ParamAccess.list);
      pManager.AddNumberParameter("TopBranchAngle",
                                  "tbAng",
                                  "Opening angle of top branches in degrees (5-60).",
                                  GH_ParamAccess.list,
                                  35.0);
      pManager[3].Optional = true;
      pManager.AddNumberParameter("SideBranchAngle",
                                  "sbAng",
                                  "Opening angle of side branches in degrees (30-120).",
                                  GH_ParamAccess.list,
                                  95.0);
      pManager[4].Optional = true;
    }

    protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
    {
      pManager.AddCurveParameter("Trunk", "T", "Tree trunk curves.", GH_ParamAccess.tree);
      pManager.AddCurveParameter("CanopyCurve",
                                 "CC",
                                 "A curve on top of the tree that represents its canopy.",
                                 GH_ParamAccess.tree);
      pManager.AddCurveParameter("SideBranch", "SB", "Tree side branch curves.", GH_ParamAccess.tree);
      pManager.AddCurveParameter("TopBranch", "TB", "Tree top branch curves.", GH_ParamAccess.tree);
      pManager.AddGenericParameter(
          "TreeInfo", "Tinfo", "Information about the tree.", GH_ParamAccess.list);
      // pManager.AddCurveParameter("Debug", "debug", "Debug curves.", GH_ParamAccess.tree);
    }

    protected override void SolveInstance(IGH_DataAccess DA)
    {
      var plnLst = new List<Rhino.Geometry.Plane>();
      if (!DA.GetDataList("Plane", plnLst))
      {
        return;
      }

      var hLst = new List<double>();
      if (!DA.GetDataList("Height", hLst))
      {
        return;
      }

      var phLst = new List<int>();
      if (!DA.GetDataList("Phase", phLst))
      {
        return;
      }

      var sideAngLst = new List<double>();
      DA.GetDataList("SideBranchAngle", sideAngLst);

      var topAngLst = new List<double>();
      DA.GetDataList("TopBranchAngle", topAngLst);

      var trunk = new List<Curve>();
      var canopyC = new List<Curve>();
      var sideB = new List<Curve>();
      var topB = new List<Curve>();
      var tInfoLst = new List<TreeProperty>();

      //! 1. determine horizontal scaling factor of the trees
      var tscal = new List<Tuple<double, double>>();
      var treeCol = new List<Tree2D>();

      if (plnLst.Count == 0)
        return;
      else if (plnLst.Count > 1)
      {
        if (hLst.Count == 1)
          hLst = Enumerable.Repeat(hLst[0], plnLst.Count).ToList();
        else if (hLst.Count != plnLst.Count)
        {
          AddRuntimeMessage(GH_RuntimeMessageLevel.Error,
                            "Height # does not match Plane #, please check.");
          return;
        }

        if (phLst.Count == 1)
          phLst = Enumerable.Repeat(phLst[0], plnLst.Count).ToList();
        else if (phLst.Count != plnLst.Count)
        {
          AddRuntimeMessage(GH_RuntimeMessageLevel.Error,
                            "Phase # does not match Plane #, please check.");
          return;
        }

        // Handle angle list - replicate single value or validate count
        if (sideAngLst.Count == 0)
          sideAngLst = Enumerable.Repeat(95.0, plnLst.Count).ToList();
        else if (sideAngLst.Count == 1)
          sideAngLst = Enumerable.Repeat(sideAngLst[0], plnLst.Count).ToList();
        else if (sideAngLst.Count != plnLst.Count)
        {
          AddRuntimeMessage(GH_RuntimeMessageLevel.Error,
                            "SideBranchAngle # does not match Plane #, please check.");
          return;
        }

        if (topAngLst.Count == 0)
          topAngLst = Enumerable.Repeat(35.0, plnLst.Count).ToList();
        else if (topAngLst.Count == 1)
          topAngLst = Enumerable.Repeat(topAngLst[0], plnLst.Count).ToList();
        else if (topAngLst.Count != plnLst.Count)
        {
          AddRuntimeMessage(GH_RuntimeMessageLevel.Error,
                            "TopBranchAngle # does not match Plane #, please check.");
          return;
        }

        // Validate angle range
        foreach (var ang in sideAngLst)
        {
          if (ang < 30 || ang > 120)
          {
            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning,
                              "SideBranchAngle should be within [30, 120]. Values will be clamped.");
            break;
          }
        }

        foreach (var ang in topAngLst)
        {
          if (ang < 5 || ang > 60)
          {
            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning,
                              "TopBranchAngle should be within [5, 60]. Values will be clamped.");
            break;
          }
        }

        // Create a copy of plane list for sorting (while keeping original order intact)
        var sortedPlaneIndices = Enumerable.Range(0, plnLst.Count).ToList();
        sortedPlaneIndices.Sort((i1, i2) =>
        {
          Vector3d res = plnLst[i1].Origin - plnLst[i2].Origin;
          if (Math.Abs(res[0]) > 1e-5)
            return plnLst[i1].OriginX.CompareTo(plnLst[i2].OriginX);
          else if (Math.Abs(res[1]) > 1e-5)
            return plnLst[i1].OriginY.CompareTo(plnLst[i2].OriginY);
          else  // align on z axis or overlap, use the same criteria
            return plnLst[i1].OriginZ.CompareTo(plnLst[i2].OriginZ);
        });

        // Calculate distances between sorted planes
        var distLst = new List<double>();
        for (int i = 0; i < sortedPlaneIndices.Count - 1; i++)
        {
          int currentIdx = sortedPlaneIndices[i];
          int nextIdx = sortedPlaneIndices[i + 1];
          var dis = plnLst[currentIdx].Origin.DistanceTo(plnLst[nextIdx].Origin);
          distLst.Add(dis);
        }

        //! 2. Draw trees in original order, collect tree widths
        var widCol = new List<double>();
        for (int i = 0; i < plnLst.Count; i++)
        {
          // Clamp angle to valid range
          double clampedSideAngle = Math.Max(30, Math.Min(120, sideAngLst[i]));
          double clampedTopAngle = Math.Max(5, Math.Min(60, topAngLst[i]));
          var t = new Tree2D(plnLst[i], hLst[i], false, clampedSideAngle, clampedTopAngle);
          var res = t.GrowToPhase(phLst[i]);

          if (!res.Item1)
          {
            AddRuntimeMessage(GH_RuntimeMessageLevel.Error, res.Item2);
            return;
          }

          treeCol.Add(t);
          widCol.Add(t.CalWidth());
        }

        //! 3. Calculate scaling factors between sorted trees
        var inbetweenScale = new List<double>();
        for (int i = 0; i < distLst.Count; i++)
        {
          int firstIdx = sortedPlaneIndices[i];
          int secondIdx = sortedPlaneIndices[i + 1];
          inbetweenScale.Add(
              Math.Min(1, distLst[i] / ((widCol[firstIdx] + widCol[secondIdx]) * 0.5)));
        }

        //! 4. Map scaling factors back to original order
        // For each tree, find its position in the sorted list
        for (int i = 0; i < plnLst.Count; i++)
        {
          int sortedPosition = sortedPlaneIndices.IndexOf(i);

          double leftScale = 1.0;
          double rightScale = 1.0;

          // If not the leftmost tree, get scale from left
          if (sortedPosition > 0)
          {
            leftScale = inbetweenScale[sortedPosition - 1];
          }

          // If not the rightmost tree, get scale from right
          if (sortedPosition < sortedPlaneIndices.Count - 1)
          {
            rightScale = inbetweenScale[sortedPosition];
          }

          tscal.Add(Tuple.Create(leftScale, rightScale));
        }
      }
      else if (plnLst.Count == 1)  // special case: only one tree
      {
        // Handle angle for single tree
        double singleSideAngle = sideAngLst.Count > 0 ? sideAngLst[0] : 95.0;
        singleSideAngle = Math.Max(30, Math.Min(120, singleSideAngle));
        double singleTopAngle = topAngLst.Count > 0 ? topAngLst[0] : 35.0;
        singleTopAngle = Math.Max(5, Math.Min(60, singleTopAngle));

        tscal.Add(Tuple.Create(1.0, 1.0));
        treeCol.Add(new Tree2D(plnLst[0], hLst[0], false, singleSideAngle, singleTopAngle));
        var res = treeCol.Last().GrowToPhase(phLst[0]);

        if (!res.Item1)
        {
          AddRuntimeMessage(GH_RuntimeMessageLevel.Error, res.Item2);
          return;
        }
      }

      //! 5. scale each tree and output
      foreach (var (t, i) in treeCol.Select((t, i) => (t, i)))
      {
        t.Scale(tscal[i]);

        // output the curves
        trunk.Add(t.mCurTrunk);
        canopyC.Add(t.mCurCanopy);
        sideB.AddRange(t.mSideBranch);
        topB.AddRange(t.mSubBranch);
      }

      //! 6. compose tree info for downstream compoment usage
      foreach (var t in treeCol)
      {
        tInfoLst.Add(new TreeProperty(t.mPln, t.mCurPhase, t.mHeight, t.mRadius, 1));
      }

      DA.SetDataList("Trunk", trunk);
      DA.SetDataList("CanopyCurve", canopyC);
      DA.SetDataList("SideBranch", sideB);
      DA.SetDataList("TopBranch", topB);
      DA.SetDataList("TreeInfo", tInfoLst);
    }
  }

  /// <summary>
  /// The 3D version of the tree component.
  /// </summary>
  /// <summary>
  /// The first part of the 3D tree component - generates tree objects.
  /// </summary>
  public class BALtree3dComposer : GH_Component
  {
    public BALtree3dComposer()
        : base("Tree_3D_Composer",
               "balTree_3dComposer",
               "Compose the 3D version of BAL tree.",
               "BAL",
               "03::plant")
    { }

    protected override System.Drawing.Bitmap Icon =>
        SysUtils.cvtByteBitmap(Properties.Resources.balTreeComposer);
    public override Guid ComponentGuid => new Guid("23af7e5d-7c82-48e6-9c7a-fb7d36e8451f");

    protected override void RegisterInputParams(GH_InputParamManager pManager)
    {
      pManager.AddPlaneParameter("Plane",
                                 "P",
                                 "Base plane(s) where the tree(s) is drawn.",
                                 GH_ParamAccess.item,
                                 Plane.WorldXY);
      pManager.AddNumberParameter(
          "GlobalScale", "globalS", "Global scale of the tree.", GH_ParamAccess.item, 1);
      pManager.AddNumberParameter(
          "TrunkScale", "trunkS", "Trunk scale of the tree.", GH_ParamAccess.item, 1);
      pManager.AddNumberParameter("SpreadAngleMain",
                                  "angMain",
                                  "Spread angle of the primary tree branches.",
                                  GH_ParamAccess.item,
                                  50);
      pManager.AddNumberParameter("SpreadAngleTop",
                                  "angTop",
                                  "Spread angle of the secontary tree branches (the top part).",
                                  GH_ParamAccess.item,
                                  35);
      pManager.AddIntegerParameter(
          "Phase", "phase", "Phase of the tree's growth.", GH_ParamAccess.item);
      pManager.AddIntegerParameter(
          "Seed", "seed", "Seed for random number to varify the tree shape.", GH_ParamAccess.item, 0);
      pManager.AddBooleanParameter("BranchRotation",
                                   "brRot",
                                   "Whether to rotate the branches sequentially.",
                                   GH_ParamAccess.item,
                                   false);
      pManager.AddIntegerParameter("DuplicateNumber",
                                   "dupNum",
                                   "[0-3] Number of top side branches for duplicate branching.",
                                   GH_ParamAccess.item,
                                   0);
      pManager.AddTextParameter("Id",
                                "id",
                                "An optional id of the tree or tree group, used for selecting " +
                                    "trees in the same group in the renderer.",
                                GH_ParamAccess.item,
                                "");
    }

    protected override void RegisterOutputParams(GH_OutputParamManager pManager)
    {
      pManager.AddGenericParameter(
          "Tree Objects",
          "Tree_Out",
          "Tree objects that can be passed to renderer or interaction components.",
          GH_ParamAccess.item);
    }

    protected override void SolveInstance(IGH_DataAccess DA)
    {
      #region Input Check
      var pln = new Plane();
      if (!DA.GetData("Plane", ref pln))
        return;

      double gScale = 1;
      if (!DA.GetData("GlobalScale", ref gScale))
        return;
      if (gScale <= 0)
      {
        AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Global scale should be positive.");
        return;
      }

      double tScale = 1;
      if (!DA.GetData("TrunkScale", ref tScale))
        return;
      if (tScale <= 0)
      {
        AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Trunk scale should be positive.");
        return;
      }

      double angMain = 0;
      if (!DA.GetData("SpreadAngleMain", ref angMain))
      {
        return;
      }

      if (angMain < 0 || angMain > 90)
      {
        AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Angle should be within [0, 90].");
        return;
      }

      double angTop = 0;
      if (!DA.GetData("SpreadAngleTop", ref angTop))
      {
        return;
      }

      if (angTop < 0 || angTop > 90)
      {
        AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Angle should be within [0, 90].");
        return;
      }

      int phase = 1;
      if (!DA.GetData("Phase", ref phase))
      {
        return;
      }

      if (phase < 1)
      {
        AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Phase should be at least 1.");
        return;
      }

      int seed = 1;
      if (!DA.GetData("Seed", ref seed))
      {
        return;
      }

      if (seed < 0)
      {
        AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Seed should be non-negative.");
        return;
      }

      bool brRot = false;
      if (!DA.GetData("BranchRotation", ref brRot))
      {
        return;
      }

      int dupNum = 1;
      if (!DA.GetData("DuplicateNumber", ref dupNum))
      {
        return;
      }
      if (dupNum < 0 || dupNum > 3)
        AddRuntimeMessage(GH_RuntimeMessageLevel.Error,
                          "DuplicateNumber is out of range [0, 3], please check.");

      string id = "";
      if (!DA.GetData("Id", ref id))
      {
        return;
      }

      #endregion

      // Generate tree objects
      var curTree = new Tree3D(pln, gScale, tScale, seed, brRot, id);
      curTree.Generate(phase, angMain, angTop, dupNum);

      var treeObjects = new Tree3DWrapper(curTree);
      DA.SetData("Tree Objects", treeObjects);
    }
  }

  /// <summary>
  /// Wrapper class for Tree3D to hold additional information
  /// </summary>
  public class Tree3DWrapper : IGH_Goo
  {
    public Tree3D Tree { get; private set; }
    public int Phase { get; private set; }
    public double Height { get; private set; }
    public double Radius { get; private set; }

    public Tree3DWrapper()
    {
      Tree = null;
      Phase = 0;
      Height = 0;
      Radius = 0;
    }

    public Tree3DWrapper(Tree3D tree)
    {
      Tree = tree;
      Phase = tree.mPhase;
      Height = tree.mHeight;
      Radius = tree.mSoloRadius;
    }

    #region IGH_Goo implementation
    public bool IsValid => Tree != null;
    public string IsValidWhyNot => Tree == null ? "Tree object is null" : string.Empty;
    public string TypeName => "Tree3D Wrapper";
    public string TypeDescription => "Wrapper for Tree3D objects with phase information";

    public IGH_Goo Duplicate()
    {
      return new Tree3DWrapper(Tree);
    }

    public bool CastFrom(object source)
    {
      if (source is Tree3D tree)
      {
        Tree = tree;
        return true;
      }
      if (source is Tree3DWrapper wrapper)
      {
        Tree = wrapper.Tree;
        Phase = wrapper.Phase;
        return true;
      }
      return false;
    }

    public bool CastTo<T>(out T target)
    {
      if (typeof(T) == typeof(Tree3D))
      {
        target = (T)(object)Tree;
        return true;
      }
      target = default;
      return false;
    }

    public object ScriptVariable()
    {
      return Tree;
    }

    public override string ToString()
    {
      return $"Tree3D (Phase: {Phase})";
    }

    public IGH_GooProxy EmitProxy()
    {
      throw new NotImplementedException();
    }

    public bool Write(GH_IWriter writer)
    {
      throw new NotImplementedException();
    }

    public bool Read(GH_IReader reader)
    {
      throw new NotImplementedException();
    }
    #endregion
  }

  /// <summary>
  /// The second part of the 3D tree component - renders tree objects.
  /// </summary>
  public class BALtree3dRenderer : GH_Component
  {
    public BALtree3dRenderer()
        : base("Tree_3D_Renderer",
               "balTree_3dRender",
               "Render the 3D version of BAL tree.",
               "BAL",
               "03::plant")
    { }

    protected override System.Drawing.Bitmap Icon =>
        SysUtils.cvtByteBitmap(Properties.Resources.balTreeRenderer);
    public override Guid ComponentGuid => new Guid("fb920ed6-7c50-466b-8645-04eb5658a7f1");

    protected override void RegisterInputParams(GH_InputParamManager pManager)
    {
      pManager.AddGenericParameter(
          "Tree Objects", "Tree_In", "Tree objects generated by to render.", GH_ParamAccess.tree);
      pManager.AddTextParameter(
          "Id",
          "id",
          "An optional id of the tree or tree group, used for selecting trees in the renderer.",
          GH_ParamAccess.item,
          "");
    }

    protected override void RegisterOutputParams(GH_OutputParamManager pManager)
    {
      pManager.AddCurveParameter("Trunk", "T", "Tree trunk curves.", GH_ParamAccess.tree);
      pManager.AddCurveParameter(
          "SideBranch", "SB", "Tree side branch curves (non-split).", GH_ParamAccess.tree);
      pManager.AddCurveParameter("TopBranch",
                                 "TB",
                                 "Tree top branch and duplicated branch curves (splitted).",
                                 GH_ParamAccess.tree);
      pManager.AddGenericParameter(
          "TreeInfo", "Tinfo", "Information about the tree.", GH_ParamAccess.tree);
    }

    protected override void SolveInstance(IGH_DataAccess DA)
    {
      // Get input data tree of tree objects
      if (!DA.GetDataTree("Tree Objects", out GH_Structure<IGH_Goo> inputTree))
      {
        return;
      }

      string selectionId = "";
      if (!DA.GetData("Id", ref selectionId))
      {
        return;
      }

      // Initialize output data trees
      DataTree<Curve> trunkCrv = new DataTree<Curve>();                    // trunk
      DataTree<Curve> singleBrCrv = new DataTree<Curve>();                 // side branches
      DataTree<Curve> splitBrCrv = new DataTree<Curve>();                  // top branches
      DataTree<TreeProperty> treeInfoTree = new DataTree<TreeProperty>();  // tree info

      // Process each path in the input data structure
      foreach (GH_Path inputPath in inputTree.Paths)
      {
        // Get all trees in current branch
        var trees = inputTree.get_Branch(inputPath);

        for (int treeIdx = 0; treeIdx < trees.Count; treeIdx++)
        {
          Tree3DWrapper treeWrapper = trees[treeIdx] as Tree3DWrapper;
          if (treeWrapper == null || !treeWrapper.IsValid)
          {
            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning,
                              "Some tree object from the input is invalid.");
            continue;
          }

          if (treeWrapper.Tree.mId != selectionId)
            continue;

          // use the input path for placing objects
          var treePath = inputPath;

          var trunk = treeWrapper.Tree.GetTrunk();
          trunkCrv.AddRange(trunk, treePath);

          // Process branches
          var (branches, splitFlags) = treeWrapper.Tree.GetBranch();
          int maxPhase = branches.Keys.Max();

          foreach (var phase in branches.Keys)
          {
            var phasePath = treePath.AppendElement(phase);
            var phaseBranches = branches[phase];
            var phaseFlags = splitFlags[phase];

            for (int i = 0; i < phaseBranches.Count; i++)
            {
              var targetTree = phaseFlags[i] ? splitBrCrv : singleBrCrv;
              targetTree.Add(phaseBranches[i], phasePath);
            }
          }

          // Calculate tree height
          treeInfoTree.Add(new TreeProperty(treeWrapper.Tree.mPln,
                                            treeWrapper.Phase,
                                            treeWrapper.Height,
                                            treeWrapper.Radius,
                                            treeWrapper.Tree.mScaledLen),
                           treePath);
        }
      }

      // Add tree info to corresponding path in output tree
      DA.SetDataTree(0, trunkCrv);
      DA.SetDataTree(1, singleBrCrv);
      DA.SetDataTree(2, splitBrCrv);
      DA.SetDataTree(3, treeInfoTree);
    }
  }

  public class BALtreeInteraction : GH_Component
  {
    public BALtreeInteraction()
        : base("Forest Interaction",
               "balForest",
               "Create interactions between trees based on space, shading, etc. to simulate tree " +
                   "status in a forest.",
               "BAL",
               "03::plant")
    { }

    protected override System.Drawing.Bitmap Icon =>
        SysUtils.cvtByteBitmap(Properties.Resources.balTreeInteraction);
    public override Guid ComponentGuid => new Guid("31624b38-fb3c-4028-9b92-dfd654a8337f");

    protected override void RegisterInputParams(GH_InputParamManager pManager)
    {
      pManager.AddGenericParameter(
          "T -> Interaction",
          "tToInteract",
          "The collection of tree objects in various species before interaction.",
          GH_ParamAccess.list);
    }

    protected override void RegisterOutputParams(GH_OutputParamManager pManager)
    {
      pManager.AddGenericParameter(
          "Interaction -> T",
          "tAfterInteract",
          "The collection of tree objects in various species after interaction.",
          GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess DA)
    {
      // Get the input tree objects
      List<Tree3DWrapper> treeWrappers = new List<Tree3DWrapper>();
      if (!DA.GetDataList("T -> Interaction", treeWrappers) || treeWrappers.Count == 0)
      {
        AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "No tree objects provided.");
        return;
      }

      // Extract Tree3D objects and collect their positions
      List<Tree3D> trees = new List<Tree3D>();
      List<Point3d> treePositions = new List<Point3d>();
      List<Tree3DWrapper> processedTrees = new List<Tree3DWrapper>();

      foreach (var wrapper in treeWrappers)
      {
        // check if wrapper is valid
        if (wrapper != null && wrapper.IsValid)
        {
          trees.Add(wrapper.Tree.Copy());
          treePositions.Add(wrapper.Tree.mPln.Origin);
        }
        else
        {
          AddRuntimeMessage(GH_RuntimeMessageLevel.Warning,
                            "One or more tree objects are invalid, these trees are omitted.");
        }
      }

      // For each tree, find its nearest neighbors using KD-tree (O(n log n) instead of O(n²))
      List<List<Point3d>> nearestNeighbors = new List<List<Point3d>>();
      Utils.GetLstNearestPoint(treePositions, out nearestNeighbors, 6);

      // Check for overlapping trees using the already-computed nearest neighbors
      // This avoids redundant O(n²) comparisons by only checking nearby trees
      for (int i = 0; i < trees.Count; i++)
      {
        if (i >= nearestNeighbors.Count || nearestNeighbors[i].Count == 0)
          continue;

        // Only check against the nearest neighbors (already sorted by distance from KD-tree)
        Point3d nearestPt = nearestNeighbors[i][0];
        double actualDist = treePositions[i].DistanceTo(nearestPt);

        // Find the index of the nearest tree to get its radius
        int nearestIdx = treePositions.FindIndex(p => p.DistanceTo(nearestPt) < 1e-6);
        if (nearestIdx < 0 || nearestIdx == i)
          continue;

        // Consider both trees' radii: warn if distance is less than 25% of combined radii
        double minDist = 0.25 * (trees[i].mSoloRadius + trees[nearestIdx].mSoloRadius);

        // Only warn once per pair (when i < nearestIdx to avoid duplicate warnings)
        if (actualDist < minDist && i < nearestIdx)
        {
          AddRuntimeMessage(GH_RuntimeMessageLevel.Warning,
                            $"Trees at positions {i} and {nearestIdx} are very close (dist: {actualDist:F2}, " +
                            $"min recommended: {minDist:F2}). Interaction still applied.");
        }
      }

      // Apply the interaction effects
      if (nearestNeighbors.Count == 0)
      {
        AddRuntimeMessage(GH_RuntimeMessageLevel.Warning,
                          "No forest interaction happens. Either trees have no neighbour, or " +
                              "something wrong happens.");
        processedTrees = treeWrappers;
      }
      else
      {
        for (int i = 0; i < trees.Count; i++)
        {
          // Set the nearest trees for this tree
          trees[i].SetNearestTrees(nearestNeighbors[i]);
          trees[i].ForestInteract();
          processedTrees.Add(new Tree3DWrapper(trees[i]));
        }
      }

      // Output the processed trees
      DA.SetDataList("Interaction -> T", processedTrees);
    }
  }

  /// <summary>
  /// The canopy component for the 3D tree (mesh format).
  /// </summary>
  public class BALtreeEnergyCanopy : GH_Component
  {
    public BALtreeEnergyCanopy()
        : base("Tree Energy Canopy",
               "balEnergyCanopy",
               "Generate the energy canopy of the 3D tree for energy analysis.",
               "BAL",
               "03::plant")
    { }

    protected override System.Drawing.Bitmap Icon =>
        SysUtils.cvtByteBitmap(Properties.Resources.balTree3DVolume);
    public override Guid ComponentGuid => new Guid("73fc1cbd-f7b7-4b0c-ad39-cc88bbfdf385");

    protected override void RegisterInputParams(GH_InputParamManager pManager)
    {
      pManager.AddCurveParameter("Trunk", "T", "Tree trunk curves.", GH_ParamAccess.tree);
      pManager[0].Optional = true;

      pManager.AddNumberParameter("TrunkRadius",
                                  "T-r",
                                  "Tree trunk radius, for creating different sized trunk.",
                                  GH_ParamAccess.tree,
                                  1);
      pManager[1].Optional = true;

      pManager.AddCurveParameter("Branch", "B", "Tree branch curves.", GH_ParamAccess.tree);
    }

    protected override void RegisterOutputParams(GH_OutputParamManager pManager)
    {
      pManager.AddMeshParameter(
          "EnergyVolume", "E", "Energy volume for energy analysis.", GH_ParamAccess.tree);
    }

    private static Vector3d FindCylinderOrientation(Curve trunk, IEnumerable<GH_Curve> branches)
    {
      Vector3d axis = trunk.TangentAtStart;
      if (!axis.Unitize())
        return Vector3d.Zero;

      foreach (GH_Curve branch in branches)
      {
        if (branch == null || branch.Value == null)
          continue;
        Vector3d direction = branch.Value.PointAtEnd - branch.Value.PointAtStart;
        if (!direction.Unitize())
          continue;

        Vector3d projected = direction - axis * (direction * axis);
        if (projected.Length > 1e-12 && projected.Unitize())
          return projected;
      }
      return Vector3d.Zero;
    }

    protected override void SolveInstance(IGH_DataAccess DA)
    {
      #region input check

      // var plnLst = new List<Plane>();
      if (!DA.GetDataTree("Trunk", out GH_Structure<GH_Curve> trunckCol) || trunckCol == null)
        trunckCol = new GH_Structure<GH_Curve>();
      if (!DA.GetDataTree("TrunkRadius", out GH_Structure<GH_Number> trunckRadiiCol) ||
          trunckRadiiCol == null)
        trunckRadiiCol = new GH_Structure<GH_Number>();
      if (!DA.GetDataTree("Branch", out GH_Structure<GH_Curve> branchCol))
      {
        return;
      }

      // Check if there is only one element in trunkRadiiCol
      if (trunckRadiiCol.PathCount == 1)
      {
        var radiusBranch = trunckRadiiCol.get_Branch(0);
        if (radiusBranch != null && radiusBranch.Count > 0)
        {
          var singleRadius = radiusBranch[0] as GH_Number;
          var expandedRadii = new GH_Structure<GH_Number>();
          for (int i = 0; i < trunckCol.PathCount; i++)
          {
            var trunkPath = trunckCol.Paths[i];
            var trunkBranch = trunckCol.get_Branch(trunkPath);
            if (singleRadius != null && trunkBranch != null && trunkBranch.Count > 0)
              expandedRadii.Append(singleRadius, new GH_Path(i));
          }
          trunckRadiiCol = expandedRadii;
        }
      }

      int trunkPathCount = 0;
      foreach (var trunkPath in trunckCol.Paths)
      {
        var trunkBranch = trunckCol.get_Branch(trunkPath);
        if (trunkBranch != null && trunkBranch.Count > 0)
          trunkPathCount++;
      }

      // Check if the path count of branchCol matches that of trunckCol
      if (trunkPathCount > 0 && branchCol.PathCount != trunkPathCount)
      {
        AddRuntimeMessage(GH_RuntimeMessageLevel.Error,
                          "The path count of Branch does not match the path count of Trunk.");
        return;
      }

      #endregion

      List<Mesh> canopyVolLst = new List<Mesh>();
      List<Mesh> trunkVolLst = new List<Mesh>();
      DataTree<Mesh> energyVolTree = new DataTree<Mesh>();

      // take tree structure as input and generate energy canopy for each GH-tree-branch
      for (int i = 0; i < branchCol.PathCount; i++)
      {
        var pth = branchCol.Paths[i];
        var brPtCol = new List<Point3d>();

        List<GH_Curve> brLst = branchCol.get_Branch(pth) as List<GH_Curve>;
        brLst.ForEach(x =>
        {
          brPtCol.Add(x.Value.PointAtStart);
          brPtCol.Add(x.Value.PointAtEnd);
        });

        var brMesh = BalCore.MeshUtils.CreateCvxHull(brPtCol);
        if (brMesh == null)
        {
          AddRuntimeMessage(
              GH_RuntimeMessageLevel.Warning,
              $"Branch path {pth}: the branch points are in one plane or at one location, so this tree has no canopy mesh.");
          continue;
        }

        Mesh energyMesh = brMesh;
        var trunkBranch = trunckCol.PathExists(pth) ? trunckCol.get_Branch(pth) : null;
        if (trunkBranch != null && trunkBranch.Count > 0)
        {
          var trCrv = trunkBranch[0] as GH_Curve;
          var radiusBranch = trunckRadiiCol.PathExists(pth)
              ? trunckRadiiCol.get_Branch(pth)
              : null;
          var trR = radiusBranch != null && radiusBranch.Count > 0
              ? radiusBranch[0] as GH_Number
              : null;

          Mesh trunkMesh = trCrv == null || trR == null
              ? null
              : BalCore.MeshUtils.CreateCylinderMesh(
                  trCrv.Value, trR.Value, 8,
                  FindCylinderOrientation(trCrv.Value, brLst));
          if (trunkMesh == null)
          {
            AddRuntimeMessage(
                GH_RuntimeMessageLevel.Warning,
                $"Branch path {pth}: the trunk curve or radius is invalid, so the canopy uses the branch hull only.");
          }
          else
          {
            energyMesh = BalCore.MeshUtils.MergeMeshes(ref brMesh, ref trunkMesh);
          }
        }

        // Energy Canopy
        if (!energyMesh.IsValid || !energyMesh.IsClosed)
          AddRuntimeMessage(
              GH_RuntimeMessageLevel.Error,
              "Canopy mesh is not a closed valid mesh. Please check.");

        energyVolTree.Add(energyMesh, new GH_Path(i));
        ;
      }

      DA.SetDataTree(0, energyVolTree);
    }
  }
}
