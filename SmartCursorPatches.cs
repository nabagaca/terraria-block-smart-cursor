using System;
using System.Reflection;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using TerrariaModder.Core.Logging;

namespace BlockSmartCursor
{
    /// <summary>
    /// Harmony patch container for Terraria's native smart cursor block-line targeting.
    /// Keeps vanilla flow, then constrains final target selection to horizontal placement rules.
    /// </summary>
    internal static class SmartCursorPatches
    {
        private static ILogger _log;
        private static bool _patched;

        private static int? _lockedRowY;
        private static int _lastItemType = -1;
        private static int _lastPlayer = -1;
        [ThreadStatic]
        private static bool _shouldProcessBlocksLinesPostfix;

        internal static bool Enabled = true;

        /// <summary>
        /// Locates and applies Harmony hooks on the native smart cursor methods.
        /// </summary>
        internal static void Apply(Harmony harmony, ILogger log)
        {
            _log = log;
            if (_patched)
            {
                return;
            }

            try
            {
                MethodInfo smartLookup = typeof(SmartCursorHelper).GetMethod(
                    "SmartCursorLookup",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    [typeof(Player)],
                    null);

                Type usageType = typeof(SmartCursorHelper).GetNestedType(
                    "SmartCursorUsageInfo",
                    BindingFlags.Public);

                MethodInfo blocksLines = typeof(SmartCursorHelper).GetMethod(
                    "Step_BlocksLines",
                    BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    [usageType, typeof(int).MakeByRefType(), typeof(int).MakeByRefType()],
                    null);

                MethodInfo lookupPrefix = typeof(SmartCursorPatches).GetMethod(
                    nameof(SmartCursorLookup_Prefix),
                    BindingFlags.NonPublic | BindingFlags.Static);

                MethodInfo blocksPostfix = typeof(SmartCursorPatches).GetMethod(
                    nameof(Step_BlocksLines_Postfix),
                    BindingFlags.NonPublic | BindingFlags.Static);
                MethodInfo blocksPrefix = typeof(SmartCursorPatches).GetMethod(
                    nameof(Step_BlocksLines_Prefix),
                    BindingFlags.NonPublic | BindingFlags.Static);

                if (smartLookup == null || blocksLines == null || lookupPrefix == null || blocksPrefix == null || blocksPostfix == null)
                {
                    log.Error("[BlockSmartCursor] Failed to find smart cursor methods. Patch not applied.");
                    return;
                }

                harmony.Patch(smartLookup, prefix: new HarmonyMethod(lookupPrefix));
                harmony.Patch(
                    blocksLines,
                    prefix: new HarmonyMethod(blocksPrefix),
                    postfix: new HarmonyMethod(blocksPostfix));
                _patched = true;

                log.Info("[BlockSmartCursor] Patched SmartCursorLookup and Step_BlocksLines");
            }
            catch (Exception ex)
            {
                log.Error($"[BlockSmartCursor] Patch error: {ex.Message}");
            }
        }

        /// <summary>
        /// Clears per-use lock state so stale targeting data does not carry across item/player/context changes.
        /// </summary>
        internal static void ResetState()
        {
            _lockedRowY = null;
            _lastItemType = -1;
            _lastPlayer = -1;
        }

        /// <summary>
        /// Runs before vanilla SmartCursorLookup.
        /// Maintains and resets our cached row lock based on current player/item/input state.
        /// </summary>
        private static void SmartCursorLookup_Prefix(Player player)
        {
            if (player == null || !Enabled)
            {
                ResetState();
                return;
            }

            Item item = player.inventory[player.selectedItem];
            if (!Main.SmartCursorIsUsed || !player.controlUseItem || !IsSupportedBlockItem(item))
            {
                ResetState();
                return;
            }

            if (_lastPlayer != player.whoAmI || _lastItemType != item.type)
            {
                _lockedRowY = null;
            }

            _lastPlayer = player.whoAmI;
            _lastItemType = item.type;
        }

        /// <summary>
        /// Runs before Step_BlocksLines and captures whether this invocation is the block-placement path
        /// we should override. This prevents clobbering focus chosen by earlier smart-cursor steps (e.g. axe).
        /// </summary>
        private static void Step_BlocksLines_Prefix(SmartCursorHelper.SmartCursorUsageInfo providedInfo, ref int focusedX, ref int focusedY)
        {
            _shouldProcessBlocksLinesPostfix = ShouldProcessBlocksLinesCall(providedInfo, focusedX, focusedY);
        }

        /// <summary>
        /// Runs after vanilla Step_BlocksLines chooses a target.
        /// Replaces the result with our horizontal-only target, or clears focus if none is valid.
        /// </summary>
        private static void Step_BlocksLines_Postfix(SmartCursorHelper.SmartCursorUsageInfo providedInfo, ref int focusedX, ref int focusedY)
        {
            if (!_shouldProcessBlocksLinesPostfix || !Enabled || providedInfo?.player == null || providedInfo.item == null)
            {
                return;
            }

            if (!IsSupportedBlockItem(providedInfo.item))
            {
                return;
            }

            int rowY = EnsureLockedRow(providedInfo, focusedY);
            Point? horizontalTarget = FindBestHorizontalTarget(providedInfo, rowY);

            if (!horizontalTarget.HasValue)
            {
                focusedX = -1;
                focusedY = -1;
                return;
            }

            focusedX = horizontalTarget.Value.X;
            focusedY = horizontalTarget.Value.Y;
        }

        /// <summary>
        /// Mirrors vanilla Step_BlocksLines entry guards so we only alter the same invocations vanilla would handle.
        /// </summary>
        private static bool ShouldProcessBlocksLinesCall(SmartCursorHelper.SmartCursorUsageInfo providedInfo, int focusedX, int focusedY)
        {
            if (!Enabled || providedInfo == null || providedInfo.item == null)
            {
                return false;
            }

            int itemType = providedInfo.item.type;
            if (itemType < 0 || itemType >= ItemID.Count)
            {
                return false;
            }

            if (!Player.SmartCursorSettings.SmartBlocksEnabled)
            {
                return false;
            }

            if (focusedX != -1 || focusedY != -1)
            {
                return false;
            }

            if (providedInfo.item.createTile <= -1 || !IsAllowedNormalBlockPlacementItem(itemType))
            {
                return false;
            }

            if (providedInfo.item.createTile >= TileID.Count)
            {
                return false;
            }

            if (!Main.tileSolid[providedInfo.item.createTile] || Main.tileSolidTop[providedInfo.item.createTile] || Main.tileFrameImportant[providedInfo.item.createTile])
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Matches vanilla exclusions for smart block placement behavior.
        /// </summary>
        private static bool IsAllowedNormalBlockPlacementItem(int itemType)
        {
            return itemType != ItemID.StaffofRegrowth
                && itemType != ItemID.AcornAxe
                && !ItemID.Sets.GrassSeeds[itemType]
                && !ItemID.Sets.Moss[itemType];
        }

        /// <summary>
        /// Locks the working row for the current continuous placement action.
        /// Uses vanilla focus if available, otherwise the current screen target row.
        /// </summary>
        private static int EnsureLockedRow(SmartCursorHelper.SmartCursorUsageInfo providedInfo, int focusedY)
        {
            if (_lockedRowY.HasValue)
            {
                return _lockedRowY.Value;
            }

            int startRow = focusedY != -1 ? focusedY : providedInfo.screenTargetY;
            int clamped = Utils.Clamp(startRow, providedInfo.reachableStartY, providedInfo.reachableEndY);
            _lockedRowY = clamped;
            return clamped;
        }

        /// <summary>
        /// Scans the reachable row and returns the closest valid horizontal block target.
        /// Applies cursor-facing side filtering and adjacency support checks.
        /// </summary>
        private static Point? FindBestHorizontalTarget(SmartCursorHelper.SmartCursorUsageInfo providedInfo, int rowY)
        {
            float bestDistance = -1f;
            Point? best = null;

            int minX = Math.Max(providedInfo.reachableStartX, 1);
            int maxX = Math.Min(providedInfo.reachableEndX, Main.maxTilesX - 2);
            if (rowY <= 0 || rowY >= Main.maxTilesY - 1)
            {
                return null;
            }

            int facingDirection = GetFacingDirection(providedInfo);
            int playerTileX = (int)(providedInfo.Center.X / 16f);

            for (int x = minX; x <= maxX; x++)
            {
                if (facingDirection > 0 && x < playerTileX)
                {
                    continue;
                }

                if (facingDirection < 0 && x > playerTileX)
                {
                    continue;
                }

                if (!IsEmptyOrBreakableTile(x, rowY))
                {
                    continue;
                }

                // Mimic line-building behavior: candidate needs a solid neighbor on either side.
                bool leftSupport = IsSolidSupportTile(x - 1, rowY);
                bool rightSupport = IsSolidSupportTile(x + 1, rowY);
                if (!leftSupport && !rightSupport)
                {
                    continue;
                }

                float dist = Vector2.Distance(new Vector2(x, rowY) * 16f + Vector2.One * 8f, providedInfo.mouse);
                if (bestDistance < 0f || dist < bestDistance)
                {
                    bestDistance = dist;
                    best = new Point(x, rowY);
                }
            }

            return best;
        }

        /// <summary>
        /// Computes placement side from mouse-vs-player horizontal offset.
        /// Falls back to player.direction when mouse is centered.
        /// </summary>
        private static int GetFacingDirection(SmartCursorHelper.SmartCursorUsageInfo providedInfo)
        {
            float mouseOffset = providedInfo.mouse.X - providedInfo.Center.X;
            if (mouseOffset > 0f)
            {
                return 1;
            }

            if (mouseOffset < 0f)
            {
                return -1;
            }

            return providedInfo.player.direction >= 0 ? 1 : -1;
        }

        /// <summary>
        /// Determines whether the held item is a placeable solid block we should handle.
        /// </summary>
        private static bool IsSupportedBlockItem(Item item)
        {
            if (item == null)
            {
                return false;
            }

            if (item.createTile < 0 || item.createTile >= TileID.Count)
            {
                return false;
            }

            if (!Main.tileSolid[item.createTile] || Main.tileSolidTop[item.createTile] || Main.tileFrameImportant[item.createTile])
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// True when the destination tile can be replaced by placement logic.
        /// </summary>
        private static bool IsEmptyOrBreakableTile(int x, int y)
        {
            Tile tile = Main.tile[x, y];
            if (tile == null)
            {
                return false;
            }

            if (!tile.active())
            {
                return true;
            }

            return Main.tileCut[tile.type] || TileID.Sets.BreakableWhenPlacing[tile.type];
        }

        /// <summary>
        /// True when a tile is active and counts as full solid support for side attachment.
        /// </summary>
        private static bool IsSolidSupportTile(int x, int y)
        {
            Tile tile = Main.tile[x, y];
            if (tile == null || !tile.active())
            {
                return false;
            }

            return Main.tileSolid[tile.type] && !Main.tileSolidTop[tile.type];
        }
    }
}
