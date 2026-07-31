using System;
using BepInEx;
using BepInEx.Logging;

[BepInPlugin(PluginGUID, PluginName, PluginVersion)]
[MycoMod(null, ModFlags.IsSandbox)]
public class MoreStackablesPlugin : BaseUnityPlugin
{
    public const string PluginGUID = "sparroh.morestackables";
    public const string PluginName = "MoreStackables";
    public const string PluginVersion = "1.0.2";

    internal new static ManualLogSource Logger;
    internal static MoreStackablesPlugin Instance;

    private static bool applied;

    private void Awake()
    {
        Instance = this;
        Logger = base.Logger;

        ConfigManager.Initialize(Config, Logger);

        PlayerData.AddRegisterUpgradesCallback(OnUpgradesRegistered);

        try
        {
            if (!applied && Global.Instance != null)
                OnUpgradesRegistered();
        }
        catch (Exception ex)
        {
            Logger.LogDebug($"[MoreStackables] Early apply skipped: {ex.Message}");
        }

        Logger.LogInfo($"{PluginName} v{PluginVersion} loaded.");
    }

    private void Update()
    {
        ConfigManager.Tick();
    }

    private void OnDestroy()
    {
        ConfigManager.Dispose();
        Instance = null;
    }

    private static void OnUpgradesRegistered()
    {
        if (applied)
            return;

        if (ConfigManager.EnableStackables == null || !ConfigManager.EnableStackables.Value)
        {
            Logger.LogInfo("[MoreStackables] Disabled in config; no flags changed.");
            applied = true;
            return;
        }

        try
        {
            if (Global.Instance == null)
            {
                Logger.LogWarning(
                    "[MoreStackables] Global.Instance is null; will retry on next registration callback.");
                return;
            }

            var logPromoted = ConfigManager.LogPromotedUpgrades != null && ConfigManager.LogPromotedUpgrades.Value;
            var promoted = StackFlagPromoter.Apply(logPromoted);
            applied = true;
            Logger.LogInfo($"[MoreStackables] Promoted {promoted} upgrade(s) from CanStackInMission to CanStack.");
        }
        catch (Exception ex)
        {
            Logger.LogError($"[MoreStackables] Failed to apply stack flags: {ex}");
        }
    }
}