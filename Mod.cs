using System;
using HarmonyLib;
using TerrariaModder.Core;
using TerrariaModder.Core.Logging;

namespace BlockSmartCursor
{
    public class Mod : IMod
    {
        public string Id => "block-smart-cursor";
        public string Name => "Block Smart Cursor";
        public string Version => "1.0.0";

        private ILogger _log;
        private ModContext _context;
        private Harmony _harmony;

        public void Initialize(ModContext context)
        {
            _log = context.Logger;
            _context = context;

            LoadConfig();

            _harmony = new Harmony("com.terrariamodder.blocksmartcursor");
            SmartCursorPatches.Apply(_harmony, _log);
            _log.Info("[BlockSmartCursor] Initialized");
        }

        public void OnConfigChanged()
        {
            LoadConfig();
            _log.Info($"[BlockSmartCursor] Config changed. Enabled={SmartCursorPatches.Enabled}");
        }

        public void OnWorldLoad()
        {
        }

        public void OnWorldUnload()
        {
            SmartCursorPatches.ResetState();
        }

        public void Unload()
        {
            try
            {
                _harmony?.UnpatchAll("com.terrariamodder.blocksmartcursor");
            }
            catch (Exception ex)
            {
                _log?.Warn($"[BlockSmartCursor] Unpatch failed: {ex.Message}");
            }

            SmartCursorPatches.ResetState();
            _log?.Info("[BlockSmartCursor] Unloaded");
        }

        private void LoadConfig()
        {
            SmartCursorPatches.Enabled = _context.Config.Get("enabled", true);
        }
    }
}

