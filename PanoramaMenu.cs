using CounterStrikeSharp.API;
using Cs2Menus;
using Microsoft.Extensions.Logging;

namespace AstraSkins;

internal sealed class PanoramaMenu : IDisposable
{
    private readonly Cs2MenusBridge _bridge;
    private readonly Dictionary<int, Cs2Menu> _menus = new();

    private PanoramaMenu(Cs2MenusBridge bridge)
    {
        _bridge = bridge;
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
            return new PanoramaMenu(bridge);
        }

        bridge.Dispose();
        logger.LogInformation("cs2menus exports were found, but its Metamod interface is inactive.");
        return null;
    }

    public bool Show(int slot, string title, IReadOnlyList<MenuOption> options, int cursor, float timeout,
        string? backLabel, string emptyLabel, Action<int> onSelect, Action onClose)
    {
        // cs2menus calls us from inside its menu dispatch. Modify or destroy a
        // menu on the next frame, after dispatch has finished.
        var offset = backLabel is null ? 0 : 1;
        var menu = _bridge.CreateMenu(MenuType.Panorama, title, (source, viewer, item) =>
        {
            Server.NextFrame(() =>
            {
                if (viewer == slot && _bridge.GetActiveMenu(slot) == source)
                {
                    onSelect(item - offset);
                }
            });
        });
        try
        {
            // The Workshop update renamed the list's text panels. Showcase
            // keeps the same label bindings across both addon versions.
            menu.SetLayout(MenuLayout.Showcase)
                .SetForceType()
                .SetCloseOnSelect(false)
                .SetExitButton(true)
                .SetStartItem(cursor + offset);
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

            if (backLabel is not null)
            {
                menu.AddItem(backLabel).SetPinnedItem(0);
            }

            if (options.Count == 0)
            {
                menu.AddItem(emptyLabel, disabled: true);
            }

            foreach (var option in options)
            {
                menu.AddItem(option.IsSelected ? $"✓ {option.Label}" : option.Label);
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
