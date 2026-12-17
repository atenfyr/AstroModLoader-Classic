using AstroModIntegrator;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

namespace AMLCustomRoutines
{
    public class ExampleCustomRoutineEA : CustomRoutine
    {
        public override string RoutineID => "ExampleCustomRoutineEA";
        public override bool Enabled => false;
        public override int APIVersion => 1;

        public override void Execute(ICustomRoutineAPI api)
        {
            api.LogToDisk("Integrator version: " + api.GetIntegratorVersion()?.ToString());
            api.LogToDisk("Game version: " + api.GetGameVersion()?.ToString());
            if (!api.GetEarlyAccess())
            {
                api.LogToDisk("Early access build is not being used, exiting routine");
                return;
            }
            api.LogToDisk("Early access build is being used");

            UAsset spinnerAsset = api.FindFile("/Game/UI/LoadingSpinner");

            foreach (Export exp in spinnerAsset.Exports)
            {
                if (exp is NormalExport nexp && nexp.ObjectName.ToString().Contains("TextBlock"))
                {
                    TextPropertyData? txt = nexp["Text"] as TextPropertyData;
                    if (txt == null) continue;
                    txt.CultureInvariantString = FString.FromString("Hello, AstroModLoader Classic!");
                    break;
                }
            }

            api.AddFile("/Game/UI/LoadingSpinner", spinnerAsset);

            api.LogToDisk("Completed " + RoutineID);
        }
    }
}
