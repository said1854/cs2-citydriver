using Colossal.Logging;
using Game;
using Game.Modding;
using Game.Rendering;
using Game.Serialization;

namespace CityDriver
{
    /// <summary>Entry point, loaded by the game from its local Mods folder.</summary>
    public sealed class Mod : IMod
    {
        public static readonly ILog Log = LogManager.GetLogger("CityDriver").SetShowsErrorsInUI(false);

        public static Settings Settings { get; private set; }

        public void OnLoad(UpdateSystem updateSystem)
        {
            Log.Info($"CityDriver {typeof(Mod).Assembly.GetName().Version} loading");
            Settings = new Settings(this);
            Settings.Register(this);
            updateSystem.UpdateAt<DriveSystem>(SystemUpdatePhase.Modification1);
            updateSystem.UpdateBefore<ChaseCameraSystem, CameraUpdateSystem>(SystemUpdatePhase.PreCulling);
            updateSystem.UpdateBefore<RouteOverlaySystem, OverlayRenderSystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateBefore<PreSerialize<DriveSystem>>(SystemUpdatePhase.Serialize);
            updateSystem.UpdateAfter<AfterSaveSystem, WriteSystem>(SystemUpdatePhase.Serialize);
        }

        public void OnDispose()
        {
            Log.Info("CityDriver disposing");
            Settings?.UnregisterInOptionsUI();
        }
    }
}
