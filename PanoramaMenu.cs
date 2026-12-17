using System.Text.Json;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Extensions;
using Cs2Menus;
using Microsoft.Extensions.Logging;

namespace AstraSkins;

internal sealed class PanoramaMenu : IDisposable
{
    // Studio has twelve visible picture slots, arranged in rows of three.
    private const int VisibleItems = 12;
    private const int ScrollStep = 3;
    private readonly Cs2MenusBridge _bridge;
    private readonly Dictionary<int, Cs2Menu> _menus = new();
    private readonly IReadOnlyDictionary<string, string> _images;

    public static int MoveViewport(int offset, int count, int direction) =>
        Math.Clamp(offset + direction * ScrollStep, 0, Math.Max(0, count - VisibleItems));

    private PanoramaMenu(Cs2MenusBridge bridge, IReadOnlyDictionary<string, string> images)
    {
        _bridge = bridge;
        _images = images;
    }

    private static IReadOnlyDictionary<string, string> LoadImages(string moduleDirectory, ILogger logger)
    {
        try
        {
            using var file = File.OpenRead(Path.Combine(moduleDirectory, "data", "preview_images.json"));
            var images = JsonSerializer.Deserialize<Dictionary<string, string>>(file) ?? new();
            logger.LogInformation("Loaded {Count} Astra Skins preview image mappings.", images.Count);
            return images;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not load Astra Skins preview images.");
            return new Dictionary<string, string>();
        }
    }

    public static PanoramaMenu? TryCreate(string moduleDirectory, ILogger logger)
    {
        var binary = Cs2MenusBridge.ResolveBinaryPath(Server.GameDirectory);
        if (!File.Exists(binary))
        {
            // CounterStrikeSharp's plugin directory also locates the game
            // directory when the engine reports a relative game path.
            var gameDirectory = Path.GetFullPath(Path.Combine(moduleDirectory, "..", "..", "..", ".."));
            binary = Cs2MenusBridge.ResolveBinaryPath(gameDirectory);
        }

        if (!Cs2MenusBridge.Load(binary))
        {
            logger.LogInformation("cs2menus could not bind to {Binary}.", binary);
            return null;
        }

        var bridge = new Cs2MenusBridge();
        if (bridge.Available)
        {
            return new PanoramaMenu(bridge, LoadImages(moduleDirectory, logger));
        }

        bridge.Dispose();
        logger.LogInformation("cs2menus exports were found, but its Metamod interface is inactive.");
        return null;
    }

    public bool Show(PlayerMenuState state, string title, IReadOnlyList<MenuOption> options, float timeout,
        Func<string, string> label, Action<int> onSelect, Action onClose)
    {
        // cs2menus calls us from inside its menu dispatch. Modify or destroy a
        // menu on the next frame, after dispatch has finished.
        var slot = state.Slot;
        var hasBack = state.BackStack.Count > 0;
        var dockItem = hasBack ? 1 : 0;
        var offset = dockItem + 1;
        var first = MoveViewport(state.PanoramaOffset, options.Count, 0);
        state.PanoramaOffset = first;
        string DockLabel() => label(state.PanoramaOnLeft ? "menu.move_right" : "menu.move_left");
        var menu = _bridge.CreateMenu(MenuType.Panorama, title, (source, viewer, item) =>
        {
            Server.NextFrame(() =>
            {
                if (viewer == slot && _bridge.GetActiveMenu(slot) == source)
                {
                    if (item == dockItem)
                    {
                        state.PanoramaOnLeft = !state.PanoramaOnLeft;
                        source.SetItemText(dockItem, DockLabel());
                        Cs2MenusBridge.SetMirrored(slot, state.PanoramaOnLeft);
                        HideUnusedHelp(slot);
                    }
                    else
                    {
                        onSelect(hasBack && item == 0 ? -1 : first + item - offset);
                    }
                }
            });
        });
        try
        {
            // Studio draws inventory art in a side panel and hands the mouse
            // back to the game when the player clicks outside it.
            menu.SetLayout(MenuLayout.Studio)
                .SetForceType()
                .SetCloseOnSelect(false)
                .SetExitButton(true);
            menu.Ended += (source, viewer, _) =>
            {
                if (viewer == slot && _menus.GetValueOrDefault(slot) == source)
                {
                    Server.NextFrame(() =>
                    {
                        if (_menus.GetValueOrDefault(slot) == source && _bridge.GetActiveMenu(slot) != source)
                        {
                            onClose();
                        }
                    });
                }
            };

            if (hasBack)
            {
                menu.AddItem(label("menu.back")).SetPinnedItem(0);
                menu.AddItem(DockLabel()).SetSecondaryItem(dockItem);
            }
            else
            {
                menu.AddItem(DockLabel()).SetPinnedItem(dockItem);
            }

            if (options.Count == 0)
            {
                menu.AddItem(label("menu.no_entries"), disabled: true);
            }

            for (var index = first; index < Math.Min(first + VisibleItems, options.Count); index++)
            {
                var option = options[index];
                var itemIndex = offset + index - first;
                menu.AddItem(option.IsSelected ? $"✓ {option.Label}" : option.Label);
                if (option.PreviewId is { } id && _images.TryGetValue(id, out var image))
                {
                    menu.SetItemImage(itemIndex, image);
                }

                if (option.IsSelected)
                {
                    menu.SetItemHighlight(itemIndex, true);
                }
            }

            if (!menu.Display(slot, timeout))
            {
                return false;
            }

            // The native renderer can offer HTML or chat when the Workshop
            // interface isn't available. In that case use AstraSkins' WASD UI.
            if (Cs2MenusBridge.GetActiveType(slot) != MenuType.Panorama)
            {
                return false;
            }

            Close(slot);
            _menus[slot] = menu;
            Cs2MenusBridge.SetMirrored(slot, state.PanoramaOnLeft);
            if (options.Count > VisibleItems)
            {
                Cs2MenusBridge.AddHint(slot, "W S", label("menu.scroll_hint"));
            }
            else
            {
                Cs2MenusBridge.HideHint(slot);
            }

            HideUnusedHelp(slot);
            return true;
        }
        finally
        {
            if (_menus.GetValueOrDefault(slot) != menu)
            {
                menu.Dispose();
            }
        }
    }

    private static void HideUnusedHelp(int slot)
    {
        // Older Studio layouts hide the help toggle by default. Newer Workshop
        // copies leave it visible even when this display has no help entries.
        var name = $"cs2menus_studio{slot}";
        var layout = Utilities.FindAllEntitiesByDesignerName<CCSCustomHudLayout>("custom_hud_layout")
            .FirstOrDefault(entity => entity.Entity?.Name == name);
        if (layout is not null)
        {
            layout.SetHasClass("cs_help", "hidden", true);
        }
    }

    public void Close(int slot)
    {
        if (_menus.Remove(slot, out var menu))
        {
            menu.Dispose();
        }
    }

    public void Dispose()
    {
        _menus.Clear();
        _bridge.Dispose();
    }
}
