using System;
using System.IO;
using Grasshopper.Kernel;
using Gsp;
using BeingAliveLanguage.BalCore;

namespace BeingAliveLanguage {
public class BALinfoExporter : GspComponent {
  public BALinfoExporter()
      : base("BAL_Info",
             "balInfo",
             "Check BAL version and whether everything is loaded correctly.",
             "BAL",
             "00::info") {}

  public override GH_Exposure Exposure => GH_Exposure.primary;
  protected override System.Drawing.Bitmap Icon => SysUtils.cvtByteBitmap(Properties.Resources.pluginIcon);
  public override Guid ComponentGuid => new Guid("dc1c6827-4e84-48f5-be11-a18e9f410291");

  protected override void RegisterInputParams(GH_InputParamManager pManager) {}

  protected override void RegisterOutputParams(GH_OutputParamManager pManager) {
    pManager.AddTextParameter(
        "Info", "info", "Plugin info for loading native lib.", GH_ParamAccess.item);
  }

  protected override void Solve(IGH_DataAccess DA) {
    try {
      string loadedPath = Native.LibraryPath;
      string libName = Path.GetFileName(loadedPath);
      string coreVersion = Native.CoreVersion();
      string pluginVersion = new BeingAliveLanguageInfo().AssemblyVersion;

      string infoText = $"Native library loaded successfully from: {loadedPath}\n" +
                        $"Library name: {libName}\n" +
                        $"Core version: {coreVersion}\n" +
                        $"Plugin version: {pluginVersion}";

      DA.SetData(0, infoText);
    } catch (Exception ex) {
      AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"Exception: {ex.Message}");
    }
  }
}
}
